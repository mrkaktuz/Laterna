using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.App;

/// <summary>The screens of the phone sign-in (HANDOFF 15a–15r).</summary>
public enum LoginStep
{
    /// <summary>15a–15d, 15i: the number (with its error or the FLOOD countdown).</summary>
    Number,
    /// <summary>15e–15h: the code.</summary>
    Code,
    /// <summary>15l–15m: the cloud password.</summary>
    Password,
    /// <summary>15j: no Telegram account on this number.</summary>
    NoAccount,
    /// <summary>15k: Telegram wants a login e-mail first.</summary>
    EmailRequired,
    /// <summary>15r: no connection (retry goes back to where it was).</summary>
    Offline,
    /// <summary>Signed in: the first wallpaper follows (15o–15q).</summary>
    Done,
}

/// <summary>
/// The phone sign-in as a state machine without UI (stage 3, I2): number → code → (password), every error a state of its
/// own (HANDOFF 15a–15r). The number, the code and the password are only passed to Telegram: never logged, never stored,
/// and forgotten after the sign-in (I2.3). One login session file at a time: a new attempt or "Other number"
/// throws the half-made one away (<paramref name="abandon"/>).
/// </summary>
public sealed class PhoneLoginFlow(
    Func<Task<IPhoneLogin?>> prepare,
    Func<IPhoneLogin, Task> signedIn,
    Func<IPhoneLogin, Task> abandon,
    Func<DateTimeOffset>? clock = null)
{
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private IPhoneLogin? _login;
    private LoginStep _beforeOffline = LoginStep.Number;
    private Func<Task>? _retry;

    public LoginStep Step { get; private set; } = LoginStep.Number;

    /// <summary>A request is running (the screen's button shows its spinner, 15d, pwd.checking).</summary>
    public bool Busy { get; private set; }

    /// <summary>The number as typed (formatted), kept while the sign-in runs; cleared after it.</summary>
    public string Phone { get; private set; } = "";

    public SentCode? Sent { get; private set; }

    /// <summary>When "Send again" becomes possible (null: never — Telegram offers no other way).</summary>
    public DateTimeOffset? ResendAt { get; private set; }

    /// <summary>Telegram asked to wait until then (FLOOD_WAIT, 15i; on the password screen pwd.flood).</summary>
    public DateTimeOffset? FloodUntil { get; private set; }

    /// <summary>The error of the current screen (under its field), null when none.</summary>
    public PhoneLoginError? Error { get; private set; }

    /// <summary>A request failed for another reason (Telegram answered oddly): login.errTitle under the field.</summary>
    public bool Failed { get; private set; }

    /// <summary>The cloud password's hint (shown, never logged).</summary>
    public string? PasswordHint { get; private set; }

    /// <summary>Anything above changed (UI thread when the calls come from it).</summary>
    public event Action? Changed;

    public bool FloodActive => FloodUntil is { } f && f > _now();

    public bool CanResend => Step == LoginStep.Code && !Busy && ResendAt is { } at && at <= _now() && !FloodActive;

    /// <summary>"Next" on 15a: checks the number (8–15 digits, 15c) and asks Telegram for the code.</summary>
    public Task SendAsync(string field)
    {
        Phone = PhoneNumbers.Format(field);
        if (!PhoneNumbers.IsPlausible(Phone)) { Set(LoginStep.Number, PhoneLoginError.PhoneInvalid); return Task.CompletedTask; }
        return RunAsync(LoginStep.Number, async () =>
        {
            await DropAsync();
            _login = await prepare() ?? throw new InvalidOperationException("No Telegram client.");
            Take(await _login.SendCodeAsync(PhoneNumbers.ForTelegram(Phone)));
            Step = LoginStep.Code;
        });
    }

    /// <summary>The code (spaces and dashes dropped); 15g wrong, 15h expired.</summary>
    public Task SubmitCodeAsync(string code)
    {
        // A word or phrase from the SMS goes as typed (trimmed); a number code as its digits.
        var digits = Sent?.Channel == CodeChannel.Word ? code.Trim() : PhoneNumbers.Digits(code);
        return RunAsync(LoginStep.Code, async () =>
        {
            var result = await Login().SubmitCodeAsync(digits);
            switch (result)
            {
                case CodeResult.SignedIn: await FinishAsync(); break;
                case CodeResult.PasswordNeeded p: PasswordHint = p.Hint; Step = LoginStep.Password; break;
            }
        });
    }

    /// <summary>"Send again" (not before Telegram allows it, I2.2).</summary>
    public Task ResendAsync()
    {
        if (!CanResend) return Task.CompletedTask;
        // An expired code cannot be "sent again" (Telegram answers PHONE_CODE_EXPIRED again): a new code instead.
        var expired = Error == PhoneLoginError.CodeExpired;
        return RunAsync(LoginStep.Code, async () =>
            Take(expired ? await Login().SendCodeAsync(PhoneNumbers.ForTelegram(Phone)) : await Login().ResendCodeAsync()));
    }

    public Task SubmitPasswordAsync(string password) =>
        RunAsync(LoginStep.Password, async () =>
        {
            await Login().SubmitPasswordAsync(password);
            await FinishAsync();
        });

    /// <summary>"Change" / "Other number" / Back from the code or password: the number stays in the field (15a).</summary>
    public async Task OtherNumberAsync()
    {
        if (Busy) return;
        await DropAsync();
        Sent = null;
        ResendAt = null;
        PasswordHint = null;
        Set(LoginStep.Number, null);
    }

    /// <summary>15k "Try again" (a new code for the same number) and 15r "Retry now".</summary>
    public Task RetryAsync()
    {
        if (Step == LoginStep.EmailRequired) return SendAsync(Phone);
        if (Step == LoginStep.Offline && _retry is { } again) return again();
        return Task.CompletedTask;
    }

    /// <summary>The sign-in page is gone (app closed, signed in elsewhere): the half-made session goes.</summary>
    public Task CancelAsync() => DropAsync();

    private IPhoneLogin Login() => _login ?? throw new PhoneLoginException(PhoneLoginError.Restart);

    private void Take(SentCode sent)
    {
        Sent = sent;
        ResendAt = sent.ResendAfter is { } wait ? _now() + wait : sent.Next is not null ? _now() : null;
    }

    private async Task RunAsync(LoginStep at, Func<Task> work)
    {
        if (Busy) return;
        if (FloodActive) { Changed?.Invoke(); return; }
        Busy = true;
        Error = null;
        Failed = false;
        Changed?.Invoke();
        try
        {
            await work();
        }
        catch (PhoneLoginException ex)
        {
            switch (ex.Error)
            {
                case PhoneLoginError.NoAccount: await DropAsync(); Step = LoginStep.NoAccount; break;
                case PhoneLoginError.EmailSetupRequired: await DropAsync(); Step = LoginStep.EmailRequired; break;
                case PhoneLoginError.Restart: await DropAsync(); Step = LoginStep.Number; Error = null; Failed = true; break;
                case PhoneLoginError.CodeExpired: Step = LoginStep.Code; Error = ex.Error; ResendAt = _now(); break;
                default: Step = at; Error = ex.Error; break;
            }
        }
        catch (FloodWaitException ex)
        {
            AppLog.Warn($"Phone sign-in: Telegram asks to wait {ex.Seconds} s.");
            FloodUntil = _now().AddSeconds(ex.Seconds);
            Step = at;
        }
        catch (Exception ex) when (NetworkErrors.IsNetwork(ex))
        {
            AppLog.Warn($"Phone sign-in: no connection ({ex.GetType().Name}).");
            _beforeOffline = at;
            _retry = () => { Step = _beforeOffline; return RunAsync(at, work); };
            Step = LoginStep.Offline;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Phone sign-in failed ({ex.GetType().Name}).");
            Step = at;
            Failed = true;
        }
        finally
        {
            Busy = false;
            Changed?.Invoke();
        }
    }

    private async Task FinishAsync()
    {
        var login = Login();
        _login = null;
        await signedIn(login);
        Phone = "";              // the number is not kept after the sign-in (I2.3)
        Sent = null;
        PasswordHint = null;
        Step = LoginStep.Done;
    }

    private async Task DropAsync()
    {
        var login = _login;
        _login = null;
        if (login is null) return;
        await login.CancelAsync();
        await abandon(login);
    }

    private void Set(LoginStep step, PhoneLoginError? error)
    {
        Step = step;
        Error = error;
        Failed = false;
        Changed?.Invoke();
    }
}

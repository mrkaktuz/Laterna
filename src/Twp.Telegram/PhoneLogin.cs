using TL;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.Telegram;

// The library marks the raw auth.* calls obsolete in favour of its own login loop, which does not tell where the code
// went, how long it is or when it may be sent again (HANDOFF 15e–15h needs all three). The calls go through the same
// Invoke (DC migration included); the authorization is handed to the library with LoginAlreadyDone.
#pragma warning disable CS0618

/// <summary>
/// Sign-in by phone number (stage 3, Android): auth.sendCode / resendCode / signIn / checkPassword through the library's
/// raw calls, so the UI knows where the code went, its length and when it may be sent again (HANDOFF 15e–15h). No flash
/// call, missed call or SMS Retriever (no app hash: those would need Google Play Services or an SMS permission). The
/// number, code and password are passed through only; nothing of them is logged (the library's log is redacted too).
/// </summary>
public sealed partial class WTelegramSource : IPhoneLogin
{
    private string? _phone;
    private string? _codeHash;
    private Account_Password? _password;

    public async Task<SentCode> SendCodeAsync(string phone, CancellationToken ct = default)
    {
        _phone = phone;
        _codeHash = null;
        _password = null;
        // During the sign-in every FLOOD_WAIT reaches the UI at once (its countdown, 15i): the library must not sleep
        // through it (it outlasts the 30 s call timeout and a background retry could finish a sign-in we never see).
        _client.FloodRetryThreshold = 0;
        var settings = new CodeSettings(); // no flash call / missed call / app hash
        var sent = await PhoneRpc(() => _client.Auth_SendCode(phone, _options.ApiId, _options.ApiHash, settings), ct);
        AppLog.Info("Sign-in code requested.");
        return Take(sent);
    }

    public async Task<SentCode> ResendCodeAsync(CancellationToken ct = default)
    {
        var (phone, hash) = Pending();
        var sent = await PhoneRpc(() => _client.Auth_ResendCode(phone, hash), ct);
        AppLog.Info("Sign-in code sent again.");
        return Take(sent);
    }

    public async Task<CodeResult> SubmitCodeAsync(string code, CancellationToken ct = default)
    {
        var (phone, hash) = Pending();
        try
        {
            var auth = await PhoneRpc(() => _client.Auth_SignIn(phone, hash, code), ct);
            if (auth is Auth_AuthorizationSignUpRequired) throw new PhoneLoginException(PhoneLoginError.NoAccount);
            return new CodeResult.SignedIn(Done(auth));
        }
        catch (PasswordNeeded)
        {
            _password = await PhoneRpc(() => _client.Account_GetPassword(), ct);
            return new CodeResult.PasswordNeeded(string.IsNullOrEmpty(_password.hint) ? null : _password.hint);
        }
    }

    public async Task<AccountInfo> SubmitPasswordAsync(string password, CancellationToken ct = default)
    {
        _password ??= await PhoneRpc(() => _client.Account_GetPassword(), ct);
        var check = await WTelegram.Client.InputCheckPassword(_password, password);
        try
        {
            var auth = await PhoneRpc(() => _client.Auth_CheckPassword(check), ct);
            return Done(auth);
        }
        catch (Exception ex) when (ex is PhoneLoginException or TelegramRequestException)
        {
            // Any failed check (wrong password, SRP_ID_INVALID, SRP_PASSWORD_CHANGED…): the next try needs fresh SRP
            // parameters, else every later try fails the same way.
            try { _password = await PhoneRpc(() => _client.Account_GetPassword(), ct); }
            catch (Exception refresh) when (refresh is not OperationCanceledException) { _password = null; }
            throw;
        }
    }

    public async Task CancelAsync()
    {
        var phone = _phone;
        var hash = _codeHash;
        _phone = _codeHash = null;
        _password = null;
        _client.FloodRetryThreshold = _options.FloodWaitAutoSeconds;
        if (phone is null || hash is null) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await PhoneRpc(() => _client.Auth_CancelCode(phone, hash), cts.Token);
        }
        catch (Exception ex) { AppLog.Info($"Sign-in code not cancelled ({ex.GetType().Name})."); }
    }

    private (string Phone, string Hash) Pending() =>
        _phone is { } p && _codeHash is { } h ? (p, h) : throw new PhoneLoginException(PhoneLoginError.Restart);

    private SentCode Take(Auth_SentCodeBase sent)
    {
        var code = Map(sent);
        _codeHash = ((Auth_SentCode)sent).phone_code_hash;
        return code;
    }

    /// <summary>What the UI needs of a sent code (where, how long, when again); throws for the states that end the step.</summary>
    internal static SentCode Map(Auth_SentCodeBase sent)
    {
        if (sent is not Auth_SentCode s) throw new PhoneLoginException(PhoneLoginError.Restart); // a ready authorization: not asked for
        var (channel, length, email) = s.type switch
        {
            Auth_SentCodeTypeApp a => (CodeChannel.App, a.length, (string?)null),
            Auth_SentCodeTypeSms m => (CodeChannel.Sms, m.length, null),
            Auth_SentCodeTypeEmailCode e => (CodeChannel.Email, e.length, e.email_pattern),
            // A word or a phrase from the SMS instead of digits: a text field, no automatic sending.
            Auth_SentCodeTypeSmsWord or Auth_SentCodeTypeSmsPhrase => (CodeChannel.Word, 0, null),
            Auth_SentCodeTypeSetUpEmailRequired => throw new PhoneLoginException(PhoneLoginError.EmailSetupRequired),
            _ => (CodeChannel.Other, 0, null),
        };
        CodeChannel? next = s.flags.HasFlag(Auth_SentCode.Flags.has_next_type) ? s.next_type switch
        {
            Auth_CodeType.Sms or Auth_CodeType.FragmentSms => CodeChannel.Sms,
            _ => CodeChannel.Other, // a call: not offered by Laterna's UI as a separate kind
        } : null;
        // "Send again" only when Telegram offers another way (next_type); without it auth.resendCode fails.
        TimeSpan? after = next is null ? null : s.flags.HasFlag(Auth_SentCode.Flags.has_timeout) ? TimeSpan.FromSeconds(s.timeout) : TimeSpan.Zero;
        return new SentCode(channel, length, after, next, email);
    }

    private AccountInfo Done(Auth_AuthorizationBase auth)
    {
        var user = _client.LoginAlreadyDone(auth);
        _phone = _codeHash = null;
        _password = null;
        _client.FloodRetryThreshold = _options.FloodWaitAutoSeconds;
        AppLog.Info("Logged in by phone number.");
        return ToAccount(user);
    }

    /// <summary>The usual call wrapper with the sign-in errors mapped to <see cref="PhoneLoginError"/>.</summary>
    private async Task<T> PhoneRpc<T>(Func<Task<T>> call, CancellationToken ct)
    {
        try { return await Rpc(call, ct); }
        catch (Exception ex) when (Classify(ex) is { } mapped) { throw mapped; }
    }

    /// <summary>"The account has a cloud password" (SESSION_PASSWORD_NEEDED): the next step, not an error.</summary>
    internal sealed class PasswordNeeded(Exception inner) : Exception("Cloud password needed.", inner);

    /// <summary>
    /// The sign-in meaning of a failed call, whatever the wrapper made of it: SESSION_PASSWORD_NEEDED comes with code
    /// 401 (the wrapper's "not authorized"), the others as request errors. Null: not a sign-in error, passed on as is.
    /// </summary>
    internal static Exception? Classify(Exception ex)
    {
        var rpc = ex as RpcException ?? ex.InnerException as RpcException;
        if (rpc is null) return null;
        if (rpc.Message == "SESSION_PASSWORD_NEEDED") return new PasswordNeeded(rpc);
        return MapError(rpc.Message) is { } error ? new PhoneLoginException(error, rpc) : null;
    }

    internal static PhoneLoginError? MapError(string error) => error switch
    {
        "PHONE_NUMBER_INVALID" or "PHONE_NUMBER_APP_SIGNUP_FORBIDDEN" => PhoneLoginError.PhoneInvalid,
        "PHONE_NUMBER_BANNED" => PhoneLoginError.PhoneBanned,
        "PHONE_CODE_INVALID" or "PHONE_CODE_EMPTY" => PhoneLoginError.CodeInvalid,
        "PHONE_CODE_EXPIRED" => PhoneLoginError.CodeExpired,
        "PHONE_NUMBER_UNOCCUPIED" => PhoneLoginError.NoAccount,
        "PASSWORD_HASH_INVALID" or "SRP_ID_INVALID" or "SRP_PASSWORD_CHANGED" => PhoneLoginError.PasswordInvalid,
        "PHONE_CODE_HASH_EMPTY" or "SEND_CODE_UNAVAILABLE" or "AUTH_RESTART" => PhoneLoginError.Restart,
        _ => null,
    };
}

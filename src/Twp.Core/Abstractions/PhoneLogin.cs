namespace Twp.Core.Abstractions;

/// <summary>Where Telegram sent the sign-in code (HANDOFF 15e: the lead line under "Enter the code").</summary>
public enum CodeChannel { App, Sms, Email, Other, /** A word or phrase from the SMS (not digits). */ Word }

/// <param name="Channel">Where this code was sent.</param>
/// <param name="Length">Digits of the code (0 = unknown; the field then takes 5).</param>
/// <param name="ResendAfter">How long Telegram asks to wait before another code (null = no other way).</param>
/// <param name="Next">Where "Send again" would send it (null = Telegram offers nothing else).</param>
/// <param name="EmailPattern">For an e-mail code: the address as Telegram shows it (masked, "a***@g***.com").</param>
public sealed record SentCode(CodeChannel Channel, int Length, TimeSpan? ResendAfter, CodeChannel? Next, string? EmailPattern = null);

/// <summary>The next step after the code.</summary>
public abstract record CodeResult
{
    public sealed record SignedIn(AccountInfo Account) : CodeResult;
    /// <summary>The account has a cloud password (2FA); the hint is never logged.</summary>
    public sealed record PasswordNeeded(string? Hint) : CodeResult;
}

/// <summary>What went wrong with the phone sign-in (each has its own state in HANDOFF 15c–15m).</summary>
public enum PhoneLoginError
{
    PhoneInvalid,
    PhoneBanned,
    CodeInvalid,
    CodeExpired,
    /// <summary>No Telegram account on this number: Laterna does not register one (15j).</summary>
    NoAccount,
    /// <summary>Telegram asks to set up a login e-mail first (SentCodeTypeSetUpEmailRequired, 15k).</summary>
    EmailSetupRequired,
    PasswordInvalid,
    /// <summary>The code was cancelled or the sign-in started again: send a new code.</summary>
    Restart,
}

public sealed class PhoneLoginException(PhoneLoginError error, Exception? inner = null)
    : Exception($"Phone sign-in: {error}", inner)
{
    public PhoneLoginError Error { get; } = error;
}

/// <summary>
/// Sign-in by phone number (stage 3, Android; HANDOFF 15a–15m): number → code → (cloud password). The number, the code
/// and the password are passed through and never stored or logged. FLOOD_WAIT comes as <see cref="FloodWaitException"/>,
/// a network failure as <see cref="TelegramConnectionException"/>.
/// </summary>
public interface IPhoneLogin
{
    /// <summary>Sends the code to <paramref name="phone"/> ("+" and digits).</summary>
    Task<SentCode> SendCodeAsync(string phone, CancellationToken ct = default);

    /// <summary>"Send again": by the next way Telegram offers (only after <see cref="SentCode.ResendAfter"/>).</summary>
    Task<SentCode> ResendCodeAsync(CancellationToken ct = default);

    Task<CodeResult> SubmitCodeAsync(string code, CancellationToken ct = default);

    Task<AccountInfo> SubmitPasswordAsync(string password, CancellationToken ct = default);

    /// <summary>"Change number" / back: the sent code is cancelled (best effort, never throws).</summary>
    Task CancelAsync();
}

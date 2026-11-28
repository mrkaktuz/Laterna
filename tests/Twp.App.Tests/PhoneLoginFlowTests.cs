using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.App.Tests;

/// <summary>A scripted Telegram for the phone sign-in: each call takes the next answer of its queue.</summary>
internal sealed class FakePhoneLogin : IPhoneLogin
{
    public Queue<Func<SentCode>> Send { get; } = new();
    public Queue<Func<SentCode>> Resend { get; } = new();
    public Queue<Func<CodeResult>> Code { get; } = new();
    public Queue<Func<AccountInfo>> Password { get; } = new();
    public List<string> Calls { get; } = [];
    public int Cancelled;

    public static SentCode App(int resendSeconds = 60) => new(CodeChannel.App, 5, TimeSpan.FromSeconds(resendSeconds), CodeChannel.Sms);
    public static readonly AccountInfo Me = new(1, "Me");

    public Task<SentCode> SendCodeAsync(string phone, CancellationToken ct = default) { Calls.Add("send " + phone); return Task.FromResult(Send.Dequeue()()); }
    public Task<SentCode> ResendCodeAsync(CancellationToken ct = default) { Calls.Add("resend"); return Task.FromResult(Resend.Dequeue()()); }
    public Task<CodeResult> SubmitCodeAsync(string code, CancellationToken ct = default) { Calls.Add("code " + code); return Task.FromResult(Code.Dequeue()()); }
    public Task<AccountInfo> SubmitPasswordAsync(string password, CancellationToken ct = default) { Calls.Add("password"); return Task.FromResult(Password.Dequeue()()); }
    public Task CancelAsync() { Cancelled++; return Task.CompletedTask; }
}

/// <summary>Stage 3 / I2.2: every path and error of the phone sign-in gives its own state, without a crash.</summary>
public class PhoneLoginFlowTests
{
    private sealed class Harness
    {
        public FakePhoneLogin Tg = new();
        public DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
        public int Prepared, SignedIn, Abandoned;
        public PhoneLoginFlow Flow;

        public Harness()
        {
            Flow = new PhoneLoginFlow(
                () => { Prepared++; return Task.FromResult<IPhoneLogin?>(Tg); },
                _ => { SignedIn++; return Task.CompletedTask; },
                _ => { Abandoned++; return Task.CompletedTask; },
                () => Now);
        }
    }

    [Fact]
    public async Task NumberCodeSignsIn()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App());
        h.Tg.Code.Enqueue(() => new CodeResult.SignedIn(FakePhoneLogin.Me));
        await h.Flow.SendAsync("+380 67 123 45 67");
        Assert.Equal(LoginStep.Code, h.Flow.Step);
        Assert.Equal("send +380671234567", h.Tg.Calls[0]);         // "+" and digits only
        Assert.Equal(5, h.Flow.Sent!.Length);
        await h.Flow.SubmitCodeAsync("12 3-45");
        Assert.Equal("code 12345", h.Tg.Calls[1]);
        Assert.Equal((LoginStep.Done, 1, ""), (h.Flow.Step, h.SignedIn, h.Flow.Phone)); // the number is forgotten
    }

    [Fact]
    public async Task NumberCodePasswordSignsIn()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App());
        h.Tg.Code.Enqueue(() => new CodeResult.PasswordNeeded("cat"));
        h.Tg.Password.Enqueue(() => throw new PhoneLoginException(PhoneLoginError.PasswordInvalid));
        h.Tg.Password.Enqueue(() => FakePhoneLogin.Me);
        await h.Flow.SendAsync("+380671234567");
        await h.Flow.SubmitCodeAsync("12345");
        Assert.Equal((LoginStep.Password, "cat"), (h.Flow.Step, h.Flow.PasswordHint));
        await h.Flow.SubmitPasswordAsync("wrong");
        Assert.Equal((LoginStep.Password, PhoneLoginError.PasswordInvalid), (h.Flow.Step, h.Flow.Error)); // K6
        await h.Flow.SubmitPasswordAsync("right");
        Assert.Equal((LoginStep.Done, 1), (h.Flow.Step, h.SignedIn));
    }

    [Fact]
    public async Task ABadNumberIsCaughtBeforeAndByTelegram()
    {
        var h = new Harness();
        await h.Flow.SendAsync("+380 67 12");                       // 7 digits: no request
        Assert.Equal((LoginStep.Number, PhoneLoginError.PhoneInvalid, 0), (h.Flow.Step, h.Flow.Error, h.Prepared));
        foreach (var error in new[] { PhoneLoginError.PhoneInvalid, PhoneLoginError.PhoneBanned })
        {
            h.Tg.Send.Enqueue(() => throw new PhoneLoginException(error));
            await h.Flow.SendAsync("+380671234567");
            Assert.Equal((LoginStep.Number, error), (h.Flow.Step, h.Flow.Error));
        }
    }

    [Fact]
    public async Task AWrongOrExpiredCodeStaysOnTheCode()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App(resendSeconds: 60));
        h.Tg.Code.Enqueue(() => throw new PhoneLoginException(PhoneLoginError.CodeInvalid));
        h.Tg.Code.Enqueue(() => throw new PhoneLoginException(PhoneLoginError.CodeExpired));
        await h.Flow.SendAsync("+380671234567");
        await h.Flow.SubmitCodeAsync("11111");
        Assert.Equal((LoginStep.Code, PhoneLoginError.CodeInvalid), (h.Flow.Step, h.Flow.Error));
        Assert.False(h.Flow.CanResend);                              // 60 s not over
        await h.Flow.SubmitCodeAsync("22222");
        Assert.Equal((LoginStep.Code, PhoneLoginError.CodeExpired), (h.Flow.Step, h.Flow.Error));
        Assert.True(h.Flow.CanResend);                               // 15h: at once
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App());
        await h.Flow.ResendAsync();
        Assert.Equal("send +380671234567", h.Tg.Calls[^1]);          // an expired code: a new one, not resendCode
        Assert.DoesNotContain("resend", h.Tg.Calls);
        Assert.Null(h.Flow.Error);
    }

    [Fact]
    public async Task AWordCodeGoesAsTyped()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => new SentCode(CodeChannel.Word, 0, null, null));
        h.Tg.Code.Enqueue(() => new CodeResult.SignedIn(FakePhoneLogin.Me));
        await h.Flow.SendAsync("+380671234567");
        await h.Flow.SubmitCodeAsync("  apple ");
        Assert.Equal("code apple", h.Tg.Calls[^1]);
        Assert.Equal(LoginStep.Done, h.Flow.Step);
    }

    [Fact]
    public async Task SendAgainOnlyWhenTelegramAllows()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App(resendSeconds: 30));
        h.Tg.Resend.Enqueue(() => new SentCode(CodeChannel.Sms, 6, null, null));
        await h.Flow.SendAsync("+380671234567");
        await h.Flow.ResendAsync();
        Assert.DoesNotContain("resend", h.Tg.Calls);                // too early (I2.2)
        h.Now = h.Now.AddSeconds(30);
        await h.Flow.ResendAsync();
        Assert.Contains("resend", h.Tg.Calls);
        Assert.Equal((CodeChannel.Sms, 6), (h.Flow.Sent!.Channel, h.Flow.Sent.Length));
        Assert.Null(h.Flow.ResendAt);                                // no other way offered now
    }

    [Fact]
    public async Task FloodWaitCountsDownAndBlocksRequests()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => throw new FloodWaitException(600, new Exception()));
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App());
        await h.Flow.SendAsync("+380671234567");
        Assert.Equal(LoginStep.Number, h.Flow.Step);
        Assert.True(h.Flow.FloodActive);
        Assert.Equal(h.Now.AddSeconds(600), h.Flow.FloodUntil);
        await h.Flow.SendAsync("+380671234567");                    // still waiting: no request
        Assert.Single(h.Tg.Calls);
        h.Now = h.Now.AddSeconds(601);
        await h.Flow.SendAsync("+380671234567");
        Assert.Equal(LoginStep.Code, h.Flow.Step);
    }

    [Fact]
    public async Task NoAccountAndEmailRequiredHaveTheirScreens()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App());
        h.Tg.Code.Enqueue(() => throw new PhoneLoginException(PhoneLoginError.NoAccount));
        await h.Flow.SendAsync("+380671234567");
        await h.Flow.SubmitCodeAsync("12345");
        Assert.Equal(LoginStep.NoAccount, h.Flow.Step);
        Assert.Equal(1, h.Abandoned);                                // no half-made session left
        h.Tg.Send.Enqueue(() => throw new PhoneLoginException(PhoneLoginError.EmailSetupRequired));
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App());
        await h.Flow.SendAsync("+380671234567");
        Assert.Equal(LoginStep.EmailRequired, h.Flow.Step);
        await h.Flow.RetryAsync();                                   // 15k "Try again": the same number
        Assert.Equal(LoginStep.Code, h.Flow.Step);
        Assert.Equal("send +380671234567", h.Tg.Calls[^1]);
    }

    [Fact]
    public async Task OfflineRetriesWhereItWas()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => throw new TelegramConnectionException("down"));
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App());
        await h.Flow.SendAsync("+380671234567");
        Assert.Equal(LoginStep.Offline, h.Flow.Step);
        await h.Flow.RetryAsync();
        Assert.Equal(LoginStep.Code, h.Flow.Step);
    }

    [Fact]
    public async Task OtherNumberCancelsTheCodeAndKeepsTheNumber()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => FakePhoneLogin.App());
        await h.Flow.SendAsync("+380671234567");
        await h.Flow.OtherNumberAsync();
        Assert.Equal((LoginStep.Number, "+380 67 123 45 67", 1, 1), (h.Flow.Step, h.Flow.Phone, h.Tg.Cancelled, h.Abandoned));
    }

    [Fact]
    public async Task AnOddAnswerIsAnErrorNotACrash()
    {
        var h = new Harness();
        h.Tg.Send.Enqueue(() => throw new TelegramRequestException(500, "INTERNAL"));
        await h.Flow.SendAsync("+380671234567");
        Assert.Equal((LoginStep.Number, true), (h.Flow.Step, h.Flow.Failed));
    }
}

/// <summary>I2.3: the number, the code and the password never reach the log (all paths, also the errors).</summary>
[Collection("AppLog")]
public class PhoneLoginPrivacyTests
{
    [Fact]
    public async Task NothingOfTheSignInIsLogged()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-login-log");
        try
        {
            AppLog.Init(dir.FullName);
            const string phone = "+380 67 765 43 21", code = "73519", password = "Marker-Pass-9157";
            var tg = new FakePhoneLogin();
            tg.Send.Enqueue(() => throw new FloodWaitException(5, new Exception()));
            tg.Send.Enqueue(() => throw new TelegramConnectionException("down"));
            tg.Send.Enqueue(() => FakePhoneLogin.App());
            tg.Code.Enqueue(() => throw new PhoneLoginException(PhoneLoginError.CodeInvalid));
            tg.Code.Enqueue(() => new CodeResult.PasswordNeeded("Hint-Marker-4402"));
            tg.Password.Enqueue(() => throw new TelegramRequestException(400, "PASSWORD_HASH_INVALID"));
            tg.Password.Enqueue(() => FakePhoneLogin.Me);
            var now = DateTimeOffset.UtcNow;
            var flow = new PhoneLoginFlow(() => Task.FromResult<IPhoneLogin?>(tg), _ => Task.CompletedTask, _ => Task.CompletedTask, () => now);
            await flow.SendAsync(phone);
            now = now.AddSeconds(10);
            await flow.SendAsync(phone);
            await flow.RetryAsync();
            await flow.SubmitCodeAsync(code);
            await flow.SubmitCodeAsync(code);
            await flow.SubmitPasswordAsync(password);
            await flow.SubmitPasswordAsync(password);
            Assert.Equal(LoginStep.Done, flow.Step);
            var log = string.Join("\n", Directory.GetFiles(dir.FullName, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
            Assert.NotEmpty(log);                                     // something was logged (the warnings)
            foreach (var secret in new[] { "765", "7654321", PhoneNumbers.Digits(phone), code, password, "Hint-Marker" })
                Assert.DoesNotContain(secret, log);
        }
        finally
        {
            AppLog.Init(Path.Combine(Path.GetTempPath(), "laterna-test-log-off"));
            dir.Delete(recursive: true);
        }
    }
}

[CollectionDefinition("AppLog", DisableParallelization = true)]
public class AppLogCollection;

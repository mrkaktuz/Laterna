using TL;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.Telegram.Tests;

/// <summary>Stage 3 / I2 (review): what Telegram's errors mean for the phone sign-in, as the call wrapper hands them on.</summary>
public class PhoneLoginErrorTests
{
    [Fact]
    public void ACloudPasswordIsTheNextStepAlsoAs401()
    {
        // The wrapper turns code 401 into NotAuthorizedException; SESSION_PASSWORD_NEEDED must still be "password needed".
        var rpc = new RpcException(401, "SESSION_PASSWORD_NEEDED");
        Assert.IsType<WTelegramSource.PasswordNeeded>(WTelegramSource.Classify(new NotAuthorizedException("x", rpc)));
        Assert.IsType<WTelegramSource.PasswordNeeded>(WTelegramSource.Classify(rpc));
    }

    [Theory]
    [InlineData(400, "PHONE_NUMBER_INVALID", PhoneLoginError.PhoneInvalid)]
    [InlineData(400, "PHONE_NUMBER_BANNED", PhoneLoginError.PhoneBanned)]
    [InlineData(400, "PHONE_CODE_INVALID", PhoneLoginError.CodeInvalid)]
    [InlineData(400, "PHONE_CODE_EXPIRED", PhoneLoginError.CodeExpired)]
    [InlineData(400, "PHONE_NUMBER_UNOCCUPIED", PhoneLoginError.NoAccount)]
    [InlineData(400, "PASSWORD_HASH_INVALID", PhoneLoginError.PasswordInvalid)]
    [InlineData(400, "SRP_ID_INVALID", PhoneLoginError.PasswordInvalid)]
    [InlineData(400, "SEND_CODE_UNAVAILABLE", PhoneLoginError.Restart)]
    [InlineData(500, "AUTH_RESTART", PhoneLoginError.Restart)]
    public void SignInErrorsHaveTheirMeaning(int code, string error, PhoneLoginError expected)
    {
        var rpc = new RpcException(code, error);
        var mapped = Assert.IsType<PhoneLoginException>(WTelegramSource.Classify(new TelegramRequestException(code, error, rpc)));
        Assert.Equal(expected, mapped.Error);
    }

    [Fact]
    public void OtherErrorsPassOn()
    {
        Assert.Null(WTelegramSource.Classify(new TelegramRequestException(400, "SOMETHING_ELSE", new RpcException(400, "SOMETHING_ELSE"))));
        Assert.Null(WTelegramSource.Classify(new TelegramConnectionException("down")));
    }
}

/// <summary>Stage 3 / I2 (review): a sent code as the sign-in page needs it.</summary>
public class SentCodeMappingTests
{
    private static Auth_SentCode Sent(Auth_SentCodeType type, Auth_CodeType? next = null, int? timeout = null)
    {
        var s = new Auth_SentCode { type = type, phone_code_hash = "h" };
        if (next is { } n) { s.next_type = n; s.flags |= Auth_SentCode.Flags.has_next_type; }
        if (timeout is { } t) { s.timeout = t; s.flags |= Auth_SentCode.Flags.has_timeout; }
        return s;
    }

    [Fact]
    public void WhereTheCodeWentItsLengthAndWhenAgain()
    {
        var app = WTelegramSource.Map(Sent(new Auth_SentCodeTypeApp { length = 5 }, Auth_CodeType.Sms, 60));
        Assert.Equal(new SentCode(CodeChannel.App, 5, TimeSpan.FromSeconds(60), CodeChannel.Sms), app);
        var sms = WTelegramSource.Map(Sent(new Auth_SentCodeTypeSms { length = 6 }));
        Assert.Equal((CodeChannel.Sms, 6, (TimeSpan?)null, (CodeChannel?)null), (sms.Channel, sms.Length, sms.ResendAfter, sms.Next)); // no other way
        var email = WTelegramSource.Map(Sent(new Auth_SentCodeTypeEmailCode { length = 6, email_pattern = "a***@g***.com" }));
        Assert.Equal((CodeChannel.Email, "a***@g***.com"), (email.Channel, email.EmailPattern));
        Assert.Equal(CodeChannel.Word, WTelegramSource.Map(Sent(new Auth_SentCodeTypeSmsWord())).Channel);
    }

    [Fact]
    public void EmailSetupAndAReadyAuthorizationEndTheStep()
    {
        var setup = Assert.Throws<PhoneLoginException>(() => WTelegramSource.Map(Sent(new Auth_SentCodeTypeSetUpEmailRequired())));
        Assert.Equal(PhoneLoginError.EmailSetupRequired, setup.Error);
        var ready = Assert.Throws<PhoneLoginException>(() => WTelegramSource.Map(new Auth_SentCodeSuccess()));
        Assert.Equal(PhoneLoginError.Restart, ready.Error);
    }
}

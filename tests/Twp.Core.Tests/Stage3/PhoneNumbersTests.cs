namespace Twp.Core.Tests.Stage3;

/// <summary>Stage 3 / I2: the phone number field (HANDOFF 15a–15c).</summary>
public class PhoneNumbersTests
{
    [Theory]
    [InlineData("UA", "+380")]
    [InlineData("pl", "+48")]
    [InlineData("US", "+1")]
    [InlineData("ZZ", "+")]
    [InlineData(null, "+")]
    public void TheSimCountryGivesItsCallingCode(string? iso, string prefix) => Assert.Equal(prefix, PhoneNumbers.PrefixFor(iso));

    [Theory]
    [InlineData("+380", "+380 (67) 123-45-67", "+380 67 123 45 67")]     // with "+": replaces the field
    [InlineData("+380", "380671234567", "+380 67 123 45 67")]            // starts with the code already in the field
    [InlineData("+380", "067 123 45 67", "+380 67 123 45 67")]           // a local number: the "0" goes
    [InlineData("+380", "0048 123 456 789", "+48 123456789")]            // 00 = international
    [InlineData("+48", "123 456 789", "+48 123456789")]
    [InlineData("+", "+1 (650) 555-0100", "+1 6505550100")]
    [InlineData("+380", "no digits here", "+380")]                       // nothing to paste: the field stays
    public void APastedNumberIsCleaned(string field, string pasted, string expected) =>
        Assert.Equal(expected, PhoneNumbers.Paste(field, pasted));

    [Theory]
    [InlineData("380671234567", "+380 67 123 45 67")]
    [InlineData("38067", "+380 67")]
    [InlineData("4915112345678", "+49 15112345678")]
    [InlineData("1234567890123456789", "+1 23456789012345")]              // cut to 15 digits
    [InlineData("3800671234567", "+380 67 123 45 67")]                   // the trunk "0" typed after the code
    [InlineData("4407911123456", "+44 7911123456")]
    [InlineData("390612345678", "+39 0612345678")]                        // Italy keeps its "0"
    public void TheFieldIsGrouped(string digits, string shown) => Assert.Equal(shown, PhoneNumbers.Format(digits));

    [Theory]
    [InlineData("+380 67 123 45 67", true)]
    [InlineData("+380 67 1", false)]                                     // 7 digits
    [InlineData("+1 650 555 01", true)]                                   // 9 digits
    public void PlausibleIs8To15Digits(string field, bool ok) => Assert.Equal(ok, PhoneNumbers.IsPlausible(field));

    [Fact]
    public void TelegramGetsPlusAndDigits() => Assert.Equal("+380671234567", PhoneNumbers.ForTelegram("+380 67 123 45 67"));
}

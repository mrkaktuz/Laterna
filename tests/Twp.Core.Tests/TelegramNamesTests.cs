using Twp.Core;

namespace Twp.Core.Tests;

public class TelegramNamesTests
{
    [Theory]
    [InlineData("vizualhub", "vizualhub")]
    [InlineData("@vizualhub", "vizualhub")]
    [InlineData("https://t.me/vizualhub", "vizualhub")]
    [InlineData("t.me/vizualhub/", "vizualhub")]
    [InlineData("  http://telegram.me/vizualhub  ", "vizualhub")]
    [InlineData("https://t.me/s/vizualhub", "vizualhub")]
    public void ParsesChannel(string text, string expected)
    {
        Assert.True(TelegramNames.TryParseChannel(text, out var ch));
        Assert.Equal(expected, ch);
    }

    [Theory]
    [InlineData("")]
    [InlineData("@ab")]
    [InlineData("hello world")]
    [InlineData("https://t.me/+invite")]
    [InlineData("https://t.me/vizualhub/1177")] // a post link is not a channel
    [InlineData("https://example.com/vizualhub")]
    public void RejectsBadChannel(string text) => Assert.False(TelegramNames.TryParseChannel(text, out _));
}

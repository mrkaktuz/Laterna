using Twp.Desktop.Platform;

namespace Twp.Desktop.Tests;

/// <summary>
/// Windows 0.4.4: a laterna:// link on the command line is read only as «--link &lt;link&gt;» —
/// a link with quotes that splits into more arguments (an app that does not escape them) never brings in another flag.
/// </summary>
public sealed class W044LinkTests
{
    [Fact]
    public void OnlyTheLinkIsRead()
    {
        Assert.Equal("laterna://mix/ABC", MixLinkProtocol.LinkOf(["--link", "laterna://mix/ABC"]));
        Assert.Equal(["--link", "laterna://mix/ABC"], MixLinkProtocol.Sanitize(["--link", "laterna://mix/ABC"]));
        // `"exe" --link "laterna://mix/A" --finish-update \\host\s\Laterna.exe ""` — what Windows makes of a quote inside %1.
        string[] smuggled = ["--link", "laterna://mix/A", "--finish-update", @"\\host\s\Laterna.exe", ""];
        Assert.Empty(MixLinkProtocol.Sanitize(smuggled));
        Assert.Null(MixLinkProtocol.LinkOf(smuggled));
        Assert.Empty(MixLinkProtocol.Sanitize(["--after-update", "--link", "laterna://mix/A"]));
        Assert.Null(MixLinkProtocol.LinkOf(["--link", "laterna://mix/A\" --window"]));
        Assert.Null(MixLinkProtocol.LinkOf(["--link", "https://example.com"]));
        Assert.Null(MixLinkProtocol.LinkOf(["--link", "laterna://mix/" + new string('A', 9000)]));
        Assert.Equal("laterna://mix/A%20&B", MixLinkProtocol.LinkOf(["--link", "laterna://mix/A%20&B"])); // % and & are only text
        Assert.Equal(["--window"], MixLinkProtocol.Sanitize(["--window"]));         // no link: as before
    }
}

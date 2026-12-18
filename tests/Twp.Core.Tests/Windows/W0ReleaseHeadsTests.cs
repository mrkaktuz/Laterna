using Twp.Core.Update;

namespace Twp.Core.Tests.Windows;

/// <summary>
/// Windows 0.4.0: a release may hold one head only (a Windows-only 0.4.0-dev, an Android-only beta fix). A phone
/// never takes a release without its APK, Windows never one without its zip — whatever else the release holds.
/// </summary>
public class W0ReleaseHeadsTests
{
    private static SemVer V(string s) { Assert.True(SemVer.TryParse(s, out var v)); return v; }

    private static ReleaseInfo R(string v, params string[] platforms) => new("v" + v, V(v), v.Contains('-'),
        [.. platforms.SelectMany(p => new ReleaseAsset[]
        {
            new(Updater.AssetName(V(v), p), new Uri("https://github.com/z"), 1),
            new(Updater.AssetName(V(v), p) + ".sha256", new Uri("https://github.com/z"), 1),
        })]);

    [Fact]
    public void APhoneSkipsAWindowsOnlyRelease()
    {
        Assert.Null(Updater.Pick(V("0.3.7-beta"), [R("0.4.0-beta", "win-x64")], "android"));
        // The older release with an APK is still found under a newer Windows-only one.
        Assert.Equal("0.3.8-beta", Updater.Pick(V("0.3.7-beta"), [R("0.4.0-beta", "win-x64"), R("0.3.8-beta", "android")], "android")!.Version.ToString());
    }

    [Fact]
    public void WindowsSkipsAnAndroidOnlyRelease()
    {
        Assert.Null(Updater.Pick(V("0.2.0-rc.13"), [R("0.3.7-beta", "android"), R("0.3.8", "android")], "win-x64"));
        Assert.Equal("0.4.0-dev", Updater.Pick(V("0.2.0-rc.13"), [R("0.4.0-dev", "win-x64"), R("0.3.8", "android")], "win-x64")!.Version.ToString());
    }

    [Fact]
    public void AReleaseOfBothHeadsReachesBoth()
    {
        ReleaseInfo[] all = [R("0.4.0-beta", "win-x64", "android")];
        Assert.NotNull(Updater.Pick(V("0.3.7-beta"), all, "android"));
        Assert.NotNull(Updater.Pick(V("0.2.0-rc.13"), all, "win-x64"));
    }

    [Fact]
    public void AFileWithoutItsChecksumIsNoRelease()
    {
        var zipOnly = new ReleaseInfo("v0.4.0-dev", V("0.4.0-dev"), true,
            [new(Updater.AssetName(V("0.4.0-dev"), "win-x64"), new Uri("https://github.com/z"), 1)]); // still uploading
        Assert.Null(Updater.Pick(V("0.2.0-rc.13"), [zipOnly], "win-x64"));
    }

    [Fact] // 0.4.2-dev (both heads): 0.4.1-dev on the laptop takes its zip; a phone on 0.3.7-beta sees it only on the dev channel
    public void TheDevReleaseOfBothHeads()
    {
        ReleaseInfo[] feed = [R("0.4.2-dev", "win-x64", "android"), R("0.4.1-dev", "win-x64", "android"), R("0.3.7-beta", "android")];
        var laptop = Updater.Pick(V("0.4.1-dev"), feed, "win-x64");
        Assert.Equal("0.4.2-dev", laptop!.Version.ToString());
        Assert.Contains(laptop.Assets, a => a.Name == Updater.AssetName(V("0.4.2-dev"), "win-x64"));
        Assert.Null(Updater.Pick(V("0.3.7-beta"), feed, "android"));                                     // beta: not a dev release
        Assert.Equal("0.4.2-dev", Updater.Pick(V("0.3.7-beta"), feed, "android", Twp.Core.Update.ReleaseChannel.Dev)!.Version.ToString());
        Assert.Equal("0.4.2-dev", Updater.Pick(V("0.4.1-dev"), feed, "android")!.Version.ToString()); // the 0.4.1-dev APK
    }

    [Fact] // 0.4.3-dev (both heads): 0.4.2-dev on the laptop and the phone takes it; a phone on beta does not see it
    public void TheDevReleaseOf043()
    {
        ReleaseInfo[] feed = [R("0.4.3-dev", "win-x64", "android"), R("0.4.2-dev", "win-x64", "android"), R("0.3.7-beta", "android")];
        Assert.Equal("0.4.3-dev", Updater.Pick(V("0.4.2-dev"), feed, "win-x64")!.Version.ToString());
        Assert.Equal("0.4.3-dev", Updater.Pick(V("0.4.2-dev"), feed, "android")!.Version.ToString());
        Assert.Null(Updater.Pick(V("0.3.7-beta"), feed, "android"));
    }

    [Fact] // 0.4.5-dev (both heads; 0.4.4-dev was tagged but never released): 0.4.3-dev on the laptop and the phone takes it
    public void TheDevReleaseOf045()
    {
        ReleaseInfo[] feed = [R("0.4.5-dev", "win-x64", "android"), R("0.4.3-dev", "win-x64", "android"), R("0.3.7-beta", "android")];
        Assert.Equal("0.4.5-dev", Updater.Pick(V("0.4.3-dev"), feed, "win-x64")!.Version.ToString());
        Assert.Equal("0.4.5-dev", Updater.Pick(V("0.4.3-dev"), feed, "android")!.Version.ToString());
        Assert.Null(Updater.Pick(V("0.3.7-beta"), feed, "android"));
    }
}

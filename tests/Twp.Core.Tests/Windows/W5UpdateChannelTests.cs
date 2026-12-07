using Twp.Core.Update;

namespace Twp.Core.Tests.Windows;

/// <summary>Windows 0.4.0: updates by channel on Windows (the zip), as a phone does by its APK.</summary>
public class W5UpdateChannelTests
{
    private static SemVer V(string s) { Assert.True(SemVer.TryParse(s, out var v)); return v; }

    private static ReleaseInfo R(string v, string platform = "win-x64") => new("v" + v, V(v), v.Contains('-'),
        [new(Updater.AssetName(V(v), platform), new Uri("https://github.com/z"), 1), new(Updater.AssetName(V(v), platform) + ".sha256", new Uri("https://github.com/z"), 1)]);

    [Fact]
    public void EachChannelTakesItselfAndTheMoreStableOnes()
    {
        ReleaseInfo[] all = [R("0.4.2-dev"), R("0.4.1-beta"), R("0.4.0")];
        Assert.Null(Updater.Pick(V("0.4.0"), all, "win-x64"));                                       // stable: no newer stable
        Assert.Equal("0.4.1-beta", Updater.Pick(V("0.4.0-beta"), all, "win-x64")!.Version.ToString());
        Assert.Equal("0.4.2-dev", Updater.Pick(V("0.4.0-dev"), all, "win-x64")!.Version.ToString());
        Assert.Null(Updater.Pick(V("0.4.1-dev"), [R("0.4.1"), R("0.4.1-beta")], "win-x64"));        // the same X.Y.Z: no update
        Assert.Null(Updater.Pick(V("0.4.0-dev"), [R("0.4.5-beta", "android")], "win-x64"));        // no zip: skipped
    }

    [Fact] // The old rc.13 (the earlier scheme, a pre-release) takes the first 0.4.0-dev with a zip
    public void Rc13TakesTheFirstWindowsDev() =>
        Assert.Equal("0.4.0-dev", Updater.Pick(V("0.2.0-rc.13"), [R("0.3.7-beta", "android"), R("0.4.0-dev")], "win-x64")!.Version.ToString());

    [Fact] // the install's channel is kept: a dev install updated by a stable build stays on dev
    public void TheInstallKeepsItsChannelOnWindows()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-wch").FullName;
        Assert.Equal(ReleaseChannel.Dev, new Updater(dir, V("0.4.0-dev"), "win-x64", new R030ChannelTestsFeed(), enabled: true, testBuild: false, downloads: false).Channel);
        var after = new Updater(dir, V("0.4.1"), "win-x64", new R030ChannelTestsFeed(), enabled: true, testBuild: false, downloads: false);
        Assert.Equal(ReleaseChannel.Dev, after.Channel);
    }

    private sealed class R030ChannelTestsFeed : IReleaseFeed
    {
        public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ReleaseInfo>>([]);
        public Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct) => Task.CompletedTask;
    }
}

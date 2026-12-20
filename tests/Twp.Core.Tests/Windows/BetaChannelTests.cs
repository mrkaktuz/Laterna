using Twp.Core.Update;

namespace Twp.Core.Tests.Windows;

/// <summary>0.4.8: the first beta of both platforms — who gets which build.</summary>
public class BetaChannelTests
{
    private static SemVer V(string s) { Assert.True(SemVer.TryParse(s, out var v)); return v; }

    private static ReleaseInfo R(string v, params string[] platforms) => new("v" + v, V(v), v.Contains('-'),
        [.. platforms.SelectMany(p => new ReleaseAsset[] { new(Updater.AssetName(V(v), p), new Uri("https://github.com/z"), 1), new(Updater.AssetName(V(v), p) + ".sha256", new Uri("https://github.com/z"), 1) })]);

    [Theory]
    [InlineData("android")]
    [InlineData("win-x64")]
    public void TheBetaAndTheDevGoWhereTheyBelong(string platform)
    {
        ReleaseInfo[] both = [R("0.4.8-beta", "android", "win-x64"), R("0.4.8-dev", "android", "win-x64"), R("0.4.7-dev", "android", "win-x64"), R("0.3.7-beta", "android")];
        ReleaseInfo[] betaOnly = [R("0.4.8-beta", "android", "win-x64"), R("0.4.7-dev", "android", "win-x64"), R("0.3.7-beta", "android")];
        if (platform == "android") Assert.Equal("0.4.8-beta", Updater.Pick(V("0.3.7-beta"), both, platform)!.Version.ToString()); // the old beta
        Assert.Equal("0.4.8-dev", Updater.Pick(V("0.4.7-dev"), both, platform)!.Version.ToString());                              // dev: its own
        Assert.Equal("0.4.8-beta", Updater.Pick(V("0.4.7-dev"), betaOnly, platform)!.Version.ToString());                         // no dev: the beta
        Assert.Null(Updater.Pick(V("0.4.8-dev"), both, platform));                                                                // the same code
        Assert.DoesNotContain(both, r => Updater.Pick(V("0.4.7-beta"), [r], platform)?.Version.Pre == "dev");                    // a beta never sees dev
    }

    [Fact] // 0.5.0-beta, the first common beta: the old beta, a 0.4.8-dev and a 0.4.7-dev take it; it never takes a -dev
    public void TheFirstCommonBetaReachesEveryone()
    {
        ReleaseInfo[] list = [R("0.5.0-beta", "android", "win-x64"), R("0.4.8-dev", "android", "win-x64"), R("0.3.7-beta", "android")];
        Assert.Equal("0.5.0-beta", Updater.Pick(V("0.3.7-beta"), list, "android")!.Version.ToString());
        Assert.Equal("0.5.0-beta", Updater.Pick(V("0.4.8-dev"), list, "android")!.Version.ToString());
        Assert.Equal("0.5.0-beta", Updater.Pick(V("0.4.8-dev"), list, "win-x64")!.Version.ToString());
        Assert.Equal("0.5.0-beta", Updater.Pick(V("0.4.7-dev"), list, "win-x64")!.Version.ToString());
        Assert.Null(Updater.Pick(V("0.5.0-beta"), [R("0.5.1-dev", "android")], "android"));
    }

    [Fact] // a dev install that took the beta build by hand stays on dev
    public void ADevInstallStaysOnDevWithTheBetaBuild()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-beta").FullName;
        try
        {
            Assert.Equal(ReleaseChannel.Dev, new Updater(dir, V("0.4.7-dev"), "android", new NoFeed(), enabled: true, testBuild: false, downloads: false).Channel);
            Assert.Equal(ReleaseChannel.Dev, new Updater(dir, V("0.4.8-beta"), "android", new NoFeed(), enabled: true, testBuild: false, downloads: false).Channel);
        }
        finally { Directory.Delete(dir, true); }
    }

    private sealed class NoFeed : IReleaseFeed
    {
        public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ReleaseInfo>>([]);
        public Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct) => Task.CompletedTask;
    }
}

using Twp.Core.Update;

namespace Twp.Core.Tests.Stage4;

/// <summary>0.3.0: release channels — stable X.Y.Z, beta X.Y.Z-beta, dev X.Y.Z-dev; a build takes its channel and the more stable ones.</summary>
public class R030ChannelTests
{
    private static SemVer V(string s) { Assert.True(SemVer.TryParse(s, out var v)); return v; }

    private static ReleaseInfo R(string v, bool? pre = null, string platform = "android") => new("v" + v, V(v), pre ?? v.Contains('-'),
        [new(Updater.AssetName(V(v), platform), new Uri("https://github.com/z"), 1), new(Updater.AssetName(V(v), platform) + ".sha256", new Uri("https://github.com/z"), 1)]);

    [Theory]
    [InlineData("0.3.0", ReleaseChannel.Stable)]
    [InlineData("0.3.0-beta", ReleaseChannel.Beta)]
    [InlineData("0.3.0-dev", ReleaseChannel.Dev)]
    [InlineData("0.2.0-rc.13", null)]
    [InlineData("0.3.0-beta.1", null)]
    public void TheChannelIsTheSuffix(string v, ReleaseChannel? expected) => Assert.Equal(expected, ReleaseChannels.Of(V(v)));

    [Fact]
    public void EachChannelTakesItselfAndTheMoreStableOnes()
    {
        ReleaseInfo[] all = [R("0.3.4-dev"), R("0.3.3-beta"), R("0.3.2"), R("0.3.1")];
        Assert.Equal("0.3.2", Updater.Pick(V("0.3.1"), all, "android")!.Version.ToString());           // stable: stable only
        Assert.Equal("0.3.3-beta", Updater.Pick(V("0.3.1-beta"), all, "android")!.Version.ToString()); // beta: beta or stable
        Assert.Equal("0.3.4-dev", Updater.Pick(V("0.3.1-dev"), all, "android")!.Version.ToString());   // dev: anything newer
        // A fix straight to stable reaches the testers.
        Assert.Equal("0.3.5", Updater.Pick(V("0.3.3-beta"), [.. all, R("0.3.5")], "android")!.Version.ToString());
    }

    [Fact]
    public void TheSameVersionOnAnotherChannelIsNoUpdate()
    {
        Assert.Null(Updater.Pick(V("0.3.5-dev"), [R("0.3.5"), R("0.3.5-beta")], "android"));
        Assert.Null(Updater.Pick(V("0.3.5"), [R("0.3.4")], "android"));                               // never down
        // Of one newer version on two channels the own one is taken.
        Assert.Equal("0.3.6-dev", Updater.Pick(V("0.3.5-dev"), [R("0.3.6"), R("0.3.6-dev")], "android")!.Version.ToString());
        Assert.Equal("0.3.6-beta", Updater.Pick(V("0.3.5-beta"), [R("0.3.6"), R("0.3.6-beta"), R("0.3.6-dev")], "android")!.Version.ToString());
    }

    [Fact]
    public void AReleaseMustSayWhatItsTagSays()
    {
        Assert.Null(Updater.Pick(V("0.3.1"), [R("0.3.2", pre: true)], "android"));                     // stable tag marked pre-release
        Assert.Null(Updater.Pick(V("0.3.1-beta"), [R("0.3.2-beta", pre: false)], "android"));          // beta tag marked release
    }

    [Fact]
    public void TheEarlierSchemeSeesTheNewOnes()
    {
        // 0.2.0-rc.13 (a pre-release of the earlier scheme) takes any newer one: it reaches 0.3.0 on any channel.
        Assert.Equal("0.3.0", Updater.Pick(V("0.2.0-rc.13"), [R("0.3.0")], "android")!.Version.ToString());
        Assert.NotNull(Updater.Pick(V("0.2.0-rc.13"), [R("0.3.0-beta")], "android"));
    }

    [Fact]
    public void AChannelChosenInDiagnosticsIsKeptAndUsed()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-channel").FullName;
        var u = new Updater(dir, V("0.3.1"), "android", new NoFeed(), enabled: true, testBuild: false, downloads: false);
        Assert.Equal(ReleaseChannel.Stable, u.Channel);
        u.ChooseChannel(ReleaseChannel.Beta);
        Assert.Equal(ReleaseChannel.Beta, u.Channel);
        var again = new Updater(dir, V("0.3.1"), "android", new NoFeed(), enabled: true, testBuild: false, downloads: false);
        Assert.Equal(ReleaseChannel.Beta, again.Channel);                                                  // after a restart too
        Assert.Equal("0.3.2-beta", Updater.Pick(V("0.3.1"), [R("0.3.2-beta")], "android", again.Channel)!.Version.ToString());
        again.ChooseChannel(ReleaseChannel.Stable);                                                         // back to its own
        Assert.Equal(ReleaseChannel.Stable, new Updater(dir, V("0.3.1"), "android", new NoFeed(), enabled: true, testBuild: false, downloads: false).Channel);
    }

    [Fact] // a dev install updated by a stable build (no newer dev one) stays on dev
    public void TheInstallKeepsItsChannel()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-channel2").FullName;
        Assert.Equal(ReleaseChannel.Dev, new Updater(dir, V("0.3.5-dev"), "android", new NoFeed(), enabled: true, testBuild: false, downloads: false).Channel);
        var afterStable = new Updater(dir, V("0.3.6"), "android", new NoFeed(), enabled: true, testBuild: false, downloads: false);
        Assert.Equal(ReleaseChannel.Dev, afterStable.Channel);
        Assert.Equal("0.3.7-dev", Updater.Pick(V("0.3.6"), [R("0.3.7-dev")], "android", afterStable.Channel)!.Version.ToString());
    }

    internal sealed class NoFeed : IReleaseFeed
    {
        public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ReleaseInfo>>([]);
        public Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct) => Task.CompletedTask;
    }
}

/// <summary>0.3.0: a phone downloads the APK of the version found, on request, and checks it.</summary>
public class R030PackageTests
{
    private static SemVer V(string s) { Assert.True(SemVer.TryParse(s, out var v)); return v; }

    private sealed class Feed(string version, byte[] apk, string? sha = null) : IReleaseFeed
    {
        private readonly string _name = Updater.AssetName(V(version), "android");
        public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ReleaseInfo>>(
            [new("v" + version, V(version), version.Contains('-'), [new(_name, new Uri("https://github.com/a"), apk.Length), new(_name + ".sha256", new Uri("https://github.com/b"), 100)])]);
        public async Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct)
        {
            var body = asset.Name.EndsWith(".sha256", StringComparison.Ordinal)
                ? System.Text.Encoding.ASCII.GetBytes($"{sha ?? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(apk))}  {_name}\n")
                : apk;
            for (var i = 0; i < body.Length; i += 1000) await destination.WriteAsync(body.AsMemory(i, Math.Min(1000, body.Length - i)), ct);
        }
    }

    private sealed class Sync : IProgress<double> { public List<double> Seen { get; } = []; public void Report(double v) => Seen.Add(v); }

    [Fact]
    public async Task TheFoundVersionIsDownloadedAndChecked()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-apk").FullName;
        var apk = new byte[5000];
        new Random(3).NextBytes(apk);
        var u = new Updater(dir, V("0.3.0-dev"), "android", new Feed("0.3.1-dev", apk), enabled: true, testBuild: false, downloads: false);
        await u.CheckNowAsync(TestContext.Current.CancellationToken);
        Assert.Equal(UpdateState.Available, u.Status.State);
        var progress = new Sync();
        var path = await u.DownloadPackageAsync(progress, TestContext.Current.CancellationToken);
        Assert.NotNull(path);
        Assert.Equal(apk, File.ReadAllBytes(path));
        Assert.Equal(UpdateState.Ready, u.Status.State);
        Assert.Equal(1.0, progress.Seen.Last());
        Assert.Empty(Directory.GetFiles(dir, "*.part"));
    }

    [Fact]
    public async Task AFileThatFailsItsHashIsNotKept()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-apk").FullName;
        var u = new Updater(dir, V("0.3.0-dev"), "android", new Feed("0.3.1-dev", [1, 2, 3], sha: new string('0', 64)), enabled: true, testBuild: false, downloads: false);
        await u.CheckNowAsync(TestContext.Current.CancellationToken);
        Assert.Null(await u.DownloadPackageAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(UpdateState.Error, u.Status.State);
        Assert.Empty(Directory.GetFiles(dir, "*.apk"));
        Assert.Empty(Directory.GetFiles(dir, "*.part"));
    }

    [Fact] // PRIVACY 0.3.0: a downloaded package of this version or an older one goes at the next start; a newer one stays
    public void InstalledPackagesGoAtTheNextStart()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-apk").FullName;
        foreach (var n in new[] { "Laterna-0.3.0-dev-android.apk", "Laterna-0.3.1-dev-android.apk", "Laterna-0.3.2-dev-android.apk", "Laterna-0.3.2-dev-android.apk.x1.part" })
            File.WriteAllBytes(Path.Combine(dir, n), [1]);
        _ = new Updater(dir, V("0.3.1-dev"), "android", new R030ChannelTests.NoFeed(), enabled: true, testBuild: false, downloads: false);
        Assert.Equal(["Laterna-0.3.2-dev-android.apk"], Directory.GetFiles(dir, "Laterna-*").Select(Path.GetFileName));
    }
}

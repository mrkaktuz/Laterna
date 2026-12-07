using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Twp.Core.Settings;
using Twp.Core.Tests.Basics;
using Twp.Core.Tests.Engine;
using Twp.Core.Update;

namespace Twp.Core.Tests.Gallery;

/// <summary>self-update from GitHub Releases (Core side).</summary>
public class UpdateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SemVer V(string s) => SemVer.TryParse(s, out var v) ? v : throw new ArgumentException(s);

    [Theory]
    [InlineData("0.2.0", "0.1.9")]
    [InlineData("0.2.0", "0.2.0-rc.9")]
    [InlineData("0.2.0-rc.10", "0.2.0-rc.9")]
    [InlineData("0.2.0-rc.1", "0.2.0-beta.1")]
    [InlineData("1.0.0", "0.99.99")]
    [InlineData("0.2.0-rc.1.1", "0.2.0-rc.1")]
    public void VersionsAreOrdered(string higher, string lower)
    {
        Assert.True(V(higher) > V(lower));
        Assert.True(V(lower) < V(higher));
    }

    [Theory]
    [InlineData("v0.2.0", "0.2.0")]
    [InlineData("0.1.0-test.29+abc123", "0.1.0-test.29")]
    public void VersionsParse(string text, string expected) => Assert.Equal(expected, V(text).ToString());

    [Theory]
    [InlineData("0.2")]
    [InlineData("latest")]
    [InlineData("0.2.0-")]
    [InlineData("")]
    [InlineData("vv0.2.0")]
    [InlineData("v١.٠.٠")]
    public void BadVersionsDoNotParse(string text) => Assert.False(SemVer.TryParse(text, out _));

    private static ReleaseInfo R(string v, bool pre = false, bool files = true) => new("v" + v, V(v), pre, files
        ? [new($"Laterna-{v}-win-x64.zip", new Uri("https://github.com/z"), 1), new($"Laterna-{v}-win-x64.zip.sha256", new Uri("https://github.com/z"), 1)]
        : []);

    [Fact]
    public void AStableBuildSeesStableReleasesAndAnRcSeesPrereleasesToo()
    {
        ReleaseInfo[] releases = [R("0.3.0-rc.1", pre: true), R("0.2.1"), R("0.2.0"), R("0.1.0")];
        Assert.Equal("0.2.1", Updater.Pick(V("0.2.0"), releases, "win-x64")!.Version.ToString());
        Assert.Equal("0.3.0-rc.1", Updater.Pick(V("0.2.0-rc.2"), releases, "win-x64")!.Version.ToString());
        Assert.Null(Updater.Pick(V("0.2.1"), releases, "win-x64"));                     // the same: nothing
        Assert.Null(Updater.Pick(V("0.4.0"), releases, "win-x64"));                     // lower: never
        // A version with a suffix marked as a full release still counts as a pre-release for stable builds.
        Assert.Null(Updater.Pick(V("0.2.1"), [R("0.3.0-rc.1", pre: false)], "win-x64"));
    }

    [Fact] // rename: a release with the old name's files only is not taken; the feed's own repository only
    public void TheOldNameIsNotTaken()
    {
        var old = new ReleaseInfo("v0.2.1", V("0.2.1"), false,
            [new("TWP-0.2.1-win-x64.zip", new Uri("https://github.com/z"), 1), new("TWP-0.2.1-win-x64.zip.sha256", new Uri("https://github.com/z"), 1)]);
        Assert.Null(Updater.Pick(V("0.2.0"), [old], "win-x64"));
        Assert.Equal("Laterna.exe", Updater.ExeName);
        Assert.Equal("Laterna-0.2.0-win-x64.zip", Updater.ZipName(V("0.2.0"), "win-x64"));
        Assert.True(GitHubReleaseFeed.IsReleaseFile(new Uri("https://github.com/mrkaktuz/Laterna/releases/download/v0.2.1/Laterna-0.2.1-win-x64.zip")));
        Assert.True(GitHubReleaseFeed.IsReleaseFile(new Uri("https://github.com/mrkaktuz/laterna/releases/download/v0.2.1/Laterna-0.2.1-win-x64.zip")));
        Assert.False(GitHubReleaseFeed.IsReleaseFile(new Uri("https://github.com/someone/fork/releases/download/v0.2.1/Laterna-0.2.1-win-x64.zip")));
        Assert.False(GitHubReleaseFeed.IsReleaseFile(new Uri("https://github.com/mrkaktuz/Laterna2/releases/download/v0.2.1/Laterna-0.2.1-win-x64.zip")));
    }

    [Fact] // a newest release without this platform's files (still uploading) does not block an older one
    public void AReleaseWithoutTheFilesIsSkipped() =>
        Assert.Equal("0.2.1", Updater.Pick(V("0.2.0"), [R("0.2.2", files: false), R("0.2.1")], "win-x64")!.Version.ToString());

    [Theory]
    [InlineData("0.2.0", true, false)]
    [InlineData("0.2.0-rc.1", true, false)]
    [InlineData("0.1.0-test.29", true, true)]
    [InlineData("0.2.0", false, true)]                                       // the "nokeys" build, local builds
    public void TestBuildsAreRecognized(string version, bool keys, bool test) => Assert.Equal(test, Updater.IsTestBuild(version, keys));

    [Theory]
    [InlineData("abc", null)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef  Laterna-0.2.0-win-x64.zip", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef *Laterna-0.2.0-win-x64.zip\r\n", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef  other.zip", null)]
    [InlineData("0123456789abcdef  Laterna-0.2.0-win-x64.zip", null)]
    public void ChecksumFilesAreReadStrictly(string text, string? hash) => Assert.Equal(hash, Updater.ParseSha256(text, "Laterna-0.2.0-win-x64.zip"));

    // ---- the updater with a feed in memory ----

    private sealed class MemoryFeed : IReleaseFeed
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public readonly List<ReleaseInfo> Releases = [];
        public int Requests;
        public Exception? Fail;
        public TaskCompletionSource? Hold;

        public void Publish(string version, byte[] exe, bool pre = false, string? sha = null, bool withExe = true)
        {
            var zipName = $"Laterna-{version}-win-x64.zip";
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                if (withExe) using (var e = zip.CreateEntry("Laterna.exe").Open()) e.Write(exe);
                using (var n = zip.CreateEntry("THIRD-PARTY-NOTICES.txt").Open()) n.Write(Encoding.ASCII.GetBytes("notices of " + version));
                using (var l = zip.CreateEntry("LICENSE.txt").Open()) l.Write(Encoding.ASCII.GetBytes("license of " + version));
                using (var x = zip.CreateEntry("../evil.txt").Open()) x.Write("never unpacked"u8);
            }
            Files[zipName] = ms.ToArray();
            Files[zipName + ".sha256"] = Encoding.ASCII.GetBytes((sha ?? Convert.ToHexStringLower(SHA256.HashData(ms.ToArray()))) + "  " + zipName + "\r\n");
            Releases.Add(new ReleaseInfo("v" + version, V(version), pre,
                [new(zipName, new Uri("https://github.com/x/" + zipName), Files[zipName].Length), new(zipName + ".sha256", new Uri("https://github.com/x/" + zipName + ".sha256"), 90)]));
        }

        public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref Requests);
            if (Fail is { } e) throw e;
            return Task.FromResult<IReadOnlyList<ReleaseInfo>>(Releases);
        }

        public async Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct)
        {
            Interlocked.Increment(ref Requests);
            if (Hold is { } h) await h.Task.WaitAsync(ct);
            var data = Files[asset.Name];
            if (data.Length > maxBytes) throw new UpdateFeedException("too large");
            await destination.WriteAsync(data, ct);
        }
    }

    private static Updater Make(TempDir t, MemoryFeed feed, string current = "0.2.0", bool enabled = true, bool test = false, FakeClock? clock = null) =>
        new(t.File("update"), V(current), "win-x64", feed, enabled, test, clock);

    private static readonly byte[] NewExe = Encoding.ASCII.GetBytes("MZ new version");

    [Fact]
    public async Task TestBuildsAndSwitchedOffAskNothing()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.3.0", NewExe);
        var test = Make(t, feed, test: true);
        await test.CheckNowAsync(Ct);
        await test.CheckIfDueAsync(online: true, Ct);
        Assert.Equal(UpdateState.Test, test.Status.State);
        var off = Make(t, feed, enabled: false);
        await off.CheckIfDueAsync(online: true, Ct);
        Assert.Equal(UpdateState.Off, off.Status.State);
        Assert.Equal(0, feed.Requests);
    }

    [Fact]
    public async Task ItChecksAtMostOnceADayAndNeverOffline()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero));
        var u = Make(t, feed, clock: clock);
        await u.CheckIfDueAsync(online: false, Ct);
        Assert.Equal(0, feed.Requests);
        await u.CheckIfDueAsync(online: true, Ct);
        Assert.Equal(1, feed.Requests);
        Assert.Equal(UpdateState.Latest, u.Status.State);
        clock.Advance(TimeSpan.FromHours(2));                            // every 3 h (was a day)
        await Make(t, feed, clock: clock).CheckIfDueAsync(online: true, Ct);  // also after a restart: the time is kept
        Assert.Equal(1, feed.Requests);
        clock.Advance(TimeSpan.FromHours(1));
        await u.CheckIfDueAsync(online: true, Ct);
        Assert.Equal(2, feed.Requests);
    }

    [Fact]
    public async Task ANewerReleaseIsDownloadedVerifiedAndReady()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        Assert.Equal(new UpdateStatus(UpdateState.Ready, "0.2.1"), u.Status);
        var ready = u.Ready();
        Assert.NotNull(ready);
        Assert.Equal(NewExe, File.ReadAllBytes(ready!.ExePath));
        Assert.Equal("license of 0.2.1", File.ReadAllText(ready.Files["LICENSE.txt"]));       // the license of that build goes along
        Assert.Equal("notices of 0.2.1", File.ReadAllText(ready.Files["THIRD-PARTY-NOTICES.txt"]));
        Assert.False(File.Exists(Path.Combine(t.Dir.FullName, "evil.txt")));
        Assert.Empty(Directory.GetFiles(t.File("update"), "*.part"));
        // Seen again after a restart; the same version again is not downloaded twice.
        var again = Make(t, feed);
        Assert.Equal(UpdateState.Ready, again.Status.State);
        var before = feed.Requests;
        await again.CheckNowAsync(Ct);
        Assert.Equal(before + 1, feed.Requests);                            // the list only
        // The running version is the new one now: nothing ready any more.
        Assert.Null(Make(t, feed, current: "0.2.1").Ready());
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("noexe")]
    public async Task ABrokenPackageIsNotInstalled(string what)
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        if (what == "hash") feed.Publish("0.2.1", NewExe, sha: new string('0', 64));
        else feed.Publish("0.2.1", NewExe, withExe: false);
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        Assert.Equal(UpdateState.Error, u.Status.State);
        Assert.Null(u.Ready());
        // No part, no staged file; update.json holds the install's channel only (0.3.0), no check time (a failed check is not "checked").
        Assert.DoesNotContain(Directory.GetFiles(t.File("update")), f => Path.GetFileName(f) != "update.json");
        var json = Path.Combine(t.File("update"), "update.json");
        if (File.Exists(json)) Assert.DoesNotContain("lastCheck", File.ReadAllText(json).Replace("\"lastCheck\": null", ""));
    }

    [Fact]
    public async Task AStagedFileChangedOnDiskIsNotInstalled()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        File.WriteAllText(u.Ready()!.ExePath, "something else");
        Assert.Null(Make(t, feed).Ready());
    }

    [Fact] // offline or GitHub down is a WARN state, never thrown
    public async Task AFailedCheckIsAStateNotAnException()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed { Fail = new HttpRequestException("no route") };
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        Assert.Equal(UpdateState.Error, u.Status.State);
    }

    [Fact]
    public void AutoUpdateIsOnWhenMissingFromAnOlderFile()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), """{"channel":"pics"}""");
        Assert.True(new SettingsStore(t.File("settings.json")).Load().AutoUpdate);
        File.WriteAllText(t.File("settings.json"), """{"channel":"pics","autoUpdate":false}""");
        Assert.False(new SettingsStore(t.File("settings.json")).Load().AutoUpdate);
    }

    // ---- GitHub feed with a fake HTTP handler ----

    private sealed class FakeHttp(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Seen = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private const string Json = """
        [ { "tag_name": "v0.3.0", "draft": true, "prerelease": false, "assets": [] },
          { "tag_name": "v0.2.1", "draft": false, "prerelease": false, "assets": [
              { "name": "Laterna-0.2.1-win-x64.zip", "browser_download_url": "https://github.com/mrkaktuz/Laterna/releases/download/v0.2.1/Laterna-0.2.1-win-x64.zip", "size": 100 },
              { "name": "evil.zip", "browser_download_url": "https://evil.example/evil.zip", "size": 1 } ] },
          { "tag_name": "nonsense", "draft": false, "prerelease": false, "assets": [] } ]
        """;

    [Fact]
    public async Task TheGitHubFeedReadsReleasesFromTheFixedAddressOnly()
    {
        var http = new FakeHttp(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Json) });
        using var feed = new GitHubReleaseFeed("0.2.0", http);
        var releases = await feed.GetReleasesAsync(Ct);
        var r = Assert.Single(releases);                                    // no drafts, no bad tags
        Assert.Equal("0.2.1", r.Version.ToString());
        Assert.Equal(["Laterna-0.2.1-win-x64.zip"], r.Assets.Select(a => a.Name)); // assets on other hosts dropped
        var request = Assert.Single(http.Seen);
        Assert.Equal("api.github.com", request.RequestUri!.Host);
        Assert.Equal($"/repos/{GitHubReleaseFeed.Repository}/releases", request.RequestUri.AbsolutePath);
        Assert.Equal("Laterna/0.2.0", request.Headers.UserAgent.ToString());    // nothing about the user
        Assert.Null(request.Headers.Authorization);
    }

    [Fact] // a new repository without releases yet: nothing to take, no error for the person
    public async Task ARepositoryWithoutReleasesIsLatestNotAnError()
    {
        foreach (var answer in new Func<HttpResponseMessage>[]
                 {
                     () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") },
                     () => new HttpResponseMessage(HttpStatusCode.NotFound),
                 })
        {
            using var t = new TempDir();
            using var feed = new GitHubReleaseFeed("0.4.0-dev", new FakeHttp(_ => answer()));
            Assert.Empty(await feed.GetReleasesAsync(Ct));
            foreach (var downloads in new[] { true, false })                    // Windows downloads, a phone only reports
            {
                var u = new Updater(t.File("update-" + downloads), V("0.4.0-dev"), downloads ? "win-x64" : "android", feed, enabled: true, testBuild: false, null, downloads);
                await u.CheckNowAsync(Ct);
                Assert.Equal(UpdateState.Latest, u.Status.State);
            }
        }
    }

    [Fact]
    public async Task APrivateRepositoryIsNoReleasesNotAnError()
    {
        var http = new FakeHttp(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var feed = new GitHubReleaseFeed("0.2.0", http);
        Assert.Empty(await feed.GetReleasesAsync(Ct));
    }

    [Theory]
    [InlineData("https://evil.example/x.zip")]
    [InlineData("http://objects.githubusercontent.com/x.zip")]
    [InlineData("https://objects.githubusercontent.com:8443/x.zip")]
    public async Task ARedirectAwayFromGitHubIsRefused(string location)
    {
        var http = new FakeHttp(r => r.RequestUri!.Host == "github.com"
            ? new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(location) } }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[10]) });
        using var feed = new GitHubReleaseFeed("0.2.0", http);
        var asset = new ReleaseAsset("Laterna-0.2.1-win-x64.zip", new Uri("https://github.com/mrkaktuz/Laterna/releases/download/v0.2.1/Laterna-0.2.1-win-x64.zip"), 10);
        await Assert.ThrowsAsync<UpdateFeedException>(() => feed.DownloadAsync(asset, new MemoryStream(), 100, Ct));
        Assert.Single(http.Seen);                                           // the other host was never asked
    }

    [Fact]
    public async Task ARedirectToGitHubsFileHostIsFollowedAndTheSizeIsLimited()
    {
        var http = new FakeHttp(r => r.RequestUri!.Host == "github.com"
            ? new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://release-assets.githubusercontent.com/f") } }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[500]) });
        using var feed = new GitHubReleaseFeed("0.2.0", http);
        var asset = new ReleaseAsset("a.zip", new Uri("https://github.com/a.zip"), 10);
        var ok = new MemoryStream();
        await feed.DownloadAsync(asset, ok, 1000, Ct);
        Assert.Equal(500, ok.Length);
        await Assert.ThrowsAsync<UpdateFeedException>(() => feed.DownloadAsync(asset, new MemoryStream(), 100, Ct));
    }

    [Fact] // switching off stops a running check; nothing is installed
    public async Task SwitchingOffStopsARunningDownload()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        var u = Make(t, feed);
        feed.Hold = new TaskCompletionSource();
        var check = u.CheckNowAsync(Ct);
        await Task.Delay(50, Ct);
        u.Enabled = false;
        await check;
        Assert.Equal(UpdateState.Off, u.Status.State);
        Assert.Null(u.Ready());
        Assert.Empty(Directory.GetFiles(t.File("update"), "Laterna-*"));
    }

    [Fact] // a version downloaded earlier is removed when updates are switched off
    public async Task SwitchingOffRemovesADownloadedVersion()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        Assert.NotNull(u.Ready());
        u.Enabled = false;
        for (var i = 0; i < 100 && Directory.GetFiles(t.File("update"), "Laterna-*").Length > 0; i++) await Task.Delay(20, Ct);
        Assert.Empty(Directory.GetFiles(t.File("update"), "Laterna-*"));
        Assert.Null(Make(t, feed).Ready());
    }

    [Fact] // an update.json that cannot be written does not turn every tick into a request
    public async Task AnUnwritableStateFileStillChecksOnlyOnceADay()
    {
        using var t = new TempDir();
        Directory.CreateDirectory(Path.Combine(t.File("update"), "update.json")); // a folder where the file should be
        var feed = new MemoryFeed();
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero));
        var u = Make(t, feed, clock: clock);
        for (var i = 0; i < 20; i++) { await u.CheckIfDueAsync(online: true, Ct); clock.Advance(TimeSpan.FromSeconds(15)); }
        Assert.Equal(1, feed.Requests);
    }

    [Fact] // a failed check is retried after an hour, not on every tick
    public async Task AFailedCheckIsRetriedAfterAnHour()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed { Fail = new HttpRequestException("403 rate limit") };
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero));
        var u = Make(t, feed, clock: clock);
        for (var i = 0; i < 200; i++) { await u.CheckIfDueAsync(online: true, Ct); clock.Advance(TimeSpan.FromSeconds(15)); } // 50 min
        Assert.Equal(1, feed.Requests);
        clock.Advance(TimeSpan.FromMinutes(11));
        await u.CheckIfDueAsync(online: true, Ct);
        Assert.Equal(2, feed.Requests);
    }

    [Fact] // after a restart About still says "latest" until the next check
    public async Task TheLastResultIsShownAfterARestart()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        await Make(t, feed).CheckNowAsync(Ct);
        Assert.Equal(UpdateState.Latest, Make(t, feed).Status.State);
    }

    [Fact] // a staged license file that changed is left out; the exe is still installed
    public async Task AChangedExtraFileIsLeftOut()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        File.WriteAllText(u.Ready()!.Files["LICENSE.txt"], "changed");
        var again = Make(t, feed).Ready();
        Assert.NotNull(again);
        Assert.False(again!.Files.ContainsKey("LICENSE.txt"));
        Assert.True(again.Files.ContainsKey("THIRD-PARTY-NOTICES.txt"));
    }

    [Fact] // release files only from this repository's releases
    public async Task AssetsOutsideTheRepositorysReleasesAreDropped()
    {
        const string json = """
            [ { "tag_name": "v0.2.1", "draft": false, "prerelease": false, "assets": [
                { "name": "Laterna-0.2.1-win-x64.zip", "browser_download_url": "https://github.com/someone/else/releases/download/v0.2.1/Laterna-0.2.1-win-x64.zip", "size": 1 },
                { "name": "Laterna-0.2.1-win-x64.zip.sha256", "browser_download_url": "https://github.com/mrkaktuz/Laterna/releases/download/v0.2.1/Laterna-0.2.1-win-x64.zip.sha256", "size": 1 } ] } ]
            """;
        var http = new FakeHttp(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        using var feed = new GitHubReleaseFeed("0.2.0", http);
        var r = Assert.Single(await feed.GetReleasesAsync(Ct));
        Assert.Equal(["Laterna-0.2.1-win-x64.zip.sha256"], r.Assets.Select(a => a.Name));
        Assert.Null(Updater.Pick(V("0.2.0"), [r], "win-x64"));             // no zip from the right place: nothing to take
    }

    [Fact] // the downloaded exe installs itself only when it is exactly the staged version
    public async Task TheStagedVersionIsFoundForItselfOnly()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        // The finishing process runs the new version: Ready() (newer than me) is empty there, StagedAs(me) is not.
        var asNew = Make(t, feed, current: "0.2.1");
        Assert.Null(asNew.Ready());
        Assert.NotNull(asNew.StagedAs(V("0.2.1")));
        Assert.Null(asNew.StagedAs(V("0.2.2")));
        Assert.Null(asNew.StagedAs(V("0.2.0")));
    }

    [Fact] // a version that never comes up is given up after two starts, not retried forever
    public async Task AVersionThatCannotBeInstalledIsGivenUp()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        Assert.True(Make(t, feed).BeginInstall(V("0.2.1")));
        Assert.True(Make(t, feed).BeginInstall(V("0.2.1")));
        var third = Make(t, feed);
        Assert.False(third.BeginInstall(V("0.2.1")));                       // the third start runs the current version
        Assert.Equal(UpdateState.Error, third.Status.State);
        Assert.Null(third.Ready());
        Assert.Empty(Directory.GetFiles(t.File("update"), "Laterna-*"));
        // Not downloaded again; a newer release is.
        var later = Make(t, feed);
        Assert.Equal(UpdateState.Error, later.Status.State);
        var before = feed.Requests;
        await later.CheckNowAsync(Ct);
        Assert.Equal(before + 1, feed.Requests);                            // the list only
        Assert.Equal(UpdateState.Error, later.Status.State);
        feed.Publish("0.2.2", NewExe);
        await later.CheckNowAsync(Ct);
        Assert.Equal(new UpdateStatus(UpdateState.Ready, "0.2.2"), later.Status);
    }

    [Fact] // the installed version clears the attempts once it runs fine
    public async Task TheInstalledVersionClearsTheAttempts()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        await Make(t, feed).CheckNowAsync(Ct);
        Assert.True(Make(t, feed).BeginInstall(V("0.2.1")));
        Make(t, feed, current: "0.2.1").InstallSucceeded();
        Assert.True(Make(t, feed).BeginInstall(V("0.2.1")));                 // counting starts again
        Assert.True(Make(t, feed).BeginInstall(V("0.2.1")));
    }

    [Fact] // the finisher could not put itself in place: given up at once
    public async Task AFailedInstallIsRememberedAtOnce()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        await Make(t, feed).CheckNowAsync(Ct);
        Make(t, feed, current: "0.2.1").InstallFailed(V("0.2.1"));
        var back = Make(t, feed);
        Assert.Null(back.Ready());
        Assert.Equal(UpdateState.Error, back.Status.State);
    }

    [Fact] // an install that cannot be counted is not handed over at all
    public async Task NoHandOverWhenTheCounterCannotBeSaved()
    {
        using var t = new TempDir();
        var feed = new MemoryFeed();
        feed.Publish("0.2.1", NewExe);
        var u = Make(t, feed);
        await u.CheckNowAsync(Ct);
        File.Delete(Path.Combine(t.File("update"), "update.json"));
        Directory.CreateDirectory(Path.Combine(t.File("update"), "update.json")); // the state file cannot be written
        Assert.False(Make(t, feed).BeginInstall(V("0.2.1")));
    }
}

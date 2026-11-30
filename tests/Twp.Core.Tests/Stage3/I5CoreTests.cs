using Twp.Core.Tests.Stage1;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Update;

namespace Twp.Core.Tests.Stage3;

/// <summary>
/// Stage 3 / I5 (I5.1, I5.2): a phone only reports a newer release (the APK on the releases page) — the same
/// choice as on Windows, nothing downloaded, no request from test builds or when switched off, once a day.
/// </summary>
public class I5UpdateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static SemVer V(string s) => SemVer.TryParse(s, out var v) ? v : throw new ArgumentException(s);

    private sealed class PhoneFeed : IReleaseFeed
    {
        public readonly List<ReleaseInfo> Releases = [];
        public int Requests, Downloads;
        public Exception? Fail;

        public void Publish(string version, bool pre = false, bool apk = true, bool zip = false)
        {
            List<ReleaseAsset> assets = [];
            if (apk) assets.AddRange([new($"Laterna-{version}-android.apk", new Uri("https://github.com/x/a"), 1), new($"Laterna-{version}-android.apk.sha256", new Uri("https://github.com/x/b"), 1)]);
            if (zip) assets.AddRange([new($"Laterna-{version}-win-x64.zip", new Uri("https://github.com/x/c"), 1), new($"Laterna-{version}-win-x64.zip.sha256", new Uri("https://github.com/x/d"), 1)]);
            Releases.Add(new ReleaseInfo("v" + version, V(version), pre, assets));
        }

        public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref Requests);
            if (Fail is { } e) throw e;
            return Task.FromResult<IReadOnlyList<ReleaseInfo>>(Releases);
        }

        public Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct)
        {
            Interlocked.Increment(ref Downloads);
            throw new InvalidOperationException("a phone never downloads");
        }
    }

    private static Updater Phone(TempDir t, PhoneFeed feed, string current = "0.2.0", bool enabled = true, bool test = false, FakeClock? clock = null) =>
        new(t.File("update"), V(current), "android", feed, enabled, test, clock, downloads: false);

    [Fact] // I5.1, I5.2: the same choice as on Windows, by the APK; reported, never downloaded
    public async Task APhoneReportsTheNewestApkAndDownloadsNothing()
    {
        using var t = new TempDir();
        var feed = new PhoneFeed();
        feed.Publish("0.3.0-rc.1", pre: true);
        feed.Publish("0.2.2", apk: false, zip: true);   // Windows only: not for the phone
        feed.Publish("0.2.1");
        var stable = Phone(t, feed);
        await stable.CheckNowAsync(Ct);
        Assert.Equal(new UpdateStatus(UpdateState.Available, "0.2.1"), stable.Status);
        Assert.Equal(0, feed.Downloads);
        Assert.False(Directory.Exists(t.File("update")) && Directory.EnumerateFiles(t.File("update"), "*.apk*").Any());
        using var t2 = new TempDir();
        var rc = Phone(t2, feed, "0.2.0-rc.2");
        await rc.CheckNowAsync(Ct);
        Assert.Equal("0.3.0-rc.1", rc.Status.Version);                 // an rc sees pre-releases too
        Assert.Equal(new Uri("https://github.com/mrkaktuz/Laterna/releases/tag/v0.2.1"), Updater.ReleasePage("0.2.1"));
    }

    [Fact] // I5.1: test builds and a switched-off check ask nothing
    public async Task TestBuildsAndSwitchedOffAskNothing()
    {
        using var t = new TempDir();
        var feed = new PhoneFeed();
        feed.Publish("0.3.0");
        var test = Phone(t, feed, test: true);
        await test.CheckIfDueAsync(true, Ct);
        await test.CheckNowAsync(Ct);
        Assert.Equal(UpdateState.Test, test.Status.State);
        var off = Phone(t, feed, enabled: false);
        await off.CheckIfDueAsync(true, Ct);
        Assert.Equal(UpdateState.Off, off.Status.State);
        Assert.Equal(0, feed.Requests);
    }

    [Fact] // I5.1: at most once a day; offline nothing; a failed check (network, GitHub) is quiet and tried later
    public async Task OnceADayAndQuietOnErrors()
    {
        using var t = new TempDir();
        var feed = new PhoneFeed();
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.Zero));
        var u = Phone(t, feed, clock: clock);
        await u.CheckIfDueAsync(false, Ct);
        Assert.Equal(0, feed.Requests);                                  // offline
        await u.CheckIfDueAsync(true, Ct);
        await u.CheckIfDueAsync(true, Ct);
        Assert.Equal(1, feed.Requests);
        Assert.Equal(UpdateState.Latest, u.Status.State);
        clock.Advance(TimeSpan.FromHours(2));                            // stage 4: every 3 h (was a day)
        await u.CheckIfDueAsync(true, Ct);
        Assert.Equal(1, feed.Requests);
        clock.Advance(TimeSpan.FromHours(1));
        feed.Fail = new UpdateFeedException("404");
        await u.CheckIfDueAsync(true, Ct);
        Assert.Equal(UpdateState.Error, u.Status.State);                 // a WARN line, no ERROR, nothing shown as a banner
        Assert.False(u.BannerWanted);
    }

    [Fact] // I5.1: a private repository (404 → no releases) is quiet: "latest", no banner; a build without keys asks nothing
    public async Task APrivateRepositoryIsQuietAndABuildWithoutKeysAsksNothing()
    {
        using var t = new TempDir();
        var feed = new PhoneFeed();                                      // GetReleases answers [] as the feed does on 404
        var u = Phone(t, feed);
        await u.CheckNowAsync(Ct);
        Assert.Equal(UpdateState.Latest, u.Status.State);
        Assert.False(u.BannerWanted);
        using var t2 = new TempDir();
        var noKeys = Phone(t2, feed, current: "0.2.0-rc.1", test: Updater.IsTestBuild("0.2.0-rc.1", hasBuiltInKeys: false));
        var before = feed.Requests;
        await noKeys.CheckIfDueAsync(true, Ct);
        await noKeys.CheckNowAsync(Ct);
        Assert.Equal(before, feed.Requests);
        Assert.Equal(UpdateState.Test, noKeys.Status.State);
    }

    [Fact] // review I5: "available" stays while it checks again, after a failed check, and when the switch is turned back on
    public async Task AFoundVersionStaysThroughFailuresAndTheSwitch()
    {
        using var t = new TempDir();
        var feed = new PhoneFeed();
        feed.Publish("0.2.1");
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.Zero));
        var u = Phone(t, feed, clock: clock);
        await u.CheckNowAsync(Ct);
        var seen = new List<UpdateState>();
        u.Changed += s => seen.Add(s.State);
        clock.Advance(TimeSpan.FromHours(25));
        feed.Fail = new UpdateFeedException("network");
        await u.CheckIfDueAsync(true, Ct);
        Assert.DoesNotContain(UpdateState.Checking, seen);
        Assert.Equal(new UpdateStatus(UpdateState.Available, "0.2.1"), u.Status);
        Assert.True(u.BannerWanted);
        u.Enabled = false;
        Assert.Equal(UpdateState.Off, u.Status.State);
        u.Enabled = true;
        Assert.Equal(new UpdateStatus(UpdateState.Available, "0.2.1"), u.Status);   // at once, not after a day
    }

    [Fact] // 14j: × hides the banner until a newer version; "available" survives a restart
    public async Task TheBannerHidesUntilTheNextVersion()
    {
        using var t = new TempDir();
        var feed = new PhoneFeed();
        feed.Publish("0.2.1");
        var u = Phone(t, feed);
        await u.CheckNowAsync(Ct);
        Assert.True(u.BannerWanted);
        u.Dismiss("0.2.1");
        Assert.False(u.BannerWanted);
        var again = Phone(t, feed);                                      // a restart
        Assert.Equal(new UpdateStatus(UpdateState.Available, "0.2.1"), again.Status);
        Assert.False(again.BannerWanted);
        feed.Publish("0.2.2");
        await again.CheckNowAsync(Ct);
        Assert.True(again.BannerWanted);                                 // a newer one shows again
        var newer = Phone(t, feed, current: "0.2.2");                    // updated by hand: nothing to show
        Assert.NotEqual(UpdateState.Available, newer.Status.State);
    }
}

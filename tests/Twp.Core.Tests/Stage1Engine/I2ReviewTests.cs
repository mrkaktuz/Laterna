using System.Diagnostics;
using System.Text;
using Twp.Core.Engine;
using Twp.Core.Settings;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage1Engine;

// Regression tests for the code review of increment I2 (incl. the K16 case list).
public class I2CacheSafetyTests
{
    private static void Touch(string path, long size = 100)
    {
        using var fs = File.Create(path);
        fs.SetLength(size);
    }

    [Fact] // K16-2: a linked folder inside the cache is not entered
    public void LinkedFolderInsideCacheIsNotTouched()
    {
        var root = Directory.CreateTempSubdirectory("laterna-k16");
        try
        {
            var cacheDir = Directory.CreateDirectory(Path.Combine(root.FullName, "cache")).FullName;
            var outside = Directory.CreateDirectory(Path.Combine(root.FullName, "outside")).FullName;
            Touch(Path.Combine(outside, "vizualhub_1_1.png"));
            Directory.CreateSymbolicLink(Path.Combine(cacheDir, "vizualhub_2_2.png"), outside);
            var cache = new ImageCache(cacheDir);
            cache.Evict(0, new HashSet<string>(), null);
            Assert.True(File.Exists(Path.Combine(outside, "vizualhub_1_1.png")));
            Assert.True(Directory.Exists(Path.Combine(cacheDir, "vizualhub_2_2.png")));
        }
        finally { root.Delete(true); }
    }

    [Fact] // K16-3: the cache folder itself is a link → nothing is deleted or written
    public void CacheFolderThatIsALinkIsRefused()
    {
        var root = Directory.CreateTempSubdirectory("laterna-k16");
        try
        {
            var target = Directory.CreateDirectory(Path.Combine(root.FullName, "elsewhere")).FullName;
            Touch(Path.Combine(target, "vizualhub_1_1.png"));
            var link = Path.Combine(root.FullName, "cache");
            Directory.CreateSymbolicLink(link, target);
            var cache = new ImageCache(link);
            Assert.True(cache.IsUnsafe);
            Assert.Empty(cache.Evict(0, new HashSet<string>(), null));
            Assert.True(File.Exists(Path.Combine(target, "vizualhub_1_1.png")));
            Assert.Throws<InvalidOperationException>(() => cache.CreatePart(Img(1)));
        }
        finally { root.Delete(true); }
    }

    [Fact] // K16-4: a hard link: eviction removes the entry only, the outside content stays
    public void HardLinkEvictionKeepsOutsideContent()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) return; // ln is used to create the link
        var root = Directory.CreateTempSubdirectory("laterna-k16");
        try
        {
            var cacheDir = Directory.CreateDirectory(Path.Combine(root.FullName, "cache")).FullName;
            var outside = Path.Combine(root.FullName, "precious.png");
            File.WriteAllText(outside, "precious");
            Process.Start("ln", [outside, Path.Combine(cacheDir, "vizualhub_1_1.png")])!.WaitForExit();
            new ImageCache(cacheDir).Evict(0, new HashSet<string>(), null);
            Assert.Equal("precious", File.ReadAllText(outside));
        }
        finally { root.Delete(true); }
    }

    [Fact] // K16-5: downloads never write through a link planted as a temp file
    public void PartFilesAreFreshAndLinksAreNotFollowed()
    {
        var root = Directory.CreateTempSubdirectory("laterna-k16");
        try
        {
            var cacheDir = Directory.CreateDirectory(Path.Combine(root.FullName, "cache")).FullName;
            var outside = Path.Combine(root.FullName, "precious.txt");
            File.WriteAllText(outside, "precious");
            var cache = new ImageCache(cacheDir);
            var target = cache.PathOf(Img(1));
            File.CreateSymbolicLink(target + ".0123456789abcdef0123456789abcdef.part", outside);
            File.CreateSymbolicLink(target + ".part", outside);
            cache.CleanPartials();
            var (fs, part) = cache.CreatePart(Img(1));
            using (fs) fs.Write("new"u8);
            Assert.EndsWith(".part", part);
            cache.Commit(part, Img(1));
            Assert.Equal("precious", File.ReadAllText(outside));
            Assert.Equal("new", File.ReadAllText(target));

            // A link planted at the final name is replaced, not written through.
            File.Delete(target);
            File.CreateSymbolicLink(target, outside);
            var (fs2, part2) = cache.CreatePart(Img(1));
            using (fs2) fs2.Write("newer"u8);
            cache.Commit(part2, Img(1));
            Assert.Equal("precious", File.ReadAllText(outside));
            Assert.Equal("newer", File.ReadAllText(target));
        }
        finally { root.Delete(true); }
    }

    [Theory] // K16-6: hostile channel names never leave the cache
    [InlineData("../x")]
    [InlineData("..\\x")]
    [InlineData("C:\\x")]
    [InlineData("\\\\srv\\x")]
    [InlineData("/etc")]
    public void HostileChannelNamesNeverLeaveTheCache(string channel)
    {
        var root = Directory.CreateTempSubdirectory("laterna-k16");
        try
        {
            var cache = new ImageCache(Path.Combine(root.FullName, "cache"));
            var img = Img(1) with { Channel = channel };
            Assert.False(cache.Has(img));
            Assert.Throws<InvalidOperationException>(() => cache.PathOf(img));
        }
        finally { root.Delete(true); }
    }

    [Fact] // K16-7: case-insensitive protect/keep
    public void ProtectAndKeepIgnoreCase()
    {
        var root = Directory.CreateTempSubdirectory("laterna-k16");
        try
        {
            Touch(Path.Combine(root.FullName, "VIZUALHUB_1_2.PNG"));
            Touch(Path.Combine(root.FullName, "VIZUALHUB_3_4.PNG"));
            var cache = new ImageCache(root.FullName);
            cache.Evict(0, new HashSet<string> { "vizualhub_3_4.png" }, protect: "vizualhub_1_2.png", onlyUnkept: true);
            Assert.True(File.Exists(Path.Combine(root.FullName, "VIZUALHUB_1_2.PNG")));
            Assert.True(File.Exists(Path.Combine(root.FullName, "VIZUALHUB_3_4.PNG")));
        }
        finally { root.Delete(true); }
    }
}

public class I2IndexTests
{
    [Theory]
    [InlineData("{\"version\":1,\"channels\":[{\"channel\":\"vizualhub\",\"images\":[null]}]}")]
    [InlineData("{\"version\":1,\"channels\":[{\"channel\":null,\"images\":[]}]}")]
    [InlineData("{\"version\":1,\"channels\":[null]}")]
    [InlineData("{\"version\":1,\"channels\":null}")]
    [InlineData("{\"version\":1,\"channels\":[{\"channel\":\"../evil\",\"images\":[]}]}")]
    public void HostileIndexDoesNotCrashTheEngine(string json)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-idx");
        try
        {
            var paths = new AppPaths(dir.FullName);
            paths.EnsureCreated();
            File.WriteAllText(paths.IndexFile, json);
            var ex = Record.Exception(() => new WallpaperEngine(paths, new FakeWallpaper(), new FakeClock(DateTimeOffset.UnixEpoch)));
            Assert.Null(ex);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void DuplicatesAndForeignImagesAreDropped()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-idx");
        try
        {
            var path = Path.Combine(dir.FullName, "index.json");
            var img = "{\"channel\":\"vizualhub\",\"messageId\":5,\"date\":\"2026-01-01T00:00:00+00:00\",\"caption\":\"\",\"fileName\":\"a.png\",\"mimeType\":\"image/png\",\"size\":10,\"documentId\":7,\"width\":1,\"height\":1,\"sizeIsExact\":true}";
            var foreign = img.Replace("\"channel\":\"vizualhub\"", "\"channel\":\"../x\"").Replace("\"messageId\":5", "\"messageId\":6");
            var exe = img.Replace("image/png", "application/x-msdownload").Replace("\"messageId\":5", "\"messageId\":8");
            File.WriteAllText(path, $"{{\"version\":1,\"channels\":[{{\"channel\":\"vizualhub\",\"images\":[{img},{img},{foreign},{exe}]}}]}}");
            var index = ImageIndex.Load(path);
            Assert.Single(index.Images("vizualhub"));
            index.Merge("vizualhub", index.Images("vizualhub")); // no ArgumentException on merge
        }
        finally { dir.Delete(true); }
    }
}

public class I2EngineReviewTests
{
    [Fact] // backoff for persistent unexpected errors
    public async Task UnexpectedErrorsBackOff()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);
        f.Telegram.FailAllCalls = new InvalidOperationException("bug");
        var syncs = 0;
        for (var minute = 0; minute < 60; minute++)
        {
            var before = f.Telegram.Calls;
            await f.Engine.TickAsync();
            await f.Engine.WhenIdleAsync();
            if (f.Telegram.Calls > before) syncs++;
            f.Clock.Advance(TimeSpan.FromMinutes(1));
        }
        Assert.InRange(syncs, 2, 4); // 0, +1, +5, +30 min — not 60
    }

    [Fact] // settings changed during a sync: the sync restarts with the new settings
    public async Task ChangingSettingsDuringSyncRestartsIt()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1, caption: "dog"), Img(2, caption: "cat"));
        f.Telegram.HoldHistory = new TaskCompletionSource(); // before SetSource: it starts a sync at once
        f.Engine.SetSource(f.Telegram);
        var first = f.Engine.SyncNowAsync();
        while (f.Telegram.HistoryCalls.Count == 0) await Task.Delay(5, TestContext.Current.CancellationToken);
        var hold = f.Telegram.HoldHistory;
        f.Telegram.HoldHistory = null;
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Mode = SourceMode.Keywords, Keywords = "cat" }));
        hold.SetResult(); // in case the restarted sync got the old gate
        await first;
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!f.Telegram.Downloads.Contains(2) && DateTime.UtcNow < deadline) await Task.Delay(10, TestContext.Current.CancellationToken);
        await f.Engine.WhenIdleAsync();
        Assert.Equal([2], f.Telegram.Downloads);
        Assert.Equal(1, f.Engine.Status.ImageCount);
    }

    [Fact] // offline cancels a running sync
    public async Task GoingOfflineStopsARunningSync()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Telegram.HoldHistory = new TaskCompletionSource(); // before SetSource: it starts a sync at once
        f.Engine.SetSource(f.Telegram);
        var sync = f.Engine.SyncNowAsync();
        while (f.Telegram.HistoryCalls.Count == 0) await Task.Delay(5, TestContext.Current.CancellationToken);
        f.Engine.OnNetworkChanged(false);
        await sync;
        var calls = f.Telegram.Calls;
        f.Telegram.HoldHistory.SetResult();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(calls, f.Telegram.Calls);
        Assert.Empty(f.Telegram.Downloads);
    }

    [Fact] // a network event does not end a flood pause; flapping network → one sync per 30 s
    public async Task NetworkEventsRespectFloodAndDebounce()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);
        f.Telegram.FailNextCall = new FloodWaitException(600, new Exception());
        await f.SyncAsync();
        f.Engine.OnNetworkChanged(false);
        f.Engine.OnNetworkChanged(true);
        await f.Engine.WhenIdleAsync();
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);
        f.Clock.Advance(TimeSpan.FromSeconds(601));
        await f.Engine.TickAsync();                    // the pause ends → resumes by itself
        await f.Engine.WhenIdleAsync();
        Assert.Single(f.Telegram.Downloads);

        var calls = f.Telegram.Calls;
        for (var i = 0; i < 5; i++) { f.Engine.OnNetworkChanged(false); f.Engine.OnNetworkChanged(true); await f.Engine.WhenIdleAsync(); }
        Assert.True(f.Telegram.Calls - calls <= 3);     // at most one sync for the burst
    }

    [Fact] // a sync cancelled by a short offline is finished when the network is back, even within the debounce
    public async Task SyncInterruptedByAShortOfflineIsFinished()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        f.Engine.OnNetworkChanged(false);
        f.Engine.OnNetworkChanged(true);                // network sync #1, starts the debounce window
        await f.Engine.WhenIdleAsync();

        f.Telegram.Post(Img(3));
        var hold = new TaskCompletionSource();
        f.Telegram.HoldHistory = hold;
        var calls = f.Telegram.HistoryCalls.Count;
        var sync = f.Engine.SyncNowAsync();
        while (f.Telegram.HistoryCalls.Count == calls) await Task.Delay(5, TestContext.Current.CancellationToken);
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        f.Engine.OnNetworkChanged(false);               // cancels the running sync
        await sync;
        f.Telegram.HoldHistory = null;
        hold.SetResult();
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        f.Engine.OnNetworkChanged(true);                // within 30 s of the last network sync
        await f.Engine.WhenIdleAsync();
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Contains(3, f.Telegram.Downloads);
    }

    [Fact] // wallpaper failures: WARN once, retried after 5 min, not on every tick
    public async Task WallpaperFailuresAreRateLimited()
    {
        await using var f = new EngineFixture();
        AppLog.Init(f.Paths.LogDir);
        f.Telegram.Post(Img(1), Img(2));
        f.Wallpaper.Fail = new InvalidOperationException("no desktop");
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var attempts = f.Wallpaper.Attempts;
        for (var i = 0; i < 8; i++) { f.Clock.Advance(TimeSpan.FromSeconds(30)); await f.Engine.TickAsync(); }
        Assert.Equal(attempts, f.Wallpaper.Attempts);  // 4 min: no retries
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        await f.Engine.TickAsync();
        Assert.Equal(attempts + 1, f.Wallpaper.Attempts);
    }

    [Fact]
    public async Task EventsAfterDisposeAreIgnored()
    {
        var f = new EngineFixture();
        f.Engine.SetSource(f.Telegram);
        await f.Engine.DisposeAsync();
        f.Engine.OnNetworkChanged(false);
        f.Engine.OnNetworkChanged(true);
        await f.Engine.SyncNowAsync();
        f.Engine.SetSource(null);
        await f.DisposeAsync();
    }
}

// Second review round of increment I2.
public class I2ReviewRound2Tests
{
    [Theory] // HIGH: unknown or protected channel must not be resolved on every tick
    [InlineData(false)]
    [InlineData(true)]
    public async Task BadChannelIsNotRetriedOnEveryTick(bool protectedChannel)
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Telegram.Protected = protectedChannel;
        if (!protectedChannel) f.Telegram.Channel = "otherwalls"; // configured vizualhub → not found
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        for (var i = 0; i < 120; i++)
        {
            f.Clock.Advance(TimeSpan.FromSeconds(30));
            await f.Engine.TickAsync();
            await f.Engine.WhenIdleAsync();
        }
        Assert.InRange(f.Telegram.Calls, 1, 4);
    }

    [Fact] // MED: a stale or foreign index is reset by the channel id
    public async Task IndexOfAnotherChannelIsReset()
    {
        await using var f = new EngineFixture();
        File.WriteAllText(f.Paths.IndexFile,
            "{\"version\":1,\"channels\":[{\"channel\":\"vizualhub\",\"channelId\":999,\"newestScannedId\":1000000,\"images\":[]}]}");
        await f.RestartAsync();
        f.Telegram.Post(Img(3), Img(4));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        Assert.Equal(2, f.Engine.Status.ImageCount);
    }

    [Fact] // LOW: sign in again → sync at once
    public async Task SigningInStartsASync()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        Assert.Single(f.Telegram.Downloads);
    }

    [Fact] // LOW: all wanted images too large → reported as nothing found
    public async Task AllImagesTooLargeIsReported()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1, size: 200L * 1024 * 1024));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        Assert.True(f.Engine.Status.NothingFound);
        Assert.Empty(f.Telegram.Downloads);
    }
}

public class I2ReviewRound3Tests
{
    [Fact] // a channel that recovers clears its problem flags
    public async Task RecoveredChannelClearsTheFlags()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Telegram.Protected = true;
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        Assert.True(f.Engine.Status.ProtectedChannel);
        f.Telegram.Protected = false;
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.False(f.Engine.Status.ProtectedChannel);
        Assert.Single(f.Telegram.Downloads);
    }

    [Fact] // settings applied from a StatusChanged handler while a sync is finishing still take effect
    public async Task SettingsFromAStatusHandlerAreNotLost()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1, caption: "dog"), Img(2, caption: "cat"));
        var applied = 0;
        f.Engine.StatusChanged += st =>
        {
            if (st.State != EngineState.Sync && st.ImageCount == 2 && Interlocked.Exchange(ref applied, 1) == 0)
                f.Engine.ApplySettings(new TwpSettings { Mode = SourceMode.Keywords, Keywords = "cat" });
        };
        f.Engine.SetSource(f.Telegram);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while ((applied == 0 || f.Engine.Status.ImageCount != 1) && DateTime.UtcNow < deadline)
        {
            await f.Engine.WhenIdleAsync();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        Assert.Equal(1, f.Engine.Status.ImageCount);
    }
}

// Manual test of I3: a session ended from the phone was noticed only at the next sync (6 h).
public class AuthCheckTests
{
    [Fact]
    public async Task SessionEndedFromThePhoneIsNoticedWithinTheCheckInterval()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        f.Telegram.Revoked = true;
        f.Clock.Advance(TimeSpan.FromMinutes(5));
        await f.Engine.TickAsync();
        Assert.NotEqual(EngineState.Login, f.Engine.Status.State);   // not due yet
        f.Clock.Advance(WallpaperEngine.AuthCheckInterval);
        await f.Engine.TickAsync();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (f.Engine.Status.State != EngineState.Login && DateTime.UtcNow < deadline) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Equal(EngineState.Login, f.Engine.Status.State);
        Assert.True(f.Engine.SessionRevoked);                // ended from Telegram's side
        f.Engine.SetSource(null);                             // own sign-out / QR sign-in starts
        Assert.Equal(EngineState.Login, f.Engine.Status.State);
        Assert.False(f.Engine.SessionRevoked);               // no "ended in Telegram" banner after our own sign-out
    }

    [Fact]
    public async Task NoChecksWhileOffline()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        f.Engine.OnNetworkChanged(false);
        var checks = f.Telegram.AccountChecks;
        f.Clock.Advance(TimeSpan.FromHours(1));
        await f.Engine.TickAsync();
        Assert.Equal(checks, f.Telegram.AccountChecks);
    }
}

// Review of the fixes after the manual I3 test.
[Collection("AppLog")]
public class I3FollowUpTests
{
    [Fact]
    public async Task SingleImageIsNotResetWhileOnScreenButComesBackIfReplaced()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        var sets = f.Wallpaper.Set.Count;
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        await f.Engine.TickAsync();
        Assert.Equal(sets, f.Wallpaper.Set.Count);            // on screen: no re-set
        f.Wallpaper.OnScreen = @"C:\Windows\Web\Wallpaper\Windows\img0.jpg"; // user changed it
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        await f.Engine.TickAsync();
        Assert.Equal(sets + 1, f.Wallpaper.Set.Count);        // put back
    }

    [Fact]
    public async Task FloodDuringSessionCheckPausesTelegramCalls()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        f.Telegram.FailAccountCheck = new FloodWaitException(3600, new Exception());
        f.Clock.Advance(WallpaperEngine.AuthCheckInterval);
        await f.Engine.TickAsync();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (f.Engine.Status.State != EngineState.Flood && DateTime.UtcNow < deadline) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);
        var checks = f.Telegram.AccountChecks;
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        await f.Engine.TickAsync();
        Assert.Equal(checks, f.Telegram.AccountChecks);
    }

    [Fact]
    public async Task SigningOutCancelsARunningSessionCheck()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        f.Telegram.HoldAccountCheck = new TaskCompletionSource();
        f.Telegram.Revoked = true;
        f.Clock.Advance(WallpaperEngine.AuthCheckInterval);
        await f.Engine.TickAsync();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (f.Telegram.AccountChecks == 0 && DateTime.UtcNow < deadline) await Task.Delay(5, TestContext.Current.CancellationToken);
        f.Engine.SetSource(null);                               // sign-out cancels the running check
        while (!f.Telegram.AccountCheckCancelled && DateTime.UtcNow < deadline) await Task.Delay(5, TestContext.Current.CancellationToken);
        Assert.True(f.Telegram.AccountCheckCancelled);
    }

    [Fact]
    public async Task UnexpectedSessionCheckErrorIsLoggedAsError()
    {
        await using var f = new EngineFixture();
        AppLog.Init(f.Paths.LogDir);
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        f.Telegram.FailAccountCheck = new InvalidOperationException("bug");
        f.Clock.Advance(WallpaperEngine.AuthCheckInterval);
        await f.Engine.TickAsync();
        var log = Path.Combine(f.Paths.LogDir, "laterna.log");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while ((!File.Exists(log) || !File.ReadAllText(log).Contains("Session check failed")) && DateTime.UtcNow < deadline)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Contains(" ERROR Session check failed", File.ReadAllText(log));
    }
}

public class ChannelCheckTests
{
    [Fact]
    public async Task ChecksChannelBeforeSaving()
    {
        await using var f = new EngineFixture();
        Assert.Equal(ChannelCheck.Unknown, await f.Engine.CheckChannelAsync("vizualhub", TestContext.Current.CancellationToken)); // not signed in
        f.Engine.SetSource(f.Telegram);
        await f.Engine.WhenIdleAsync();
        Assert.Equal(ChannelCheck.Ok, await f.Engine.CheckChannelAsync("vizualhub", TestContext.Current.CancellationToken));
        Assert.Equal(ChannelCheck.NotFound, await f.Engine.CheckChannelAsync("nonexistentchannel1234", TestContext.Current.CancellationToken));
        f.Telegram.Protected = true;
        Assert.Equal(ChannelCheck.Protected, await f.Engine.CheckChannelAsync("vizualhub", TestContext.Current.CancellationToken));
        f.Engine.OnNetworkChanged(false);
        Assert.Equal(ChannelCheck.Unknown, await f.Engine.CheckChannelAsync("vizualhub", TestContext.Current.CancellationToken));
    }
}


public class ChangingFlagTests
{
    [Fact]
    public async Task IsChangingWhileTheWallpaperIsBeingSet()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Img(3));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.False(f.Engine.IsChanging);
        var seen = new List<bool>();
        f.Engine.StatusChanged += _ => { lock (seen) seen.Add(f.Engine.IsChanging); };
        f.Wallpaper.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var next = f.Engine.NextAsync();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!f.Engine.IsChanging && DateTime.UtcNow < deadline) await Task.Delay(5, TestContext.Current.CancellationToken);
        Assert.True(f.Engine.IsChanging);                 // a huge image is being set
        f.Wallpaper.Gate.SetResult();
        Assert.True(await next);
        Assert.False(f.Engine.IsChanging);
        lock (seen) Assert.Contains(true, seen);          // the UI was told both ways
        lock (seen) Assert.False(seen[^1]);
    }
}


// Stage 2 / I2: the next wallpaper decided in advance, 1-minute interval, wallpaper position.
public class Stage2NextTests
{
    private static async Task<EngineFixture> Ready(int n = 5)
    {
        var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, n).Select(i => Img(i)).ToArray());
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        return f;
    }

    [Fact]
    public async Task PeekedImageIsTheOneNextSets()
    {
        await using var f = await Ready();
        for (var i = 0; i < 12; i++) // several rounds: also at a round boundary
        {
            var peek = f.Engine.PeekNext();
            Assert.NotNull(peek);
            await f.Engine.NextAsync();
            Assert.Equal(peek!.CacheFileName, f.Wallpaper.Set[^1]);
        }
    }

    [Fact]
    public async Task PeekedImageIsTheOneTheScheduleSets()
    {
        await using var f = await Ready();
        var peek = f.Engine.PeekNext();
        f.Clock.Advance(TimeSpan.FromHours(1));
        await f.Engine.TickAsync();
        Assert.Equal(peek!.CacheFileName, f.Wallpaper.Set[^1]);
    }

    [Fact]
    public async Task HidingTheCurrentOneSetsThePeekedOne()
    {
        await using var f = await Ready();
        var peek = f.Engine.PeekNext();
        await f.Engine.HideCurrentAsync();
        Assert.Equal(peek!.CacheFileName, f.Wallpaper.Set[^1]);
    }

    [Fact]
    public async Task APeekedFileThatIsGoneIsSkipped()
    {
        await using var f = await Ready();
        var peek = f.Engine.PeekNext()!;
        File.Delete(f.Engine.PathOf(peek)!);
        var again = f.Engine.PeekNext();
        Assert.NotNull(again);
        Assert.NotEqual(peek.Key, again!.Key);
        await f.Engine.NextAsync();
        Assert.Equal(again.CacheFileName, f.Wallpaper.Set[^1]);
    }

    [Fact]
    public async Task OneImageHasNoNext()
    {
        await using var f = await Ready(1);
        Assert.Null(f.Engine.PeekNext());
    }

    [Fact]
    public async Task OneMinuteWithASlowSetterNeverOverlaps()
    {
        await using var f = await Ready();
        f.Engine.ApplySettings(f.Engine.Settings with { IntervalMinutes = 1 });
        f.Wallpaper.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        var first = f.Engine.TickAsync();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!f.Engine.IsChanging && DateTime.UtcNow < deadline) await Task.Delay(5, TestContext.Current.CancellationToken);
        var before = f.Wallpaper.Attempts;
        for (var i = 0; i < 5; i++) { f.Clock.Advance(TimeSpan.FromMinutes(1)); _ = f.Engine.TickAsync(); } // ticks while it hangs
        f.Wallpaper.Gate.SetResult();
        await first;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.True(f.Wallpaper.Attempts - before <= 1, $"{f.Wallpaper.Attempts - before} changes queued up"); // no backlog
    }

    [Fact]
    public async Task ANewPositionResetsTheCurrentWallpaperOnly()
    {
        await using var f = await Ready();
        var current = f.Wallpaper.Set[^1];
        var count = f.Wallpaper.Set.Count;
        var lastChange = f.Engine.Status.LastSync;
        f.Engine.ApplySettings(f.Engine.Settings with { Fit = Twp.Core.Settings.WallpaperFit.Center });
        await f.Engine.ReapplyTask;
        Assert.Equal(count + 1, f.Wallpaper.Set.Count);
        Assert.Equal(current, f.Wallpaper.Set[^1]);                         // the same image, not the next one
        Assert.Equal(Twp.Core.Settings.WallpaperFit.Center, f.Wallpaper.Fits[^1]);
        await f.Engine.NextAsync();
        Assert.Equal(Twp.Core.Settings.WallpaperFit.Center, f.Wallpaper.Fits[^1]); // and later changes use it
    }
}

public class Stage2ReviewTests
{
    [Fact]
    public async Task AfterARestartTheNextIsNeverTheImageOnScreen()
    {
        for (var seed = 0; seed < 10; seed++)
        {
            await using var f = new EngineFixture();
            f.Telegram.Post(Img(1), Img(2));
            f.Engine.SetSource(f.Telegram);
            await f.SyncAsync();
            var onScreen = f.Wallpaper.Set[^1];
            await f.RestartAsync();
            Assert.NotEqual(onScreen, f.Engine.PeekNext()!.CacheFileName);
        }
    }

    [Fact]
    public async Task ShutdownWaitsForThePositionReapply()
    {
        var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        f.Wallpaper.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Engine.ApplySettings(f.Engine.Settings with { Fit = Twp.Core.Settings.WallpaperFit.Tile });
        var dispose = f.DisposeAsync().AsTask();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(dispose.IsCompleted);           // waits for the running reapply (up to 5 s)
        f.Wallpaper.Gate.SetResult();
        await dispose;
    }
}

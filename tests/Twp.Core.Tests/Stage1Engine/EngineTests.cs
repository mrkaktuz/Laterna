using Twp.Core.Engine;
using Twp.Core.Settings;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage1Engine;

public class EngineSyncTests
{
    [Fact] // I2-1 (K14)
    public async Task ResyncWithoutNewPostsDownloadsNothingAndAsksOnlyForNewer()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Img(3));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.Equal(3, f.Telegram.Downloads.Count);

        f.Telegram.HistoryCalls.Clear();
        await f.SyncAsync();
        Assert.Equal(3, f.Telegram.Downloads.Count);
        Assert.All(f.Telegram.HistoryCalls, c => Assert.Equal(3, c.After)); // nothing older than the last known id
    }

    [Fact] // I2-1: new post via "Update now" and via the 6-hour schedule
    public async Task NewPostArrivesByUpdateNowAndBySchedule()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();

        f.Telegram.Post(Img(3));
        await f.SyncAsync();
        Assert.Contains(3, f.Telegram.Downloads);

        f.Telegram.Post(Img(4));
        f.Clock.Advance(TimeSpan.FromHours(2));             // stage 4: every 3 h by default (was 6)
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.DoesNotContain(4, f.Telegram.Downloads);
        f.Clock.Advance(TimeSpan.FromHours(1));
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Contains(4, f.Telegram.Downloads);
        Assert.Equal(4, f.Engine.Status.ImageCount);
    }

    [Fact] // I2-4
    public async Task FirstWallpaperIsSetAfterTheFirstDownload()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Img(3));
        f.Telegram.HoldDownloadsAfterFirst = new TaskCompletionSource();
        f.Engine.SetSource(f.Telegram);
        var sync = f.Engine.SyncNowAsync();

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (f.Wallpaper.Set.Count == 0 && DateTime.UtcNow < deadline) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Single(f.Wallpaper.Set);
        Assert.Equal("vizualhub_3_50003.png", f.Wallpaper.Set[0]); // newest first
        Assert.Equal(EngineState.Sync, f.Engine.Status.State);

        f.Telegram.HoldDownloadsAfterFirst.SetResult();
        await sync;
        Assert.Equal(3, f.Engine.Status.ImageCount);
        Assert.Single(f.Wallpaper.Set);
    }

    [Fact] // I2-9: content protection
    public async Task ProtectedChannelDownloadsNothing()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Telegram.Protected = true;
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.Empty(f.Telegram.Downloads);
        Assert.True(f.Engine.Status.ProtectedChannel);
        Assert.Empty(Directory.GetFiles(f.Paths.CacheDir));
    }

    [Fact]
    public async Task LatestScansDeeperUntilItHasNImages()
    {
        await using var f = new EngineFixture();
        // 1000 messages: only every 10th is an image, so the first scan (400 messages) finds 40 < 100.
        for (var id = 1; id <= 1000; id++)
            if (id % 10 == 0) f.Telegram.Post(Img(id, size: 10)); else f.Telegram.TextPost(id);
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { LatestCount = 100 })); // stage 4: the default is 10
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.Equal(100, f.Engine.Status.ImageCount);
    }

    [Fact]
    public async Task AnOlderFileWithPostLinksAndNoTicksIsNothingSelected()
    {
        // I8 Ф4: links in settings.json are not read; "Selected" without ticks says "nothing selected" and keeps
        // the wallpapers already downloaded.
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Img(3));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.Equal(3, f.Engine.Status.ImageCount);
        var sets = f.Wallpaper.Set.Count;
        File.WriteAllText(f.Paths.SettingsFile, """{ "channel": "vizualhub", "mode": "Posts", "postLinks": "https://t.me/vizualhub/1\nhttps://t.me/vizualhub/2" }""");
        await f.RestartAsync();
        Assert.Equal(SourceMode.Posts, f.Engine.Settings.Mode);
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.True(f.Engine.Status.NothingFound);
        Assert.Equal(sets, f.Wallpaper.Set.Count);             // the wallpaper on screen is not replaced by a linked one
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Mode = SourceMode.Latest })); // the next save
        Assert.DoesNotContain("postLinks", File.ReadAllText(f.Paths.SettingsFile), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingFoundKeepsThePreviousRotation()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1, caption: "space"), Img(2, caption: "sea"));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Mode = SourceMode.Keywords, Keywords = "dragons" }));
        await f.Engine.WhenIdleAsync();
        Assert.Equal(2, f.Engine.Status.ImageCount);
        Assert.True(await f.Engine.NextAsync());
    }
}

public class EngineFloodAndAuthTests
{
    [Fact] // I2-2 (K15)
    public async Task FloodWaitPausesThenResumesWithoutException()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        f.Telegram.FailNextCall = new FloodWaitException(300, new Exception("FLOOD_WAIT_300"));
        await f.SyncAsync();
        var st = f.Engine.Status;
        Assert.Equal(EngineState.Flood, st.State);
        Assert.Equal(f.Clock.UtcNow.AddSeconds(300), st.FloodUntil);

        var callsBefore = f.Telegram.Calls;
        f.Clock.Advance(TimeSpan.FromSeconds(299));
        await f.Engine.TickAsync();
        await f.Engine.SyncNowAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Equal(callsBefore, f.Telegram.Calls);       // nothing before X seconds

        f.Clock.Advance(TimeSpan.FromSeconds(1));
        await f.Engine.TickAsync();                         // resumes by itself
        await f.Engine.WhenIdleAsync();
        Assert.Equal(2, f.Telegram.Downloads.Count);
        Assert.NotEqual(EngineState.Flood, f.Engine.Status.State);
    }

    [Fact] // I2-8
    public async Task RevokedSessionStopsSyncButRotationContinues()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Img(3));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();

        f.Telegram.FailAllCalls = new NotAuthorizedException("AUTH_KEY_UNREGISTERED");
        f.Telegram.Post(Img(4));
        await f.SyncAsync();
        Assert.Equal(EngineState.Login, f.Engine.Status.State);
        var calls = f.Telegram.Calls;

        f.Clock.Advance(TimeSpan.FromHours(7));
        var shown = f.Wallpaper.Set.Count;
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Equal(calls, f.Telegram.Calls);              // no more Telegram calls
        Assert.Equal(shown + 1, f.Wallpaper.Set.Count);     // the cache keeps rotating
    }

    [Fact]
    public async Task UnknownChannelIsReported()
    {
        await using var f = new EngineFixture();
        f.Engine.SetSource(f.Telegram);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channel = "nonexistentchannel1234" }));
        await f.Engine.WhenIdleAsync();
        Assert.True(f.Engine.Status.ChannelNotFound);
    }
}

public class EngineScheduleTests
{
    private static async Task<EngineFixture> Ready(int images = 4)
    {
        var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, images).Select(i => Img(i)).ToArray());
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        return f;
    }

    [Fact] // I2-5 (K11): interval
    public async Task ChangesWithTheChosenInterval()
    {
        await using var f = await Ready();
        var n = f.Wallpaper.Set.Count;
        f.Clock.Advance(TimeSpan.FromMinutes(29));
        await f.Engine.TickAsync();
        Assert.Equal(n, f.Wallpaper.Set.Count);
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        await f.Engine.TickAsync();
        Assert.Equal(n + 1, f.Wallpaper.Set.Count);
    }

    [Fact] // I2-5: sleep for 2+ intervals → exactly one change
    public async Task AfterSleepExactlyOneChange()
    {
        await using var f = await Ready();
        var n = f.Wallpaper.Set.Count;
        f.Clock.Advance(TimeSpan.FromMinutes(95));
        await f.Engine.TickAsync();
        await f.Engine.TickAsync();
        Assert.Equal(n + 1, f.Wallpaper.Set.Count);
    }

    [Fact] // I2-5: restart overdue / not overdue
    public async Task RestartHonoursTheRemainingTime()
    {
        await using var f = await Ready();
        var n = f.Wallpaper.Set.Count;

        f.Clock.Advance(TimeSpan.FromMinutes(10));
        await f.RestartAsync();
        f.Engine.SetSource(f.Telegram);
        await f.Engine.TickAsync();
        Assert.Equal(n, f.Wallpaper.Set.Count);          // 20 minutes left
        f.Clock.Advance(TimeSpan.FromMinutes(20));
        await f.Engine.TickAsync();
        Assert.Equal(n + 1, f.Wallpaper.Set.Count);

        f.Clock.Advance(TimeSpan.FromHours(3));
        await f.RestartAsync();
        await f.Engine.TickAsync();                      // overdue: one change right away (even before login)
        await f.Engine.TickAsync();
        Assert.Equal(n + 2, f.Wallpaper.Set.Count);
    }

    [Fact]
    public async Task NextAndHide()
    {
        await using var f = await Ready(3);
        Assert.True(await f.Engine.NextAsync());
        var hidden = f.Engine.Status.CurrentKey!;
        await f.Engine.HideCurrentAsync();
        Assert.NotEqual(hidden, f.Engine.Status.CurrentKey);
        Assert.Equal(2, f.Engine.Status.ImageCount);
        await f.SyncAsync();                              // a re-sync does not bring it back
        Assert.Equal(2, f.Engine.Status.ImageCount);
        await f.RestartAsync();
        Assert.Equal(2, f.Engine.Status.ImageCount);
    }
}

public class EngineNetworkTests
{
    [Fact] // I2-6 (K17)
    public async Task OfflineMeansNoTelegramCallsAndOnlineResyncs()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();

        f.Engine.OnNetworkChanged(false);
        Assert.Equal(EngineState.Offline, f.Engine.Status.State);
        var calls = f.Telegram.Calls;
        f.Clock.Advance(TimeSpan.FromHours(7));
        var shown = f.Wallpaper.Set.Count;
        await f.Engine.TickAsync();
        await f.Engine.SyncNowAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Equal(calls, f.Telegram.Calls);
        Assert.Equal(shown + 1, f.Wallpaper.Set.Count);   // rotation from the cache continues

        f.Telegram.Post(Img(3));
        f.Engine.OnNetworkChanged(true);
        await f.Engine.WhenIdleAsync();
        Assert.Equal(1, f.Telegram.StaleMarks);
        Assert.Contains(3, f.Telegram.Downloads);
        Assert.Equal(EngineState.Ok, f.Engine.Status.State);
    }

    [Fact]
    public async Task NetworkErrorRetriesAfterAMinute()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1));
        f.Telegram.FailNextCall = new IOException("transport", new System.Net.Sockets.SocketException(10060));
        f.Engine.SetSource(f.Telegram);                 // signing in starts a sync at once
        await f.Engine.WhenIdleAsync();
        Assert.Empty(f.Telegram.Downloads);
        f.Clock.Advance(TimeSpan.FromSeconds(30));
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Empty(f.Telegram.Downloads);
        f.Clock.Advance(TimeSpan.FromSeconds(30));
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Single(f.Telegram.Downloads);
    }
}

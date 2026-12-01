using Twp.Core.Engine;
using Twp.Core.Tests.Stage1Engine;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage3;

/// <summary>Stage 3 / I3 (I3.1–I3.4): a phone's background rotation and sync, metered networks, downscaling.</summary>
public class I3BackgroundTests
{
    private static readonly TimeSpan Early = TimeSpan.FromMinutes(5);

    private static async Task<EngineFixture> Ready(int interval = 30)
    {
        var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, 6).Select(i => Img(i)).ToArray());
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        f.Engine.ApplySettings(f.Engine.Settings with { IntervalMinutes = interval });
        await f.Engine.ReapplyTask;
        return f;
    }

    [Fact]
    public async Task TheRotationJobChangesFromTheCacheWithoutAnyNetworkCall()
    {
        await using var f = await Ready();
        var calls = f.Telegram.Calls;
        var shown = f.Wallpaper.Set.Count;
        f.Clock.Advance(TimeSpan.FromMinutes(26));                       // within the flex window (30 − 5)
        Assert.True(await f.Engine.RotateIfDueAsync(Early));
        Assert.Equal(shown + 1, f.Wallpaper.Set.Count);
        f.Clock.Advance(TimeSpan.FromMinutes(10));                       // too early for the next one
        Assert.False(await f.Engine.RotateIfDueAsync(Early));
        Assert.Equal(shown + 1, f.Wallpaper.Set.Count);
        Assert.Equal(calls, f.Telegram.Calls);
    }

    [Fact]
    public async Task TheRotationJobWorksWithoutAClient()
    {
        await using var f = await Ready();
        await f.RestartAsync();                                          // the process started for the job: no session
        var calls = f.Telegram.Calls;
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.True(await f.Engine.RotateIfDueAsync(Early));
        Assert.Equal(calls, f.Telegram.Calls);
    }

    [Fact]
    public async Task TheSyncJobSyncsOnlyWhenDueAndOnce()
    {
        await using var f = await Ready();
        var history = f.Telegram.HistoryCalls.Count;
        await f.Engine.SyncIfDueAsync();                                 // just synced: nothing
        Assert.Equal(history, f.Telegram.HistoryCalls.Count);
        f.Telegram.Post(Img(7));
        f.Clock.Advance(TimeSpan.FromHours(6));
        await Task.WhenAll(f.Engine.SyncIfDueAsync(), f.Engine.SyncIfDueAsync()); // two runs at once: one sync
        var afterOne = f.Telegram.HistoryCalls.Count;
        Assert.True(afterOne > history);
        await f.Engine.SyncIfDueAsync();
        Assert.Equal(afterOne, f.Telegram.HistoryCalls.Count);
        Assert.Contains(7, f.Telegram.Downloads);
    }

    [Fact]
    public async Task TheSyncJobKeepsAFloodPause()
    {
        await using var f = await Ready();
        f.Clock.Advance(TimeSpan.FromHours(6));
        f.Telegram.FailNextCall = new FloodWaitException(3600, new Exception("FLOOD_WAIT_3600"));
        await f.Engine.SyncIfDueAsync();
        var calls = f.Telegram.Calls;
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        await f.Engine.SyncIfDueAsync();                                 // still within the pause: no call at all
        Assert.Equal(calls, f.Telegram.Calls);
    }

    [Fact]
    public async Task AFloodPauseOutlivesTheProcess()
    {
        await using var f = await Ready();
        f.Clock.Advance(TimeSpan.FromHours(6));
        f.Telegram.FailNextCall = new FloodWaitException(3600, new Exception("FLOOD_WAIT_3600"));
        await f.Engine.SyncIfDueAsync();
        await f.RestartAsync();                                          // a new process for the next job
        f.Engine.SetSource(f.Telegram, syncNow: false);
        var calls = f.Telegram.Calls;
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        await f.Engine.SyncIfDueAsync();
        Assert.Equal(calls, f.Telegram.Calls);                           // still paused: no call
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        await f.Engine.SyncIfDueAsync();
        Assert.True(f.Telegram.Calls > calls);                           // after the pause: synced
    }

    [Fact]
    public async Task ASyncStoppedBySystemEndsAndIsFinishedLater()
    {
        await using var f = await Ready();
        f.Clock.Advance(TimeSpan.FromHours(6));
        f.Telegram.Post(Img(7), Img(8));
        f.Telegram.HoldHistory = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = f.Engine.SyncIfDueAsync();
        for (var i = 0; i < 200 && f.Telegram.HistoryCalls.Count == 0; i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        f.Engine.CancelSync();                                           // OnStopJob
        await job.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(7, f.Telegram.Downloads);
        f.Telegram.HoldHistory = null;
        await f.Engine.SyncIfDueAsync();                                 // the interrupted one counts as due
        Assert.Contains(7, f.Telegram.Downloads);
    }

    [Fact]
    public async Task AClientForTheBackgroundDoesNotSyncByItself()
    {
        await using var f = await Ready();
        await f.RestartAsync();
        var calls = f.Telegram.Calls;
        f.Engine.SetSource(f.Telegram, syncNow: false);
        await f.Engine.WhenIdleAsync();
        Assert.Equal(calls, f.Telegram.Calls);                           // not due (synced just now): nothing
        Assert.True(f.Engine.HasSource);
        Assert.True(f.Engine.SourceIs(f.Telegram));
    }

    [Fact]
    public async Task OnAMeteredNetworkOnlyAPersonSyncs()
    {
        await using var f = await Ready();
        var metered = true;
        f.Engine.AutoSyncAllowedProbe = () => !metered;
        Assert.False(f.Engine.WaitingForUnmetered);                      // synced just now
        f.Clock.Advance(TimeSpan.FromHours(7));
        var history = f.Telegram.HistoryCalls.Count;
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Equal(history, f.Telegram.HistoryCalls.Count);            // the automatic sync waits
        Assert.True(f.Engine.WaitingForUnmetered);                       // HANDOFF 14k
        await f.SyncAsync();                                             // "Update" (P9): anywhere
        Assert.True(f.Telegram.HistoryCalls.Count > history);
        Assert.False(f.Engine.WaitingForUnmetered);
        f.Clock.Advance(TimeSpan.FromHours(7));
        metered = false;
        Assert.False(f.Engine.WaitingForUnmetered);
        var before = f.Telegram.HistoryCalls.Count;
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.True(f.Telegram.HistoryCalls.Count > before);             // Wi-Fi: as before
    }

    [Fact]
    public async Task SettingsAppliedTellsThePhoneToPlanAgain()
    {
        await using var f = new EngineFixture();
        var seen = new List<int>();
        f.Engine.SettingsApplied += s => seen.Add(s.IntervalMinutes);
        f.Engine.ApplySettings(f.Engine.Settings with { IntervalMinutes = 120 });
        Assert.Equal([120], seen);
    }

    [Theory]
    [InlineData(6000, 3990, 1080, 2400, 1)]    // a landscape photo cropped to a portrait screen: 3990 → 2400 needs it all
    [InlineData(3990, 6000, 1080, 2400, 2)]    // portrait: 1995×3000 still covers 1080×2400
    [InlineData(8000, 6000, 1080, 2400, 2)]    // 4000×3000 covers (height 2400)
    [InlineData(12000, 8000, 1080, 2400, 2)]   // 6000×4000 covers, 3000×2000 would not
    [InlineData(6000, 8000, 1080, 2400, 2)]
    [InlineData(1920, 1080, 1080, 2400, 1)]    // smaller than the screen: as it is
    [InlineData(6000, 3990, 2400, 2400, 1)]    // a launcher that asks for a square (parallax) wallpaper
    [InlineData(0, 0, 1080, 2400, 1)]
    public void ALargeImageIsScaledDownByPowersOfTwoNotBelowTheScreen(int w, int h, int sw, int sh, int expected) =>
        Assert.Equal(expected, Downscale.SampleSize(w, h, sw, sh));

    [Theory] // rc.12 (review): "Fit" decodes for the picture inside the screen, not for the cover
    [InlineData(6000, 4000, 1220, 2712, 4)]    // 1500×1000 still fills the 1220 width
    [InlineData(3788, 8192, 1220, 2712, 2)]    // 1894×4096 ≥ 2712 high
    [InlineData(800, 600, 1220, 2712, 1)]
    [InlineData(0, 0, 1220, 2712, 1)]
    public void FitDecodesForThePictureInsideTheScreen(int w, int h, int sw, int sh, int expected) =>
        Assert.Equal(expected, Downscale.FitSampleSize(w, h, sw, sh));

    [Theory] // rc.12 (RC11 п.4а): "Fill" shows the middle of the picture, at the screen's proportions
    [InlineData(4000, 3000, 1080, 2400, 1325, 0, 1350, 3000)]   // landscape on a portrait phone: the middle third
    [InlineData(1080, 3000, 1080, 2400, 0, 300, 1080, 2400)]    // taller than the screen: top and bottom go evenly
    [InlineData(1080, 2400, 1080, 2400, 0, 0, 1080, 2400)]      // the screen's own proportions: all of it
    [InlineData(0, 0, 1080, 2400, 0, 0, 0, 0)]
    public void FillShowsTheMiddle(int w, int h, int sw, int sh, int ex, int ey, int ew, int eh)
    {
        Assert.Equal((ex, ey, ew, eh), Downscale.CenterCrop(w, h, sw, sh));
    }

    [Theory] // rc.11: the decoded image goes to the system just big enough to cover the screen
    [InlineData(1894, 4096, 1220, 2712, 1255, 2712)]  // the owner's 3788×8192 after the 2× decode
    [InlineData(4000, 3000, 1080, 2400, 3200, 2400)]  // landscape: the height decides
    [InlineData(1100, 2500, 1080, 2400, 1100, 2500)]  // at most 10 % larger: as it is
    [InlineData(800, 1600, 1080, 2400, 800, 1600)]    // smaller than the screen: never made larger
    [InlineData(0, 0, 1080, 2400, 0, 0)]
    public void ADecodedImageIsScaledToCoverTheScreen(int w, int h, int sw, int sh, int ew, int eh)
    {
        var (cw, ch) = Downscale.CoverSize(w, h, sw, sh);
        Assert.Equal((ew, eh), (cw, ch));
        if (w > 0 && cw != w) Assert.True(cw >= sw && ch >= sh);
    }
}

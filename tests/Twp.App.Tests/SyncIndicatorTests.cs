using Twp.Core.Engine;

namespace Twp.App.Tests;

/// <summary>Stage 2 / I8в: "Updating…" in the window (Ф1) and the turning tray icon (Ф2).</summary>
public class SyncIndicatorTests
{
    private sealed class FakeTicker : ITicker
    {
        public bool IsRunning { get; private set; }
        public int Starts;
        public void Start() { IsRunning = true; Starts++; }
        public void Stop() => IsRunning = false;
        public event EventHandler? Tick;
        public void Fire() { if (IsRunning) Tick?.Invoke(this, EventArgs.Empty); }
    }

    private static (SyncIndicator S, FakeTicker T, Func<TimeSpan, TimeSpan> Move) New()
    {
        var now = TimeSpan.FromHours(5);
        var t = new FakeTicker();
        var s = new SyncIndicator(t, () => now);
        return (s, t, d => now += d);
    }

    [Fact]
    public void FramesTurnOnlyWhileSyncing()
    {
        var (s, t, move) = New();
        s.Update(EngineState.Ok);
        Assert.False(s.Shown);
        Assert.False(t.IsRunning);                       // no timer outside a sync
        s.Update(EngineState.Sync);
        Assert.True(s.Shown);
        Assert.True(t.IsRunning);
        var frames = new List<int> { s.Frame };
        for (var i = 0; i < SyncIndicator.Frames; i++) { move(SyncIndicator.FrameTime); t.Fire(); frames.Add(s.Frame); }
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 0], frames); // 8 frames, then the loop
        s.Update(EngineState.Sync);                      // a repeated status does not restart
        Assert.Equal(1, t.Starts);
        move(TimeSpan.FromMilliseconds(300));
        s.Update(EngineState.Ok);                        // more than 1 s passed: ends at once
        Assert.False(s.Shown);
        Assert.False(t.IsRunning);
        Assert.Equal(0, s.Frame);
    }

    [Fact]
    public void AQuickSyncIsShownForAtLeastASecond()
    {
        var (s, t, move) = New();
        var changes = 0;
        s.Changed += () => changes++;
        s.Update(EngineState.Sync);
        move(TimeSpan.FromMilliseconds(300));
        s.Update(EngineState.Ok);
        Assert.True(s.Shown);                            // still "Updating…": no blink
        move(TimeSpan.FromMilliseconds(600)); t.Fire();
        Assert.True(s.Shown);
        move(TimeSpan.FromMilliseconds(100)); t.Fire();  // 1 s from the start
        Assert.False(s.Shown);
        Assert.False(t.IsRunning);
        Assert.True(changes >= 3);                       // shown, a frame, hidden
    }

    [Fact]
    public void ASyncAgainDuringTheMinimumKeepsShowing()
    {
        var (s, t, move) = New();
        s.Update(EngineState.Sync);
        move(TimeSpan.FromMilliseconds(200));
        s.Update(EngineState.Empty);
        s.Update(EngineState.Sync);                      // the next sync started before the minimum ended
        move(TimeSpan.FromSeconds(2)); t.Fire();
        Assert.True(s.Shown);
        Assert.True(t.IsRunning);
    }

    [Theory]
    [InlineData(EngineState.Offline)]
    [InlineData(EngineState.Login)]
    [InlineData(EngineState.Flood)]
    public void AProblemEndsItAtOnce(EngineState problem)
    {
        var (s, t, move) = New();
        s.Update(EngineState.Sync);
        move(TimeSpan.FromMilliseconds(200));
        s.Update(problem);                               // HANDOFF Д3.4: login > offline > flood > sync
        Assert.False(s.Shown);
        Assert.False(t.IsRunning);
    }

    [Fact]
    public void StopOnQuitStopsTheTimer()
    {
        var (s, t, _) = New();
        s.Update(EngineState.Sync);
        s.Stop();
        Assert.False(t.IsRunning);
        Assert.False(s.Shown);
    }
}

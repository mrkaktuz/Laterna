using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage4;

/// <summary>Stage 4 / I2: pause, the history ("Back" / "Next"), counts per channel and "Next at".</summary>
public class I2PlayerTests
{
    private static readonly TimeSpan Early = TimeSpan.FromMinutes(5);

    private static async Task<EngineFixture> Ready(int images = 10, int interval = 30)
    {
        var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, images).Select(i => Img(i)).ToArray());
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { IntervalMinutes = interval, LatestCount = 100 }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.NotNull(f.Engine.Current);
        return f;
    }

    private static string? Key(EngineFixture f) => f.Engine.Current?.Key;

    [Fact] // I2.1
    public async Task PauseStopsEveryAutomaticChangeButNotTheSync()
    {
        await using var f = await Ready();
        f.Engine.Pause();
        var set = f.Wallpaper.Set.Count;
        for (var i = 0; i < 3; i++)
        {
            f.Clock.Advance(TimeSpan.FromMinutes(31));
            await f.Engine.TickAsync();
            Assert.False(await f.Engine.RotateIfDueAsync(Early));
        }
        Assert.Equal(set, f.Wallpaper.Set.Count);
        f.Telegram.Post(Img(50));
        await f.SyncAsync();
        Assert.Equal(11, f.Engine.Status.ImageCount);                                    // the sync goes on
        await f.RestartAsync();
        Assert.True(f.Engine.IsPaused);                                                  // kept over a restart
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { IntervalMinutes = 60 }));
        Assert.True(f.Engine.IsPaused);                                                  // "Save" does not play
    }

    [Fact] // I2.2 + I2.12
    public async Task PlayChangesNothingNowAndCountsTheIntervalFromPlay()
    {
        await using var f = await Ready();
        f.Engine.Pause();
        Assert.Null(f.Engine.NextChangeShownAt);
        f.Clock.Advance(TimeSpan.FromHours(3));
        var set = f.Wallpaper.Set.Count;
        f.Engine.Play();
        await f.Engine.TickAsync();
        Assert.Equal(set, f.Wallpaper.Set.Count);                                        // no change at Play
        Assert.Equal(f.Clock.UtcNow + TimeSpan.FromMinutes(30), f.Engine.NextChangeShownAt);
        f.Clock.Advance(TimeSpan.FromMinutes(29));
        await f.Engine.TickAsync();
        Assert.Equal(set, f.Wallpaper.Set.Count);
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        await f.Engine.TickAsync();
        Assert.Equal(set + 1, f.Wallpaper.Set.Count);                                    // a whole interval after Play
    }

    [Fact] // I2.3: next ×5, back ×3, next ×3 goes forward through the history, the 4th next is a new picture
    public async Task BackAndNextWalkTheHistoryLikeAPlayer()
    {
        await using var f = await Ready();
        var shown = new List<string> { Key(f)! };
        for (var i = 0; i < 5; i++)
        {
            var peek = f.Engine.PeekNext()!.Key;
            Assert.True(await f.Engine.NextAsync());
            Assert.Equal(peek, Key(f));
            shown.Add(Key(f)!);
        }
        Assert.Equal(6, shown.Distinct().Count());
        for (var i = 1; i <= 3; i++)
        {
            var peek = f.Engine.PeekPrevious()!.Key;
            Assert.True(await f.Engine.PreviousAsync());
            Assert.Equal(peek, Key(f));
            Assert.Equal(shown[^(1 + i)], Key(f));                                    // 5th, 4th, 3rd shown
        }
        for (var i = 2; i >= 0; i--)
        {
            Assert.Equal(shown[^(1 + i)], f.Engine.PeekNext()!.Key);                  // the right thumbnail = what Next sets
            Assert.True(await f.Engine.NextAsync());
            Assert.Equal(shown[^(1 + i)], Key(f));
        }
        var fresh = f.Engine.PeekNext()!.Key;
        Assert.True(await f.Engine.NextAsync());
        Assert.Equal(fresh, Key(f));
        Assert.DoesNotContain(fresh, shown);                                            // a new one from the rotation
    }

    [Fact] // I2.3: at the start of the history "Back" is inactive
    public async Task BackAtTheStartDoesNothing()
    {
        await using var f = await Ready();
        Assert.Null(f.Engine.PeekPrevious());
        var set = f.Wallpaper.Set.Count;
        Assert.False(await f.Engine.PreviousAsync());
        Assert.Equal(set, f.Wallpaper.Set.Count);
    }

    [Fact] // I2.4
    public async Task TheScheduleGoesForwardThroughTheHistory()
    {
        await using var f = await Ready();
        var first = Key(f);
        await f.Engine.NextAsync();
        var second = Key(f);
        await f.Engine.NextAsync();
        await f.Engine.PreviousAsync();
        await f.Engine.PreviousAsync();
        Assert.Equal(first, Key(f));
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        await f.Engine.TickAsync();
        Assert.Equal(second, Key(f));
    }

    [Fact] // I2.5: at most 20, kept over a restart with the position; a hidden or gone picture is skipped
    public async Task TheHistoryKeepsTwentyAndSkipsWhatIsGone()
    {
        await using var f = await Ready(images: 30);
        for (var i = 0; i < 25; i++) await f.Engine.NextAsync();
        var backs = 0;
        while (await f.Engine.PreviousAsync()) backs++;
        Assert.Equal(EngineConst.HistoryLimit - 1, backs);
        for (var i = 0; i < 3; i++) await f.Engine.NextAsync();
        var here = Key(f);
        var before = f.Engine.PeekPrevious()!.Key;
        await f.RestartAsync();
        Assert.Equal(here, Key(f));
        Assert.Equal(before, f.Engine.PeekPrevious()!.Key);                            // the position too

        // The picture before this one is deleted from the cache: "Back" jumps over it.
        var gone = f.Engine.PeekPrevious()!;
        File.Delete(Path.Combine(f.Paths.CacheDir, gone.CacheFileName));
        await f.RestartAsync();
        Assert.NotEqual(gone.Key, f.Engine.PeekPrevious()?.Key);
        Assert.True(await f.Engine.PreviousAsync());
        Assert.NotEqual(gone.Key, Key(f));
    }

    [Fact] // I2.5: a picture of a removed channel is skipped
    public async Task AFormerChannelsPictureIsSkipped()
    {
        await using var f = await Ready();
        await f.Engine.NextAsync();
        Assert.NotNull(f.Engine.PeekPrevious());
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["otherchan"], Channel = "otherchan" }));
        Assert.Null(f.Engine.PeekPrevious());
    }

    [Fact] // I2.6: a person's changes work while paused, keep the pause and restart the count
    public async Task PersonsChangesWorkWhilePaused()
    {
        await using var f = await Ready();
        f.Engine.Pause();
        Assert.True(await f.Engine.NextAsync());
        Assert.True(await f.Engine.PreviousAsync());
        var hidden = Key(f);
        Assert.True(await f.Engine.HideCurrentAsync());
        Assert.NotEqual(hidden, Key(f));
        Assert.True(f.Engine.IsPaused);
        f.Engine.Play();
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(await f.Engine.NextAsync());
        Assert.Equal(f.Clock.UtcNow + TimeSpan.FromMinutes(30), f.Engine.NextChangeShownAt); // counted from "Next"
    }

    [Fact] // I2.6: "Don't show this" takes it out of the history and sets what was on the right
    public async Task HideSetsTheRightThumbnail()
    {
        await using var f = await Ready();
        await f.Engine.NextAsync();
        await f.Engine.NextAsync();
        await f.Engine.PreviousAsync();
        var right = f.Engine.PeekNext()!.Key;
        var hidden = Key(f)!;
        await f.Engine.HideCurrentAsync();
        Assert.Equal(right, Key(f));
        await f.Engine.PreviousAsync();
        Assert.NotEqual(hidden, Key(f));
    }

    [Fact] // I2.7: a second engine over the same folder (a job's process after the pages') sees the pause and the history
    public async Task AnotherProcessSeesThePauseAndTheHistory()
    {
        await using var f = await Ready();
        await f.Engine.NextAsync();
        await f.Engine.NextAsync();
        await f.Engine.PreviousAsync();
        f.Engine.Pause();
        var key = Key(f);
        var prev = f.Engine.PeekPrevious()!.Key;
        var next = f.Engine.PeekNext()!.Key;
        await using var other = new WallpaperEngine(f.Paths, new FakeWallpaper(), f.Clock, new Random(1));
        Assert.True(other.IsPaused);
        Assert.Equal(key, other.Current?.Key);
        Assert.Equal(prev, other.PeekPrevious()?.Key);
        Assert.Equal(next, other.PeekNext()?.Key);
        Assert.Null(other.NextChangeShownAt);
        f.Engine.Play();
        Assert.False(other.IsPaused);                                                    // live, not only at start
    }

    [Fact] // I2.8
    public async Task TheCountsPerChannelAddUpToTheRotation()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, 7).Select(i => Img(i)).ToArray());
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var counts = f.Engine.CountsByChannel();
        Assert.Equal(f.Engine.Status.ImageCount, counts.Values.Sum());
        var before = counts["vizualhub"];
        await f.Engine.HideCurrentAsync();
        Assert.Equal(before - 1, f.Engine.CountsByChannel()["vizualhub"]);
        Assert.Equal(f.Engine.Status.ImageCount, f.Engine.CountsByChannel().Values.Sum());
    }

    [Fact] // I2.12: the shown time follows the last change and the interval; none with fewer than 2 pictures
    public async Task NextAtFollowsTheLastChange()
    {
        await using var f = await Ready();
        await f.Engine.NextAsync();
        var at = f.Clock.UtcNow;
        Assert.Equal(at + TimeSpan.FromMinutes(30), f.Engine.NextChangeShownAt);
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { IntervalMinutes = 60 }));
        Assert.Equal(at + TimeSpan.FromMinutes(60), f.Engine.NextChangeShownAt);         // recounted from the last change
        await using var one = await Ready(images: 1);
        Assert.Null(one.Engine.NextChangeShownAt);
    }

    [Fact] // I2.10: Windows (never paused) changes on schedule as before
    public async Task WithoutPauseTheScheduleIsAsBefore()
    {
        await using var f = await Ready();
        var set = f.Wallpaper.Set.Count;
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        await f.Engine.TickAsync();
        Assert.Equal(set + 1, f.Wallpaper.Set.Count);
        Assert.Equal(f.Engine.NextChangeAt, f.Engine.NextChangeShownAt);
    }

    [Fact] // a picture can be in the history more than once (a small rotation): "Back" walks every position
    public async Task BackWalksTheWholeHistoryWithRepeats()
    {
        await using var f = await Ready(images: 3);
        var shown = new List<string> { Key(f)! };
        for (var i = 0; i < 8; i++) { Assert.True(await f.Engine.NextAsync()); shown.Add(Key(f)!); }
        Assert.True(shown.Count > shown.Distinct().Count());
        var back = new List<string>();
        while (await f.Engine.PreviousAsync()) back.Add(Key(f)!);
        Assert.Equal(Enumerable.Reverse(shown).Skip(1), back);
        var forward = new List<string>();
        for (var i = 0; i < shown.Count - 1; i++) { Assert.True(await f.Engine.NextAsync()); forward.Add(Key(f)!); }
        Assert.Equal(shown.Skip(1), forward);
    }

    [Theory] // fewer pictures than the history holds: after "Back" the schedule reaches the end and takes new ones again
    [InlineData(3, 10, 1)]
    [InlineData(10, 25, 2)]
    public async Task AfterBackTheScheduleStillReachesNewPictures(int images, int nexts, int backs)
    {
        await using var f = await Ready(images: images);
        for (var i = 0; i < nexts; i++) await f.Engine.NextAsync();
        var newest = Key(f);
        for (var i = 0; i < backs; i++) Assert.True(await f.Engine.PreviousAsync());
        for (var i = 0; i < backs; i++) { f.Clock.Advance(TimeSpan.FromMinutes(31)); await f.Engine.TickAsync(); }
        Assert.Equal(newest, Key(f));                                                    // back at the newest
        var seen = new HashSet<string>();
        for (var i = 0; i < 3 * images; i++) { f.Clock.Advance(TimeSpan.FromMinutes(31)); await f.Engine.TickAsync(); seen.Add(Key(f)!); }
        Assert.Equal(images, seen.Count);                                                // every picture comes again
    }

    [Fact] // a damaged cursor is put back on the picture on screen ("Next" never replays old pictures)
    public async Task ADamagedCursorPointsAtThePictureOnScreen()
    {
        await using var f = await Ready();
        for (var i = 0; i < 8; i++) await f.Engine.NextAsync();
        var cur = Key(f)!;
        var before = f.Engine.PeekPrevious()!.Key;
        await f.Engine.DisposeAsync();
        var json = File.ReadAllText(f.Paths.StateFile);
        File.WriteAllText(f.Paths.StateFile, System.Text.RegularExpressions.Regex.Replace(json, "\"historyCursor\":\\s*\\d+", "\"historyCursor\": \"x\""));
        await f.RestartAsync();
        Assert.Equal(cur, Key(f));
        Assert.Equal(before, f.Engine.PeekPrevious()!.Key);
    }

    [Fact] // "Play" when not paused changes nothing (the count goes on)
    public async Task PlayWithoutPauseKeepsTheCount()
    {
        await using var f = await Ready();
        var at = f.Engine.NextChangeShownAt;
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(f.Engine.Play());
        Assert.Equal(at, f.Engine.NextChangeShownAt);
    }

    [Fact] // a history field of the wrong type does not lose the rest of state.json
    public async Task AWrongHistoryTypeKeepsTheState()
    {
        await using var f = await Ready();
        var cur = Key(f)!;
        await f.Engine.DisposeAsync();
        File.WriteAllText(f.Paths.StateFile, $$"""{"currentKey":"{{cur}}","history":5,"historyCursor":"x"}""");
        await f.RestartAsync();
        Assert.Equal(cur, Key(f));
    }

    [Fact] // a damaged history in state.json: the engine starts, the cursor is clamped
    public async Task ADamagedHistoryIsRepaired()
    {
        await using var f = await Ready();
        await f.Engine.DisposeAsync();
        var state = File.ReadAllText(f.Paths.StateFile);
        var cur = Key(f)!;
        File.WriteAllText(f.Paths.StateFile, $$"""{"currentKey":"{{cur}}","history":["x",null,""],"historyCursor":99}""");
        await f.RestartAsync();
        Assert.Equal(cur, Key(f));
        Assert.True(await f.Engine.NextAsync());
        _ = state;
    }
}

file static class EngineConst
{
    public const int HistoryLimit = WallpaperEngine.HistoryLimit;
}

using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>0.3.0 (В4, the "Wallpapers" tab): what the screen cards and the first choice (C1) read from the screens.</summary>
public class R030CardTests
{
    private static ColorInfo Info(ColorTag tag) => new(tag, new Dictionary<ColorTag, double>(), tag == ColorTag.Mono ? 0 : 0.5);

    private static MultiTelegram? _last;

    private static async Task<(EngineFixture F, Screens S, MixStore M)> Ready(int posts = 6, int[]? mono = null)
    {
        var f = new EngineFixture();
        f.Wallpaper.Screens.UnionWith([WallpaperScreen.Lock, WallpaperScreen.Both]);
        var t = _last = new MultiTelegram();
        t.Post("a_pics", [.. Enumerable.Range(1, posts).Select(i => MultiTelegram.Img("a_pics", i) with { Width = 1080, Height = 1920 })]);
        // Inline thumbnails: byte 1 = black and white, else blue (the test's own "decoder").
        foreach (var i in Enumerable.Range(1, posts)) t.InlineThumbs[(MultiTelegram.Img("a_pics", i) with { Width = 1080, Height = 1920 }).Key] = [(byte)((mono ?? []).Contains(i) ? 1 : 2)];
        f.Engine.ClassifyInline = b => Info(b[0] == 1 ? ColorTag.Mono : ColorTag.Blue);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics"], IntervalMinutes = 30 }));
        OldBuiltIns.Write(f.Paths.MixesFile); // 0.3.1: the three of 0.3.0-dev, made own ones by the store
        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        return (f, screens, mixes);
    }

    [Fact]
    public async Task BeforeTheFirstChoiceItsPicturesAreDownloaded()
    {
        var (f, s, m) = await Ready(mono: [6, 4]);
        await using var _f = f;
        Assert.True(s.NothingSetUp);
        var news = s.PicturesOf(m.Find("new")!);
        Assert.NotEmpty(news);
        Assert.All(news, i => Assert.NotNull(f.Engine.PathOf(i)));        // "New from channels": ready for C1
        // The colours came with the sync (the inline thumbnails): "Black and white" has its two, downloaded too.
        var mono = s.PicturesOf(m.Find("mono")!);
        Assert.Equal([6, 4], mono.Select(i => i.MessageId));
        Assert.All(mono, i => Assert.NotNull(f.Engine.PathOf(i)));
        Assert.Equal(6, f.Engine.InlineLabels);
    }

    [Fact] // В8.2: a label from the inline thumbnail is not decided again; the small copy decides over it; unknown posts' labels go
    public async Task InlineLabelsAreKeptAndTheSmallCopyWins()
    {
        var (f, s, m) = await Ready(mono: [5]);
        await using var _f = f;
        var five = s.PicturesOf(m.Find("mono")!).Single();
        await f.SyncAsync();
        Assert.Equal(6, f.Engine.InlineLabels);                              // the second sync decided nothing again
        f.Engine.SetColor(f.Engine.PathOf(five)!, Info(ColorTag.Red));       // what the small copy decides
        Assert.Equal(ColorTag.Red, f.Engine.ColorOf(five)!.Tag);
        f.Engine.WantedChanged();
        Assert.Empty(s.PicturesOf(m.Find("mono")!));
    }

    [Fact]
    public async Task UpNextIsWhatNextSets()
    {
        var (f, s, _) = await Ready();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Home, ["new"], 30, QueueOrder.Random);
        Assert.False(s.NothingSetUp);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        var up = s.Upcoming(ScreenKind.Home, 3);
        Assert.Equal(3, up.Count);
        Assert.Equal(3, up.Select(i => i.Key).Distinct().Count());
        Assert.DoesNotContain(s.CurrentOf(ScreenKind.Home)!.Key, up.Select(i => i.Key));
        Assert.Equal(up.Select(i => i.Key), s.Upcoming(ScreenKind.Home, 3).Select(i => i.Key)); // nothing moves
        foreach (var expected in up)
        {
            Assert.True(await s.NextAsync(ScreenKind.Home));
            Assert.Equal(expected.Key, s.CurrentOf(ScreenKind.Home)!.Key);
        }
        // After "Back" the history comes first.
        var now = s.CurrentOf(ScreenKind.Home)!.Key;
        Assert.True(await s.BackAsync(ScreenKind.Home));
        Assert.Equal(now, s.Upcoming(ScreenKind.Home, 3)[0].Key);
    }

    [Fact]
    public async Task ASmallMixShowsWhatItHas()
    {
        var (f, s, _) = await Ready(posts: 3);
        await using var _f = f;
        s.FollowMixes(ScreenKind.Lock, ["new"], 60, QueueOrder.Newest);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        var up = s.Upcoming(ScreenKind.Lock, 3);
        Assert.Equal(3, s.CurrentOf(ScreenKind.Lock)!.MessageId);
        Assert.Equal([2, 1, 3], up.Select(i => i.MessageId));               // round and round: the one on screen comes third
        Assert.Empty(s.Upcoming(ScreenKind.Home, 3));                       // not set up
    }

    [Fact]
    public async Task OffAndTheFirstOfferAreKept()
    {
        var (f, s, m) = await Ready();
        await using var _f = f;
        s.SetMode(ScreenKind.Lock, ScreenMode.Off);
        s.MarkFirstOffered();
        Assert.False(s.NothingSetUp);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        Assert.Empty(f.Wallpaper.Set);
        var again = new Screens(f.Engine, m, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Equal(ScreenMode.Off, again.PlanOf(ScreenKind.Lock).Mode);
        Assert.Equal(ScreenMode.None, again.PlanOf(ScreenKind.Home).Mode);
        Assert.True(again.FirstOffered);
    }

    [Fact] // review: "Change" to other mixes keeps the pause; "Up next" after "Back" is what "Next" sets, repeats too
    public async Task ThePauseStaysAndUpNextMatchesAfterBack()
    {
        var (f, s, m) = await Ready(posts: 3, mono: [3]);
        await using var _f = f;
        s.FollowMixes(ScreenKind.Home, ["new", "mono"], 30, QueueOrder.Random);
        await f.SyncAsync();
        for (var i = 0; i < 4; i++) Assert.True(await s.NextAsync(ScreenKind.Home));
        Assert.True(await s.BackAsync(ScreenKind.Home));
        Assert.True(await s.BackAsync(ScreenKind.Home));
        var up = s.Upcoming(ScreenKind.Home, 3).Select(i => i.Key).ToList();
        var got = new List<string>();
        for (var i = 0; i < 3; i++) { Assert.True(await s.NextAsync(ScreenKind.Home)); got.Add(s.CurrentOf(ScreenKind.Home)!.Key); }
        Assert.Equal(up, got);
        s.Pause(ScreenKind.Home, true);
        s.FollowMixes(ScreenKind.Home, ["new"], 60, QueueOrder.Newest);
        Assert.True(s.PlanOf(ScreenKind.Home).Paused);
    }

    [Fact] // a hidden picture leaves the screens: the one showing it moves on, the histories forget it
    public async Task AHiddenPictureLeavesTheScreens()
    {
        var (f, s, m) = await Ready();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Home, ["new"], 30, QueueOrder.Newest);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        var shown = s.CurrentOf(ScreenKind.Home)!;
        Assert.True(await f.Engine.HideAsync(shown.Key));
        await s.PictureHiddenAsync(shown.Key);
        Assert.NotEqual(shown.Key, s.CurrentOf(ScreenKind.Home)!.Key);
        Assert.Null(s.PeekPrevious(ScreenKind.Home));                       // not back to it
        Assert.DoesNotContain(s.PicturesOf(m.Find("new")!), i => i.Key == shown.Key);
        Assert.Equal((true, false), s.Using("new"));
        s.SetMode(ScreenKind.Lock, ScreenMode.LikeHome);
        Assert.Equal((true, true), s.Using("new"));
        Assert.Equal(["new"], s.MixIdsOf(ScreenKind.Home));
        Assert.Equal("new", s.CurrentMixOf(ScreenKind.Home));
    }

    [Fact] // 0.3.5 (a tester's note): a picture taken out of the mix a screen follows — not the wallpaper, not in "Back"
    public async Task APictureTakenOutOfTheMixLeavesTheScreen()
    {
        var (f, s, m) = await Ready();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Home, ["new"], 30, QueueOrder.Newest);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        Assert.True(await s.NextAsync(ScreenKind.Home));
        Assert.True(await s.NextAsync(ScreenKind.Home));
        var middle = s.PeekPrevious(ScreenKind.Home)!;
        var shown = s.CurrentOf(ScreenKind.Home)!;
        m.Take("new", [middle]);
        await s.PictureLeftMixAsync("new", middle.Key);                     // not shown: only out of the history
        Assert.Equal(shown.Key, s.CurrentOf(ScreenKind.Home)!.Key);
        Assert.NotEqual(middle.Key, s.PeekPrevious(ScreenKind.Home)?.Key);
        m.Take("new", [shown]);
        await s.PictureLeftMixAsync("new", shown.Key);                      // shown: the screen moves on
        Assert.NotEqual(shown.Key, s.CurrentOf(ScreenKind.Home)!.Key);
        for (var i = 0; i < 5 && await s.BackAsync(ScreenKind.Home); i++)
            Assert.DoesNotContain(s.CurrentOf(ScreenKind.Home)!.Key, new[] { shown.Key, middle.Key });
    }

    [Fact] // 0.3.5: taken out of one mix, but another mix of the same screen still gives it — the screen keeps it
    public async Task APictureAnotherMixStillGivesStays()
    {
        var (f, s, m) = await Ready();
        await using var _f = f;
        var picture = s.PicturesOf(m.Find("new")!)[0];
        m.Add("favorites", [picture]);
        s.FollowMixes(ScreenKind.Home, ["new", "favorites"], 30, QueueOrder.Newest);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        for (var i = 0; i < 8 && s.CurrentOf(ScreenKind.Home)?.Key != picture.Key; i++) await s.NextAsync(ScreenKind.Home);
        Assert.Equal(picture.Key, s.CurrentOf(ScreenKind.Home)!.Key);
        m.Take("new", [picture]);
        await s.PictureLeftMixAsync("new", picture.Key);
        Assert.Equal(picture.Key, s.CurrentOf(ScreenKind.Home)!.Key);
    }

    [Fact] // 31m7: a mix's way of placing changed — the picture a screen took from it is put again at once
    public async Task ANewWayOfPlacingIsAppliedAtOnce()
    {
        var (f, s, m) = await Ready();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Lock, ["new"], 30, QueueOrder.Newest);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        var before = f.Wallpaper.Set.Count;
        m.SetFit("new", WallpaperFit.Fit);
        await s.FitChangedAsync("new");
        Assert.Equal(before + 1, f.Wallpaper.Set.Count);
        Assert.Equal(WallpaperFit.Fit, f.Wallpaper.Fits.Last());
        await s.FitChangedAsync("favorites");                              // no screen took from it
        Assert.Equal(before + 1, f.Wallpaper.Set.Count);
    }

    [Fact] // review 0.3.0 (HIGH): editing mixes downloads what they want — no scan of the channels for each edit
    public async Task EditingMixesAsksTelegramNothing()
    {
        var (f, s, m) = await Ready();
        await using var _f = f;
        var t = _last!;
        await f.SyncAsync();
        var asked = t.HistoryCalls.Count;
        var created = m.Create("Sea", null, auto: false).Mix!;
        foreach (var i in s.PicturesOf(m.Find("new")!).Take(3)) { m.Add(created.Id, [i]); await f.Engine.WhenIdleAsync(); }
        m.Rename(created.Id, "Sea and sky");
        m.SetFit(created.Id, WallpaperFit.Fit);
        s.FollowMixes(ScreenKind.Home, [created.Id], 60, QueueOrder.Random);
        await f.Engine.WhenIdleAsync();
        Assert.Equal(asked, t.HistoryCalls.Count);                          // not one more request for the history
        Assert.True(f.Engine.LightRuns > 0);
        // A rule that wants more than the index has: only then its channel is asked (for the older posts).
        m.SetRule("new", new MixRule { Count = 50 });
        await f.Engine.WhenIdleAsync();
        Assert.True(t.HistoryCalls.Count >= asked);
    }

    [Fact] // review 0.3.0 (LOW): a hand-added picture keeps its label after its channel left the list
    public async Task HandAddedPicturesKeepTheirLabels()
    {
        var (f, s, m) = await Ready(mono: [6]);
        await using var _f = f;
        var six = s.PicturesOf(m.Find("mono")!).Single();
        m.Add("favorites", [six]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["b_none"], IntervalMinutes = 30 }));
        await f.SyncAsync();
        Assert.Equal(ColorTag.Mono, f.Engine.ColorOf(six)?.Tag);
    }
}

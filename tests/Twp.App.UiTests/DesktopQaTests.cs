using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows 0.4.0: what the criteria ask of the window with real mouse input where it matters.</summary>
public class DesktopQaTests
{
    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-qa");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var orient = TwpSettings.PlatformOrientation;
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try { Localization.Apply(UiLanguage.En); body(dir.FullName); }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }

    private static Point Center(Control c, Window w) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;

    private static void MouseClick(Window w, Control c, MouseButton button = MouseButton.Left, RawInputModifiers mods = RawInputModifiers.None)
    {
        w.UpdateLayout();
        var p = Center(c, w);
        Assert.Same(c, w.InputHitTest(p) is Visual v ? v.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("tile")) ?? (Visual)v : null);
        w.MouseDown(p, button, mods);
        w.MouseUp(p, button, mods);
        Settle();
    }

    [Fact] // 0.4.6: clearing the cache — a sheet over everything that «Назад» and a tap outside do not close, then the toast
    public void ClearingTheCacheBlocksUntilItEnds() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Wait.Until(() => Directory.GetFiles(app.Host.Paths.CacheDir).Length > 0, 20);
        var go = new TaskCompletionSource();
        ui.ClearHoldForTests = () => go.Task;
        ui.ShowSettings(); Ui.Pump();
        Click(Find<Button>(ui.Settings!, "ClearCache"));
        Click(Find<Button>(ui.Shell, "QuestionOk"));
        Ui.Pump();
        Assert.NotNull(ui.ClearSheetForTests);
        Assert.True(ui.Shell.GoBack());                                                         // consumed, nothing closes
        Assert.NotNull(ui.ClearSheetForTests);
        Assert.True(ui.Shell.ModalOpen);
        go.SetResult();
        Wait.Until(() => ui.ClearSheetForTests is null, 20);
        Ui.Pump();
        Assert.False(ui.Shell.ModalOpen);
        Assert.StartsWith(T.Get("gs.cleared", ("size", "")).Split(' ')[0], ui.Shell.ToastForTests ?? "");
        Stop(app, win);
    });

    [Fact] // 0.4.6: hidden to the tray maximized — shown maximized (from the tray, a link…); hidden normal — normal
    public void TheTrayKeepsTheWindowsState() => OnDesktop(dir =>
    {
        var (app, _, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        win.WindowState = Avalonia.Controls.WindowState.Maximized;
        Settle();
        win.HideToTray();
        Assert.False(win.IsVisible);
        win.WindowState = Avalonia.Controls.WindowState.Normal;                    // what Windows does to a hidden window (the bug of 0.4.5)
        win.ShowUp();
        Settle();
        Assert.Equal(Avalonia.Controls.WindowState.Maximized, win.WindowState);
        win.WindowState = Avalonia.Controls.WindowState.Normal;
        Settle();
        win.HideToTray();
        win.WindowState = Avalonia.Controls.WindowState.Maximized;                 // the other way: a saved «maximized» must not win
        win.ShowUp();
        Settle();
        Assert.Equal(Avalonia.Controls.WindowState.Normal, win.WindowState);
        Stop(app, win);
    });

    [Fact] // «Змінити» — two mixes, an order and 15 min are kept and read again after a restart
    public void ChangeIsKeptOverARestart() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        ui.ShowChangeSheetForTests(ScreenKind.Home, ScreenMode.Mixes, ["new", "mono"], QueueOrder.Newest, 15);
        Settle();
        Click(Find<Button>(ui.SheetForTests!, "ChangeDone"));
        Settle();
        Stop(app, win);
        var (app2, _, win2) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var plan = app2.Host.Screens!.PlanOf(ScreenKind.Home);
        Assert.Equal(ScreenMode.Mixes, plan.Mode);
        Assert.Equal(["new", "mono"], plan.MixIds);
        Assert.Equal(QueueOrder.Newest, plan.Order);
        Assert.Equal(15, plan.IntervalMinutes);
        Stop(app2, win2);
    });

    [Fact] // «Налаштування Windows» on the lock card (Windows' own lock screen chosen) opens Windows' lock screen settings
    public void TheLockCardOpensWindowsSettings() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        ui.ScreensTab!.LockCard.ModeForTests = "spotlight";
        ui.ScreensTab.Update();
        Settle();
        Click(Find<Button>(ui.ScreensTab.LockCard, "CardLockSettings"));
        Assert.Equal(1, DesktopW2RenderTests.LockSettingsOpened);
        Stop(app, win);
    });

    [Fact] // The settings page's choices are kept over a restart; «Почати з нуля» keeps the sign-in
    public void SettingsAreKeptAndStartOverKeepsTheSession() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Theme = UiTheme.Dark, CacheLimitGb = 7, Language = UiLanguage.Uk, SyncHours = 6 }));
        File.WriteAllBytes(app.Host.Paths.SessionFile, [1, 2, 3]);                     // a session (its content is not read here)
        Stop(app, win);
        var store = new SettingsStore(Path.Combine(dir, "settings.json")).LoadOrCreate();
        Assert.Equal((UiTheme.Dark, 7, UiLanguage.Uk, 6), (store.Theme, store.CacheLimitGb, store.Language, store.SyncHours));
        var (app2, ui2, win2) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var markers = new[] { "backup-offer.done", "shade-offer.done" }.Select(m => Path.Combine(app2.Host.Paths.Root, m)).ToList();
        foreach (var m in markers) File.WriteAllText(m, "");
        var go = ui2.StartOverAsync();
        Wait.Until(() => go.IsCompleted, 20);
        Assert.True(File.Exists(app2.Host.Paths.SessionFile));                           // still signed in
        Assert.All(markers, m => Assert.False(File.Exists(m)));                          // the backups' and the shade's offers again
        Assert.Equal(ScreenMode.None, app2.Host.Screens!.PlanOf(ScreenKind.Home).Mode);
        Stop(app2, win2);
    });

    [Fact] // with a real mouse: a click opens the view, Ctrl+click chooses, the right button opens the picture's menu
    public void TheMouseWorksOnAChannelsPictures() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        ui.ShowChannel("vizualhub");
        Settle();
        var page = ui.ChannelMix!;
        Wait.Until(() => page.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("tile") && b.IsEnabled) >= 3, 20);
        List<Button> Tiles() { win.UpdateLayout(); return [.. page.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tile") && b.IsEnabled)
            .OrderBy(b => b.TranslatePoint(default, page)!.Value.Y).ThenBy(b => b.TranslatePoint(default, page)!.Value.X)]; }
        MouseClick(win, Tiles()[0], MouseButton.Right);
        var menu = ui.PictureMenuForTests!;
        Assert.Equal(5, menu.Children.OfType<Button>().Count());                          // view, set, to a mix, save as, don't show
        Assert.Equal(["CtxView", "CtxSet", "CtxToMix", "CtxSave", "CtxHide"], menu.Children.OfType<Button>().Select(b => b.Name));
        ui.Shell.GoBack();
        Settle();
        // 0.4.1: the page shows this device's orientation first — which tile is an album depends on it.
        static bool IsAlbum(Button t) => (AutomationProperties.GetName(t) ?? "").StartsWith("Album", StringComparison.Ordinal);
        List<Button> Singles() => [.. Tiles().Where(t => !IsAlbum(t))];
        MouseClick(win, Singles()[0], mods: RawInputModifiers.Control);
        MouseClick(win, Singles()[1], mods: RawInputModifiers.Control);
        Assert.Equal(2, page.Gallery.Local!.Chosen.Count);
        MouseClick(win, Tiles().First(IsAlbum), mods: RawInputModifiers.Control);       // an album of two: both ticked
        Assert.Equal(4, page.Gallery.Local!.Chosen.Count);
        MouseClick(win, Tiles().First(IsAlbum), mods: RawInputModifiers.Control);       // and off again
        Assert.Equal(2, page.Gallery.Local!.Chosen.Count);
        MouseClick(win, Singles()[2], mods: RawInputModifiers.Control);
        Assert.True(page.Selecting);
        Assert.Equal(3, page.Gallery.Local!.Chosen.Count);
        var (_, mine) = app.Host.Mixes!.Create("Mine", null, auto: false);
        Click(Find<Button>(page, "SelectionAdd"));                                       // «Додати в добірку… (3)»
        Settle();
        Find<CheckBox>(ui.SheetForTests!, $"AddTo_{mine!.Id}").IsChecked = true;
        Click(Find<Button>(ui.SheetForTests!, "AddChosenGo"));
        Settle();
        Assert.Equal(3, app.Host.Screens!.PicturesOf(app.Host.Mixes.Find(mine.Id)!).Count);
        Assert.False(page.Selecting);
        MouseClick(win, Singles()[1]);
        Assert.NotNull(ui.MixView);                                                     // a plain click: the view
        Stop(app, win);
    });

    [Theory] // кр. 36: an open album goes back to the posts — its «←», Esc, the mouse's back button — at the same place
    [InlineData("arrow", 1280)]
    [InlineData("esc", 1280)]
    [InlineData("mouse", 1280)]
    [InlineData("arrow", 720)]
    [InlineData("esc", 720)]
    public void AnAlbumGoesBackToThePostsAtTheSamePlace(string how, int width) => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, width, width == 720 ? 560 : 688, count: 60);
        Settle();
        ui.ShowChannel("vizualhub");
        Settle();
        var page = ui.ChannelMix!;
        var gallery = page.Gallery;
        Wait.Until(() => { Settle(); return page.GetVisualDescendants().OfType<Button>().Any(b => (AutomationProperties.GetName(b) ?? "").StartsWith("Album", StringComparison.Ordinal) && b.IsEnabled); }, 20);
        var scroll = gallery.Scroller!;
        scroll.Offset = new Vector(0, Math.Min(200, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
        Settle();
        var before = scroll.Offset.Y;
        win.UpdateLayout();
        var album = page.GetVisualDescendants().OfType<Button>().First(b => (AutomationProperties.GetName(b) ?? "").StartsWith("Album", StringComparison.Ordinal) && b.IsEffectivelyVisible
            && b.TranslatePoint(default, scroll) is { } p && p.Y >= 0 && p.Y < scroll.Viewport.Height - 20);
        MouseClick(win, album);
        Assert.True(gallery.AlbumOpen);
        switch (how)
        {
            case "arrow":
                var back = width == 720 && !ui.Shell.SplitShown ? null : Find<Button>(page, "AlbumBack");
                if (back is not null) Click(back); else ui.Shell.GoBack();               // narrow: the header's «←»
                break;
            case "esc": Press(win, Key.Escape); break;
            default:
                var at = Center(gallery, win);
                win.MouseDown(at, MouseButton.XButton1);
                win.MouseUp(at, MouseButton.XButton1);
                Settle();
                break;
        }
        Assert.False(gallery.AlbumOpen);
        Settle();
        Assert.Equal(before, gallery.Scroller!.Offset.Y, 1);
        Stop(app, win);
    });

    [Theory] // 0.4.2: strips and banners are never in the grid — under "All" too (and still under a filter)
    [InlineData(false)]
    [InlineData(true)]
    public void StripsAreNotShownUnderAll(bool filtered) => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        DesktopW2RenderTests.Source!.Channels["stripy"] = new() { Count = 30, Strips = [29, 27, 24] };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. app.Engine.Settings.AllChannels, "stripy"] }));
        Settle();
        ui.ShowChannel("stripy");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return gallery.LoadedCount > 0; }, 20);
        gallery.SetOrientation(filtered ? ImageOrientation.Landscape : ImageOrientation.All);
        Settle();
        var shown = gallery.ShownImages;
        Assert.NotEmpty(shown);
        Assert.DoesNotContain(shown, i => i.MessageId is 29 or 27 or 24);
        Stop(app, win);
    });

    [Fact] // 0.4.2: the tiles show their pictures' blurred previews at once — no grey square — until the thumbnails come
    public void TilesShowTheirPreviewsAtOnce() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["previewed"] = new() { Count = 30, TinyPreviews = true };
        tg.HoldOriginals = new TaskCompletionSource();                                  // not downloaded ahead (a tile would take it)
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. app.Engine.Settings.AllChannels, "previewed"] }));
        Settle();
        tg.HoldThumbs = new TaskCompletionSource();
        ui.ShowChannel("previewed");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return gallery.LoadedCount > 0 && gallery.LiveTiles.Count(t => t.Image is not null) >= 6; }, 20);
        Settle();
        var tiles = gallery.LiveTiles.Where(t => t.Image is not null).ToList();
        Assert.All(tiles, t => Assert.True(t.PreviewShown, $"post {t.Image!.MessageId} has no preview"));
        Assert.DoesNotContain(tiles, t => t.Waiting);                                    // nothing pulses grey
        Assert.NotEmpty(gallery.LiveAlbumPreviews);                                       // the albums' cards too
        Assert.All(gallery.LiveAlbumPreviews, a => Assert.Equal(a.Cards, a.Previews));
        tg.HoldThumbs.SetResult();
        Wait.Until(() => { Settle(); return gallery.LiveTiles.Where(t => t.Image is not null).All(t => t.HasBitmap); }, 20);
        Wait.For(300);
        Settle();
        Assert.DoesNotContain(gallery.LiveTiles, t => t.PreviewShown);          // the thumbnails took over
        tg.HoldOriginals.SetResult();
        Stop(app, win);
    });

    [Fact] // 0.4.2: downloaded pictures need no thumbnail request; tiles come back from memory; one timing line a page
    public void TilesFromTheCacheAndFromMemory() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Twp.Core.AppLog.Init(Path.Combine(dir, "logs"));
        ThumbMemory.Clear();
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["cached"] = new() { Count = 12, AllLandscape = true };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. app.Engine.Settings.AllChannels, "cached"] }));
        Settle();
        var first = app.Engine.LoadGalleryPageAsync("cached", 0, CancellationToken.None).GetAwaiter().GetResult();
        Assert.Contains(first.Images, i => i.MessageId == 6);                               // an album (6, 7) too
        foreach (var i in first.Images) Assert.NotNull(app.Engine.GetOriginalAsync(i).GetAwaiter().GetResult());
        // The background download settles (it fetches the same pictures ahead; its cache trim runs meanwhile).
        Wait.Until(() => { Settle(); return app.Engine.Fill.State == Twp.Core.Engine.FillState.Done && first.Images.All(i => app.Engine.CachedOriginal(i) is not null); }, 20);
        var thumbs = tg.Thumbs;
        ui.ShowChannel("cached");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return gallery.LoadedCount > 0 && gallery.LiveTiles.Where(t => t.Image is not null).All(t => t.HasBitmap); }, 20);
        Assert.True(thumbs == tg.Thumbs, string.Join(", ", tg.ThumbKeys.Skip(thumbs)));  // from the downloaded pictures
        Wait.Until(() => File.ReadAllText(Path.Combine(dir, "logs", "laterna.log")).Contains("Tiles: the first in"), 5);
        Assert.Single(File.ReadAllLines(Path.Combine(dir, "logs", "laterna.log")), l => l.Contains("Tiles: the first in"));
        ui.Shell.GoBack();
        Settle();
        Assert.True(ThumbMemory.KeptForTests.Count > 0);                                // the tiles left their bitmaps
        ui.ShowChannel("cached");
        gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return gallery.LoadedCount > 0 && gallery.LiveTiles.Any(t => t.Image is not null); }, 20);
        Settle();
        Assert.Contains(gallery.LiveTiles, t => t.Image is not null && t.HasBitmap && !t.PreviewShown);
        Assert.Equal(thumbs, tg.Thumbs);
        Stop(app, win);
        ThumbMemory.Clear();
    });

    [Fact] // memory of decoded thumbnails: within its limit, the oldest go first
    public void ThumbMemoryKeepsItsLimit() => HeadlessApp.OnUi(() =>
    {
        ThumbMemory.Clear();
        var limit = ThumbMemory.LimitBytes;
        try
        {
            ThumbMemory.LimitBytes = 3 * 100 * 100 * 4;
            for (var i = 0; i < 5; i++)
                ThumbMemory.Give($"k{i}", new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(100, 100), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul));
            Assert.Equal((3, 3L * 100 * 100 * 4), ThumbMemory.KeptForTests);
            Assert.Null(ThumbMemory.Take("k0"));                                         // the oldest went
            using var kept = ThumbMemory.Take("k4");
            Assert.NotNull(kept);
            Assert.Equal(2, ThumbMemory.KeptForTests.Count);
        }
        finally { ThumbMemory.LimitBytes = limit; ThumbMemory.Clear(); }
    });

    [Fact] // 0.4.2: a channel of compressed photos only — Laterna takes them (said on the page), each tile marked; off → the offer
    public void CompressedPhotosOfAPhotoOnlyChannel() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["photos"] = new() { Count = 20, Photos = [.. Enumerable.Range(1, 20)], AllLandscape = true };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. app.Engine.Settings.AllChannels, "photos"] }));
        Wait.Until(() => { Settle(); return app.Engine.PhotosOf("photos").Checked; }, 20);
        Assert.True(app.Engine.TakesPhotos("photos"));
        ui.ShowChannel("photos");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
        Settle();
        Assert.True(page.PhotosAutoShown);                                              // «Увімкнула Laterna…»
        Assert.Contains(page.GetVisualDescendants().OfType<Border>(), b => b.Name == "CompressedMark");
        app.Engine.ChoosePhotos("photos", false);                                       // the person turns them off
        Wait.Until(() => { Settle(); return page.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "PhotosOn" && b.IsEffectivelyVisible); }, 20);
        page.Update();
        Assert.False(page.PhotosAutoShown);                                             // the person decided
        Click(Find<Button>(page, "PhotosOn"));                                          // the empty state's offer
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
        Assert.True(app.Engine.PhotosOf("photos").Chosen);
        Stop(app, win);
    });

    [Fact] // 0.4.2: a mixed channel keeps its photos off and marks nothing; a channel with nothing says so (no endless grey tiles)
    public void MixedAndEmptyChannels() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["mixed"] = new() { Count = 20, Photos = [3, 5, 7], AllLandscape = true };
        tg.Channels["nothing"] = new() { Count = 0 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. app.Engine.Settings.AllChannels, "mixed", "nothing"] }));
        Wait.Until(() => { Settle(); return app.Engine.PhotosOf("mixed").Checked; }, 20);
        Assert.False(app.Engine.TakesPhotos("mixed"));
        ui.ShowChannel("mixed");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
        Assert.DoesNotContain(page.Gallery.ShownImages, i => i.IsPhoto);
        Assert.DoesNotContain(page.GetVisualDescendants().OfType<Border>(), b => b.Name == "CompressedMark");
        ui.Shell.GoBack();
        Settle();
        ui.ShowChannel("nothing");
        var empty = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return empty.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.noPicsT", ("channel", "nothing")) && t.IsEffectivelyVisible); }, 20);
        Assert.DoesNotContain(empty.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("tile") && b.IsEffectivelyVisible);
        Stop(app, win);
    });

    [Fact] // 0.4.2: a long channel of text only says so after at most 3 requests; a picture first met on the 2nd page shows
    public void ChannelsWithoutPicturesOnTheirFirstPages() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["only_text"] = new() { Count = 1000, TextAbove = 0 };
        tg.Channels["late_pics"] = new() { Count = 250, TextAbove = 100, AllLandscape = true }; // the newest 150 posts are text
        Settle();
        int Asked(string channel) { lock (tg.Pages) return tg.Pages.Count(p => p.Channel == channel); }
        ui.ShowChannel("only_text");                                                    // a look: not in the list (no index of its own)
        var empty = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return empty.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.noPicsT", ("channel", "only_text")) && t.IsEffectivelyVisible); }, 20);
        Wait.For(500);
        Settle();
        Assert.InRange(Asked("only_text"), 1, 3);
        ui.Shell.GoBack();
        Settle();
        ui.ShowChannel("late_pics");
        var late = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return late.Gallery.LoadedCount > 0; }, 20);
        Assert.DoesNotContain(late.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("chp.noPicsT", ("channel", "late_pics")) && t.IsEffectivelyVisible);
        Assert.All(late.Gallery.ShownImages, i => Assert.True(i.MessageId <= 100));
        Stop(app, win);
    });

    [Fact] // 0.4.2: a fast scroll — the tiles passed before their request started ask for nothing
    public void AFastScrollAsksOnlyForWhatItStopsAt() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["long_pics"] = new() { Count = 300, AllLandscape = true };
        tg.HoldOriginals = new TaskCompletionSource();                                  // nothing downloaded ahead
        tg.HoldThumbs = new TaskCompletionSource();
        Settle();
        ui.ShowChannel("long_pics");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); lock (tg.ThumbsAsked) return gallery.LoadedCount > 0 && tg.ThumbsAsked.Count > 0; }, 20);
        Wait.For(400);
        Settle();
        var first = gallery.LiveTiles.Where(t => t.Image is not null).Select(t => t.Image!.Key).Concat(gallery.LiveAlbumImages.Select(i => i.Key)).ToHashSet();
        for (var i = 0; i < 40; i++) { gallery.ScrollToEnd(); Wait.For(10); }          // to the end, past everything
        Wait.Until(() => { Settle(); return gallery.LoadedCount >= 300; }, 20);
        gallery.ScrollToEnd();
        Settle();
        tg.HoldThumbs.SetResult();
        Wait.Until(() => { Settle(); return gallery.LiveTiles.Where(t => t.Image is not null).All(t => t.HasBitmap); }, 20);
        var last = gallery.LiveTiles.Where(t => t.Image is not null).Select(t => t.Image!.Key).Concat(gallery.LiveAlbumImages.Select(i => i.Key)).ToHashSet();
        // What went to Telegram: the source's hold stands where its batch and the account's pace wait (a request given
        // up there is never sent), so what came through it is what was asked for.
        List<string> asked;
        lock (tg.ThumbKeys) asked = [.. tg.ThumbKeys.Where(k => k.StartsWith("long_pics/", StringComparison.Ordinal))];
        var passed = asked.Where(k => !first.Contains(k) && !last.Contains(k)).ToList();
        Assert.True(passed.Count <= Twp.Core.Engine.WallpaperEngine.ThumbParallel,
            $"{passed.Count} thumbnails asked for tiles only passed by ({asked.Count} asked, {first.Count} first, {last.Count} last): {string.Join(",", passed)}");
        tg.HoldOriginals.SetResult();
        Stop(app, win);
    });

    [Fact] // a page that fails says so (a channel looked at, not in the list: its pages come from Telegram, not an index)
    public void APageThatFailsSaysSo() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["look_pics"] = new() { Count = 30, AllLandscape = true };
        Settle();
        tg.PageError = new Twp.Core.TelegramRequestException(400, "CHANNEL_INVALID");
        ui.ShowChannel("look_pics");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return gallery.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "ErrBanner" && b.IsEffectivelyVisible); }, 10);
        Assert.Contains(gallery.GetVisualDescendants().OfType<Border>(), b => b.Name == "ErrBanner" && b.IsEffectivelyVisible);
        tg.PageError = null;
        Stop(app, win);
    });

    [Fact] // 0.4.3: an open album — no «loading more» line under it. 0.4.4: an album's front card is asked with the
    // tiles, its back cards (blurred meanwhile) only after the front came — then together
    public void AnOpenAlbumHasNoLoadingMoreAndItsBackCardsWaitForTheFront() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["album_pics"] = new() { Count = 200, AllLandscape = true };
        tg.HoldOriginals = new TaskCompletionSource();                                  // tiles from thumbnails, not downloads
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. app.Engine.Settings.AllChannels, "album_pics"] }));
        Settle();
        tg.HoldThumbs = new TaskCompletionSource();
        ui.ShowChannel("album_pics");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return gallery.LiveAlbumImages.Count >= 2; }, 20);
        Wait.For(300);
        Settle();
        // Only the front cards asked while nothing came (the front: the last of the cards shown, drawn on top).
        var albums = gallery.LiveAlbumImages.GroupBy(i => i.GroupId).Where(g => g.Count() >= 2).Select(g => g.Select(i => i.Key).Take(3).ToList()).ToList();
        Assert.NotEmpty(albums);
        Wait.Until(() => { lock (tg.ThumbsAsked) return albums.Any(c => tg.ThumbsAsked.Contains(c[^1])); }, 5);
        List<string> album;
        lock (tg.ThumbsAsked)
        {
            album = albums.First(c => tg.ThumbsAsked.Contains(c[^1]));                   // a front card asked …
            foreach (var cards in albums) Assert.All(cards.SkipLast(1), k => Assert.DoesNotContain(k, tg.ThumbsAsked)); // … no back card
        }
        tg.HoldThumbs.SetResult();
        Wait.Until(() => { Settle(); lock (tg.ThumbsAsked) return album.All(tg.ThumbsAsked.Contains); }, 10);
        lock (tg.ThumbsAsked) Assert.All(album, k => Assert.Contains(k, tg.ThumbsAsked)); // the back cards came after
        gallery.OpenAlbum([.. gallery.LiveAlbumImages.Where(i => album.Contains(i.Key))]);
        Settle();
        gallery.ScrollToEnd();
        Wait.For(300);
        Settle();
        Assert.True(gallery.AlbumOpen);
        Assert.DoesNotContain(gallery.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("gal.more") && t.IsEffectivelyVisible);
        tg.HoldOriginals.SetResult();
        Stop(app, win);
    });

    [Fact] // 0.4.4: two columns — the open channel's and the open mix's rows marked, exactly
    // one, kept when the list is built again; the mix's cover is there beside an open mix (0.4.3: empty)
    public void TwoColumnsMarkWhatIsOpenAndKeepTheCover() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 760);
        var tg = DesktopW2RenderTests.Source!;
        tg.Channels["second_pics"] = new() { Count = 20 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "second_pics"] }));
        PhoneScreensTests.StartScreens(app, ui);
        ui.Shell.SwitchTab(NavTab.Channels);
        ui.ShowChannel("vizualhub");
        Settle();
        Assert.True(ui.Shell.SplitShown);
        Assert.Equal(["vizualhub"], ui.ChannelsTab!.OpenRowsForTests);
        ui.ShowChannel("second_pics");
        Settle();
        Assert.Equal(["second_pics"], ui.ChannelsTab!.OpenRowsForTests);              // moved with the page
        ui.ChannelsTab!.Update();                                                       // the list built again (a sync)
        Settle();
        Assert.Equal(["second_pics"], ui.ChannelsTab!.OpenRowsForTests);
        ui.Shell.GoBack();
        Settle();
        Assert.Empty(ui.ChannelsTab!.OpenRowsForTests);                                 // nothing beside it: none
        ui.Shell.SwitchTab(NavTab.Mixes);
        Settle();
        var mix = app.Host.Mixes!.All.First(m => app.Host.Screens!.PicturesOf(m).Count > 0);
        ui.ShowMix(mix.Id);
        Settle();
        Assert.Equal([mix.Id], ui.MixesTab!.OpenRowsForTests);
        var row = Find<Button>(ui.MixesTab!, $"Mix_{mix.Id}");
        Wait.Until(() => { Settle(); return row.GetVisualDescendants().OfType<Twp.App.Controls.MiniPicture>().Any(p => p.HasPicture || p.ShowsStandIn); }, 10);
        Assert.Contains(row.GetVisualDescendants().OfType<Twp.App.Controls.MiniPicture>(), p => p.HasPicture || p.ShowsStandIn); // the cover
        Stop(app, win);
    });

    [Fact] // 0.4.2: the end of a channel under a filter — «M з N»
    public void TheEndUnderAFilterSaysMOfN() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        ui.ShowChannel("vizualhub");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); gallery.ScrollToEnd(); return gallery.LoadedCount > 0 && gallery.GetVisualDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").StartsWith("That’s all", StringComparison.Ordinal)); }, 30);
        gallery.SetOrientation(ImageOrientation.Portrait);
        Settle();
        gallery.ScrollToEnd();
        Settle();
        var end = gallery.GetVisualDescendants().OfType<TextBlock>().First(t => (t.Text ?? "").StartsWith("That’s all", StringComparison.Ordinal));
        Assert.Matches(@"That’s all: \d+ of \d+ images? in @vizualhub", end.Text);
        Stop(app, win);
    });

    [Fact] // кр. 37: @username opens t.me/<username> — a click, with the address in the tooltip
    public void TheUsernameOpensTheChannelInTelegram() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        lock (DesktopW2RenderTests.OpenedUrls) DesktopW2RenderTests.OpenedUrls.Clear();
        ui.ShowChannel("vizualhub");
        Settle();
        var link = Find<Button>(ui.ChannelMix!, "ChannelLink");
        Assert.Contains("t.me/vizualhub", ToolTip.GetTip(link) as string ?? "");
        Assert.Equal("@vizualhub in Telegram", AutomationProperties.GetName(link));
        win.UpdateLayout();
        var at = Center(link, win);
        Assert.Same(link, (win.InputHitTest(at) as Visual)?.GetSelfAndVisualAncestors().OfType<Button>().First()); // the link takes the click
        win.MouseDown(at, MouseButton.Left);
        win.MouseUp(at, MouseButton.Left);
        Settle();
        lock (DesktopW2RenderTests.OpenedUrls) Assert.Equal([new Uri("https://t.me/vizualhub")], DesktopW2RenderTests.OpenedUrls);
        Stop(app, win);
    });

    private static void Press(Window w, Key key, KeyModifiers mods = KeyModifiers.None)
    {
        w.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = mods, Source = w });
        Settle();
    }

    [Fact] // A public group's name is refused with its own words (not "no such channel")
    public void APublicGroupIsNotAChannel() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        DesktopW2RenderTests.Source!.Groups.Add("somegroup");
        Settle();
        ui.ShowAddChannel();
        Settle();
        Find<TextBox>(ui.Shell, "AddChannelBox").Text = "somegroup";
        Settle();
        Click(Find<Button>(ui.Shell, "AddChannelOk"));
        var err = Find<TextBlock>(ui.Shell, "AddChannelErr");
        Wait.Until(() => { Settle(); return err.IsVisible; }, 20);
        Assert.Equal(T.Get("win.chGroup", ("channel", "somegroup")), err.Text);
        Assert.DoesNotContain("somegroup", app.Engine.Settings.AllChannels);
        Stop(app, win);
    });

    [Fact] // Ctrl+A chooses all of a channel's page, Ctrl+N a new mix, Enter/F11 the whole picture, Ctrl+Z undoes
    public void TheWindowsKeysWork() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        Click(Find<Button>(ui.Shell, "NavChannels"));
        ui.ShowChannel("vizualhub");
        Settle();
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount >= 3; }, 20);
        Press(win, Key.A, KeyModifiers.Control);
        Assert.True(page.Selecting);
        Assert.True(page.Gallery.Local!.Chosen.Count >= 3);
        Press(win, Key.Escape);
        Assert.False(page.Selecting);

        Click(Find<Button>(ui.Shell, "NavMixes"));
        Settle();
        Press(win, Key.N, KeyModifiers.Control);
        Assert.True(ui.Shell.ModalOpen);                                                  // «Нова добірка»
        Press(win, Key.Escape);
        Assert.False(ui.Shell.ModalOpen);

        StartScreens(app, ui);
        ui.ShowMix("new");
        Settle();
        var screens = app.Host.Screens!;
        var mixes = app.Host.Mixes!;
        var before = screens.PicturesOf(mixes.Find("new")!).Count;
        Button FirstTile() { Wait.Until(() => ui.MixPage!.GetVisualDescendants().OfType<Button>().Any(b => b.Name?.StartsWith("Tile_", StringComparison.Ordinal) == true), 20);
            return ui.MixPage!.GetVisualDescendants().OfType<Button>().First(b => b.Name?.StartsWith("Tile_", StringComparison.Ordinal) == true); }
        var tile = FirstTile();
        tile.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete, Source = tile });
        Settle();
        Assert.Equal(before - 1, screens.PicturesOf(mixes.Find("new")!).Count);
        Press(win, Key.Z, KeyModifiers.Control);                                          // the toast's «Скасувати»
        Assert.Equal(before, screens.PicturesOf(mixes.Find("new")!).Count);

        Click(FirstTile());                                                               // the view
        Assert.NotNull(ui.MixView);
        foreach (var key in new[] { Key.Enter, Key.F11 })
        {
            Press(win, key);                                                              // the whole picture
            Wait.Until(() => { Settle(); return ui.Shell.GetVisualDescendants().OfType<Panel>().Any(p => p.Name == "Viewer"); }, 20);
            Press(win, Key.Escape);
            Assert.DoesNotContain(ui.Shell.GetVisualDescendants().OfType<Panel>(), p => p.Name == "Viewer");
        }
        Stop(app, win);
    });

    [Fact] // Ctrl+S in a mix's view is «Зберегти як…» (Windows' dialog; a cancel says nothing)
    public void CtrlSSavesAs() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        var mix = app.Host.Mixes!.Find("new")!;
        ui.ShowMixViewer(mix, app.Host.Screens!.PicturesOf(mix), 0);
        Settle();
        Press(win, Key.S, KeyModifiers.Control);
        Wait.Until(() => { Settle(); return DesktopW2RenderTests.SaveAsCalls > 0; }, 20);
        Assert.Equal(1, DesktopW2RenderTests.SaveAsCalls);
        Assert.Null(ui.Shell.ToastForTests);                                              // cancelled: no toast
        Stop(app, win);
    });

    [Fact] // «Поставити» on the desktop that follows a mix warns with Windows' words
    public void PuttingOverTheDesktopsMixWarnsWithWindowsWords() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        var mix = app.Host.Mixes!.Find("new")!;
        ui.ShowMixViewer(mix, app.Host.Screens!.PicturesOf(mix), 0);
        Settle();
        Click(Find<Button>(ui.MixView!, "ViewerSet"));
        Click(Find<Button>(ui.SheetForTests!, "PutHome"));
        var card = Find<Border>(ui.Shell, "QuestionCard");
        var texts = card.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains(T.Get("win.warnDesk"), texts);
        Assert.Contains(texts, t => t?.EndsWith(T.Get("win.warnBody"), StringComparison.Ordinal) == true);
        Assert.Equal(ScreenMode.Mixes, app.Host.Screens.PlanOf(ScreenKind.Home).Mode);   // nothing changed before OK
        Stop(app, win);
    });
}

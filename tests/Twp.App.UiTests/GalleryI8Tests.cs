using Avalonia.Controls;
using Avalonia.Input;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary> in the window: tab titles and avatars, mass actions, filters, tab arrows.</summary>
public partial class GalleryTests
{
    private static GalleryWindow OpenAt(AppController app, double width, double height)
    {
        var g = new GalleryWindow(app) { Width = width, Height = height };
        g.Show();
        return g;
    }

    [Fact] // cleaned titles, "@name" without one, an avatar asked once; a broken photo is the letter
    public void TabsShowTitlesAndAvatars()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var (app, tg) = Start(Path.Combine(dir.FullName, "t"), tg =>
                    {
                        tg.Channels["vizualhub"] = new() { Count = 30, Title = "Vizual‮Hub​ Walls", Photo = 7 };
                        tg.Channels["plain_pics"] = new() { Count = 5 };
                        tg.Channels["broken_pic"] = new() { Count = 5, Title = "Broken", Photo = 9, BadPhoto = true };
                        tg.Channels["closed_art"] = new() { Protected = true, Photo = 3 };
                    },
                    s => s with { Channels = ["vizualhub", "plain_pics", "broken_pic", "closed_art", "gone_pics"] });
                var g = Open(app, 760, 620);
                // Downloads run off the UI thread: wait for both, then a moment for anything extra to show up.
                Wait.Until(() => g.TabLook("vizualhub").Avatar && g.TabLook("gone_pics").Problem && Volatile.Read(ref tg.PhotoDownloads) >= 2);
                Wait.For(300);
                Assert.Equal("VizualHub Walls", g.TabLook("vizualhub").Title);                         // bidi override and zero-width removed
                Assert.DoesNotContain('‮', g.TabLook("vizualhub").Title);
                Assert.Equal(("@gone_pics", false, "G", true), g.TabLook("gone_pics"));               // not found: letter + mark
                Assert.False(g.TabLook("plain_pics").Avatar);                                           // no photo: the letter
                Assert.Equal("P", g.TabLook("plain_pics").Letter);
                Assert.False(g.TabLook("broken_pic").Avatar);                                           // not an image: the letter
                Assert.False(g.TabLook("closed_art").Avatar);                                           // protected: never asked
                var asked = tg.PhotoDownloads;
                Assert.True(asked == 2, $"asked {asked}: {string.Join(", ", new[] { "vizualhub", "plain_pics", "broken_pic", "closed_art", "gone_pics" }.Select(c => $"{c}={g.TabLook(c)}"))}");
                g.Close();
                var again = Open(app, 760, 620);
                Wait.Until(() => again.TabLook("vizualhub").Avatar);
                Wait.For(300);
                Assert.Equal(asked, tg.PhotoDownloads);                                                 // reopened: no photo asked again
                Assert.False(again.TabLook("broken_pic").Avatar);                                       // the stored broken file: still the letter
                again.Close();
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    private static GalleryWindow Open(AppController app, double width, double height) => OpenAt(app, width, height);

    [Fact] // in the window: actions on what is shown; ≥ 10 to clear asks first, Cancel changes nothing
    public void MassActionsWorkOnWhatIsShownAndAskBeforeClearingMany()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var (app, _) = Start(Path.Combine(dir.FullName, "m"), tg => tg.Channels["vizualhub"] = new() { Count = 40 }, s => s with { Channels = ["vizualhub"] });
                var g = Open(app, 760, 620);
                Wait.Until(() => g.LoadedCount > 0 && !g.FindControl<Border>("LimitBanner")!.IsVisible && g.ShownCount > 0);
                Wait.For(200);
                var shown = g.ShownCount;
                Click(g.FindControl<Button>("SelAll")!);
                Assert.Equal(shown, app.Engine.PickedCount);
                g.SetFilterForTests(new GalleryFilter(ImageOrientation.Portrait));                   // ids % 5 == 0
                var portraits = g.ShownCount;
                Assert.True(portraits is > 0 and < 10);
                Click(g.FindControl<Button>("SelNone")!);                                              // < 10: no question
                Assert.False(g.ConfirmOpen);
                Assert.Equal(shown - portraits, app.Engine.PickedCount);                               // only the shown ones
                g.SetFilterForTests(GalleryFilter.None);
                Click(g.FindControl<Button>("SelNone")!);                                              // ≥ 10: asks
                Assert.True(g.ConfirmOpen);
                Click(g.FindControl<Button>("ConfirmCancel")!);
                Assert.False(g.ConfirmOpen);
                Assert.Equal(shown - portraits, app.Engine.PickedCount);                               // nothing changed
                Click(g.FindControl<Button>("SelInvert")!);                                            // clears ≥ 10: asks too
                Assert.True(g.ConfirmOpen);
                Click(g.FindControl<Button>("ConfirmOk")!);
                Assert.Equal(portraits, app.Engine.PickedCount);                                       // inverted
                g.FindControl<CheckBox>("OnlyPicked")!.IsChecked = true;
                Ui.Pump();
                Assert.False(g.FindControl<Button>("SelAll")!.IsEnabled);                             // not in "Selected only"
                Assert.False(g.FindControl<Button>("SelInvert")!.IsEnabled);
                g.Close();
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    [Fact] // After the next page loads, "Select all" has something to do again
    public void SelectAllIsUsableAgainAfterTheNextPage()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                // 0.4.8: the index takes the whole channel at once (3000) — more than «Вибрати все» may tick (1000): here the
                // newest 5500 posts are text, so the index (6000 posts at most) holds 500 pictures and the next page is older.
                var (app, _) = Start(Path.Combine(dir.FullName, "p"), tg => tg.Channels["vizualhub"] = new() { Count = 6200, TextAbove = 700 }, s => s with { Channels = ["vizualhub"] },
                    deepSeconds: 120);
                var g = Open(app, 760, 620);
                Wait.Until(() => g.LoadedCount > 0 && g.LiveTiles.Any(t => t.HasBitmap));
                Wait.For(200);
                var selAll = g.FindControl<Button>("SelAll")!;
                Click(selAll);
                Assert.False(selAll.IsEnabled);                                                        // all shown are ticked
                var before = g.LoadedCount;
                for (var i = 0; i < 10 && g.LoadedCount == before; i++) { g.ScrollToEnd(); Wait.For(100); }
                Wait.Until(() => g.LoadedCount > before);
                Ui.Pump();
                Assert.True(selAll.IsEnabled);                                                         // the new images are not ticked
                g.Close();
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    [Fact] // A filter changes only the view; nothing matches → at most 3 pages on its own, then "Search further"
    public void AFilterWithNoMatchLoadsAtMostThreePagesThenAsks()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var (app, tg) = Start(Path.Combine(dir.FullName, "f"), tg => tg.Channels["vizualhub"] = new() { Count = Twp.Core.Engine.WallpaperEngine.ChannelPictures + 1000, AllLandscape = true }, // older posts beyond the index (0.4.8: 3000)
                    s => s with { Channels = ["vizualhub"] });
                var g = Open(app, 760, 620);
                Wait.Until(() => g.LoadedCount > 0);
                Wait.For(300);
                app.Engine.SetPicked(g.LiveTiles.First(t => t.Image is not null).Image!, true);
                var ticks = app.Engine.PickedCount;
                int Pages() { lock (tg.Pages) return tg.Pages.Count; }
                var before = Pages();
                g.SetFilterForTests(new GalleryFilter(ImageOrientation.Portrait));
                Wait.Until(() => g.FindControl<StackPanel>("CenterState")!.IsVisible, 20);
                Assert.True(g.FindControl<Button>("FilterMore")!.IsVisible);
                Assert.Equal(T.Get("gal.filterEmpty"), g.FindControl<TextBlock>("CenterText")!.Text);
                var pagesPerLoad = WallpaperEngineRequestsPerPage;
                Assert.InRange(Pages() - before, 1, 3 * pagesPerLoad);                                // ≤ 3 pages of ≤ 3 requests
                Assert.Equal(ticks, app.Engine.PickedCount);                                           // ticks untouched
                var mid = Pages();
                Click(g.FindControl<Button>("FilterMore")!);
                Wait.Until(() => g.FindControl<StackPanel>("CenterState")!.IsVisible && Pages() > mid, 20);
                Wait.For(300);
                Assert.InRange(Pages() - mid, 1, 3 * pagesPerLoad);
                Click(g.FindControl<Button>("FilterReset")!);
                Assert.True(g.ShownCount > 0);
                Assert.Equal(GalleryFilter.None, GalleryWindow.SharedFilter);
                g.Close();
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    private const int WallpaperEngineRequestsPerPage = Twp.Core.Engine.WallpaperEngine.GalleryRequestsPerPage;

    [Fact] // arrows only on the hidden side; none when all tabs fit; ←/→ brings the chosen tab into view
    public void TabArrowsShowWhereTabsAreHidden()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var names = Enumerable.Range(1, 10).Select(i => $"channel_number_{i:00}").ToArray();
                var (app, _) = Start(Path.Combine(dir.FullName, "a"), tg => { foreach (var n in names) tg.Channels[n] = new() { Count = 3, Title = $"A long channel title {n}" }; },
                    s => s with { Channels = names });
                var g = Open(app, 560, 440);
                Wait.Until(() => g.TabArrows.Next);
                Assert.Equal((false, true), (g.TabArrows.Prev, g.TabArrows.Next));
                g.ScrollTabsBy(100_000); Ui.Pump();
                Assert.Equal((true, false), (g.TabArrows.Prev, g.TabArrows.Next));
                g.ScrollTabsBy(-100_000); Ui.Pump();
                // The keyboard: → to the last tab scrolls it into view.
                g.ShowTab(names[0]);
                var tabs = g.FindControl<StackPanel>("Tabs")!;
                for (var i = 1; i < names.Length; i++)
                {
                    tabs.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Right, Source = tabs });
                    Wait.For(30);
                }
                Assert.Equal(names[^1], g.ActiveTab);
                Assert.True(g.TabArrows.Offset > 0);
                Assert.True(g.TabArrows.Prev);
                g.Close();
                Stop(app);
                var (app2, _) = Start(Path.Combine(dir.FullName, "b"), tg => tg.Channels["vizualhub"] = new() { Count = 3 }, s => s with { Channels = ["vizualhub"] });
                var one = Open(app2, 760, 620);
                Ui.Pump();
                Wait.For(100);
                Assert.Equal((false, false), (one.TabArrows.Prev, one.TabArrows.Next));               // all fit: no arrows
                one.Close();
                Stop(app2);
            });
        }
        finally { Clean(dir); }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>
/// Stage 3 / I4: the gallery on the phone (HANDOFF 9, П. 5, 17a–17l) — the same engine as on Windows, laid out for touch:
/// renders of the states at 360 and 412 dp, uk/en × light/dark through <see cref="LayoutChecks"/> and the system bars,
/// and the touch behaviour (three square columns, long press, the filter sheet, the menu, the view, "Back").
/// </summary>
public class PhoneGalleryTests
{
    private static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Ui.Pump(); }

    private static PointerPressedEventArgs Press(Control c) =>
        new(c, new Pointer(1, PointerType.Touch, true), c, default, 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None) { RoutedEvent = InputElement.PointerPressedEvent };

    private static Button Named(Control root, string name) =>
        root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);

    /// <summary>A phone with a channel of <paramref name="count"/> images synced, the gallery page open on it.</summary>
    private static (AppController App, PhoneUi Ui, Window Win, GalleryView View, GalleryTelegram Tg) Open(string dir, int width, int height,
        int count = 40, IEnumerable<int>? picked = null, IEnumerable<string>? hidden = null)
    {
        GalleryTelegram.MakeImage();
        NextPreview.SizedMaker = (p, side) => Task.FromResult(NextPreview.Decode(p, side)); // on the session's thread (headless)
        Directory.CreateDirectory(dir);
        if (hidden is not null) File.WriteAllText(Path.Combine(dir, "hidden.json"), System.Text.Json.JsonSerializer.Serialize(hidden.ToArray()));
        var app = Fakes.Controller(dir);
        var tg = new GalleryTelegram();
        tg.Channels["vizualhub"] = new() { Count = count, Title = "Візуальний хаб" };
        tg.Channels["mountains"] = new() { Count = 6, Title = "Гори · шпалери" };
        foreach (var id in picked ?? []) app.Engine.SetPicked(GalleryTelegram.Img("vizualhub", id), true);
        // "Selected" needs a tick (I8 Ф4): with none, the default mode.
        var settings = app.Engine.Settings with { Channels = ["vizualhub", "mountains"] };
        if (picked is not null) settings = settings with { Mode = SourceMode.Posts };
        Assert.Empty(app.Engine.ApplySettings(settings));
        app.Engine.SetSource(tg);
        Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync, 30);
        var (_, ui, win) = PhoneStateTests.Phone(dir, width, height, controller: app);
        ui.ShowHome();
        ui.ShowSettings();
        ui.ShowGallery();
        var view = ui.Gallery!;
        Wait.Until(() => view.LoadedCount > 0 && view.LiveTiles.Count(t => t.HasBitmap) >= 3);
        return (app, ui, win, view, tg);
    }

    private static void Stop(AppController app, Window win)
    {
        win.Close();
        var stop = app.DisposeAsync().AsTask();
        Wait.Until(() => stop.IsCompleted, 10);
        NextPreview.SizedMaker = (p, side) => Task.Run(() => NextPreview.Decode(p, side));
        GalleryView.SharedFilter = GalleryFilter.None;
    }

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-pgal");
        var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                T.DeviceKey = "app.deviceAndroid";
                try { body(dir.FullName); }
                finally
                {
                    TwpSettings.PlatformOrientation = orient;
                    TwpSettings.PlatformMinInterval = min;
                    T.DeviceKey = "app.device";
                }
            });
        }
        finally
        {
            for (var i = 0; i < 5; i++)
            {
                try { dir.Delete(true); break; }
                catch (IOException) { Thread.Sleep(100); }
            }
        }
    }

    [Theory]
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheGalleryStatesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        OnPhone(dir =>
        {
            Ui.Theme(theme);
            Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
            var (app, ui, win, view, _) = Open(Path.Combine(dir, "a"), width, height, picked: [40, 38, 35, 33],
                hidden: [$"vizualhub/{GalleryTelegram.Img("vizualhub", 34).DocumentId}"]);
            var prefix = $"phone-{lang}-{theme}-{width}-";
            void Check(string id)
            {
                Ui.Pump();
                Ui.Save(win, prefix + id);
                issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
            }
            Check("17a");
            Click(Named(ui.Shell, "PhoneFilters"));
            Assert.True(view.FilterSheetOpen);
            Check("17c");
            view.SetFilterForTests(new GalleryFilter(ImageOrientation.Portrait));
            view.CloseFilterSheet();
            Check("17d");
            // 17f: the "⋮" menu (a Flyout does not render headless): its card shown in the modal layer for the picture.
            ui.Shell.ShowModal(new Border { Child = view.MenuForTests(), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, Margin = new Thickness(0, 56, 8, 0), CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1), [!Border.BackgroundProperty] = win.GetResourceObservable("Surface").ToBinding(),
                [!Border.BorderBrushProperty] = win.GetResourceObservable("Border").ToBinding() });
            Check("17f");
            ui.Shell.CloseModal();
            view.SetFilterForTests(GalleryFilter.None);
            Wait.Until(() => view.LiveTiles.Any(t => t.Image is { } i && app.Engine.IsPicked(i)));
            var first = view.LiveTiles.First(t => t.Image is { } i && app.Engine.IsPicked(i));
            Click(first.Tile);
            Assert.True(view.ViewerOpen);
            Wait.Until(() => view.FindControl<Image>("ViewImage")!.Source is not null);
            Check("17h");
            view.CloseViewer();
            view.OpenViewer(GalleryTelegram.Img("vizualhub", 34));
            Check("17j");
            view.CloseViewer();
            Stop(app, win);
        });
        Assert.True(issues.Count == 0, string.Join("\n", issues));
    }

    [Fact] // 17a: three square columns at 360 and 412 dp, gap 4
    public void TheGridHasThreeSquareColumns()
    {
        OnPhone(dir =>
        {
            Localization.Apply(UiLanguage.En);
            foreach (var (w, h) in new[] { (360, 800), (412, 915) })
            {
                var (app, _, win, view, _) = Open(Path.Combine(dir, $"g{w}"), w, h);
                Assert.Equal(3, view.Columns);
                var tile = view.LiveTiles.First(t => t.Image is not null);
                Assert.Equal(tile.Width, tile.Height);
                Assert.InRange(tile.Width, (w - 32 - 2 * 4) / 3.0 - 1, (w - 32 - 2 * 4) / 3.0 + 0.5);
                Stop(app, win);
            }
        });
    }

    [Fact] // 17a: a tap opens the view, a tap on the tick or a long press selects (and the release opens nothing)
    public void ALongPressSelectsAndATapOpens()
    {
        OnPhone(dir =>
        {
            Localization.Apply(UiLanguage.En);
            var (app, _, win, view, _) = Open(Path.Combine(dir, "p"), 360, 800);
            var tile = view.LiveTiles.First(t => t.Image is not null);
            Assert.True(tile.Tile.GetValue(InputElement.IsHoldingEnabledProperty));
            tile.Hold();                                              // what the Holding gesture calls
            Click(tile.Tile);                                         // the release after the long press
            Assert.True(app.Engine.IsPicked(tile.Image!));
            Assert.False(view.ViewerOpen);
            Click(tile.Check);
            Assert.False(app.Engine.IsPicked(tile.Image!));
            Click(tile.Tile);
            Assert.True(view.ViewerOpen);
            Stop(app, win);
        });
    }

    [Fact] // "Back": the view → the grid → "What to show"; the bar hides and turns dark under the view (17h)
    public void BackGoesFromTheViewToTheGridToTheSettings()
    {
        OnPhone(dir =>
        {
            Localization.Apply(UiLanguage.En);
            var (app, ui, win, view, _) = Open(Path.Combine(dir, "b"), 360, 800);
            Click(view.LiveTiles.First(t => t.Image is not null).Tile);
            Assert.True(view.ViewerOpen);
            Assert.True(ui.Shell.BarDark);
            Assert.False(ui.Shell.GetVisualDescendants().OfType<Grid>().First(g => g.Parent is Border { Name: "PageBar" }).IsVisible);
            Assert.True(ui.Shell.GoBack());
            Assert.False(view.ViewerOpen);
            Assert.False(ui.Shell.BarDark);
            Assert.Same(view, ui.Shell.Top!.Content);
            Assert.True(ui.Shell.GoBack());
            Assert.Same(ui.Settings, ui.Shell.Top!.Content);
            Assert.Null(ui.Gallery);
            Stop(app, win);
        });
    }

    [Fact] // 17c, 17d: filters from the sheet at once, the row says which and resets; Back and the scrim close the sheet
    public void TheFilterSheetFiltersAtOnceAndTheRowResets()
    {
        OnPhone(dir =>
        {
            Localization.Apply(UiLanguage.En);
            var (app, ui, win, view, _) = Open(Path.Combine(dir, "f"), 360, 800);
            var all = view.ShownCount;
            Click(Named(ui.Shell, "PhoneFilters"));
            var sheet = ui.Shell.GetVisualDescendants().OfType<Border>().First(b => b.Name == "FilterSheet");
            var portrait = sheet.GetVisualDescendants().OfType<RadioButton>().Where(r => r.GroupName == "sheetOrient").ElementAt(2);
            portrait.IsChecked = true;
            Ui.Pump();
            Assert.Equal(new GalleryFilter(ImageOrientation.Portrait), GalleryView.SharedFilter);
            Assert.True(view.ShownCount < all);
            Assert.True(ui.Shell.GoBack());                           // Back closes the sheet only
            Assert.False(view.FilterSheetOpen);
            Assert.Same(view, ui.Shell.Top!.Content);
            var row = view.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PhoneFilterRow");
            Assert.True(row.IsVisible);
            Assert.Contains(T.Get("gal.f.port"), row.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
            Click(Named(view, "PhoneFilterReset"));
            Assert.Equal(GalleryFilter.None, GalleryView.SharedFilter);
            Assert.False(row.IsVisible);
            Assert.Equal(all, view.ShownCount);
            // A tap on the dimmed page closes the sheet too.
            Click(Named(ui.Shell, "PhoneFilters"));
            var scrim = ui.Shell.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ModalScrim");
            scrim.RaiseEvent(Press(scrim));
            Ui.Pump();
            Assert.False(view.FilterSheetOpen);
            Stop(app, win);
        });
    }

    [Fact] // 17f: the "⋮" menu acts on the loaded images that pass the filters; its tip is visible
    public void TheMenuSelectsAll()
    {
        OnPhone(dir =>
        {
            Localization.Apply(UiLanguage.En);
            var (app, _, win, view, _) = Open(Path.Combine(dir, "m"), 360, 800);
            var menu = view.MenuForTests();
            Assert.Contains(T.Get("chp.menuNote"), menu.GetLogicalDescendantsText());
            // A full-width row, not a 44 px icon button (design review I4-1).
            menu.Measure(new Size(360, 800));
            menu.Arrange(new Rect(menu.DesiredSize));
            var all = menu.GetLogicalDescendantsOfType<Button>().First(b => b.Name == "MenuselAll");
            Assert.True(all.Bounds.Width >= 200, $"menu row {all.Bounds.Width} wide");
            Assert.True(all.IsEnabled);
            Click(all);
            Assert.Equal(view.LoadedCount, app.Engine.PickedCount);
            Stop(app, win);
        });
    }

    [Fact] // rc.12 (RC11 п.6): in the real "⋮" flyout the note wraps inside the card (no sideways scroll, nothing cut)
    public void TheMenuNoteWrapsInTheFlyout()
    {
        OnPhone(dir =>
        {
            Localization.Apply(UiLanguage.Uk);
            var (app, _, win, view, _) = Open(Path.Combine(dir, "w"), 412, 915);
            var more = view.PhoneActions as Button ?? ((Panel)view.PhoneActions!).Children.OfType<Button>().First(b => b.Name == "PhoneMore");
            more.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 5; i++) Ui.Pump();
            var presenter = win.GetVisualDescendants().OfType<Avalonia.Controls.FlyoutPresenter>()
                .Concat(TopLevel.GetTopLevel(win)!.GetVisualDescendants().OfType<Avalonia.Controls.FlyoutPresenter>())
                .Concat(Avalonia.Controls.Primitives.OverlayLayer.GetOverlayLayer(win)?.GetVisualDescendants().OfType<Avalonia.Controls.FlyoutPresenter>() ?? [])
                .FirstOrDefault();
            Assert.NotNull(presenter);
            var note = presenter!.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == T.Get("chp.menuNote"));
            var card = presenter.Bounds;
            Assert.True(card.Width <= 282.5, $"menu {card.Width} wide");                                              // Д9ґ: 280 + the frame
            Assert.True(note.Bounds.Width <= card.Width - 23, $"note {note.Bounds.Width} in a {card.Width} card");   // 12 + 12 margins
            Assert.True(note.Bounds.Height > 20, "the note is on more than one line");
            var scroll = presenter.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (scroll is not null) Assert.Equal(0, scroll.Extent.Width - scroll.Viewport.Width, 1);
            Stop(app, win);
        });
    }

    [Fact] // I4.3 [L]: 1000 previews scroll to the end on the phone with few pictures in memory
    public void AThousandPreviewsScrollToTheEnd()
    {
        OnPhone(dir =>
        {
            Localization.Apply(UiLanguage.En);
            var (app, _, win, view, _) = Open(Path.Combine(dir, "k"), 360, 800, count: 1000);
            var maxLive = 0;
            for (var i = 0; i < 400 && view.LoadedCount < 1000; i++)
            {
                view.ScrollToEnd();
                Wait.For(15);
                maxLive = Math.Max(maxLive, view.LiveBitmaps);
            }
            Assert.Equal(1000, view.LoadedCount);
            Assert.True(maxLive <= view.Columns * 12, $"{maxLive} pictures at once with {view.Columns} columns");
            Stop(app, win);
        });
    }
}

internal static class LogicalTextExtensions
{
    public static IEnumerable<T> GetLogicalDescendantsOfType<T>(this Control root) where T : Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(root).OfType<T>();

    public static IEnumerable<string?> GetLogicalDescendantsText(this Control root) =>
        root.GetLogicalDescendantsOfType<TextBlock>().Select(t => t.Text);
}

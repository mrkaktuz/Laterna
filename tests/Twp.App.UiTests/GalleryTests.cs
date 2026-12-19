using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>The gallery window and its states 10a–10q, 9f–9g.</summary>
[Collection("Preview")]
public partial class GalleryTests
{
    /// <summary>The engine may still be closing a file for a moment after it stopped.</summary>
    private static void Clean(DirectoryInfo dir)
    {
        for (var i = 0; i < 20; i++)
        {
            try { dir.Delete(true); return; }
            catch (IOException) { Thread.Sleep(100); }
        }
    }

    private static void Settle(Window w) { for (var i = 0; i < 10; i++) { Ui.Pump(); Thread.Sleep(10); } }

    private static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Ui.Pump(); }

    private static void Key(Window w, Key key) => w.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    private static (AppController App, GalleryTelegram Tg) Start(string dir, Action<GalleryTelegram> channels, Func<TwpSettings, TwpSettings> settings,
        IEnumerable<string>? hidden = null, IEnumerable<ChannelImage>? picked = null, int deepSeconds = 120)
    {
        GalleryTelegram.MakeImage();
        NextPreview.SizedMaker = (p, side) => Task.FromResult(NextPreview.Decode(p, side)); // on the session's thread (headless)
        Directory.CreateDirectory(dir);
        if (hidden is not null) File.WriteAllText(Path.Combine(dir, "hidden.json"), System.Text.Json.JsonSerializer.Serialize(hidden.ToArray()));
        var app = Fakes.Controller(dir);
        var tg = new GalleryTelegram();
        channels(tg);
        foreach (var i in picked ?? []) app.Engine.SetPicked(i, true); // "Selected" needs a tick
        Assert.Empty(app.Engine.ApplySettings(settings(app.Engine.Settings)));
        app.Engine.SetSource(tg);
        Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync, 30);
        Wait.Until(() => app.Engine.DeepTask.IsCompleted, deepSeconds); // its index read too (a page it asks later is not the gallery's; 0.4.8: up to 3000 deep — 2 min for a slow runner)
        lock (tg.Pages) tg.Pages.Clear();
        return (app, tg);
    }

    /// <summary>0.4.3: the original of a post of @vizualhub no longer in the cache (the downloads ahead took it meanwhile).</summary>
    private static void ForgetOriginal(AppController app, int post)
    {
        if (app.Engine.KnownImages("vizualhub").FirstOrDefault(i => i.MessageId == post) is { } image && app.Engine.CachedOriginal(image) is { } file)
            try { File.Delete(file); } catch (IOException) { }
    }

    private static void Stop(AppController app)
    {
        var stop = app.DisposeAsync().AsTask();
        Wait.Until(() => stop.IsCompleted, 10);
        NextPreview.SizedMaker = (p, side) => Task.Run(() => NextPreview.Decode(p, side));
    }

    [Fact]
    public void AThousandThumbnailsScrollToTheEndWithFewPicturesInMemory()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Ui.Theme("light");
                Localization.Apply(UiLanguage.En);
                var (app, tg) = Start(Path.Combine(dir.FullName, "d"),
                    tg => { tg.Channels["vizualhub"] = new() { Count = 1000 }; tg.Channels["art_daily"] = new() { Count = 5 }; },
                    s => s with { Channels = ["vizualhub", "art_daily"] });
                var g = new GalleryWindow(app);
                g.Show();
                Wait.Until(() => g.LoadedCount > 0 && g.LiveTiles.Any(t => t.HasBitmap));
                Assert.Equal(["vizualhub", "art_daily"], g.TabNames);              // a tab per saved channel
                Assert.Single(tg.Pages);                                             // the first page only
                var maxLive = 0;
                for (var i = 0; i < 400 && g.LoadedCount < 1000; i++)
                {
                    g.ScrollToEnd();
                    Wait.For(15);
                    maxLive = Math.Max(maxLive, g.LiveBitmaps);
                }
                Wait.For(200);
                maxLive = Math.Max(maxLive, g.LiveBitmaps);
                Assert.Equal(1000, g.LoadedCount);
                // 100 messages a request, each page once; 0.3.1: what the channel's index holds needs no request.
                Assert.True(tg.Pages.Count <= 10, $"{tg.Pages.Count} requests");
                Assert.Equal(tg.Pages.Count, tg.Pages.Distinct().Count());
                // Only the rows on screen and a few around them hold pictures (4 columns here).
                Assert.True(maxLive <= g.Columns * 10, $"{maxLive} pictures at once with {g.Columns} columns");
                var thumbs = tg.Thumbs;
                Assert.True(thumbs < 1000, $"{thumbs} thumbnails asked: the skipped rows must not be fetched");
                g.Close();
                Ui.Pump();

                // Opened again: the first rows come from thumbs\ (no new thumbnail requests for them).
                var again = new GalleryWindow(app);
                again.Show();
                Wait.Until(() => again.LiveTiles.Count(t => t.HasBitmap) >= again.Columns);
                // No thumbnail asked twice (0.4.3: the rows made ahead may ask for a few not seen before).
                lock (tg.ThumbKeys) Assert.Equal(tg.ThumbKeys.Count, tg.ThumbKeys.Distinct().Count());
                // A tick is saved at once and counted on the tab.
                var first = again.LiveTiles.First(t => t.Image is not null);
                Click(first.Check);
                Assert.Equal(1, app.Engine.PickedCount);
                Assert.True(app.Engine.IsPicked(first.Image!));
                // The view: Esc closes it, then the window.
                Click(first.Tile);
                Assert.True(again.ViewerOpen);
                Wait.Until(() => again.FindControl<Image>("ViewImage")!.Source is not null);
                Key(again, Avalonia.Input.Key.Escape);
                Assert.False(again.ViewerOpen);
                Assert.True(again.IsVisible);
                Key(again, Avalonia.Input.Key.Escape);
                Assert.False(again.IsVisible);
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    [Fact] // an open window
    public void AnOpenGalleryFollowsDontShowThis()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var (app, _) = Start(Path.Combine(dir.FullName, "d"), tg => tg.Channels["vizualhub"] = new() { Count = 60 },
                    s => s with { Channels = ["vizualhub"], Mode = SourceMode.Posts }, picked: [GalleryTelegram.Img("vizualhub", 10)]);
                var g = new GalleryWindow(app);
                g.Show();
                Wait.Until(() => g.LiveTiles.Any(t => t.Image?.MessageId == 58));
                GalleryView.TileView Tile(int id) => g.LiveTiles.First(t => t.Image?.MessageId == id);
                Assert.True(Tile(58).Check.IsEnabled);                 // no tile is locked by a link any more
                // Ticked, shown, then "Don't show this" from the tray: the tile loses its tick and shows "hidden".
                Click(Tile(60).Check);
                Assert.True((bool)Tile(60).Check.Tag!);
                Wait.For(200);                                                            // the engine may make 60 current by itself
                var current = app.Engine.Current;
                if (current?.MessageId != 60)
                {
                    // Make 60 the wallpaper on screen to hide it from the tray.
                    for (var i = 0; i < 10 && app.Engine.Current?.MessageId != 60; i++) { app.Engine.NextAsync().GetAwaiter().GetResult(); Ui.Pump(); }
                }
                Assert.Equal(60, app.Engine.Current?.MessageId);
                Assert.True(app.Engine.HideCurrentAsync().GetAwaiter().GetResult());
                Wait.Until(() => !(bool)Tile(60).Check.Tag!);
                Assert.False((bool)Tile(60).Check.Tag!);
                g.Close();
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    [Fact] // "Updating…" in the status card while the engine syncs; Next stays usable
    public void TheStatusCardSaysUpdatingWhileTheEngineSyncs()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Ui.Theme("light");
                Localization.Apply(UiLanguage.Uk);
                var (app, tg) = Start(Path.Combine(dir.FullName, "s"), tg => tg.Channels["vizualhub"] = new() { Count = 40 }, s => s with { Channels = ["vizualhub"] });
                Wait.Until(() => app.Engine.Status.State == Twp.Core.Engine.EngineState.Ok && !app.Sync.Shown, 5);
                app.ShowSettings();
                var w = app.OpenSettings!;
                TextBlock Line() => w.FindControl<TextBlock>("StatusTime")!;
                Wait.Until(() => Line().Text == T.Get("set.statusTime", ("time", T.Time(app.Engine.Status.LastSync!.Value))));
                Assert.False(w.FindControl<Control>("StatusSpinner")!.IsVisible);

                tg.HoldPages = new TaskCompletionSource();
                var sync = app.Engine.SyncNowAsync();
                Wait.Until(() => app.Engine.Status.State == Twp.Core.Engine.EngineState.Sync && Line().Text == T.Get("set.statusSync"));
                Assert.Equal(T.Get("set.statusSync"), Line().Text);
                // The same moment the tray says "Updating…".
                Assert.Equal(T.Get("tray.st.syncNoCount"), TrayController.StatusText(app.Engine.Status, app.Engine.Settings));
                Assert.True(w.FindControl<Control>("StatusSpinner")!.IsVisible);
                Assert.True(w.FindControl<TextBlock>("StatusCount")!.IsVisible);          // the count stays
                Assert.True(w.FindControl<Button>("NextButton")!.IsEnabled);              // Next is not blocked
                Ui.Save(w, "uk-light-default-9u");
                // A window opened in the middle of the sync shows it at once.
                w.Close();
                Ui.Pump();
                app.ShowSettings();
                w = app.OpenSettings!;
                Ui.Pump();
                Assert.Equal(T.Get("set.statusSync"), Line().Text);

                tg.HoldPages.SetResult();
                tg.HoldPages = null;
                Wait.Until(() => sync.IsCompleted && !app.Sync.Shown, 10);
                Assert.Equal(T.Get("set.statusTime", ("time", T.Time(app.Engine.Status.LastSync!.Value))), Line().Text); // the time of the end
                Assert.False(w.FindControl<Control>("StatusSpinner")!.IsVisible);
                Assert.False(app.Sync.Animating);                                          // no timer after the sync
                w.Close();
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    [Fact]
    public void TheGalleryButtonWaitsForASavedChannelList()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var app = Fakes.Controller(dir.FullName);
                var s = new SettingsWindow(app);
                s.Show();
                Ui.Pump();
                s.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 1;               // "Selected": "Set up" opens the gallery
                var button = s.FindControl<Button>("ConfigureButton")!;
                Assert.True(button.IsEnabled);
                s.FindControl<TextBox>("ChannelBox")!.Text = "art_daily";
                s.AddChannelAsync().GetAwaiter().GetResult();
                Ui.Pump();
                Assert.False(button.IsEnabled);                                     // the list differs from the saved one
                Assert.Equal(T.Get("set.src.galleryUnsaved"), ToolTip.GetTip(button));
                Assert.True(s.FindControl<TextBlock>("GalleryUnsaved")!.IsVisible);
                s.Close();
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    [Fact] // in the window: a closed view cancels the download of the original
    public void ClosingTheViewStopsTheDownload()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var (app, tg) = Start(Path.Combine(dir.FullName, "d"), tg => tg.Channels["vizualhub"] = new() { Count = 300 },
                    // The orientation explicitly: the default follows a static the phone tests change while they run.
                    s => s with { Channels = ["vizualhub"], LatestCount = 10, LatestOrientation = ImageOrientation.All });
                var g = new GalleryWindow(app);
                g.Show();
                Wait.Until(() => g.LoadedCount > 0);
                tg.HoldOriginals = new TaskCompletionSource();
                var old = g.LiveTiles.Last(t => t.Image is not null);                 // not among the newest 10: not cached
                Assert.Null(app.Engine.CachedOriginal(old.Image!));
                Click(old.Tile);
                Wait.Until(() => g.FindControl<Border>("ViewLoading")!.IsVisible);
                Assert.True(g.FindControl<Border>("ViewLoading")!.IsVisible);
                g.CloseViewer();
                Wait.For(100);
                Assert.Empty(Directory.GetFiles(Path.Combine(dir.FullName, "d", "cache"), "*.part"));
                Assert.Null(app.Engine.CachedOriginal(old.Image!));
                g.Close();
                Stop(app);
            });
        }
        finally { Clean(dir); }
    }

    [Theory]
    [MemberData(nameof(StateTests.Variants), MemberType = typeof(StateTests))]
    public void GalleryStatesPassTheLayoutChecks(string lang, string theme, string size)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-gal");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Ui.Theme(theme);
                Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                var prefix = $"{lang}-{theme}-{size}-";
                void Check(Window w, string id)
                {
                    Ui.Pump();
                    Ui.Save(w, prefix + id);
                    issues.AddRange(LayoutChecks.Run(w).Select(i => $"[{prefix}{id}] {i}"));
                }
                GalleryWindow Open(AppController app)
                {
                    var w = new GalleryWindow(app);
                    if (size == "min") { w.Width = w.MinWidth; w.Height = w.MinHeight; }
                    w.Show();
                    return w;
                }

                // a channel with picks, a hidden and portrait images.
                var key998 = $"vizualhub/{GalleryTelegram.Img("vizualhub", 998).DocumentId}";
                var (app, tg) = Start(Path.Combine(dir.FullName, "a"), tg =>
                    {
                        tg.Channels["vizualhub"] = new() { Count = 60, Title = "Vizual Hub", Photo = 1 };
                        tg.Channels["art_daily_with_a_long_name"] = new() { Count = 5, Title = "Art Daily — the longest title of all the channels here" };
                        tg.Channels["empty_pics"] = new() { Count = 0 };
                        tg.Channels["closed_art"] = new() { Protected = true };
                    },
                    // a channel that is gone (not found) gets its own tab state
                    s => s with { Channels = ["vizualhub", "art_daily_with_a_long_name", "empty_pics", "closed_art", "gone_pics"], Mode = SourceMode.Posts },
                    hidden: [$"vizualhub/{GalleryTelegram.Img("vizualhub", 57).DocumentId}", key998],
                    picked: [GalleryTelegram.Img("vizualhub", 60), GalleryTelegram.Img("vizualhub", 56)]);
                var g = Open(app);
                Wait.Until(() => g.LoadedCount > 0 && g.LiveTiles.Count(t => t.HasBitmap) >= 6);
                Check(g, "10a");
                g.ShowTab("art_daily_with_a_long_name");
                Wait.Until(() => g.LoadedCount == 5 && g.LiveTiles.Count(t => t.HasBitmap) == 5);
                Check(g, "10d");
                g.ShowTab("empty_pics");
                Wait.Until(() => g.FindControl<StackPanel>("CenterState")!.IsVisible);
                Check(g, "10e");
                g.ShowTab("closed_art");
                Wait.Until(() => g.FindControl<StackPanel>("CenterState")!.IsVisible);
                Check(g, "10i");
                g.ShowTab("gone_pics");
                Wait.Until(() => g.FindControl<StackPanel>("CenterState")!.IsVisible && g.TabLook("gone_pics").Problem);
                Check(g, "10s");
                g.ShowTab("vizualhub");
                Wait.Until(() => g.LiveTiles.Count(t => t.HasBitmap) >= 6);
                g.FindControl<CheckBox>("OnlyPicked")!.IsChecked = true;
                Wait.Until(() => g.LiveTiles.Count(t => t.HasBitmap) >= 2);
                Assert.Equal(2, g.LiveTiles.Count(t => t.Image is not null));                // the two picked (0.4.3: it waited for 3 till the timeout)
                Check(g, "10k");
                g.FindControl<CheckBox>("OnlyPicked")!.IsChecked = false;
                g.FindControl<Border>("LimitBanner")!.IsVisible = true;
                Check(g, "10l");
                g.FindControl<TextBlock>("LimitText")!.Text = T.Get("gal.limitPartial", ("n", 50));
                Check(g, "10v");                                                              // "Select all" hit the limit
                g.FindControl<Border>("LimitBanner")!.IsVisible = false;
                // the size list open; 10r: the tab strip scrolled (arrows on both sides at the minimum width).
                g.FindControl<ComboBox>("SizeBox")!.IsDropDownOpen = true;
                Check(g, "10t");
                g.FindControl<ComboBox>("SizeBox")!.IsDropDownOpen = false;
                g.ScrollTabsBy(120); Ui.Pump();
                Check(g, "10r");
                g.ScrollTabsBy(-10_000); Ui.Pump();
                // the questions before clearing many ticks.
                Ui.Call(g, "SelectAll");                                                       // in a narrow window: the menu's item
                Ui.Call(g, "ClearAll");
                Check(g, "10x");
                Click(g.FindControl<Button>("ConfirmCancel")!);
                Ui.Call(g, "Invert");
                Check(g, "10z");
                Click(g.FindControl<Button>("ConfirmCancel")!);
                // nothing loaded matches (the auto pages used up); 10y: "Selected only" in a tab without ticks.
                g.SetFilterForTests(new GalleryFilter(ImageOrientation.Portrait, MinSize.Uhd4K));
                Wait.Until(() => g.FindControl<StackPanel>("CenterState")!.IsVisible);
                Check(g, "10w");
                g.SetFilterForTests(GalleryFilter.None);
                g.ShowTab("art_daily_with_a_long_name");
                g.FindControl<CheckBox>("OnlyPicked")!.IsChecked = true;
                Wait.Until(() => g.FindControl<StackPanel>("CenterState")!.IsVisible);
                Check(g, "10y");
                g.FindControl<CheckBox>("OnlyPicked")!.IsChecked = false;
                g.ShowTab("vizualhub");
                Wait.Until(() => g.LiveTiles.Count(t => t.HasBitmap) >= 6);
                Click(g.LiveTiles.First(t => t.Image?.MessageId == 60).Tile);
                Wait.Until(() => g.FindControl<Image>("ViewImage")!.Source is not null && !g.FindControl<Border>("ViewLoading")!.IsVisible);
                Check(g, "10n");
                g.CloseViewer();
                // the original is being downloaded; 10q: it failed.
                tg.HoldOriginals = new TaskCompletionSource();
                ForgetOriginal(app, 59);                                                        // downloaded ahead meanwhile: asked again
                Click(g.LiveTiles.First(t => t.Image?.MessageId == 59).Tile);
                Wait.Until(() => g.FindControl<Border>("ViewLoading")!.IsVisible);
                Check(g, "10p");
                g.CloseViewer();
                tg.HoldOriginals = null;
                tg.OriginalError = new Twp.Core.TelegramRequestException(400, "FILE_ID_INVALID");
                ForgetOriginal(app, 59);
                Click(g.LiveTiles.First(t => t.Image?.MessageId == 59).Tile);
                Wait.Until(() => g.FindControl<Border>("ViewErr")!.IsVisible);
                Check(g, "10q");
                g.CloseViewer();
                g.Close();
                Stop(app);

                // 10b first page, 10c more, 10f error, 10g flood, 10h offline (mode "Latest": the mode banner 10j shows).
                var (app2, tg2) = Start(Path.Combine(dir.FullName, "b"), tg =>
                    {
                        tg.Channels["vizualhub"] = new() { Count = 400 };
                        tg.Channels["art_daily"] = new() { Count = 40 };
                        tg.Channels["third_pics"] = new() { Count = 40 };
                    },
                    s => s with { Channels = ["vizualhub", "art_daily", "third_pics"], LatestCount = 10 });
                tg2.HoldPages = new TaskCompletionSource();
                var g2 = Open(app2);
                Wait.For(100);
                Check(g2, "10b");
                tg2.HoldPages.SetResult();
                tg2.HoldPages = null;
                Wait.Until(() => g2.LiveTiles.Count(t => t.HasBitmap) >= 6);
                tg2.HoldPages = new TaskCompletionSource();
                g2.ScrollToEnd();
                Wait.For(100);
                g2.ScrollToEnd();
                Wait.For(50);
                Check(g2, "10c");
                tg2.HoldPages.SetResult();
                tg2.HoldPages = null;
                // 10f: a page failed — the render of the state (0.4.3: the channel's pages come from its index, without a
                // request to fail; a real failure of a page is DesktopQaTests.APageThatFailsSaysSo).
                g2.FailPageForTests();
                g2.ScrollToEnd();
                Wait.For(50);
                Check(g2, "10f");
                g2.ShowTab("art_daily");
                Settle(g2);
                g2.FailPageForTests();
                Check(g2, "10f-first");
                g2.ShowTab("third_pics");
                Settle(g2);
                g2.ShowWaitForTests(600);                                           // 10g: Telegram asks to wait (the state's render)
                Wait.Until(() => g2.FindControl<Border>("WaitBanner")!.IsVisible || g2.FindControl<StackPanel>("CenterState")!.IsVisible, 3);
                Check(g2, "10g");
                g2.Close();
                Stop(app2);

                var (app3, _) = Start(Path.Combine(dir.FullName, "c"), tg => tg.Channels["vizualhub"] = new() { Count = 40 }, s => s with { Channels = ["vizualhub"] });
                app3.Engine.OnNetworkChanged(false);
                var g3 = Open(app3);
                Wait.Until(() => g3.FindControl<Border>("WaitBanner")!.IsVisible);
                Check(g3, "10h");
                g3.Close();
                Stop(app3);

                // 13c–13e in "What to show": "Selected" with ticks counted, without ticks on Save, "Set up" inactive.
                var (app4, _) = Start(Path.Combine(dir.FullName, "e"), tg => tg.Channels["vizualhub"] = new() { Count = 40 },
                    s => s with { Channels = ["vizualhub"] });
                var s0 = new SettingsWindow(app4);
                if (size == "min") { s0.Width = s0.MinWidth; s0.Height = s0.MinHeight; }
                s0.Show();
                s0.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 1;
                Click(s0.FindControl<Button>("SaveButton")!);                     // no ticks
                Assert.Null(s0.FindControl<TextBox>("PostsBox"));                  // no links field
                Assert.True(s0.FindControl<Grid>("SourceErrRow")!.IsVisible);
                s0.FindControl<Grid>("SourceErrRow")!.BringIntoView();
                Check(s0, "13d");
                s0.Close();
                app4.Engine.SetPicked(GalleryTelegram.Img("vizualhub", 40), true);
                var s = new SettingsWindow(app4);
                if (size == "min") { s.Width = s.MinWidth; s.Height = s.MinHeight; }
                s.Show();
                s.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 1;
                Ui.Pump();
                s.FindControl<Button>("ConfigureButton")!.BringIntoView();
                Check(s, "13c");
                s.FindControl<TextBox>("ChannelBox")!.Text = "art_daily";
                s.AddChannelAsync().GetAwaiter().GetResult();
                Ui.Pump();
                s.FindControl<Button>("ConfigureButton")!.BringIntoView();
                Check(s, "13e");
                s.Close();
                Stop(app4);
            });
        }
        finally { Clean(dir); }
        Assert.True(issues.Count == 0, $"{issues.Count} layout issue(s):\n" + string.Join("\n", issues));
    }
}

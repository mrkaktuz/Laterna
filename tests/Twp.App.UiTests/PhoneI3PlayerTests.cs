using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>Stage 4 / I3: the player on the home page with the real engine — taps, long press, pause, theme, texts.</summary>
public class PhoneI3PlayerTests
{
    private static (AppController App, PhoneUi Ui, Window Win) Ready(string dir, int images = 6)
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir);
        var tg = new GalleryTelegram();
        tg.Channels["vizualhub"] = new() { Count = images };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub", LatestCount = 100, LatestOrientation = ImageOrientation.All }));
        app.Engine.SetSource(tg);
        Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync && app.Engine.Current is not null, 30);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        Settle(ui);
        return (app, ui, win);
    }

    private static void Settle(PhoneUi ui) { ui.Home!.Update(); for (var i = 0; i < 10; i++) { Ui.Pump(); Thread.Sleep(10); } }

    private static Point Centre(Window win, Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, Math.Min(c.Bounds.Height / 2, 40)), win)!.Value;

    private static void Tap(Window win, Control c)
    {
        var p = Centre(win, c);
        win.MouseDown(p, MouseButton.Left);
        win.MouseUp(p, MouseButton.Left);
        Ui.Pump();
    }

    private static void Stop(AppController app, Window win)
    {
        win.Close();
        var stop = app.DisposeAsync().AsTask();
        Wait.Until(() => stop.IsCompleted, 10);
    }

    [Fact] // I3.2: a tap on the right = Next, on the left = Back, on the current = pause / play
    public void TapsDriveThePlayer() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var home = ui.Home!;
        var first = app.Engine.Current!.Key;
        Assert.True(app.Engine.Status.ImageCount >= 3, $"rotation {app.Engine.Status.ImageCount}, can advance {app.Engine.Status.CanAdvance}");
        var next = app.Engine.PeekNext()!.Key;
        Assert.Equal(next, home.ShownKeys.Next);                                   // the right thumbnail = what Next sets
        Tap(win, home.FindControl<Control>("NextColumn")!);
        Wait.Until(() => app.Engine.Current?.Key == next);
        Settle(ui);
        Assert.Equal(next, home.ShownKeys.Current);
        Assert.Equal(first, home.ShownKeys.Prev);
        Tap(win, home.FindControl<Control>("PrevColumn")!);
        Wait.Until(() => app.Engine.Current?.Key == first);
        Tap(win, home.FindControl<Control>("CurrentThumb")!);
        Assert.True(app.Engine.IsPaused);
        Settle(ui);
        Assert.Equal(T.Get("player.paused"), home.FindControl<TextBlock>("NextAtText")!.Text);
        Assert.Null(home.FindControl<Control>("PausedChip"));                       // rc.10 (Д8ґ): only in the count row
        Tap(win, home.FindControl<Control>("CurrentThumb")!);
        Assert.False(app.Engine.IsPaused);
        Settle(ui);
        Assert.StartsWith(T.Get("player.nextAt", ("time", "")).Trim(), home.FindControl<TextBlock>("NextAtText")!.Text); // I3.8
        Stop(app, win);
    });

    [Fact] // rc.10 п.15: the pictures are there again after a new theme and a new language (the page is made again)
    public void PicturesStayAfterThemeAndLanguage() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        app.Engine.NextAsync().GetAwaiter().GetResult(); // a "Back" picture too
        ui.Home!.Update();
        bool All() => ui.Home!.PicturesForTests is (true, true, true);
        void Check(string when) { Wait.Until(All, 10); Assert.True(All(), $"{when}: {ui.Home!.PicturesForTests}"); }
        try
        {
            Check("at start");
            AppController.ApplyTheme(UiTheme.Dark); Check("dark theme");
            app.ApplyLanguage(UiLanguage.Uk); Settle(ui); Check("new language");
            AppController.ApplyTheme(UiTheme.System); Check("system theme");
        }
        finally { AppController.ApplyTheme(UiTheme.System); Localization.Apply(UiLanguage.En); }
        Stop(app, win);
    });

    [Fact] // rc.10: five taps on the settings' title show "Diagnostics"; "Save log" writes the log; leaving hides it
    public void HiddenDiagnosticsSaveTheLog() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        Twp.Core.AppLog.Init(Path.Combine(dir, "logs"));
        Twp.Core.AppLog.Info("A line before the save.");
        ui.ShowSettings(); Ui.Pump();
        var view = ui.Settings!;
        for (var i = 0; i < 4; i++) ui.Shell.Top!.TitleTapped!();
        Assert.False(view.DiagnosticsShown);                                     // four are not enough
        ui.Shell.Top!.TitleTapped!();
        Ui.Pump();
        Assert.True(view.DiagnosticsShown);
        Assert.Equal(T.Get("set.diagShown"), ui.Shell.ToastForTests);
        var saved = new MemoryStream();
        ui.LogTargetForTests = () => Task.FromResult<Stream?>(saved);
        view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SaveLog").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Wait.Until(() => ui.Shell.ToastForTests == T.Get("set.logSaved"), 10);
        Assert.Equal(T.Get("set.logSaved"), ui.Shell.ToastForTests);
        Assert.Contains("A line before the save.", System.Text.Encoding.UTF8.GetString(saved.ToArray()));
        ui.LogTargetForTests = () => Task.FromResult<Stream?>(null);              // cancelled: nothing said
        ui.Shell.GoBack(); Ui.Pump();
        ui.ShowSettings(); Ui.Pump();
        Assert.False(ui.Settings!.DiagnosticsShown);                              // leaving the page hid it
        Stop(app, win);
    });

    [Fact] // rc.10 (Д8б): a swipe left = Next, right = Back; a short one changes nothing; no tap, no long press
    public void ASwipeOverTheStageChangesThePicture() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var home = ui.Home!;
        home.HoldTime = TimeSpan.FromSeconds(5);
        var stage = home.FindControl<Control>("CurrentThumb")!;
        var c = Centre(win, stage);
        string? Key() => app.Engine.Current?.Key;
        void Swipe(double dx, int steps = 6)
        {
            win.MouseDown(c, MouseButton.Left);
            for (var i = 1; i <= steps; i++) { win.MouseMove(c + new Point(dx * i / steps, 2), RawInputModifiers.LeftMouseButton); Ui.Pump(); }
            win.MouseUp(c + new Point(dx, 2), MouseButton.Left);
            Wait.For(400);
        }
        var first = Key();
        var next = home.ShownKeys.Next;
        Swipe(-20);                                                             // under the threshold: nothing
        Assert.Equal(first, Key());
        Assert.False(app.Engine.IsPaused);                                      // not a tap on the picture either
        Swipe(-120);                                                            // left: Next
        Wait.Until(() => Key() != first, 10);
        Assert.Equal(next, Key());
        Settle(ui);
        Swipe(120);                                                             // right: Back
        Wait.Until(() => Key() == first, 10);
        Assert.Equal(first, Key());
        Assert.Null(ui.Viewer);                                                 // no long press
        Stop(app, win);
    });

    [Fact] // rc.10 (Д8в): the eye-off on the current picture asks first; "Cancel" keeps it, "Don't show" hides it
    public void TheEyeOffAsksBeforeHiding() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var home = ui.Home!;
        var current = app.Engine.Current!.Key;
        var hide = home.FindControl<Button>("HideButton")!;
        Assert.True(hide.IsEffectivelyVisible);
        hide.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Ui.Pump();
        Assert.True(ui.Shell.ModalOpen);
        Assert.False(app.Engine.IsPaused);                                      // the eye-off is not a tap on the picture
        ui.Shell.GoBack(); Ui.Pump();                                           // = Cancel
        Assert.Equal(current, app.Engine.Current!.Key);
        hide.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Ui.Pump();
        ui.Shell.GetVisualDescendants().OfType<Button>().First(b => b.Name == "QuestionOk").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Wait.Until(() => app.Engine.Current?.Key != current, 10);
        Assert.NotEqual(current, app.Engine.Current!.Key);
        Stop(app, win);
    });

    [Fact] // review: the eye-off hides the picture it was tapped on, even when a change comes while the question is open
    public void TheEyeOffHidesThePictureItWasTappedOn() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var home = ui.Home!;
        var tapped = app.Engine.Current!.Key;
        home.FindControl<Button>("HideButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Ui.Pump();
        app.Engine.NextAsync().GetAwaiter().GetResult();                        // the schedule changed it meanwhile
        var now = app.Engine.Current!.Key;
        var count = app.Engine.Status.ImageCount;
        ui.Shell.GetVisualDescendants().OfType<Button>().First(b => b.Name == "QuestionOk").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Wait.Until(() => app.Engine.Status.ImageCount == count - 1, 10);
        Assert.Equal(count - 1, app.Engine.Status.ImageCount);
        Assert.Equal(now, app.Engine.Current!.Key);                             // not hidden: the one on screen now
        for (var i = 0; i < 10; i++) { app.Engine.NextAsync().GetAwaiter().GetResult(); Assert.NotEqual(tapped, app.Engine.Current!.Key); }
        Stop(app, win);
    });

    [Fact] // rc.10 (Д8г): the player stays, only the list scrolls; on 360×640 the scene gets smaller so a row is in sight
    public void OnlyTheListScrollsAndTheSceneFitsTheHeight() => OnPhone(dir =>
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir);
        var tg = new GalleryTelegram();
        foreach (var c in new[] { "vizualhub", "mountains", "seaside", "forest", "cities" }) tg.Channels[c] = new() { Count = 4 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "mountains", "seaside", "forest", "cities"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
        app.Engine.SetSource(tg);
        Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync && app.Engine.Current is not null, 30);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 640, controller: app);
        ui.ShowHome(); Settle(ui); Wait.For(200);
        var home = ui.Home!;
        var cur = home.FindControl<Control>("CurrentThumb")!;
        Assert.InRange(cur.Bounds.Width, 112, 183);                             // smaller than 184 on 640
        double Y(Visual v) => v.TranslatePoint(default, win)!.Value.Y;
        var before = Y(cur);
        home.Scroller.Offset = new Vector(0, 300); Wait.For(100);
        Assert.Equal(before, Y(cur));                                           // the player did not move
        Assert.True(home.Scroller.Offset.Y > 0);                                // the list did
        Stop(app, win);
    });

    [Fact] // rc.10 (QA P1): after an update from rc.9 (its tour.shown, no new marker) the home page's tour shows once
    public void TheNewTourShowsOnceAfterTheUpdate() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        File.WriteAllBytes(app.Host.Paths.TourFile, []);                       // rc.9's marker
        ui.HomeTourOnShow = true;
        ui.ApplyLanguage();                                                    // the home page made again (as at a start)
        Wait.Until(() => ui.TourStep == 0, 10);
        Assert.Equal(0, ui.TourStep);
        ui.Shell.GoBack(); Ui.Pump();                                          // = Skip
        Assert.Null(ui.TourStep);
        ui.ShowHome(); Wait.For(400);                                          // the home page again: not again
        Assert.Null(ui.TourStep);
        Stop(app, win);
    });

    [Fact] // rc.11 (the owner's log): insets taken at scaling 1 (a 1×1 window after a wallpaper change) are read again
    public void TheInsetsAreReadAgainWhenTheWindowChanges() => OnPhone(dir =>
    {
        var (app, ui, win) = PhoneStateTests.Phone(dir, 412, 915);
        try
        {
            var bar = ui.Shell.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PageBar");
            ui.Shell.SetInsetsForTests(new Thickness(0, 128, 0, 24));      // what came at scaling 1
            Assert.Equal(128, bar.Padding.Top);
            ui.Shell.SetInsetsSourceForTests(() => PhoneStateTests.Bars);        // what the system says now
            win.Height = 900;
            Wait.Until(() => bar.Padding.Top == PhoneStateTests.Bars.Top, 5);
            Assert.Equal(PhoneStateTests.Bars.Top, bar.Padding.Top);
        }
        finally { win.Close(); var stop = app.DisposeAsync().AsTask(); Wait.Until(() => stop.IsCompleted, 10); }
    });

    [Fact] // rc.11 (the owner's log): the running bar of "Looking for new posts" runs without "Looping animations must not use the Run method"
    public void TheRunningBarRunsWithoutAnError() => OnPhone(dir =>
    {
        var scale = Motion.Scale;
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(TwpSettings.ForNewInstall());
        var (app, ui, win) = PhoneStateTests.Phone(dir, 412, 915);
        try
        {
            Motion.Scale = 1;
            var sync = new Twp.Core.Engine.EngineStatus(Twp.Core.Engine.EngineState.Sync, null, null, 0, null, false, false, false, false);
            ui.ShowHome();
            var home = ui.Home!;
            home.ProgressForTests = new Dictionary<string, Twp.Core.Engine.ChannelSync> { [TwpSettings.DefaultChannels[0]] = new(Twp.Core.Engine.SyncStep.Checking) };
            home.StatusForTests = sync; home.SyncForTests = true;
            home.Update();
            Wait.Until(() => PlayerHomeView.RunningTask is not null, 5);
            for (var i = 0; i < 10; i++) { Ui.Pump(); Thread.Sleep(20); }
            Assert.NotNull(PlayerHomeView.RunningTask);
            Assert.False(PlayerHomeView.RunningTask!.IsFaulted);
            Assert.False(PlayerHomeView.RunningTask.IsCompleted);       // it goes round and round
            home.ProgressForTests = null; home.SyncForTests = false; home.StatusForTests = sync with { State = Twp.Core.Engine.EngineState.Ok }; home.Update();
            Wait.Until(() => PlayerHomeView.RunningTask!.IsCompleted, 5);
            Assert.True(PlayerHomeView.RunningTask!.IsCompletedSuccessfully); // stopped without an error
        }
        finally { Motion.Scale = scale; win.Close(); var stop = app.DisposeAsync().AsTask(); Wait.Until(() => stop.IsCompleted, 10); }
    });

    [Fact] // rc.13: the player decodes the small copies; each original is decoded once (one at a time), not per picture of it
    public void ThePlayerDecodesSmallCopiesOnly() => OnPhone(dir =>
    {
        var decode = SmallCopies.Decode;
        try
        {
            SmallCopies.Decode = p => { Thread.Sleep(150); return decode(p); };          // a slow phone
            SmallCopies.OriginalDecodes = 0; SmallCopies.MostAtOnce = 0;
            var app = Fakes.Controller(Path.Combine(dir, "a"));
            GalleryTelegram.MakeImage();
            var tg = new GalleryTelegram();
            tg.Channels["vizualhub"] = new() { Count = 6 };
            Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
            app.Engine.SetSource(tg);
            Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Current is not null, 30);
            var (_, ui, win) = PhoneStateTests.Phone(Path.Combine(dir, "a"), 412, 915, controller: app);
            ui.ShowHome(); ui.Home!.Update();
            var shown = app.Engine.MixPaths();
            Wait.Until(() => shown.All(p => SmallCopies.Ready(p) is not null), 30);        // the sweep makes all of them
            Wait.Until(() => shown.All(app.Engine.HasColor), 10);                           // 0.3.0: each with its colour label
            Assert.Equal(shown.Count, SmallCopies.OriginalDecodes);                          // once each, not per picture
            Assert.Equal(1, SmallCopies.MostAtOnce);                                         // one at a time
            var before = SmallCopies.OriginalDecodes;
            PlayerHomeView.OriginalOpensForTests = 0;
            for (var i = 0; i < 3; i++)
            {
                var t = app.Engine.NextAsync(); Wait.Until(() => t.IsCompleted, 10);
                ui.Home.Update();
                for (var k = 0; k < 10; k++) { Ui.Pump(); Thread.Sleep(20); }
            }
            Assert.Equal(before, SmallCopies.OriginalDecodes);                               // "Next" opens no original for the player
            Assert.Equal(0, PlayerHomeView.OriginalOpensForTests);
            // Review: in the background (Android onPause) the player makes nothing ahead.
            AppForeground.Set(false);
            try
            {
                var decodes = SmallCopies.OriginalDecodes;
                foreach (var p in shown) foreach (var tag in new[] { "small.jpg", "small.png" }) if (Twp.Core.Engine.ImageCache.DerivedFor(p, tag) is { } d && File.Exists(d)) File.Delete(d);
                ui.Home.Update();
                for (var k = 0; k < 20; k++) { Ui.Pump(); Thread.Sleep(20); }
                Assert.Equal(decodes, SmallCopies.OriginalDecodes);                          // no sweep, nothing made ahead
            }
            finally { AppForeground.Set(true); for (var k = 0; k < 10; k++) { Ui.Pump(); Thread.Sleep(20); } } // its Update runs while the page is there
            Assert.True(ui.Home.PicturesForTests.Current);
            ui.Home.OnClosed();
            win.Close();
            var stop = app.DisposeAsync().AsTask(); Wait.Until(() => stop.IsCompleted, 10);
        }
        finally { SmallCopies.Decode = decode; }
    });

    [Fact] // rc.13 (QA В1.4): a broken original is tried once a session; the player gets the original back
    public void ABrokenOriginalIsTriedOnce() => OnPhone(dir =>
    {
        var decode = SmallCopies.Decode;
        var attempts = 0;
        try
        {
            SmallCopies.Decode = p => { Interlocked.Increment(ref attempts); throw new InvalidDataException("broken"); };
            var cache = Path.Combine(dir, "cache");
            Directory.CreateDirectory(cache);
            var original = Path.Combine(cache, "vizualhub_1_11.png");
            File.WriteAllBytes(original, [1, 2, 3]);
            for (var i = 0; i < 6; i++)
            {
                var t = SmallCopies.SourceAsync(original);
                Wait.Until(() => t.IsCompleted, 10);
                Assert.Equal(original, t.Result);
            }
            Assert.Equal(1, attempts);
        }
        finally { SmallCopies.Decode = decode; }
    });

    [Fact] // rc.13 (Д10): "© 2026 YYdev" in About on both platforms; not on the third-party notices
    public void AboutSaysTheAuthor() => OnPhone(dir =>
    {
        foreach (var phone in new[] { true, false })
        {
            Uri? opened = null;
            var app = Fakes.Controller(Path.Combine(dir, "c" + phone), openUrl: u => opened = u);
            var view = new AboutView(app, phone);
            var win = new Window { Width = 412, Height = 915, Content = view }; win.Show(); Ui.Pump();
            var line = view.FindControl<TextBlock>("CopyrightText")!;
            Assert.Equal("© 2026 YYdev", line.Text);
            Assert.True(line.IsEffectivelyVisible && line.Bounds.Width > 0);
            Assert.False(line.Focusable);
            // Д10а: only "yydev.top" is the link; it opens the author's site.
            var site = view.FindControl<Button>("SiteLink")!;
            Assert.True(site.IsEffectivelyVisible && site.Bounds.Height >= 44);
            site.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(new Uri("https://yydev.top/"), opened);
            view.ShowNotices(true); Ui.Pump();
            Assert.False(line.IsEffectivelyVisible);
            win.Close();
            var stop = app.DisposeAsync().AsTask(); Wait.Until(() => stop.IsCompleted, 10);
        }
    });

    private sealed class CountingFeed : Twp.Core.Update.IReleaseFeed
    {
        public int Calls;
        public Task<IReadOnlyList<Twp.Core.Update.ReleaseInfo>> GetReleasesAsync(CancellationToken ct)
        { Interlocked.Increment(ref Calls); return Task.FromResult<IReadOnlyList<Twp.Core.Update.ReleaseInfo>>([]); }
        public Task DownloadAsync(Twp.Core.Update.ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact] // rc.11: a tap on the version in "About" checks for updates at once; with the check turned off, nothing is asked
    public void ATapOnTheVersionChecksForUpdates() => OnPhone(dir =>
    {
        foreach (var enabled in new[] { true, false })
        {
            var feed = new CountingFeed();
            Assert.True(Twp.Core.Update.SemVer.TryParse("0.2.0-rc.10", out var current));
            var updater = new Twp.Core.Update.Updater(Path.Combine(dir, "upd" + enabled), current, "android", feed, enabled, testBuild: false, downloads: false);
            var app = Fakes.Controller(Path.Combine(dir, "app" + enabled), updater: updater);
            var view = new AboutView(app, phone: true);
            var win = new Window { Content = view }; win.Show();
            AboutView.ResetCheckTapForTests();
            view.FindControl<Button>("VersionButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Wait.Until(() => feed.Calls > 0, enabled ? 10 : 1);
            Assert.Equal(enabled ? 1 : 0, feed.Calls);
            // A second tap right after: no second request (one check per 30 s).
            view.FindControl<Button>("VersionButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 10; i++) { Ui.Pump(); Thread.Sleep(20); }
            Assert.Equal(enabled ? 1 : 0, feed.Calls);
            win.Close();
            var stop = app.DisposeAsync().AsTask(); Wait.Until(() => stop.IsCompleted, 10);
        }
    });

    [Fact] // QA: "Remove animations" (scale 0) stops the endless spinners too (their styles are taken out)
    public void NoSpinnersWithoutAnimations() => HeadlessApp.OnUi(() =>
    {
        var spin = new Avalonia.Styling.Style(x => x.OfType<Twp.App.Controls.LineIcon>().Class("spin"));
        spin.Animations.Add(new Avalonia.Animation.Animation { Duration = TimeSpan.FromSeconds(1) });
        var other = new Avalonia.Styling.Style(x => x.OfType<Border>().Class("banner"));
        var styles = new Avalonia.Styling.Styles { other, new Avalonia.Styling.Styles { spin } };
        Motion.StopSpinners(styles);                                   // scale 1: kept
        Assert.Single(((Avalonia.Styling.Styles)styles[1]));
        var scale = Motion.Scale;
        try
        {
            Motion.Scale = 0;
            Motion.StopSpinners(styles);
            Assert.Empty((Avalonia.Styling.Styles)styles[1]);
            Assert.Same(other, styles[0]);
        }
        finally { Motion.Scale = scale; }
    });

    [Fact] // I3.2: a long press opens the whole-screen view and is not a tap; a touch closes it; a move cancels both
    public void LongPressOpensTheViewAndMoveCancels() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var home = ui.Home!;
        home.HoldTime = TimeSpan.FromMilliseconds(60);
        var current = app.Engine.Current!.Key;
        var col = home.FindControl<Control>("NextColumn")!;
        var p = Centre(win, col);
        win.MouseDown(p, MouseButton.Left);
        Wait.Until(() => ui.Viewer is not null, 5);
        win.MouseUp(p, MouseButton.Left);
        Ui.Pump();
        Assert.Same(ui.Viewer!.Content, ui.Shell.Top!.Content);
        Assert.Equal(current, app.Engine.Current!.Key);                          // not a "Next"
        var viewer = (Control)ui.Viewer.Content;
        Tap(win, viewer);
        Assert.Same(ui.Home, ui.Shell.Top!.Content);
        // A move of more than 8 starting on a thumbnail is a scroll: neither a tap nor a long press. The hold is long
        // here: a loaded machine must not let it fire before the move (the move's cancel is checked itself below).
        home.HoldTime = TimeSpan.FromSeconds(5);
        win.MouseDown(p, MouseButton.Left);
        var afterDown = home.PressForTests;
        win.MouseMove(p + new Point(0, 30));
        var afterMove = home.PressForTests;
        Assert.True(afterDown.Any, $"no press after down; viewer {ui.Viewer is not null}, top {ui.Shell.Top!.Content.GetType().Name}");
        Assert.True(afterMove.Cancelled, $"move did not cancel: {afterMove}");
        Thread.Sleep(120); Ui.Pump();
        win.MouseUp(p + new Point(0, 30), MouseButton.Left);
        Ui.Pump();
        Assert.Equal(current, app.Engine.Current!.Key);
        Assert.True(ReferenceEquals(ui.Home, ui.Shell.Top!.Content), "a view opened");
        Stop(app, win);
    });

    [Fact] // I3.3: a change by the background job while the home page is open shows at once
    public void ABackgroundChangeShowsAtOnce() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        app.MarkStartedForTests(); // the pages follow the engine as after a real start (the harness does not start them)
        var task = app.Engine.NextAsync();
        Wait.Until(() => task.IsCompleted);
        // via StatusChanged, no tap (0.3.2: the pages follow the engine at most once a second — the last change comes too)
        Wait.Until(() => ui.Home!.ShownKeys.Current == app.Engine.Current!.Key && ui.Home.ShownKeys.Next == app.Engine.PeekNext()?.Key, 5);
        Assert.Equal(app.Engine.Current!.Key, ui.Home!.ShownKeys.Current);
        Assert.Equal(app.Engine.PeekNext()?.Key, ui.Home.ShownKeys.Next);
        Stop(app, win);
    });

    [Fact] // I3.5: the theme follows the saved setting at once; "System" follows the system again
    public void TheThemeChangesWithoutARestart() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Theme = UiTheme.Dark }));
        Ui.Pump();
        Assert.Equal(ThemeVariant.Dark, Application.Current!.ActualThemeVariant);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Theme = UiTheme.Light }));
        Ui.Pump();
        Assert.Equal(ThemeVariant.Light, Application.Current!.ActualThemeVariant);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Theme = UiTheme.System }));
        Ui.Pump();
        Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);
        Stop(app, win);
    });

    [Theory] // I3.9: no "rotation" on the home page or the general settings
    [InlineData(UiLanguage.Uk)]
    [InlineData(UiLanguage.En)]
    public void NoRotationWordIsShown(UiLanguage lang) => OnPhone(dir =>
    {
        Localization.Apply(lang);
        var (app, ui, win) = Ready(dir);
        static IEnumerable<string> Texts(Control root) => root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "");
        Assert.DoesNotContain(Texts(ui.Home!), t => t.Contains("ротац", StringComparison.OrdinalIgnoreCase) || t.Contains("rotation", StringComparison.OrdinalIgnoreCase));
        ui.ShowSettings(); Ui.Pump();
        Assert.DoesNotContain(Texts(ui.Settings!), t => t.Contains("ротац", StringComparison.OrdinalIgnoreCase) || t.Contains("rotation", StringComparison.OrdinalIgnoreCase));
        Stop(app, win);
    });

    [Fact] // "Check channels: 6 h" on the settings page is applied at once as syncHours 6 (rc.10: no "Save")
    public void TheCheckPeriodIsSaved() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowSettings(); Ui.Pump();
        var s = ui.Settings!;
        s.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.UniformGrid>().First(g => g.Name == "SyncHours").Children.OfType<RadioButton>().ElementAt(2).IsChecked = true;
        Wait.Until(() => app.Engine.Settings.SyncHours == 6, 10);
        Assert.Equal(6, app.Engine.Settings.SyncHours);
        Assert.False(s.FindControl<Control>("Footer")!.IsVisible);                    // no "Save"
        Assert.NotNull(ui.Settings);                                                   // the page stays
        Assert.Contains("\"syncHours\": 6", File.ReadAllText(Path.Combine(dir, "settings.json")));
        Stop(app, win);
    });

    [Fact] // the general page keeps every channel's own source; applying it does not write one for all
    public void TheGeneralPageKeepsTheChannelsSources() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings.WithSource("vizualhub", new ChannelSource { LatestCount = 20 })));
        ui.ShowSettings(); Ui.Pump();
        var s = ui.Settings!;
        s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Targets")!.Children.OfType<RadioButton>().First().IsChecked = true;
        Wait.Until(() => app.Engine.Settings.Target == Twp.Core.Abstractions.WallpaperScreen.Home, 10);
        Assert.Equal(20, app.Engine.Settings.RuleOf("vizualhub").LatestCount);
        Assert.Equal(Twp.Core.Abstractions.WallpaperScreen.Home, app.Engine.Settings.Target);
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-i3");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                try { Localization.Apply(UiLanguage.En); body(dir.FullName); }
                finally
                {
                    TwpSettings.PlatformOrientation = orient;
                    TwpSettings.PlatformMinInterval = min;
                    Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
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
}

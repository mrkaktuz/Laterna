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
        Assert.True(home.FindControl<Control>("PausedChip")!.IsVisible);
        Tap(win, home.FindControl<Control>("CurrentThumb")!);
        Assert.False(app.Engine.IsPaused);
        Settle(ui);
        Assert.StartsWith(T.Get("player.nextAt", ("time", "")).Trim(), home.FindControl<TextBlock>("NextAtText")!.Text); // I3.8
        Stop(app, win);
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
        var task = app.Engine.NextAsync();
        Wait.Until(() => task.IsCompleted);
        Wait.Until(() => ui.Home!.ShownKeys.Current == app.Engine.Current!.Key, 5);  // via StatusChanged, no tap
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

    [Fact] // "Check channels: 6 h" on the settings page is saved as syncHours 6
    public void TheCheckPeriodIsSaved() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowSettings(); Ui.Pump();
        var s = ui.Settings!;
        s.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.UniformGrid>().First(g => g.Name == "SyncHours").Children.OfType<RadioButton>().ElementAt(2).IsChecked = true;
        s.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Wait.Until(() => ui.Settings is null, 10);
        Assert.Equal(6, app.Engine.Settings.SyncHours);
        Assert.Contains("\"syncHours\": 6", File.ReadAllText(Path.Combine(dir, "settings.json")));
        Stop(app, win);
    });

    [Fact] // the general page keeps every channel's own source; its Save does not write one for all
    public void TheGeneralPageKeepsTheChannelsSources() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings.WithSource("vizualhub", new ChannelSource { LatestCount = 20 })));
        ui.ShowSettings(); Ui.Pump();
        var s = ui.Settings!;
        s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Targets")!.Children.OfType<RadioButton>().First().IsChecked = true;
        s.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Wait.Until(() => ui.Settings is null, 10);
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

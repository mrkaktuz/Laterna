using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>Stage 3 / I7: the question before the first wallpaper of a new installation, with the real engine.</summary>
public class PhoneI7Tests
{
    private static Button Named(Control root, string name) =>
        root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);

    private static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Ui.Pump(); }

    /// <summary>A new installation (the marker) synced from a channel of six images; nothing set yet.</summary>
    private static (AppController App, PhoneUi Ui, Window Win) Asking(string dir)
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir);
        app.Engine.FirstChoiceFile = app.Host.Paths.FirstChoiceFile;
        File.WriteAllText(app.Host.Paths.FirstChoiceFile, "");
        var tg = new GalleryTelegram();
        tg.Channels["vizualhub"] = new() { Count = 6 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub" }));
        app.Engine.SetSource(tg);
        Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync, 30);
        Assert.NotNull(app.Engine.FirstCandidate);
        Assert.Null(app.Engine.Current);                                        // the sync set nothing
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        Ui.Call(ui, "ShowFirstWallpaper");
        Ui.Pump();
        return (app, ui, win);
    }

    private static void Stop(AppController app, Window win)
    {
        win.Close();
        var stop = app.DisposeAsync().AsTask();
        Wait.Until(() => stop.IsCompleted, 10);
    }

    [Fact]
    public void SetPutsThePictureOnTheChosenScreenAndEndsTheWait() => OnPhone(dir =>
    {
        var (app, ui, win) = Asking(dir);
        var first = (PhoneFirstView)ui.Shell.Top!.Content!;
        first.Update(); Ui.Pump();
        Assert.Equal(T.Get("first.set"), first.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == T.Get("first.set")).Text);
        var targets = first.GetVisualDescendants().OfType<RadioButton>().Where(r => r.GroupName == "firstTarget").ToList();
        Assert.Equal(WallpaperScreen.Both, targets.Single(r => r.IsChecked == true).Tag);   // the saved target
        targets.Single(r => (WallpaperScreen)r.Tag! == WallpaperScreen.Lock).IsChecked = true;
        Click(Named(first, "FirstOk"));
        Wait.Until(() => app.Engine.Current is not null && !first.Busy);
        Assert.False(app.Engine.AwaitingFirstChoice);
        Assert.False(File.Exists(app.Host.Paths.FirstChoiceFile));
        Assert.Equal(WallpaperScreen.Lock, new SettingsStore(app.Host.Paths.SettingsFile).Load().Target);
        Assert.Equal(T.Get("first.doneTitle"), first.PageTitle);                 // 15p
        Stop(app, win);
    });

    [Fact]
    public void NotNowGoesHomeWhereSetAsksAgain() => OnPhone(dir =>
    {
        var (app, ui, win) = Asking(dir);
        var first = (PhoneFirstView)ui.Shell.Top!.Content!;
        first.Update(); Ui.Pump();
        Click(Named(first, "FirstSettings"));                                   // "Not now"
        Assert.Same(ui.Home, ui.Shell.Top!.Content);
        var home = ui.Home!;
        home.Update(); Ui.Pump();
        Assert.Contains(home.FindControl<Control>("CurrentThumb")!.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("home.notSet"));
        var set = home.FindControl<Button>("SetNowButton")!;
        Assert.True(set.IsVisible && set.IsEnabled);
        Assert.False(home.FindControl<Control>("NextColumn")!.IsEnabled);
        Assert.False(home.FindControl<Button>("HideButton")!.IsEnabled);
        Assert.Null(app.Engine.Current);
        Click(set);
        Assert.IsType<PhoneFirstView>(ui.Shell.Top!.Content);                     // the same question
        Stop(app, win);
    });

    [Fact] // rc.10: a changed network is applied at once; "Back" asks nothing
    public void AChangedNetworkIsAppliedAtOnce() => OnPhone(dir =>
    {
        var (app, ui, win) = PhoneStateTests.Phone(dir, 360, 800);
        ui.ShowHome(); ui.ShowSettings(); Ui.Pump();
        var s = ui.Settings!;
        var nets = s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Networks")!.Children.OfType<RadioButton>().ToList();
        nets[^1].IsChecked = true;
        Wait.Until(() => app.Engine.Settings.SyncNetwork == SyncNetwork.Any, 10);
        Assert.Equal(SyncNetwork.Any, app.Engine.Settings.SyncNetwork);
        nets[0].IsChecked = true;
        Wait.Until(() => app.Engine.Settings.SyncNetwork == SyncNetwork.WifiOnly, 10);
        Assert.Equal(SyncNetwork.WifiOnly, app.Engine.Settings.SyncNetwork);
        ui.Shell.GoBack(); Ui.Pump();
        Assert.False(ui.Shell.ModalOpen);
        Assert.Null(ui.Settings);
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-i7");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                try { Localization.Apply(UiLanguage.En); body(dir.FullName); }
                finally { TwpSettings.PlatformOrientation = orient; TwpSettings.PlatformMinInterval = min; }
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

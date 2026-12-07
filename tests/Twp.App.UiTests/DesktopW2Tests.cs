using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows 0.4.0: the window's cards, "Change" as a dialog, × hides the window (the app stays in the tray).</summary>
public class DesktopW2Tests
{
    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-w2");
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

    [Fact] // The desktop card's buttons are the tray's state; the lock screen card's act on the lock screen only
    public void TheCardsDriveTheirOwnScreen() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        var screens = app.Host.Screens!;
        var view = ui.ScreensTab!;
        Click(view.HomeCard.PauseButton);
        Assert.True(screens.PlanOf(ScreenKind.Home).Paused);
        Assert.Equal(T.Get("win.tray.st.paused"), TrayController.DeskStatus(app.Engine.Status, screens)); // the tray says so
        Assert.False(screens.PlanOf(ScreenKind.Lock).Paused);
        Click(view.HomeCard.PauseButton);
        var home = screens.CurrentOf(ScreenKind.Home)!.Key;
        var go = Task.Run(() => screens.NextAsync(ScreenKind.Lock));
        Click(view.LockCard.NextButton);
        Wait.Until(() => go.IsCompleted, 10);
        Settle();
        Assert.Equal(home, screens.CurrentOf(ScreenKind.Home)!.Key);                    // the desktop did not move
        Stop(app, win);
    });

    [Fact] // "Change" is a dialog in the middle of the window, with Windows' texts
    public void ChangeIsADialog() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        ui.ScreensTab!.RaiseChange(ScreenKind.Lock);
        Settle();
        var sheet = ui.SheetForTests!;
        Assert.Contains("dialog", sheet.Classes);
        Assert.InRange(sheet.Bounds.Width, 480, 560);
        Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, sheet.VerticalAlignment);
        var texts = sheet.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains(T.Get("win.same"), texts);                                          // "Same as desktop"
        Assert.Contains(T.Get("win.intNote"), texts);                                       // one change after a sleep
        Assert.True(ui.Shell.GoBack());                                                     // Esc closes it
        Assert.False(ui.Shell.ModalOpen);
        Stop(app, win);
    });

    [Fact] // × hides the window; the app (and its timer) goes on in the tray
    public void ClosingTheWindowHidesIt() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Assert.True(win.IsVisible);
        win.Close();
        Settle();
        Assert.False(win.IsVisible);
        win.ShowUp();
        Assert.True(win.IsVisible);
        Assert.True(ui.Shell.RailShown);
        Stop(app, win);
    });

    [Fact] // a phone's shell never shows the rail, however wide
    public void APhoneKeepsTheBottomBar() => OnDesktop(dir =>
    {
        var (app, ui, win) = Ready(dir, width: 1280, height: 800);
        Settle();
        Assert.False(ui.Shell.RailShown);
        Assert.False(ui.ScreensTab!.CardsSideBySide);
        Stop(app, win);
    });

    [Fact] // The first offer — "Later" changes nothing; "Yes" puts «Нове з каналів» on the desktop every hour
    public void TheFirstOfferSetsUpTheDesktop() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var screens = app.Host.Screens!;
        Wait.Until(() => { ui.Update(); return ui.DeskOfferForTests is { IsVisible: true }; }, 20);
        Click(Find<Button>(ui.DeskOfferForTests!, "DeskOfferLater"));
        Assert.Equal(ScreenMode.None, screens.PlanOf(ScreenKind.Home).Mode);            // nothing set
        Assert.Null(TopLevel.GetTopLevel(ui.DeskOfferForTests!));                       // out of the page
        Stop(app, win);

        var (app2, ui2, win2) = DesktopW2RenderTests.Desktop(dir, 1280, 688);           // the next start: offered again
        var screens2 = app2.Host.Screens!;
        Wait.Until(() => { ui2.Update(); return ui2.DeskOfferForTests is { IsVisible: true }; }, 20);
        Click(Find<Button>(ui2.DeskOfferForTests!, "DeskOfferYes"));
        var plan = screens2.PlanOf(ScreenKind.Home);
        Assert.Equal(ScreenMode.Mixes, plan.Mode);
        Assert.Equal(60, plan.IntervalMinutes);
        var mix = app2.Host.Mixes!.Find(plan.MixIds[0])!;
        Assert.StartsWith(T.Get("mig.new"), mix.Name);                                   // "… 2" beside a portrait one of that name
        Assert.Equal(ImageOrientation.Landscape, mix.Rule!.Orientation);
        Assert.Equal(10, mix.Rule.Count);
        Assert.Equal(ScreenMode.Off, screens2.PlanOf(ScreenKind.Lock).Mode);              // the lock screen untouched (off on Windows)
        Stop(app2, win2);
    });
}

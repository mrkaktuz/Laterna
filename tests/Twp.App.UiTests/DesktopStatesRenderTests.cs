using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// Windows 0.4.0: the states of 21 not on the run's main path — a screen off / external / one picture,
/// the update banner, the slideshow note, the add-channel errors, deleting, the tiles' menus, choosing, a new mix,
/// diagnostics, "Start over", little disk space — layout checks and frames (uk at the minimum, en at a laptop's size).
/// </summary>
public class DesktopStatesRenderTests
{
    public static IEnumerable<object[]> Variants() => [["uk", "dark", 720, 560], ["en", "light", 1280, 688]];

    [Theory]
    [MemberData(nameof(Variants))]
    public void TheOtherStatesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-wsr");
        var orient = TwpSettings.PlatformOrientation;
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    var (app, ui, win) = DesktopW2RenderTests.Desktop(dir.FullName, width, height);
                    var prefix = $"win-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    void Back() { while (ui.Shell.ModalOpen && ui.Shell.GoBack()) Settle(); Settle(); }
                    void Mouse(Control c, MouseButton button = MouseButton.Left, RawInputModifiers mods = RawInputModifiers.None)
                    {
                        win.UpdateLayout();
                        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), win)!.Value;
                        win.MouseDown(p, button, mods);
                        win.MouseUp(p, button, mods);
                        Settle();
                    }
                    List<Button> Tiles(Control page) { win.UpdateLayout(); return [.. page.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tile") && b.IsEnabled)
                        .OrderBy(b => b.TranslatePoint(default, page)!.Value.Y).ThenBy(b => b.TranslatePoint(default, page)!.Value.X)]; }

                    StartScreens(app, ui);
                    var screens = app.Host.Screens!;
                    Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null && screens.CurrentOf(ScreenKind.Lock) is not null, 20);
                    var view = ui.ScreensTab!;
                    // The desktop off; the lock screen on one picture with «Повернути добірку…».
                    var home = screens.PlanOf(ScreenKind.Home);
                    screens.SetMode(ScreenKind.Home, ScreenMode.Off);
                    var one = screens.CurrentOf(ScreenKind.Lock)!;
                    var single = Task.Run(() => screens.SetSingleAsync([ScreenKind.Lock], one, WallpaperFit.Fill));
                    Wait.Until(() => single.IsCompleted, 10);
                    view.Update();
                    Check("W2d");
                    // The desktop's picture is not Laterna's.
                    screens.FollowMixes(ScreenKind.Home, home.MixIds, home.IntervalMinutes, home.Order);
                    view.HomeCard.ExternalForTests = true;
                    view.Update();
                    Check("W2e");
                    view.HomeCard.ExternalForTests = null;
                    // A new version is ready.
                    view.BannerForTests = "0.4.1-dev";
                    view.Update();
                    Check("W2g");
                    view.BannerForTests = null;
                    // Windows' slideshow chosen after Laterna's picture.
                    var back = Task.Run(() => screens.BringBackAsync(ScreenKind.Lock));
                    Wait.Until(() => back.IsCompleted, 10);
                    view.LockCard.ModeForTests = "slideshow";
                    view.Update();
                    Check("W2i");
                    view.LockCard.ModeForTests = null;
                    view.Update();

                    // adding a channel, its errors.
                    DesktopW2RenderTests.Source!.Groups.Add("somegroup");
                    ui.Shell.SwitchTab(NavTab.Channels);
                    Settle();
                    ui.ShowAddChannel();
                    Settle();
                    Check("W3c");
                    foreach (var (name, id) in new[] { ("nosuchchannel", "W3d"), ("somegroup", "W3d2") })
                    {
                        Find<TextBox>(ui.Shell, "AddChannelBox").Text = name;
                        Settle();
                        Click(Find<Button>(ui.Shell, "AddChannelOk"));
                        var err = Find<TextBlock>(ui.Shell, "AddChannelErr");
                        Wait.Until(() => { Settle(); return err.IsVisible; }, 20);
                        Check(id);
                    }
                    Back();
                    // deleting a channel (the only one: «Видалити» is off).
                    ui.ShowChannel("vizualhub");
                    Settle();
                    var page = ui.ChannelMix!;
                    Check("W3g");
                    // The right button on a tile.
                    Wait.Until(() => Tiles(page).Count >= 3, 20);
                    Mouse(Tiles(page)[0], MouseButton.Right);
                    Check("W3h");
                    Back();
                    // choosing, its menu, «Куди додати вибрані».
                    Mouse(Tiles(page)[0], mods: RawInputModifiers.Control);
                    Mouse(Tiles(page)[1], mods: RawInputModifiers.Control);
                    Check("W3i");
                    Click(Find<Button>(page, "SelectionMenu"));
                    Check("W3j");
                    Back();
                    Settle();
                    Click(Find<Button>(page, "SelectionAdd"));
                    Check("W3k");
                    Back();
                    page.Gallery.StopSelecting();
                    Settle();

                    // A new mix; W4i: a mix tile's menu; W4l: deleting the mix on the desktop.
                    ui.Shell.SwitchTab(NavTab.Mixes);
                    Settle();
                    ui.ShowNewMix(null);
                    Settle();
                    Check("W4b");
                    Back();
                    ui.ShowMix("new");
                    Settle();
                    Button MixTile() => ui.MixPage!.GetVisualDescendants().OfType<Button>().First(b => b.Name?.StartsWith("Tile_", StringComparison.Ordinal) == true);
                    Wait.Until(() => ui.MixPage!.GetVisualDescendants().OfType<Button>().Any(b => b.Name?.StartsWith("Tile_", StringComparison.Ordinal) == true), 20);
                    Mouse(MixTile(), MouseButton.Right);
                    Check("W4i");
                    Back();
                    Settle();
                    Click(Find<Button>(ui.Shell, "MixMenu"));
                    Click(Find<Button>(ui.MixMenuForTests!, "MixDelete"));
                    Check("W4l");
                    Back();

                    // diagnostics; W5d: «Почати з нуля?»; W5f: little space on the cache's disk.
                    SettingsView.FreeForTests = 512L << 20;
                    app.ShowSettings();
                    Settle();
                    ui.Settings!.ShowDiagnostics();
                    Check("W5f");
                    ui.Settings.GetVisualDescendants().OfType<ScrollViewer>().First().Offset = new Vector(0, 4000);
                    Check("W5c");
                    Click(Find<Button>(ui.Settings, "StartOver"));
                    Check("W5d");
                    Back();
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; SettingsView.FreeForTests = null; }
            });
            Assert.True(issues.Count == 0, string.Join("\n", issues));
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }
}

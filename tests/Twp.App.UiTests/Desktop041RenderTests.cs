using Avalonia.Headless;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// Windows 0.4.1: the new states — the toast of a switch, «Тека кешу» with a refusal and the gone drive, the desktop
/// menu's switch, the desktop card switched / held, the lock screen's link, an open album, the account's wait, the
/// way's preview and the picture's view — uk/en, light/dark, the smallest window, 1280×688 (1920×1032 at 150 %) and
/// 1920×1032; layout checks and frames.
/// </summary>
[Collection("TelegramWait")]
public class Desktop041RenderTests
{
    public static IEnumerable<object[]> Variants() =>
        from lang in new[] { "uk", "en" }
        from theme in new[] { "light", "dark" }
        from size in new[] { (720, 560), (1280, 688), (1920, 1032) }
        select new object[] { lang, theme, size.Item1, size.Item2 };

    private sealed class Menu : IDesktopMenu
    {
        public bool IsEnabled { get; set; } = true;
        public void SetEnabled(bool enabled, string text) => IsEnabled = enabled;
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void TheNewStatesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-r041");
        var orient = TwpSettings.PlatformOrientation;
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                TelegramWait.ResetForTests();
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    var (app, ui, win) = DesktopW2RenderTests.Desktop(dir.FullName, width, height, desktopMenu: new Menu());
                    var prefix = $"r041-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    void Back() { while (ui.Shell.ModalOpen && ui.Shell.GoBack()) Settle(); Settle(); }

                    StartScreens(app, ui);
                    var screens = app.Host.Screens!;
                    Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null && screens.CurrentOf(ScreenKind.Lock) is not null, 20);
                    var view = ui.ScreensTab!;
                    // W9k: switched to "Picture"; then held in "Slideshow"; the lock card's link (W9l) in both.
                    view.HomeCard.SwitchedForTests = "slideshow";
                    view.Update();
                    Check("W9k");
                    view.HomeCard.SwitchedForTests = null;
                    view.HomeCard.DesktopModeForTests = "spotlight";
                    view.Update();
                    Check("W9k-held");
                    view.HomeCard.DesktopModeForTests = null;
                    view.Update();

                    // The picture's view (W9a) and the way with its preview (W9c).
                    var mix = app.Host.Mixes!.Find("new")!;
                    ui.ShowMixViewer(mix, screens.PicturesOf(mix), 0);
                    Settle();
                    ui.MixView!.PointerOverForTests(true);
                    Check("W9a");
                    ui.Shell.GoBack();
                    Settle();
                    ui.ShowMix(mix.Id);
                    Settle();
                    Click(Find<Button>(ui.MixPage!, "FitRow"));
                    Find<RadioButton>(ui.SheetForTests!, "MixFit_center").IsChecked = true;
                    Check("W9c");
                    Back();
                    ui.Shell.GoBack();
                    Settle();

                    // A channel: the account's wait on its empty page first (W8e), then the link (W8d) and an open album (W8c).
                    DesktopW2RenderTests.Source!.PageErrorOnce = new FloodWaitException(2, new Exception("FLOOD_WAIT_2"));
                    ui.ShowChannel("vizualhub");
                    var page = ui.ChannelMix!;
                    Wait.For(300);
                    Check("W8e");
                    Wait.Until(() => { Settle(); return page.GetVisualDescendants().OfType<Button>().Any(b => (Avalonia.Automation.AutomationProperties.GetName(b) ?? "").StartsWith(T.Get("alb.title", ("n", "")).TrimEnd(), StringComparison.Ordinal)); }, 20);
                    Check("W8d");
                    var album = page.GetVisualDescendants().OfType<Button>().First(b => (Avalonia.Automation.AutomationProperties.GetName(b) ?? "").StartsWith(T.Get("alb.title", ("n", "")).TrimEnd(), StringComparison.Ordinal));
                    win.UpdateLayout();
                    var at = album.TranslatePoint(new Point(album.Bounds.Width / 2, album.Bounds.Height / 2), win)!.Value;
                    win.MouseDown(at, MouseButton.Left);
                    win.MouseUp(at, MouseButton.Left);
                    Settle();
                    Check("W8c");
                    page.Gallery.CloseAlbum();
                    ui.Shell.GoBack();
                    Settle();

                    // Settings: the toast of a switch (W8a), «Тека кешу» with a refusal (W9e), the drive gone (W9j).
                    app.ShowSettings();
                    Settle();
                    Find<ToggleSwitch>(ui.Settings!, "Autostart").IsChecked = true;
                    Settle();
                    Check("W8a");
                    SettingsView.PickFolderForTests = () => app.Host.Paths.CacheDir;
                    Click(Find<Button>(ui.Settings!, "CacheMove"));
                    var scroll = ui.Settings!.GetVisualDescendants().OfType<ScrollViewer>().First();
                    win.UpdateLayout();
                    scroll.Offset = new Vector(0, Math.Max(0, Find<Control>(ui.Settings!, "CacheFolderSection").TranslatePoint(default, scroll.Content as Visual ?? scroll)!.Value.Y - 40));
                    Check("W9e");
                    scroll.Offset = new Vector(0, 4000);
                    Check("W5menu");
                    Stop(app, win);
                }
                finally
                {
                    TwpSettings.PlatformOrientation = orient;
                    SettingsView.PickFolderForTests = null;
                    TelegramWait.ResetForTests();
                }
            });
            Assert.True(issues.Count == 0, string.Join("\n", issues));
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }
}

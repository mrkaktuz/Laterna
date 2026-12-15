using Twp.Core.Abstractions;
using Avalonia.Controls;
using Twp.App.Views;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// Windows 0.4.0: the window of the Windows app — the phone's pages with the rail — at the
/// minimum (720×560) and maximised (1920×1032 at 100 %, 1280×688 at 150 %), uk/en × light/dark, through the layout
/// checks; frames saved for the design check when TWP_UI_RENDERS is set.
/// </summary>
public class DesktopW2RenderTests
{
    public static IEnumerable<object[]> Variants() =>
        from lang in new[] { "uk", "en" }
        from theme in new[] { "light", "dark" }
        from size in new[] { (720, 560), (1920, 1032), (1280, 688) }
        select new object[] { lang, theme, size.Item1, size.Item2 };

    internal static bool LockBlocked;
    internal static int LockSettingsOpened;
    internal static GalleryTelegram? Source;
    internal static int SaveAsCalls;
    internal static readonly List<Uri> OpenedUrls = [];

    internal static (AppController App, PhoneUi Ui, DesktopWindow Win) Desktop(string dir, int width, int height, int count = 30, IAutoStart? autoStart = null, IDesktopMenu? desktopMenu = null)
    {
        GalleryTelegram.MakeImage();
        LockBlocked = false;
        LockSettingsOpened = 0;
        SaveAsCalls = 0;
        var app = Fakes.Controller(dir, screens: true, windowLayout: true, lockBlocked: () => LockBlocked, openLockSettings: () => LockSettingsOpened++, saveAs: (_, _, _) => { Interlocked.Increment(ref SaveAsCalls); return Task.FromResult<bool?>(null); }, autoStart: autoStart, desktopMenu: desktopMenu, openUrl: u => { lock (OpenedUrls) OpenedUrls.Add(u); });
        var tg = Source = new GalleryTelegram();
        foreach (var id in new[] { 30, 25 }) tg.Mono.Add(("vizualhub", id));
        tg.Channels["vizualhub"] = new() { Count = count };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub" }));
        app.Engine.SetSource(tg);
        var ui = new PhoneUi(app) { ChannelTourEnabled = false, HomeTourOnShow = false, TabsTourAfterFirst = false };
        app.Phone = ui;
        var win = new DesktopWindow(app, ui) { Width = width, Height = height };
        app.Window = win;
        win.Show();
        ui.ShowHome();
        return (app, ui, win);
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void TheWallpapersOfTheWindowPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-w2r");
        var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    T.DeviceKey = "app.device";
                    var (app, ui, win) = Desktop(dir.FullName, width, height);
                    var prefix = $"win-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    Assert.True(ui.Shell.RailShown);                          // the rail always, even at the minimum
                    Check("W2c");                                             // not set up yet
                    StartScreens(app, ui);
                    var screens = app.Host.Screens!;
                    Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null, 20);
                    ui.ScreensTab!.Update();
                    Check("W1a");                                             // both screens on mixes
                    Assert.Equal(width - DesktopWindow.RailForTests >= 840, ui.ScreensTab!.CardsSideBySide);
                    screens.Pause(ScreenKind.Home, true);
                    ui.ScreensTab.Update();
                    Check("W2b");
                    screens.Pause(ScreenKind.Home, false);
                    // Windows refused the lock screen's picture, then a policy forbids changing it.
                    ui.ScreensTab.LockCard.FailureForTests = (DateTimeOffset.UtcNow, "COMException 0x80070005");
                    ui.ScreensTab.Update();
                    Check("W2k");
                    Assert.True(ui.ScreensTab.LockCard.Line2.Length > 0);
                    ui.ScreensTab.LockCard.FailureForTests = null;
                    // the person chose "Windows spotlight" again after Laterna's picture: the card waits for them.
                    ui.ScreensTab.LockCard.ModeForTests = "spotlight";
                    ui.ScreensTab.Update();
                    Check("W2h");
                    Assert.True(ui.ScreensTab.LockCard.HeldByWindows);
                    ui.ScreensTab.LockCard.ModeForTests = null;
                    LockBlocked = true;
                    ui.ScreensTab.Update();
                    Check("W2j");
                    Assert.True(ui.ScreensTab.LockCard.Blocked);
                    Assert.False(ui.ScreensTab.LockCard.ChangeButton.IsEnabled);
                    LockBlocked = false;
                    ui.ScreensTab.Update();
                    app.ShowSettings();
                    Check("W5a");                                             // the settings page
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; TwpSettings.PlatformMinInterval = min; }
            });
            Assert.True(issues.Count == 0, string.Join("\n", issues));
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }
}

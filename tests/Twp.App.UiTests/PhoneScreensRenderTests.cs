using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// 0.3.0 (В4, stage 1): the "Wallpapers" tab's states (31a–31g) through the layout checks — uk/en × light/dark, 360 and
/// 412 dp; the frames are saved for the design check when TWP_UI_RENDERS is set.
/// </summary>
public class PhoneScreensRenderTests
{
    [Theory]
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheWallpapersTabPassesTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-030r");
        var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    T.DeviceKey = "app.deviceAndroid";
                    var (app, ui, win) = Ready(dir.FullName, width: width, height: height);
                    var view = ui.ScreensTab!;
                    app.Host.Screens!.MarkFirstOffered(); // C1 is opened by hand below (the first sync may be over before 31a)
                    var prefix = $"phone030-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }

                    // 31a: the first sync; 31a2: waiting for black and white.
                    view.FirstForTests = (0, 0, false);
                    view.SyncForTests = true;
                    view.Update();
                    Check("31a");
                    view.FirstForTests = (6, 1, false);
                    view.Update();
                    Check("31a2");
                    view.FirstForTests = null;
                    view.SyncForTests = null;
                    // 31b: C1 once the pictures are there.
                    Wait.Until(() => { view.Update(); return view.FirstReady && view.FirstWithLock; }, 40);
                    ui.ShowFirstChoice();
                    Check("31b");
                    Click(Find<Button>(ui.SheetForTests!, "FirstGo"));
                    var screens = app.Host.Screens!;
                    Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null && screens.CurrentOf(ScreenKind.Lock) is not null, 20);
                    view.Update();
                    // 31c: both screens with mixes; 31f3 + a status banner over them.
                    Check("31c");
                    // 31h: the tour's steps over the tab.
                    ui.ShowTabsTour(0);
                    Check("31h");
                    ui.ShowTabsTour(2);
                    Check("31h3");
                    Click(Find<Button>(ui.Shell, "TourNext"));
                    // 31i: Android's permission to install.
                    ui.ShowInstallPermissionForTests();
                    Check("31i");
                    ui.Shell.GoBack();
                    // "Not from Laterna" on the lock screen.
                    view.LockCard.ExternalForTests = true;
                    view.Update();
                    Check("31c3");
                    view.LockCard.ExternalForTests = null;
                    view.BannerForTests = "0.3.1-dev";
                    view.WaitWifiForTests = true;
                    view.SyncForTests = false;
                    view.Update();
                    Check("31f3");
                    view.SelfUpdateForTests = new ScreensView.SelfUpdate(ScreensView.SelfUpdateState.Downloading, "0.3.1-dev", 0.4);
                    view.Update();
                    Check("31f");
                    view.SelfUpdateForTests = new ScreensView.SelfUpdate(ScreensView.SelfUpdateState.Failed, "0.3.1-dev");
                    view.Update();
                    Check("31f2");
                    view.SelfUpdateForTests = null;
                    view.BannerForTests = null;
                    view.WaitWifiForTests = null;
                    view.SyncForTests = null;
                    // 31c2: paused + the lock screen like home.
                    screens.Pause(ScreenKind.Home, true);
                    _ = screens.LikeHomeAsync();
                    Wait.Until(() => screens.PlanOf(ScreenKind.Lock).Mode == ScreenMode.LikeHome, 10);
                    view.Update();
                    Check("31c2");
                    // 31d2: one picture over two mixes; 31e: an empty mix and the lock screen off.
                    screens.Pause(ScreenKind.Home, false);
                    screens.FollowMixes(ScreenKind.Home, ["new", "mono"], 60, QueueOrder.Newest);
                    screens.KeepCurrent(ScreenKind.Home, WallpaperFit.Fill);
                    view.Update();
                    Check("31d2");
                    screens.FollowMixes(ScreenKind.Home, ["favorites"], 60, QueueOrder.Random);
                    screens.SetMode(ScreenKind.Lock, ScreenMode.Off);
                    view.Update();
                    Check("31e");
                    // 31g: "Change"; 31g2: the picker.
                    ui.ShowChangeSheet(ScreenKind.Lock);
                    Check("31g");
                    Click(Find<Button>(ui.SheetForTests!, "ChangeCancel"));
                    ui.ShowChangeSheet(ScreenKind.Home);
                    Settle();
                    Click(Find<Button>(ui.SheetForTests!, "MixesField"));
                    Check("31g2");
                    Stop(app, win);
                }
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
        Assert.True(issues.Count == 0, string.Join("\n", issues.Distinct().Take(60)));
    }
}

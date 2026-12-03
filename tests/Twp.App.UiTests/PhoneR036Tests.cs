using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.3.6: «Робота у фоні» in the phone's settings, the switch that stays, a quiet check of the screens.</summary>
public class PhoneR036Tests
{
    [Theory]
    [InlineData(UiLanguage.Uk, false)]
    [InlineData(UiLanguage.Uk, true)]
    [InlineData(UiLanguage.En, false)]
    [InlineData(UiLanguage.En, true)]
    public void TheBackgroundCard(UiLanguage language, bool free) => OnPhone(language, dir =>
    {
        var asked = 0;
        var app = Fakes.Controller(dir, screens: true, batteryFree: () => free, askBattery: () => asked++);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        ui.ShowSettings();
        Settle();
        var settings = ui.Settings!;
        var card = Find<Border>(settings, "BackgroundCard");
        card.BringIntoView();
        Settle();
        Assert.Empty(LayoutChecks.Run(win));
        if (free) Find<Border>(settings, "BatteryRow");                     // allowed: nothing to tap
        else { Click(Find<Button>(settings, "BatteryRow")); Assert.Equal(1, asked); }
        var sw = Find<ToggleSwitch>(settings, "KeepAlive");
        Assert.False(sw.IsChecked);                                         // off by default
        sw.IsChecked = true;
        Wait.Until(() => { Settle(); return app.Engine.Settings.KeepAlive; }, 10);
        Stop(app, win);
        var again = Fakes.Controller(dir, screens: true);                   // after a restart of the app
        var (_, _, win2) = PhoneStateTests.Phone(dir, 360, 800, controller: again);
        Assert.True(again.Engine.Settings.KeepAlive);
        Stop(again, win2);
    });

    [Fact] // «Почати з нуля» keeps the person's switch
    public void StartingOverKeepsTheSwitch() => OnPhone(UiLanguage.En, dir =>
    {
        var app = Fakes.Controller(dir, screens: true);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { KeepAlive = true }));
        var over = ui.StartOverAsync();
        Wait.Until(() => { Settle(2); return over.IsCompleted; }, 30);
        Assert.True(over.IsCompletedSuccessfully);
        Assert.True(app.Engine.Settings.KeepAlive);
        Stop(app, win);
    });

    [Fact] // 0.3.7 (owner): a tapped «Нові шпалери» — one channel opens it, several open «Канали»; a channel gone — «Канали»
    public void ANotificationOpensTheChannel() => OnPhone(UiLanguage.En, dir =>
    {
        var (app, ui, win) = Ready(dir);
        Wait.Until(() => { Settle(2); return app.Engine.Status.LastSync is not null; }, 30);
        ui.OpenFromNotification("channel:vizualhub");
        Settle();
        Assert.Equal(NavTab.Channels, ui.Shell.Tab);
        Assert.Equal("vizualhub", ui.ChannelMix?.Channel);
        Assert.Equal(2, ui.Shell.Depth);
        ui.OpenFromNotification("channels");
        Settle();
        Assert.Equal(NavTab.Channels, ui.Shell.Tab);
        Assert.Equal(1, ui.Shell.Depth);
        ui.OpenFromNotification("channel:somethingelse");                    // not in the list (removed meanwhile)
        Settle();
        Assert.Equal(1, ui.Shell.Depth);
        ui.OpenFromNotification("wallpapers");
        Settle();
        Assert.Equal(NavTab.Wallpapers, ui.Shell.Tab);
        Stop(app, win);
    });

    [Fact] // 0.3.7 (owner): «Міняти шпалери вчасно?» after the first sync, once; «Дозволити» asks Android
    public void TheBatteryIsOfferedOnce() => OnPhone(UiLanguage.En, dir =>
    {
        var asked = 0;
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir, screens: true, batteryFree: () => false, askBattery: () => asked++);
        var tg = new GalleryTelegram();
        tg.Channels["vizualhub"] = new() { Count = 30 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub" }));
        app.Engine.SetSource(tg);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        Wait.Until(() => { ui.Update(); Settle(2); return ui.Shell.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "BatteryOffer"); }, 30);
        Assert.Empty(LayoutChecks.Run(win));
        Click(Find<Button>(ui.Shell, "BatteryYes"));
        Assert.Equal(1, asked);
        ui.Update();
        Settle();
        Assert.DoesNotContain(ui.Shell.GetVisualDescendants().OfType<Border>(), b => b.Name == "BatteryOffer");
        Stop(app, win);
        var again = Fakes.Controller(dir, screens: true, batteryFree: () => false, askBattery: () => asked++);
        again.Engine.SetSource(new GalleryTelegram { Channels = { ["vizualhub"] = new() { Count = 30 } } });
        var (_, ui2, win2) = PhoneStateTests.Phone(dir, 360, 800, controller: again);
        ui2.ShowHome();
        Wait.Until(() => { ui2.Update(); Settle(2); return again.Engine.Status.LastSync is not null; }, 30);
        Assert.DoesNotContain(ui2.Shell.GetVisualDescendants().OfType<Border>(), b => b.Name == "BatteryOffer"); // once
        Stop(again, win2);
    });

    [Fact] // 0.3.7 (QA): a notification tapped while the app was not running opens its channel once the pages are there
    public void ANotificationFromAColdStartWaitsForThePages() => OnPhone(UiLanguage.En, dir =>
    {
        var (app, ui, win) = Ready(dir);
        Wait.Until(() => { Settle(2); return app.Engine.Status.LastSync is not null; }, 30);
        app.Host.OpenRequested = null;                                       // as before the pages are made
        app.Host.RequestOpen("channel:vizualhub");
        Assert.Equal("channel:vizualhub", app.Host.PendingOpen);
        ui.RestartPagesForTests();                                          // the pages set their handler (no tour)
        Wait.Until(() => { Settle(2); return ui.ChannelMix?.Channel == "vizualhub"; }, 10);
        Assert.Null(app.Host.PendingOpen);
        Stop(app, win);
    });

    [Theory] // 0.3.7 (QA): the two cards never together; the battery's after the notifications'; both fit, light and dark
    [InlineData(UiLanguage.Uk, false)]
    [InlineData(UiLanguage.En, true)]
    public void TheCardsComeOneAfterTheOther(UiLanguage language, bool dark) => OnPhone(language, dir =>
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir, screens: true, batteryFree: () => false, askBattery: () => { },
            notificationsAllowed: () => false, askNotifications: () => { });
        var tg = new GalleryTelegram();
        tg.Channels["vizualhub"] = new() { Count = 30 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub", Theme = dark ? UiTheme.Dark : UiTheme.Light }));
        app.Engine.SetSource(tg);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        bool Has(string name) => ui.Shell.GetVisualDescendants().OfType<Border>().Any(b => b.Name == name);
        Wait.Until(() => { ui.Update(); Settle(2); return Has("NotifyOffer"); }, 30);
        Assert.False(Has("BatteryOffer"));
        Assert.Empty(LayoutChecks.Run(win));
        Click(Find<Button>(ui.Shell, "NotifyNo"));
        ui.Update();
        Settle();
        Assert.True(Has("BatteryOffer"));
        Assert.False(Has("NotifyOffer"));
        Assert.Empty(LayoutChecks.Run(win));
        Stop(app, win);
    });

    [Fact] // 0.3.7 (QA): during the tour a tapped notification goes nowhere
    public void DuringTheTourANotificationOpensNothing() => OnPhone(UiLanguage.En, dir =>
    {
        var (app, ui, win) = Ready(dir);
        Wait.Until(() => { Settle(2); return app.Engine.Status.LastSync is not null; }, 30);
        ui.RestartTour(2);
        Settle(3);
        var (tab, depth) = (ui.Shell.Tab, ui.Shell.Depth);
        ui.OpenFromNotification("channel:vizualhub");
        Settle();
        Assert.Equal((tab, depth), (ui.Shell.Tab, ui.Shell.Depth));
        Stop(app, win);
    });

    private static void OnPhone(UiLanguage language, Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-036");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                try { Localization.Apply(language); body(dir.FullName); }
                finally { Localization.Apply(UiLanguage.En); TwpSettings.PlatformOrientation = orient; TwpSettings.PlatformMinInterval = min; }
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

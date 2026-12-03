using Avalonia.Controls;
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

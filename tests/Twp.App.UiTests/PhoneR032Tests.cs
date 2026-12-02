using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.3.2 (the notes of the 0.3.1-dev run): the background download's banner, «Готую першу картинку…», the UI watchdog.</summary>
public class PhoneR032Tests
{
    [Fact] // п. 34 (HANDOFF 18.5): mobile data with "Wi-Fi only" — the first 50 came, the banner says it waits for Wi-Fi; × hides it on every tab
    public void TheBannerShowsWhatTheBackgroundDownloadWaitsFor() => OnPhone(dir =>
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir, screens: true);
        app.Engine.AutoSyncAllowedProbe = () => false;                 // mobile data
        var tg = new GalleryTelegram();
        tg.Channels["vizualhub"] = new() { Count = 120 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub", SyncNetwork = SyncNetwork.WifiOnly }));
        app.Engine.SetSource(tg);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        Wait.Until(() => { ui.Update(); Settle(2); return app.Engine.Fill.State == FillState.WaitingWifi; }, 40);
        Assert.True(app.Engine.IsReady("vizualhub"));
        ui.Update();
        Settle();
        var banner = ui.DownloadBannersForTests[NavTab.Wallpapers];
        Assert.True(banner.IsEffectivelyVisible);
        Assert.Equal(T.Get("dl.wifi"), Find<TextBlock>(banner, "DownloadLine").Text);
        Click(Find<Button>(banner, "DownloadHide"));
        Assert.False(banner.IsVisible);
        Click(Find<Button>(ui.Shell, "NavChannels"));
        ui.Update();
        Settle();
        Assert.False(ui.DownloadBannersForTests[NavTab.Channels].IsVisible); // hidden on every tab
        DownloadBanner.Hidden = false;
        Stop(app, win);
    });

    [Fact] // пп. 19, 23 (HANDOFF 18.8): a screen set up before its mix has a picture — «Готую першу картинку…», no "next at"; then its first picture by itself
    public void AScreenWaitingForItsFirstPictureSaysSo() => OnPhone(dir =>
    {
        var hold = new TaskCompletionSource();
        var (app, ui, win) = Ready(dir, holdPages: hold);
        Settle();
        var screens = app.Host.Screens!;
        var (_, mix) = app.Host.Mixes!.Create("All", new MixRule { AllChannels = true, Take = MixTake.Latest, Count = 10 }, auto: true);
        screens.FollowMixes(ScreenKind.Home, [mix!.Id], 180, QueueOrder.Random);
        ui.Update();
        Settle();
        var card = ui.ScreensTab!.HomeCard;
        Assert.True(card.Preparing);
        Assert.NotNull(Find<TextBlock>(card, "CardPreparing"));
        Assert.DoesNotContain(card.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains(T.Get("scr.nextAt", ("time", "")).Trim()) == true);
        hold.SetResult();
        Wait.Until(() => { ui.Update(); Settle(2); return screens.CurrentOf(ScreenKind.Home) is not null; }, 40);
        ui.Update();
        Settle();
        Assert.False(ui.ScreensTab!.HomeCard.Preparing);
        Stop(app, win);
    });

    [Fact] // п. 30: the UI thread blocked over the threshold — one line with how long and what was going on; a short block — none
    public void TheWatchdogTellsAFreeze() => OnPhone(_ =>
    {
        var lines = new List<string>();
        var threshold = UiWatchdog.Threshold;
        UiWatchdog.Threshold = TimeSpan.FromMilliseconds(600);
        using var dog = new UiWatchdog(() => "page TestPage", l => { lock (lines) lines.Add(l); });
        try
        {
            Thread.Sleep(300);                                               // short: nothing
            for (var i = 0; i < 30; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(50); }
            lock (lines) Assert.Empty(lines);
            Thread.Sleep(2500);                                              // a freeze
            Wait.Until(() => { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); lock (lines) return lines.Count > 0; }, 10);
            lock (lines) Assert.Matches(@"The UI did not answer for \d+[.,]\d s \(page TestPage\)\.", lines[0]);
        }
        finally { UiWatchdog.Threshold = threshold; }
    });

    [Fact] // п. 37: a channel whose update failed says so — not «Канал не знайдено», no dot on the tab
    public void AFailedChannelIsNotNotFound() => OnPhone(dir =>
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir, screens: true);
        var tg = new GalleryTelegram { PageError = new InvalidOperationException("odd") };
        tg.Channels["vizualhub"] = new() { Count = 30 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub" }));
        app.Engine.SetSource(tg);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        Wait.Until(() => app.Engine.Status.ChannelProblems.TryGetValue("vizualhub", out var p) && p == ChannelProblem.Failed, 30);
        Click(Find<Button>(ui.Shell, "NavChannels"));
        ui.Update();
        Settle();
        var texts = ui.Shell.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains(T.Get("ch.failed"), texts);
        Assert.DoesNotContain(T.Get("ch.notFound"), texts);
        Assert.False(ui.Shell.ChannelsBadgeForTests);
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-032");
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

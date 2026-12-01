using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>0.3.0 (В4, stage 1): the bottom bar with its three tabs, the "Wallpapers" tab, its cards and sheets.</summary>
public class PhoneScreensTests
{
    internal static ColorInfo Mono => new(ColorTag.Mono, new Dictionary<ColorTag, double>(), 0);

    /// <summary>A phone with the screens: one channel of 30 posts (6 portrait: 5, 10 … 30); <paramref name="mono"/> of them black and white.</summary>
    internal static (AppController App, PhoneUi Ui, Window Win) Ready(string dir, int[]? mono = null, int width = 360, int height = 800, TaskCompletionSource? holdPages = null)
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir, screens: true);
        var tg = new GalleryTelegram();
        foreach (var id in mono ?? [30, 25]) tg.Mono.Add(("vizualhub", id));
        tg.Channels["vizualhub"] = new() { Count = 30 };
        tg.HoldPages = holdPages;
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub" }));
        app.Engine.SetSource(tg);
        var (_, ui, win) = PhoneStateTests.Phone(dir, width, height, controller: app);
        ui.ShowHome();
        return (app, ui, win);
    }

    internal static void Settle(int rounds = 10) { for (var i = 0; i < rounds; i++) { Ui.Pump(); Thread.Sleep(10); } }

    internal static void Click(Button b)
    {
        Assert.True(b.IsEffectivelyEnabled, $"{b.Name} is off");
        b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle();
    }

    internal static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name) ?? throw new Xunit.Sdk.XunitException($"{name} not found");

    internal static void Stop(AppController app, Window win)
    {
        win.Close();
        var stop = app.DisposeAsync().AsTask();
        Wait.Until(() => stop.IsCompleted, 10);
    }

    /// <summary>Waits for the first sync and for the first choice to open by itself.</summary>
    internal static void FirstChoiceOpen(AppController app, PhoneUi ui)
    {
        Wait.Until(() => { ui.Update(); return ui.SheetForTests?.Name == "FirstSheet" && ui.Shell.ModalOpen; }, 40);
        Assert.Equal("FirstSheet", ui.SheetForTests?.Name);
    }

    [Fact] // Н: three tabs, each with its own stack; "Back" from a tab's root goes to "Wallpapers", from there it leaves
    public void TheTabsKeepTheirPagesAndBackGoesHome() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        app.Host.Screens!.MarkFirstOffered(); // C1 would open by itself on the way back to "Wallpapers"
        var shell = ui.Shell;
        Settle();
        Assert.True(shell.TabsOn);
        Assert.Equal(NavTab.Wallpapers, shell.Tab);
        Assert.True(shell.NavShown);
        Assert.NotNull(ui.ScreensTab);
        Click(Find<Button>(shell, "NavChannels"));
        Assert.Equal(NavTab.Channels, shell.Tab);
        ui.ShowChannel("vizualhub");
        Settle();
        Assert.Equal(2, shell.Depth);
        Assert.True(shell.NavShown);                                   // a page in a tab keeps the bar
        Click(Find<Button>(shell, "NavMixes"));
        Assert.Equal(1, shell.Depth);
        Click(Find<Button>(shell, "NavChannels"));
        Assert.Equal(2, shell.Depth);                                  // the channel's page is still there
        Assert.True(shell.GoBack());
        Assert.Equal(1, shell.Depth);
        Assert.True(shell.GoBack());                                   // the root of "Channels" → "Wallpapers"
        Assert.Equal(NavTab.Wallpapers, shell.Tab);
        Assert.False(shell.GoBack());                                  // the root of "Wallpapers" → the system closes the app
        // The settings (the gear) have no bottom bar.
        Click(Find<Button>(shell, "GearButton"));
        Assert.False(shell.NavShown);
        Assert.True(shell.GoBack());
        Assert.True(shell.NavShown);
        // A broken channel puts the dot on "Channels".
        shell.SetChannelsBadge(true);
        Assert.Equal(T.Get("nav.chansIssue"), Avalonia.Automation.AutomationProperties.GetName(Find<Button>(shell, "NavChannels")));
        Stop(app, win);
    });

    [Fact] // 31a → 31a2 → 31b: the start card waits; C1 opens by itself once with both screens; "Set" starts both
    public void TheFirstChoiceStartsBothScreens() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var view = ui.ScreensTab!;
        Settle();
        Assert.True(Find<Border>(view, "IntroCard").IsVisible);
        Assert.Equal(ScreenCard.CardState.NotSet, view.HomeCard.State);
        Assert.Equal(T.Get("scr.setup"), view.HomeCard.ChangeButton.Content);
        FirstChoiceOpen(app, ui);
        var sheet = ui.SheetForTests!;
        Assert.NotNull(sheet.GetVisualDescendants().OfType<ToggleSwitch>().FirstOrDefault(t => t.Name == "FirstLock"));
        Assert.True(app.Host.Screens!.FirstOffered);
        // Not by itself again.
        Click(Find<Button>(sheet, "FirstLater"));
        Assert.False(ui.Shell.ModalOpen);
        ui.Update();
        Settle();
        Assert.False(ui.Shell.ModalOpen);
        Assert.True(Find<Button>(view, "IntroStart").IsEffectivelyEnabled);
        Assert.True(view.FirstWithLock, $"state {view.FirstState(false)}");
        Click(Find<Button>(view, "IntroStart"));
        sheet = ui.SheetForTests!;
        Assert.True(Find<ToggleSwitch>(sheet, "FirstLock").IsChecked);
        Assert.Equal("FirstSheet", sheet.Name);
        Click(Find<Button>(sheet, "FirstGo"));
        var screens = app.Host.Screens!;
        Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null && screens.CurrentOf(ScreenKind.Lock) is not null, 20);
        Assert.Equal(["new"], screens.PlanOf(ScreenKind.Home).MixIds);
        Assert.Equal(["mono"], screens.PlanOf(ScreenKind.Lock).MixIds);
        Assert.Equal(180, screens.PlanOf(ScreenKind.Home).IntervalMinutes);
        Assert.Equal(QueueOrder.Random, screens.PlanOf(ScreenKind.Lock).Order);
        view.Update();
        Settle();
        Assert.False(Find<Border>(view, "IntroCard").IsVisible);
        Assert.Equal(ScreenCard.CardState.Mixes, view.HomeCard.State);
        Assert.Equal(T.Get("mix.new"), view.HomeCard.Line1);
        Assert.Contains(T.Every(180).Replace(' ', ' '), view.HomeCard.Line2);
        Assert.Equal(3, view.HomeCard.UpNextShown);
        Assert.Equal(3, view.LockCard.UpNextShown);                    // two black-and-white take turns: other, this, other
        Stop(app, win);
    });

    [Fact] // 31b without the lock screen: fewer than two black-and-white pictures once all is looked through
    public void WithoutBlackAndWhiteOnlyTheHomeScreenIsOffered() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir, mono: []);
        FirstChoiceOpen(app, ui);
        var sheet = ui.SheetForTests!;
        Assert.DoesNotContain(sheet.GetVisualDescendants().OfType<ToggleSwitch>(), t => t.Name == "FirstLock");
        Assert.NotNull(app.Engine.ColorOf(GalleryTelegram.Img("vizualhub", 30)));    // the colour came with the sync
        Click(Find<Button>(sheet, "FirstGo"));
        var screens = app.Host.Screens!;
        Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null, 20);
        Assert.Equal(ScreenMode.None, screens.PlanOf(ScreenKind.Lock).Mode);
        Stop(app, win);
    });

    [Fact] // 31c, 31c2, 31e, 31d: Next, pause, off, one picture and "Bring back", the picker of mixes
    public void TheCardsAndChangeWork() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        FirstChoiceOpen(app, ui);
        Click(Find<Button>(ui.SheetForTests!, "FirstGo"));
        var screens = app.Host.Screens!;
        var view = ui.ScreensTab!;
        Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null, 20);
        view.Update();
        Settle();
        var home = view.HomeCard;
        // "Next" sets what "Up next" showed first.
        var next = screens.Upcoming(ScreenKind.Home, 1)[0];
        Click(home.NextButton);
        Wait.Until(() => screens.CurrentOf(ScreenKind.Home)?.Key == next.Key, 10);
        Assert.True(home.PrevButton.IsEffectivelyEnabled);
        // Pause.
        Click(home.PauseButton);
        Assert.Equal(ScreenCard.CardState.Paused, home.State);
        Assert.Equal(T.Get("player.paused"), home.Line2);
        Click(home.PauseButton);
        Assert.Equal(ScreenCard.CardState.Mixes, home.State);
        // "Change" → the picker: "Favourites" added (empty), the order "Newest".
        Click(home.ChangeButton);
        Assert.Equal("ChangeSheet", ui.SheetForTests!.Name);
        Click(Find<Button>(ui.SheetForTests!, "MixesField"));
        Assert.Equal("PickerSheet", ui.SheetForTests!.Name);
        Find<CheckBox>(ui.SheetForTests!, "Pick_favorites").IsChecked = true;
        Settle();
        Click(Find<Button>(ui.SheetForTests!, "PickerDone"));
        Assert.Equal("ChangeSheet", ui.SheetForTests!.Name);
        Find<RadioButton>(ui.SheetForTests!, "Order_Newest").IsChecked = true;
        Settle();
        Assert.Contains(T.Get("ord.turns"), Find<TextBlock>(ui.SheetForTests!, "OrderHelp").Text);
        Click(Find<Button>(ui.SheetForTests!, "ChangeDone"));
        Wait.Until(() => screens.PlanOf(ScreenKind.Home).MixIds.Count == 2, 10);
        Assert.Equal(["new", "favorites"], screens.PlanOf(ScreenKind.Home).MixIds);
        Assert.Equal(QueueOrder.Newest, screens.PlanOf(ScreenKind.Home).Order);
        view.Update();
        Settle();
        Assert.Equal(T.Get("mix.andMore", ("name", T.Get("mix.new")), ("n", 1)), home.Line1);
        // "One picture": the picture stays; "Bring back" returns both mixes.
        Click(home.ChangeButton);
        Find<RadioButton>(ui.SheetForTests!, "What_Single").IsChecked = true;
        Settle();
        Assert.False(Find<StackPanel>(ui.SheetForTests!, "CollSection").IsVisible);
        Click(Find<Button>(ui.SheetForTests!, "ChangeDone"));
        Wait.Until(() => screens.PlanOf(ScreenKind.Home).Mode == ScreenMode.Single, 10);
        view.Update();
        Settle();
        Assert.Equal(ScreenCard.CardState.Single, home.State);
        Assert.True(home.RestoreShown);
        Assert.Equal(T.Get("src.restoreN", ("name", T.Get("mix.new")), ("n", 1)), home.RestoreText);
        Click(home.RestoreButton);
        Wait.Until(() => screens.PlanOf(ScreenKind.Home).Mode == ScreenMode.Mixes, 10);
        Assert.Equal(["new", "favorites"], screens.PlanOf(ScreenKind.Home).MixIds);
        // The lock screen: "Like home", then "Off".
        Click(view.LockCard.ChangeButton);
        Find<RadioButton>(ui.SheetForTests!, "What_LikeHome").IsChecked = true;
        Click(Find<Button>(ui.SheetForTests!, "ChangeDone"));
        Wait.Until(() => screens.PlanOf(ScreenKind.Lock).Mode == ScreenMode.LikeHome, 10);
        Wait.Until(() => screens.CurrentOf(ScreenKind.Lock)?.Key == screens.CurrentOf(ScreenKind.Home)?.Key, 10);
        view.Update();
        Settle();
        Assert.Equal(ScreenCard.CardState.LikeHome, view.LockCard.State);
        Click(view.LockCard.ChangeButton);
        Find<RadioButton>(ui.SheetForTests!, "What_Off").IsChecked = true;
        Click(Find<Button>(ui.SheetForTests!, "ChangeDone"));
        view.Update();
        Settle();
        Assert.Equal(ScreenCard.CardState.Off, view.LockCard.State);
        Assert.Equal(T.Get("src.off"), view.LockCard.Line1);
        Stop(app, win);
    });

    [Fact] // 31h: after C1 "Set", the tour of the tabs, 3 steps, once
    public void TheTourOfTheTabsFollowsTheFirstChoiceOnce() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.TabsTourAfterFirst = true;
        FirstChoiceOpen(app, ui);
        Click(Find<Button>(ui.SheetForTests!, "FirstGo"));
        Wait.Until(() => ui.TourStep == 0 && ui.Shell.ModalOpen, 10);
        Assert.Equal(0, ui.TourStep);
        Settle();
        Click(Find<Button>(ui.Shell, "TourNext"));
        Wait.Until(() => ui.TourStep == 1, 5);
        Settle();
        Click(Find<Button>(ui.Shell, "TourSkip"));
        Assert.Null(ui.TourStep);
        Assert.False(ui.Shell.ModalOpen);
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(app.Host.Paths.TourFile)!, "tour-tabs.shown")));
        ui.ShowTabsTourIfNew();                                         // not again
        Assert.Null(ui.TourStep);
        Stop(app, win);
    });

    [Fact] // review: C1 does not "burn" while another tab is open — it opens by itself when "Wallpapers" is back
    public void TheFirstChoiceWaitsForTheWallpapersTab() => OnPhone(dir =>
    {
        var hold = new TaskCompletionSource();
        var (app, ui, win) = Ready(dir, holdPages: hold);                   // the sync waits until "Channels" is open
        Click(Find<Button>(ui.Shell, "NavChannels"));
        hold.SetResult();
        Wait.Until(() => { ui.Update(); return ui.ScreensTab?.FirstReady == true; }, 40);
        ui.Update();
        Settle();
        Assert.False(app.Host.Screens!.FirstOffered);
        Assert.False(ui.Shell.ModalOpen);
        Click(Find<Button>(ui.Shell, "NavWallpapers"));
        ui.Update();
        Settle();
        Assert.Equal("FirstSheet", ui.SheetForTests?.Name);
        Assert.True(app.Host.Screens!.FirstOffered);
        Stop(app, win);
    });

    [Fact] // 31u, 31u2, 31u3: no "Wallpapers" group; "Show tips again"; the update channel in Diagnostics
    public void TheSettingsOfTheScreens() => OnPhone(dir =>
    {
        var feed = new NoReleases();
        Assert.True(Twp.Core.Update.SemVer.TryParse("0.3.0-dev", out var current));
        var updater = new Twp.Core.Update.Updater(Path.Combine(dir, "upd"), current, "android", feed, true, testBuild: false, downloads: false);
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir, screens: true, updater: updater);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        Settle();
        Click(Find<Button>(ui.Shell, "GearButton"));
        var settings = ui.Settings!;
        Settle();
        Assert.DoesNotContain(settings.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("gs.wall") && t.IsEffectivelyVisible);
        Assert.False(ui.Shell.NavShown);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(app.Host.Paths.TourFile)!, "tour-tabs.shown"), []);
        Click(Find<Button>(settings, "ShowHints"));
        Assert.Equal(T.Get("gs.hintsDone"), ui.Shell.ToastForTests);
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(app.Host.Paths.TourFile)!, "tour-tabs.shown")));
        settings.ShowDiagnostics();
        Settle();
        Assert.True(Find<RadioButton>(settings, "UpdCh_dev").IsChecked);   // the build's own
        Find<RadioButton>(settings, "UpdCh_beta").IsChecked = true;
        Settle();
        Assert.Equal(Twp.Core.Update.ReleaseChannel.Beta, updater.Channel);
        Assert.Equal(T.Get("set.updChDone", ("channel", T.Get("set.updCh.beta"))), ui.Shell.ToastForTests);
        Wait.Until(() => feed.Calls > 0, 10);                               // checked at once
        Find<RadioButton>(settings, "UpdCh_dev").IsChecked = true;
        Settle();
        Assert.Equal(Twp.Core.Update.ReleaseChannel.Dev, updater.Channel);
        Stop(app, win);
    });

    private sealed class NoReleases : Twp.Core.Update.IReleaseFeed
    {
        public int Calls;
        public Task<IReadOnlyList<Twp.Core.Update.ReleaseInfo>> GetReleasesAsync(CancellationToken ct)
        { Interlocked.Increment(ref Calls); return Task.FromResult<IReadOnlyList<Twp.Core.Update.ReleaseInfo>>([]); }
        public Task DownloadAsync(Twp.Core.Update.ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact] // 31g2: one to five mixes; the last tick cannot go
    public void ThePickerKeepsOneToFive() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var mixes = app.Host.Mixes!;
        for (var i = 0; i < 4; i++) Assert.Equal(MixError.None, mixes.Create($"Mix {i}", null, auto: false).Error);
        Settle();
        ui.ShowChangeSheet(ScreenKind.Home);
        Settle();
        Click(Find<Button>(ui.SheetForTests!, "MixesField"));
        var sheet = ui.SheetForTests!;
        Find<CheckBox>(sheet, "Pick_new").IsChecked = false;                // the only tick stays (Accent, not greyed)
        Settle(1);
        Assert.True(Find<CheckBox>(sheet, "Pick_new").IsChecked);
        Assert.True(Find<CheckBox>(sheet, "Pick_new").IsEnabled);
        var boxes = sheet.GetVisualDescendants().OfType<CheckBox>().ToList();
        Assert.Equal(7, boxes.Count);
        foreach (var b in boxes.Where(b => b.Name != "Pick_new").Take(4)) { b.IsChecked = true; Settle(1); }
        Assert.False(boxes.Last().IsEnabled);                              // a sixth: no
        Assert.True(Find<CheckBox>(sheet, "Pick_new").IsEnabled);
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-030");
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

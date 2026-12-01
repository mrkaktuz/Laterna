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

    /// <summary>
    /// 0.3.1 (C1 is gone): what 0.3.0's first choice did — after the first sync, «Нове з каналів» on the home screen and
    /// «Чорно-білі» on the lock screen (when two are labelled), every 3 hours, random; each shows its first picture.
    /// </summary>
    internal static void StartScreens(AppController app, PhoneUi ui, bool withLock = true)
    {
        var screens = app.Host.Screens!;
        var mixes = app.Host.Mixes!;
        int Ready(string id) => mixes.Find(id) is { } m ? screens.PicturesOf(m).Count(i => app.Engine.PathOf(i) is not null) : 0;
        Wait.Until(() => { ui.Update(); return Ready("new") > 0 && (!withLock || Ready("mono") >= 2); }, 40);
        screens.FollowMixes(ScreenKind.Home, ["new"], 180, QueueOrder.Random);
        if (withLock) screens.FollowMixes(ScreenKind.Lock, ["mono"], 180, QueueOrder.Random);
        var go = Task.Run(async () => { await screens.NextAsync(ScreenKind.Home); if (withLock) await screens.NextAsync(ScreenKind.Lock); });
        Wait.Until(() => go.IsCompleted, 20);
        ui.Update();
        Settle();
    }

    [Fact] // Н: three tabs, each with its own stack; "Back" from a tab's root goes to "Wallpapers", from there it leaves
    public void TheTabsKeepTheirPagesAndBackGoesHome() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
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

    [Fact] // 31c, 31c2, 31e, 31d: Next, pause, off, one picture and "Bring back", the picker of mixes
    public void TheCardsAndChangeWork() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        StartScreens(app, ui);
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
        Assert.Equal(T.Get("mix.andMore", ("name", T.Get("mig.new")), ("n", 1)), home.Line1);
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
        Assert.Equal(T.Get("src.restoreN", ("name", T.Get("mig.new")), ("n", 1)), home.RestoreText);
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
        Click(Find<Button>(settings, "ShowHints"));
        Assert.Equal(T.Get("gs.hintsDone"), ui.Shell.ToastForTests);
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
        app.Host.Screens!.FollowMixes(ScreenKind.Home, ["new"], 180, QueueOrder.Random); // 0.3.1: a screen never set up starts with none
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

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.3.1: the first load and the tour of a new install — the whole path, wrong forms, a restart.</summary>
public class PhoneTour31Tests : IDisposable
{
    // The tour follows the platform's orientation — these are a phone's (portrait), as the Android head
    // sets it; a tablet's test sets landscape itself. The UI tests run one at a time (one collection).
    private readonly ImageOrientation _platform = TwpSettings.PlatformOrientation;

    public PhoneTour31Tests() => TwpSettings.PlatformOrientation = ImageOrientation.Portrait;

    public void Dispose()
    {
        TwpSettings.PlatformOrientation = _platform;
        GC.SuppressFinalize(this);
    }

    private const string A = "asichakdesign", B = "wallpapers";

    /// <summary>A new install (no mixes, the new-install marker), two channels of 30 posts (6 portrait), the tour on.</summary>
    private static (AppController App, PhoneUi Ui, Window Win, GalleryTelegram Tg) NewInstall(string dir, bool vizualhub = true, TaskCompletionSource? hold = null)
    {
        GalleryTelegram.MakeImage();
        PhoneUi.FirstLoadAtLeastSeconds = 0;
        var paths = new AppPaths(dir);
        paths.EnsureCreated();
        File.WriteAllText(paths.MixesFile, """{"version":1,"mixes":[]}""");
        File.WriteAllBytes(paths.FirstChoiceFile, []);
        var app = Fakes.Controller(dir, screens: true);
        var tg = new GalleryTelegram();
        foreach (var c in new[] { A, B, TwpSettings.TourChannel }) tg.Channels[c] = new() { Count = 30 };
        if (!vizualhub) tg.Channels.Remove(TwpSettings.TourChannel);
        tg.HoldPages = hold;
        foreach (var c in new[] { A, B }) foreach (var id in new[] { 30, 25 }) tg.Mono.Add((c, id));
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [A, B], Channel = A }));
        app.Engine.SetSource(tg);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        Settle();
        return (app, ui, win, tg);
    }

    private static Button TourButton(PhoneUi ui, string name) =>
        ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"{name} not in the tour: step {ui.Tour31Step}, target {ui.Tour31Target?.Name}, layer {ui.Shell.TourLayer.IsVisible}/{ui.Shell.TourLayer.Children.Count}, "
            + $"texts [{string.Join(" | ", ui.Shell.TourLayer.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))}], modal {ui.Shell.ModalOpen} {ui.SheetForTests?.Name}, "
            + "");

    private static void Tick(PhoneUi ui, Func<bool> until, int seconds = 20) => Wait.Until(() => { ui.Update(); Settle(2); return until(); }, seconds);

    private static void Step1(AppController app, PhoneUi ui, bool wrongFirst = false)
    {
        Tick(ui, () => ui.Tour31Target?.Name == "NavChannels");
        Click(Find<Button>(ui.Shell, "NavChannels"));
        Tick(ui, () => ui.Tour31Target?.Name == "ChannelAdd");
        Click(Find<Button>(ui.Shell, "ChannelAdd"));
        Tick(ui, () => ui.Tour31Target?.Name == "AddChannelOk");
        var box = Find<TextBox>(ui.Shell, "AddChannelBox");
        if (wrongFirst)
        {
            box.Text = "somethingelse";
            Settle();
            Click(Find<Button>(ui.Shell, "AddChannelOk"));
            Assert.Equal(T.Get("tr.s1Bad"), Find<TextBlock>(ui.Shell, "AddChannelErr").Text);
            Assert.DoesNotContain("somethingelse", app.Engine.Settings.AllChannels);
        }
        box.Text = TwpSettings.TourChannel;
        Settle();
        Click(Find<Button>(ui.Shell, "AddChannelOk"));
        Tick(ui, () => app.Engine.Settings.AllChannels.Contains(TwpSettings.TourChannel) && ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"));
        Click(TourButton(ui, "TourMain"));                                  // «Далі»
        Tick(ui, () => ui.Tour31Step == 2);
    }

    private static MixRule Bw(int count = 5) => new()
    {
        AllChannels = true, Take = MixTake.Latest, Count = count, Orientation = ImageOrientation.Portrait, Colors = [ColorTag.Mono],
        PerChannel = new(StringComparer.OrdinalIgnoreCase) { [B] = new ChannelSource { Off = true } },
    };

    private static MixRule Land() { var r = Bw(); r.Orientation = ImageOrientation.Landscape; return r; }

    private static void Step2(AppController app, PhoneUi ui, bool wrongFirst = false)
    {
        Tick(ui, () => ui.Tour31Target?.Name == "NavMixes");
        Click(Find<Button>(ui.Shell, "NavMixes"));
        Tick(ui, () => ui.Tour31Target?.Name == "MixAdd");
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Assert.Equal(T.Get("tr.nameBw"), Find<TextBox>(ui.SheetForTests!, "NewMixName").Text);   // the tour filled the name in
        if (wrongFirst)
        {
            // 0.3.5 (a tester's note): the wrong kind — its own error, gone on the next card.
            Find<RadioButton>(ui.SheetForTests!, "NewMixEmpty").IsChecked = true;
            Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));
            Assert.Equal(T.Get("tr.e.kindNew"), ui.Tour31Error);
            Find<RadioButton>(ui.SheetForTests!, "NewMixRule").IsChecked = true;
        }
        Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));
        Tick(ui, () => ui.RulePage is not null && ui.Tour31Target?.Name == "RuleCreate");
        if (wrongFirst) Assert.Null(ui.Tour31Error);
        if (wrongFirst)
        {
            foreach (var (rule, error) in new[] { (Bw(4), "tr.e.n5"), (Land(), "tr.e.port") })
            {
                ui.RulePage!.SetForTests(rule);
                Click(Find<Button>(ui.Shell, "RuleCreate"));
                Assert.Equal(T.Get(error), ui.Tour31Error);
                Assert.Empty(app.Host.Mixes!.All);                           // nothing was made
            }
            var two = Bw();
            two.PerChannel![A] = new ChannelSource { Off = true };
            ui.RulePage!.SetForTests(two);
            Click(Find<Button>(ui.Shell, "RuleCreate"));
            Assert.Equal(T.Get("tr.e.skip2", ("n", 2)), ui.Tour31Error);
            Assert.Equal(2, ui.Tour31Step);
        }
        ui.RulePage!.SetForTests(Bw());
        Click(Find<Button>(ui.Shell, "RuleCreate"));
        Tick(ui, () => ui.Tour31Step == 3);
        Assert.Single(app.Host.Mixes!.All);
    }

    [Fact] // A tablet's tour asks for landscape — step 2 «Горизонтальні», step 3 landscape from any channel
    public void ATabletsTourAsksForLandscape() => OnPhone(dir =>
    {
        TwpSettings.PlatformOrientation = ImageOrientation.Landscape;      // a tablet (restored by Dispose)
        var (app, ui, win, tg) = NewInstall(dir);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"), 40);
        Click(TourButton(ui, "TourMain"));
        Tick(ui, () => ui.Tour31Step == 1);
        Step1(app, ui);
        // Step 2: «Вертикальні» is the wrong one now, with the tablet's text; «Горизонтальні» goes on.
        Tick(ui, () => ui.Tour31Target?.Name == "NavMixes");
        Click(Find<Button>(ui.Shell, "NavMixes"));
        Tick(ui, () => ui.Tour31Target?.Name == "MixAdd");
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));
        Tick(ui, () => ui.RulePage is not null && ui.Tour31Target?.Name == "RuleCreate");
        Assert.Equal(ImageOrientation.Landscape, ui.RulePage!.Current.Orientation);     // A new rule — the platform's
        ui.RulePage!.SetForTests(Bw());
        Click(Find<Button>(ui.Shell, "RuleCreate"));
        Assert.Equal(T.Get("tr.e.land"), ui.Tour31Error);
        Assert.Empty(app.Host.Mixes!.All);
        ui.RulePage!.SetForTests(Land());
        Click(Find<Button>(ui.Shell, "RuleCreate"));
        Tick(ui, () => ui.Tour31Step == 3);
        // Step 3: a portrait one is the wrong one; three landscape from one channel are enough (the starting channels have
        // few landscape pictures — CI 04.12, the tour's risk in the plan).
        Tick(ui, () => ui.Tour31Target?.Name is "NavMixes" or "MixAdd");
        Click(Find<Button>(ui.Shell, "NavMixes"));
        Tick(ui, () => ui.Tour31Target?.Name == "MixAdd");
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));
        Tick(ui, () => ui.PickPage is not null && ui.Tour31Target?.Name == "PickDone");
        Assert.Contains(ui.Shell.TourLayer.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith(T.Get("tr.s3c1"), StringComparison.Ordinal) == true);
        ui.PickPage!.PickForTests([.. new[] { 1, 2, 3 }.Select(i => GalleryTelegram.Img(A, i)), GalleryTelegram.Img(A, 5)]);
        Click(Find<Button>(ui.Shell, "PickDone"));
        Assert.Equal(T.Get("tr.e.pickPort", ("n", 1)), ui.Tour31Error);
        var pick = ui.PickPage!;
        ui.Shell.Close(ui.Shell.Top!);
        Tick(ui, () => ui.Tour31Target?.Name is "NavMixes" or "MixAdd");
        Click(Find<Button>(ui.Shell, "NavMixes"));
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));
        Tick(ui, () => ui.PickPage is not null && ui.PickPage != pick);
        ui.PickPage!.PickForTests([.. new[] { 1, 2, 3 }.Select(i => GalleryTelegram.Img(A, i))]);
        Click(Find<Button>(ui.Shell, "PickDone"));
        Tick(ui, () => ui.Tour31Step == 4);
        win.Close();
    });

    [Fact] // The first load without the bar; the tour 1 → 6 by its targets only; wrong forms save nothing
    public void TheTourLeadsThroughTheWholeApp() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = NewInstall(dir);
        Assert.Equal(0, ui.Tour31Step);
        Assert.False(ui.Shell.NavShown);                                    // no bar, no gear, no buttons
        Assert.DoesNotContain(ui.Shell.GetVisualDescendants().OfType<Button>(), b => b.Name == "GearButton" && b.IsEffectivelyVisible);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"), 40);
        Assert.False(ui.Shell.NavShown);
        // the tour's buttons have the app's styles (a card measured before it was in the tree had none).
        var start = TourButton(ui, "TourMain");
        Settle();
        Assert.True(ui.Shell.TryFindResource("Accent", ui.Shell.ActualThemeVariant, out var accent));
        Assert.Equal(((Avalonia.Media.ISolidColorBrush)accent!).Color, ((Avalonia.Media.ISolidColorBrush)start.Background!).Color);
        Click(TourButton(ui, "TourMain"));                                  // «Почати»
        Tick(ui, () => ui.Tour31Step == 1);
        Assert.True(ui.Shell.NavShown);                                     // the bar from step 1 (only the target works)
        Step1(app, ui, wrongFirst: true);
        Step2(app, ui, wrongFirst: true);

        // Step 3: «Вибрані» — picked pictures, ≥ 3 from ≥ 2 channels, all portrait.
        Tick(ui, () => ui.Tour31Target?.Name is "NavMixes" or "MixAdd");
        Click(Find<Button>(ui.Shell, "NavMixes"));
        Tick(ui, () => ui.Tour31Target?.Name == "MixAdd");
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Assert.Equal(T.Get("tr.namePick"), Find<TextBox>(ui.SheetForTests!, "NewMixName").Text);
        Assert.True(Find<RadioButton>(ui.SheetForTests!, "NewMixEmpty").IsChecked);
        Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));
        Tick(ui, () => ui.PickPage is not null && ui.Tour31Target?.Name == "PickDone");
        var portraitA = new[] { 5, 10 }.Select(i => GalleryTelegram.Img(A, i)).ToList();
        ui.PickPage!.PickForTests(portraitA);
        Click(Find<Button>(ui.Shell, "PickDone"));
        Assert.Equal(T.Get("tr.e.pick3", ("n", 2)), ui.Tour31Error);          // two: not yet
        ui.PickPage!.PickForTests([GalleryTelegram.Img(A, 15)]);
        Click(Find<Button>(ui.Shell, "PickDone"));
        Assert.Equal(T.Get("tr.e.pick2"), ui.Tour31Error);                  // all from one channel
        ui.PickPage!.PickForTests([GalleryTelegram.Img(B, 1)]);             // a landscape one
        Click(Find<Button>(ui.Shell, "PickDone"));
        Assert.Equal(T.Get("tr.e.pickLand", ("n", 1)), ui.Tour31Error);
        Assert.Single(app.Host.Mixes!.All);
        var pick = ui.PickPage!;
        ui.Shell.Close(ui.Shell.Top!);                                      // start again cleanly: the tour leads back
        Tick(ui, () => ui.Tour31Target?.Name is "NavMixes" or "MixAdd");
        Click(Find<Button>(ui.Shell, "NavMixes"));
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));
        Tick(ui, () => ui.PickPage is not null && ui.PickPage != pick);
        ui.PickPage!.PickForTests([.. portraitA, GalleryTelegram.Img(B, 5)]);
        Click(Find<Button>(ui.Shell, "PickDone"));
        Tick(ui, () => ui.Tour31Step == 4);
        var picked = app.Host.Mixes!.All.Single(m => !m.Auto);

        // Step 4: «Вписати» for «Вибрані».
        Tick(ui, () => ui.Tour31Target?.Name == "FitRow");
        Click(Find<Button>(ui.Shell, "FitRow"));
        Tick(ui, () => ui.Tour31Target?.Name == "MixFit_fit");
        Find<RadioButton>(ui.SheetForTests!, "MixFit_fit").IsChecked = true;
        Tick(ui, () => ui.Tour31Step == 5);

        // Step 5: home — «Вибрані»; lock — «Чорно-білі» with another order and interval.
        Click(Find<Button>(ui.Shell, "NavWallpapers"));
        Tick(ui, () => ui.Tour31Target == ui.ScreensTab?.HomeCard.ChangeButton);
        Click(ui.ScreensTab!.HomeCard.ChangeButton);
        Assert.Equal(ScreenKind.Home, ui.ChangeOpen!.Value.Screen);
        void Change(ScreenKind s, string mix, QueueOrder order, int minutes)
        {
            ui.Shell.GoBack();                                              // the sheet made again with the choice (as the picker would)
            ui.ShowChangeSheetForTests(s, ScreenMode.Mixes, [mix], order, minutes);
            Settle();
            Click(Find<Button>(ui.SheetForTests!, "ChangeDone"));
        }
        Change(ScreenKind.Home, picked.Id, QueueOrder.Random, 60);
        Tick(ui, () => ui.Tour31Target == ui.ScreensTab?.LockCard.ChangeButton);
        Click(ui.ScreensTab!.LockCard.ChangeButton);
        Change(ScreenKind.Lock, picked.Id, QueueOrder.Newest, 180);
        Assert.Equal(T.Get("tr.e.tourMix", ("name", app.Host.Mixes!.All.Single(m => m.Auto).Name)), ui.Tour31Error); // home's mix: not saved
        Assert.NotEqual(ScreenMode.Mixes, app.Host.Screens!.PlanOf(ScreenKind.Lock).Mode);
        var bw = app.Host.Mixes!.All.Single(m => m.Auto).Id;
        Change(ScreenKind.Lock, bw, QueueOrder.Random, 180);
        Assert.Equal(T.Get("tr.e.sameOrd"), ui.Tour31Error);
        Change(ScreenKind.Lock, bw, QueueOrder.Newest, 180);
        Tick(ui, () => ui.Tour31Step == 6);

        // Step 6: the end — the bar and the gear.
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"));
        Click(TourButton(ui, "TourMain"));
        Tick(ui, () => ui.Tour31Step is null);
        Assert.True(ui.Shell.NavShown);
        Assert.Contains(ui.Shell.GetVisualDescendants().OfType<Button>(), b => b.Name == "GearButton" && b.IsEffectivelyVisible);
        var screens = app.Host.Screens!;
        Assert.NotEqual(screens.PlanOf(ScreenKind.Home).IntervalMinutes, screens.PlanOf(ScreenKind.Lock).IntervalMinutes);
        Assert.NotEqual(screens.PlanOf(ScreenKind.Home).Order, screens.PlanOf(ScreenKind.Lock).Order);
        Assert.False(File.Exists(Path.Combine(app.Host.Paths.Root, "tour-031.json")));
        Stop(app, win);
    });

    [Fact] // closed after step 2 → the next start goes on with step 3; the channel and «Чорно-білі» stay
    public void ARestartGoesOnFromTheStep() => OnPhone(dir =>
    {
        var (app, ui, win, _) = NewInstall(dir);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"), 40);
        Click(TourButton(ui, "TourMain"));
        Step1(app, ui);
        Step2(app, ui);
        Stop(app, win);
        var app2 = Fakes.Controller(dir, screens: true);
        var (_, ui2, win2) = PhoneStateTests.Phone(dir, 360, 800, controller: app2);
        ui2.ShowHome();
        Settle();
        Assert.Equal(3, ui2.Tour31Step);
        Assert.Contains(TwpSettings.TourChannel, app2.Engine.Settings.AllChannels);
        Assert.Single(app2.Host.Mixes!.All);
        Stop(app2, win2);
    });

    [Fact] // 0.3.5: a repeat tour does not count the mixes made before — step 2 is not skipped
    public void ARepeatTourMakesItsOwnMixes() => OnPhone(dir =>
    {
        var (app, ui, win, _) = NewInstall(dir);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"), 40);
        Click(TourButton(ui, "TourMain"));
        Step1(app, ui);
        Step2(app, ui);
        Assert.Equal(3, ui.Tour31Step);
        ui.Shell.SwitchTab(NavTab.Wallpapers);
        ui.Shell.PopToRoot();
        ui.RestartTour(2);
        Tick(ui, () => ui.Tour31Target?.Name is "NavMixes" or "MixAdd");
        Assert.Equal(2, ui.Tour31Step);                                     // «Чорно-білі» of the first tour does not count
        Stop(app, win);
        var app2 = Fakes.Controller(dir, screens: true);                    // and after a restart of the app
        var (_, ui2, win2) = PhoneStateTests.Phone(dir, 360, 800, controller: app2);
        ui2.ShowHome();
        Tick(ui2, () => ui2.Tour31Target?.Name is "NavMixes" or "MixAdd");
        Assert.Equal(2, ui2.Tour31Step);
        Click(Find<Button>(ui2.Shell, "NavMixes"));
        Tick(ui2, () => ui2.Tour31Target?.Name == "MixAdd");
        Click(Find<Button>(ui2.Shell, "MixAdd"));
        Assert.Equal(T.Get("tr.nameBw") + " 2", Find<TextBox>(ui2.SheetForTests!, "NewMixName").Text);
        Stop(app2, win2);
    });

    [Fact] // @vizualhub not found → «Пропустити цей крок»; «Пропустити тур» asks and says where to take it again
    public void AStepAndTheWholeTourCanBeSkipped() => OnPhone(dir =>
    {
        var (app, ui, win, _) = NewInstall(dir, vizualhub: false);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"), 40);
        Click(TourButton(ui, "TourMain"));
        Tick(ui, () => ui.Tour31Target?.Name == "NavChannels");
        Click(Find<Button>(ui.Shell, "NavChannels"));
        Click(Find<Button>(ui.Shell, "ChannelAdd"));
        Find<TextBox>(ui.Shell, "AddChannelBox").Text = TwpSettings.TourChannel;
        Settle();
        Click(Find<Button>(ui.Shell, "AddChannelOk"));
        Tick(ui, () => ui.Tour31Card?.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains(T.Get("tr.s1Gone")) == true) == true);
        Click(TourButton(ui, "TourMain"));                                  // «Пропустити цей крок»
        Tick(ui, () => ui.Tour31Step == 2);
        ui.Shell.GoBack();                                                  // the add sheet closes
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourSkipAll"));
        Click(TourButton(ui, "TourSkipAll"));
        Click(TourButton(ui, "TourSecond"));                                // «Повернутися до туру»
        Assert.Equal(2, ui.Tour31Step);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourSkipAll"));
        Click(TourButton(ui, "TourSkipAll"));
        Click(TourButton(ui, "TourMain"));                                  // «Розберуся без туру»
        Assert.Contains(ui.Tour31Card!.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("tr.againT"));
        Click(TourButton(ui, "TourMain"));
        Tick(ui, () => ui.Tour31Step is null);
        Assert.True(ui.Shell.NavShown);
        Stop(app, win);
    });

    [Fact] // The first load follows the sync — offline shows «Немає зв'язку» with «Спробувати знову» and «Вийти з Telegram»
    public void TheFirstLoadShowsAnError() => OnPhone(dir =>
    {
        var hold = new TaskCompletionSource();
        var (app, ui, win, _) = NewInstall(dir, hold: hold);
        Tick(ui, () => ui.Tour31Card?.Name == "FirstLoad");
        Assert.DoesNotContain(ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>(), b => b.Name == "FirstRetry");
        app.Engine.OnNetworkChanged(false);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "FirstRetry"));
        Assert.Contains(ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>(), b => b.Name == "FirstLogout");
        Assert.Contains(ui.Shell.TourLayer.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("fl.offT"));
        Assert.False(ui.Shell.NavShown);
        app.Engine.OnNetworkChanged(true);
        hold.SetResult();
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"), 40); // one channel read: the start
        Stop(app, win);
    });

    [Fact] // 0.3.2: «Пропустити тур» is whole; skipping a new install's tour adds @vizualhub; again — not
    public void SkippingANewInstallsTourAddsItsChannel() => OnPhone(dir =>
    {
        var (app, ui, win, _) = NewInstall(dir);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourSecond"), 40);
        var skip = TourButton(ui, "TourSecond");
        Settle();
        Assert.True(skip.Bounds.Width > 200, $"«Пропустити тур» is {skip.Bounds.Width} wide");
        Assert.Equal(T.Get("tr.skipAll"), skip.Content);
        Click(skip);
        Click(TourButton(ui, "TourMain"));                                  // «Розберуся без туру»
        Click(TourButton(ui, "TourMain"));                                  // «Гаразд»
        Tick(ui, () => ui.Tour31Step is null);
        Assert.Contains(TwpSettings.TourChannel, app.Engine.Settings.AllChannels);
        Assert.Equal(1, app.Engine.Settings.AllChannels.Count(c => c == TwpSettings.TourChannel));
        // 0.3.3: the two more channels are offered once — «Додати обидва» adds them.
        Tick(ui, () => ui.Shell.ModalOpen);
        Click(Find<Button>(ui.Shell, "QuestionOk"));
        Assert.All(TwpSettings.SuggestedChannels, c => Assert.Contains(c, app.Engine.Settings.AllChannels));
        // «Пройти тур знову», skipped: nothing added (the channel removed first).
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [A, B] }));
        ui.RestartTour(1);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourSkipAll"));
        Click(TourButton(ui, "TourSkipAll"));
        Click(TourButton(ui, "TourMain"));
        Click(TourButton(ui, "TourMain"));
        Tick(ui, () => ui.Tour31Step is null);
        Assert.DoesNotContain(TwpSettings.TourChannel, app.Engine.Settings.AllChannels);
        Stop(app, win);
    });

    [Fact] // 0.3.2: «what and why» first; over a sheet the card is at the top, open, and covers nothing of it; no keyboard
    public void TheCardOverASheetCoversNothingAndSaysWhy() => OnPhone(dir =>
    {
        var (app, ui, win, _) = NewInstall(dir);
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourMain"), 40);
        Click(TourButton(ui, "TourMain"));
        Tick(ui, () => ui.Tour31Target?.Name == "NavChannels");
        Assert.Contains(ui.Tour31Card!.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "TourWhy" && t.Text == T.Get("tr.s1W"));
        Assert.Contains(ui.Tour31Card!.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("tr.s1T"));
        Step1(app, ui);
        Tick(ui, () => ui.Tour31Target?.Name == "NavMixes");
        Assert.Contains(ui.Tour31Card!.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "TourWhy" && t.Text == T.Get("tr.s2W"));
        Click(Find<Button>(ui.Shell, "NavMixes"));
        Tick(ui, () => ui.Tour31Target?.Name == "MixAdd");
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Tick(ui, () => ui.Tour31Target?.Name == "NewMixGo");
        Settle(20);
        ui.Update();
        Settle(10);
        Assert.False(ui.NewMixNameForTests!.IsFocused);                    // no keyboard over «Що брати»
        var sheet = ui.SheetForTests!;
        var card = ui.Tour31Card!;
        var cardBox = new Avalonia.Rect(card.Bounds.Size).TransformToAABB(card.TransformToVisual(ui.Shell)!.Value);
        var sheetBox = new Avalonia.Rect(sheet.Bounds.Size).TransformToAABB(sheet.TransformToVisual(ui.Shell)!.Value);
        Assert.True(cardBox.Bottom <= sheetBox.Top + 0.5, $"card {cardBox}, sheet {sheetBox}");
        Assert.Contains(card.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "TourText" && t.Text == T.Get("tr.s2c", ("button", T.Get("new.next"))));
        Assert.DoesNotContain(card.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains('{') == true);
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-031");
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

    [Fact] // 0.4.8: a new install's tour skipped, copies in «Збережене» — they are offered first (their list); «Не зараз» — the channels
    public void ANewInstallOffersItsBackupsAfterTheTour() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = NewInstall(dir);
        tg.Saved.Add((new Twp.Core.Backups.SavedFile(77, DateTimeOffset.UtcNow.AddDays(-1), "#laterna_backup\nДе: Test Phone 7", "laterna-backup-1.ltrn", 100, 7077), [1]));
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourSecond"), 40);
        Click(TourButton(ui, "TourSecond"));
        Click(TourButton(ui, "TourMain"));                                  // «Розберуся без туру»
        Click(TourButton(ui, "TourMain"));                                  // «Гаразд»
        Tick(ui, () => ui.Tour31Step is null);
        Tick(ui, () => ui.Shell.ModalOpen);
        Assert.True(ui.BackupsOfferedForTests);
        Assert.Contains(ui.Shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("bk.foundT"));
        Assert.Contains(ui.Shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Test Phone 7", StringComparison.Ordinal) == true);
        Click(Find<Button>(ui.Shell, "QuestionOk"));                         // «Переглянути копії»
        Tick(ui, () => ui.BackupsListForTests is { Children.Count: > 0 });
        Assert.Contains(ui.BackupsListForTests!.Children.OfType<Button>(), b => b.Name == "Backup_77");
        Assert.DoesNotContain(ui.Shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("sug.title")); // not offered over it
        Stop(app, win);
    });

    [Fact] // 0.4.8: «Не зараз» on the copies — the suggested channels come as before
    public void NotNowOnTheBackupsLeadsToTheChannels() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = NewInstall(dir);
        tg.Saved.Add((new Twp.Core.Backups.SavedFile(78, DateTimeOffset.UtcNow, "#laterna_backup\nДе: Windows", "laterna-backup-2.ltrn", 100, 7078), [1]));
        Tick(ui, () => ui.Shell.TourLayer.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "TourSecond"), 40);
        Click(TourButton(ui, "TourSecond"));
        Click(TourButton(ui, "TourMain"));
        Click(TourButton(ui, "TourMain"));
        Tick(ui, () => ui.Tour31Step is null);
        Tick(ui, () => ui.BackupsOfferedForTests && ui.Shell.ModalOpen);
        Click(Find<Button>(ui.Shell, "QuestionCancel"));                     // «Не зараз»
        Tick(ui, () => ui.Shell.ModalOpen);
        Assert.Contains(ui.Shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("sug.title"));
        Click(Find<Button>(ui.Shell, "QuestionOk"));
        Assert.All(TwpSettings.SuggestedChannels, c => Assert.Contains(c, app.Engine.Settings.AllChannels));
        Stop(app, win);
    });
}

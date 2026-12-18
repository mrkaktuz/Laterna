using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.3.0: the "Mixes" tab — the list, a new mix, the rule, a mix's page, the view, Set / To mix / More.</summary>
public class PhoneMixesTests
{
    /// <summary>Both screens started (C1 "Set"), the "Mixes" tab open.</summary>
    internal static (AppController App, PhoneUi Ui, Avalonia.Controls.Window Win) Started(string dir, int width = 360, int height = 800)
    {
        var (app, ui, win) = Ready(dir, width: width, height: height);
        StartScreens(app, ui);
        var screens = app.Host.Screens!;
        Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null && screens.CurrentOf(ScreenKind.Lock) is not null, 20);
        Click(Find<Button>(ui.Shell, "NavMixes"));
        Settle();
        return (app, ui, win);
    }

    [Fact] // 31k → 31m → 31n: the list, a mix's page with its grid, the view at a picture
    public void TheListOpensAMixAndItsView() => OnPhone(dir =>
    {
        var (app, ui, win) = Started(dir);
        var list = ui.MixesTab!;
        Assert.NotNull(Find<Button>(list, "Mix_new"));
        Assert.NotNull(Find<Button>(list, "Mix_favorites"));
        Assert.NotNull(Find<Button>(list, "Mix_mono"));
        Assert.Contains(list.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("mix.onHome"));
        Click(Find<Button>(list, "Mix_new"));
        var page = ui.MixPage!;
        Settle();
        Assert.Equal(6, page.Shown.Count);                                  // the 6 portrait posts
        Assert.Equal(2, ui.Shell.Depth);
        Assert.True(ui.Shell.NavShown);
        // Orientation "Landscape": none.
        page.Strip.SetOrientation(ImageOrientation.Landscape);           // «Орієнтація ▾» → «Горизонтальні»
        Settle();
        Assert.Empty(page.Shown);
        Assert.True(Find<StackPanel>(page, "MixEmpty").IsVisible);
        page.Strip.SetOrientation(ImageOrientation.All);
        Settle();
        var tile = page.GetVisualDescendants().OfType<Button>().First(b => b.Name?.StartsWith("Tile_") == true);
        Click(tile);
        var view = ui.MixView!;
        Assert.Equal(0, view.Index);
        Assert.Equal(T.Get("view.of", ("m", 1), ("n", 6)), Find<TextBlock>(view, "ViewerCount").Text);
        view.Go(1);
        Assert.Equal(1, view.Index);
        Assert.Empty(app.Host.Screens!.PlanOf(ScreenKind.Home).Mode == ScreenMode.Single ? ["set"] : Array.Empty<string>()); // looking sets nothing
        Stop(app, win);
    });

    [Fact] // leaving a tab closes what was opened in it — coming back shows its list
    public void ComingBackToATabShowsItsList() => OnPhone(dir =>
    {
        var (app, ui, win) = Started(dir);
        ui.ShowMix("new");
        Settle();
        Assert.Equal(2, ui.Shell.Depth);
        Assert.NotNull(ui.MixPage);
        ui.Shell.SwitchTab(NavTab.Channels);
        Settle();
        Assert.Null(ui.MixPage);                                            // the mix's page closed (let go of what it held)
        ui.Shell.SwitchTab(NavTab.Mixes);
        Settle();
        Assert.Equal(1, ui.Shell.Depth);
        Assert.NotNull(Find<Button>(ui.MixesTab!, "Mix_new"));
        Stop(app, win);
    });

    /// <summary>A finger's tap at a control's centre (a touch pointer is never "over" anything).</summary>
    private static void Tap(Avalonia.Controls.Window win, Control target, Control stage, int holdMs = 0)
    {
        var at = new Avalonia.Rect(target.Bounds.Size).TransformToAABB(target.TransformToVisual(win)!.Value).Center;
        var pointer = new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), Avalonia.Input.PointerType.Touch, true);
        stage.RaiseEvent(new Avalonia.Input.PointerPressedEventArgs(stage, pointer, win, at, 0,
            new Avalonia.Input.PointerPointProperties(Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PointerUpdateKind.LeftButtonPressed), Avalonia.Input.KeyModifiers.None)
            { RoutedEvent = Avalonia.Input.InputElement.PointerPressedEvent });
        if (holdMs > 0) { var until = DateTime.UtcNow.AddMilliseconds(holdMs); while (DateTime.UtcNow < until) { Ui.Pump(); Thread.Sleep(20); } }
        stage.RaiseEvent(new Avalonia.Input.PointerReleasedEventArgs(stage, pointer, win, at, 0,
            new Avalonia.Input.PointerPointProperties(Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PointerUpdateKind.LeftButtonReleased), Avalonia.Input.KeyModifiers.None, Avalonia.Input.MouseButton.Left)
            { RoutedEvent = Avalonia.Input.InputElement.PointerReleasedEvent });
        Ui.Pump();
    }

    [Fact] // on a phone a finger's tap on a side moves, on the middle one (or holding it) opens the whole screen
    public void TheViewAnswersAFingerByWhereItTouches() => OnPhone(dir =>
    {
        var (app, ui, win) = Started(dir);
        ui.ShowMix("new");
        Settle();
        Click(ui.MixPage!.GetVisualDescendants().OfType<Button>().Where(b => b.Name?.StartsWith("Tile_") == true).Skip(1).First());
        var view = ui.MixView!;
        Settle();
        var stage = Find<Grid>(view, "ViewerStage");
        var opened = new List<string>();
        view.WholeScreenRequested += i => opened.Add(i.Key);
        Assert.Equal(1, view.Index);
        Tap(win, Find<Control>(view, "ViewerNext"), stage);
        Assert.Equal(2, view.Index);
        Tap(win, Find<Control>(view, "ViewerPrev"), stage);
        Tap(win, Find<Control>(view, "ViewerPrev"), stage);
        Assert.Equal(0, view.Index);
        Assert.Empty(opened);
        var depth = ui.Shell.Depth;
        void Close() { Wait.Until(() => ui.Shell.Depth > depth, 10); ui.Shell.GoBack(); Settle(); Assert.Equal(depth, ui.Shell.Depth); }
        Tap(win, Find<Control>(view, "ViewerCurrent"), stage);
        Assert.Equal([view.Current!.Key], opened);
        Close();                                                            // the whole screen opened
        Tap(win, Find<Control>(view, "ViewerCurrent"), stage, holdMs: 700); // the hold opens it once (not again on release)
        Assert.Equal(2, opened.Count);
        Close();
        Stop(app, win);
    });

    [Fact] // "Set…" on the home screen warns (it follows a mix), then one picture; "Bring back" on the card
    public void SetFromTheViewWarnsAndPutsOnePicture() => OnPhone(dir =>
    {
        var (app, ui, win) = Started(dir);
        var screens = app.Host.Screens!;
        ui.ShowMix("new");
        Settle();
        var page = ui.MixPage!;
        Click(page.GetVisualDescendants().OfType<Button>().Last(b => b.Name?.StartsWith("Tile_") == true));
        var view = ui.MixView!;
        var image = view.Current!;
        Click(Find<Button>(view, "ViewerSet"));
        Assert.Equal("PutSheet", ui.SheetForTests!.Name);
        Find<RadioButton>(ui.SheetForTests!, "PutFit_stretch").IsChecked = true;
        Click(Find<Button>(ui.SheetForTests!, "PutHome"));
        var question = Find<Border>(ui.Shell, "QuestionCard");
        Assert.Contains(question.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("warn.titleHome"));
        Click(Find<Button>(question, "QuestionOk"));
        Wait.Until(() => screens.PlanOf(ScreenKind.Home).Mode == ScreenMode.Single, 10);
        Assert.Equal(image.Key, screens.CurrentOf(ScreenKind.Home)!.Key);
        Assert.Equal(WallpaperFit.Stretch, screens.PlanOf(ScreenKind.Home).SingleFit);
        Assert.Equal(["new"], screens.MixesBefore(ScreenKind.Home));
        Wait.Until(() => ui.Shell.ToastForTests == T.Get("put.doneHome"), 5);
        Assert.True(view.HintShown);                                        // 0.3.5: the tip stays after "Set"
        // The lock screen: no warning when it follows nothing.
        screens.SetMode(ScreenKind.Lock, ScreenMode.Off);
        Click(Find<Button>(view, "ViewerSet"));
        Click(Find<Button>(ui.SheetForTests!, "PutLock"));
        Wait.Until(() => screens.PlanOf(ScreenKind.Lock).Mode == ScreenMode.Single, 10);
        Stop(app, win);
    });

    [Fact] // 31k2 → 31m2 (empty, static), rename, remove; 31k2 → 31l → "Create" (automatic, chosen channels)
    public void NewMixesAreMadeRenamedAndRemoved() => OnPhone(dir =>
    {
        var (app, ui, win) = Started(dir);
        var mixes = app.Host.Mixes!;
        Click(Find<Button>(ui.MixesTab!, "MixAdd"));
        Click(Find<Button>(ui.Shell, "MixCreate"));                              // 0.4.6: «Створити нову»
        var sheet = ui.SheetForTests!;
        Assert.False(Find<Button>(sheet, "NewMixGo").IsEffectivelyEnabled); // no name
        Find<TextBox>(sheet, "NewMixName").Text = T.Get("mig.fav");        // a 0.3.0-dev built-in's name (an own mix now) is taken
        Find<RadioButton>(sheet, "NewMixEmpty").IsChecked = true;          // 0.3.1: «Вибрати»
        Settle();
        Assert.Equal(T.Get("new.errDup"), Find<TextBlock>(sheet, "NewMixError").Text);
        Assert.Equal(T.Get("new.pickGo"), Find<Button>(sheet, "NewMixGo").Content);
        Find<TextBox>(sheet, "NewMixName").Text = "Море";
        Settle();
        Click(Find<Button>(sheet, "NewMixGo"));
        Assert.NotNull(ui.PickPage);                                        // the "Pick" page; «Готово» with none — an empty static mix
        Click(Find<Button>(ui.PickPage!, "PickDone"));
        var sea = mixes.All.Single(m => m.Name == "Море");
        Assert.False(sea.Auto);
        Assert.True(Find<StackPanel>(ui.MixPage!, "MixEmpty").IsVisible);
        // A duplicate name.
        Click(Find<Button>(ui.Shell, "NavMixes"));                          // back to the list (tap on the active tab)
        Click(Find<Button>(ui.MixesTab!, "MixAdd"));
        Click(Find<Button>(ui.Shell, "MixCreate"));                              // 0.4.6: «Створити нову»
        Find<TextBox>(ui.SheetForTests!, "NewMixName").Text = "море";
        Settle();
        Assert.Equal(T.Get("new.errDup"), Find<TextBlock>(ui.SheetForTests!, "NewMixError").Text);
        Find<TextBox>(ui.SheetForTests!, "NewMixName").Text = "Гори";
        Find<RadioButton>(ui.SheetForTests!, "NewMixRule").IsChecked = true;   // «Нові»
        Settle();
        Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));                 // the rule's page
        var rule = ui.RulePage!;
        Assert.False(ui.Shell.NavShown);
        Find<RadioButton>(rule, "RuleSome").IsChecked = true;
        Settle();
        Assert.False(Find<Button>(rule, "RuleCreate").IsEffectivelyEnabled); // no channel chosen
        Click(Find<Button>(rule, "RuleChan_vizualhub"));
        Click(Find<Button>(rule, "Color_Mono"));
        Click(Find<Button>(rule, "RuleCreate"));
        var hills = mixes.All.Single(m => m.Name == "Гори");
        Assert.True(hills.Auto);
        Assert.Equal(["vizualhub"], hills.Rule!.Channels);
        Assert.Equal([ColorTag.Mono], hills.Rule.Colors);
        Assert.Equal(2, app.Host.Screens!.PicturesOf(hills).Count);
        // Rename and remove "Море" while the home screen takes turns with it.
        app.Host.Screens!.FollowMixes(ScreenKind.Home, ["new", sea.Id], 60, QueueOrder.Random);
        ui.Shell.SwitchTab(NavTab.Mixes);
        ui.Shell.PopToRoot();
        ui.ShowMix(sea.Id);
        Settle();
        Click(Find<Button>(ui.Shell, "MixMenu"));
        Click(Find<Button>(ui.MixMenuForTests!, "MixRename"));
        Find<TextBox>(ui.Shell, "RenameBox").Text = "Море і небо";
        Settle();
        Click(Find<Button>(ui.Shell, "RenameOk"));
        Assert.Equal("Море і небо", mixes.Find(sea.Id)!.Name);
        Click(Find<Button>(ui.Shell, "MixMenu"));
        Click(Find<Button>(ui.MixMenuForTests!, "MixDelete"));
        var question = Find<Border>(ui.Shell, "QuestionCard");
        Assert.Contains(question.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains(T.Get("mix.delShared", ("screen", T.Get("scr.homeS")))) == true);
        Click(Find<Button>(question, "QuestionOk"));
        Assert.Null(mixes.Find(sea.Id));
        Assert.Equal(["new"], app.Host.Screens.PlanOf(ScreenKind.Home).MixIds);
        Assert.Equal(1, ui.Shell.Depth);
        Stop(app, win);
    });

    [Fact] // to "Favourites" and back; removed from an automatic mix and "Undo"; the colour filter
    public void ToMixMoreAndTheColourFilter() => OnPhone(dir =>
    {
        var (app, ui, win) = Started(dir);
        var mixes = app.Host.Mixes!;
        var screens = app.Host.Screens!;
        ui.ShowMix("new");
        Settle();
        // The colour filter: black and white → the two.
        Click(Find<Button>(ui.MixPage!, "ColorFilter"));
        Click(Find<Button>(ui.SheetForTests!, "Color_Mono"));
        Assert.Equal(2, ui.MixPage!.Shown.Count);
        Click(Find<Button>(ui.SheetForTests!, "ColorReset"));
        Assert.Equal(6, ui.MixPage!.Shown.Count);
        Click(Find<Button>(ui.SheetForTests!, "ColorDone"));
        Click(ui.MixPage!.GetVisualDescendants().OfType<Button>().First(b => b.Name?.StartsWith("Tile_") == true));
        var view = ui.MixView!;
        var image = view.Current!;
        Click(Find<Button>(view, "ViewerToMix"));
        Find<CheckBox>(ui.SheetForTests!, "ToMix_favorites").IsChecked = true;
        Settle();
        Assert.Contains(screens.PicturesOf(mixes.Find("favorites")!), i => i.Key == image.Key);
        Find<CheckBox>(ui.SheetForTests!, "ToMix_favorites").IsChecked = false;
        Settle();
        Assert.Empty(screens.PicturesOf(mixes.Find("favorites")!));
        Click(Find<Button>(ui.SheetForTests!, "ToMixDone"));
        // "More" → remove from "New from channels" (its rule gave it): excluded; "Undo" brings it back by the rule.
        Click(Find<Button>(view, "ViewerMore"));
        Click(Find<Button>(ui.SheetForTests!, "MoreRemove"));
        Assert.Contains(image.Key, mixes.Find("new")!.Excluded);
        Assert.Equal(5, view.Pictures.Count);
        Assert.Equal(T.Get("view.removed", ("name", T.Get("mig.new"))), ui.Shell.ToastForTests);
        Click(ui.Shell.ToastActionForTests);
        Assert.DoesNotContain(image.Key, mixes.Find("new")!.Excluded);
        Assert.Empty(mixes.Find("new")!.Manual);
        Assert.Equal(6, view.Pictures.Count);
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-030m");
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

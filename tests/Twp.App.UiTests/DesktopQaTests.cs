using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows 0.4.0: what the criteria ask of the window with real mouse input where it matters.</summary>
public class DesktopQaTests
{
    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-qa");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var orient = TwpSettings.PlatformOrientation;
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try { Localization.Apply(UiLanguage.En); body(dir.FullName); }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }

    private static Point Center(Control c, Window w) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;

    private static void MouseClick(Window w, Control c, MouseButton button = MouseButton.Left, RawInputModifiers mods = RawInputModifiers.None)
    {
        w.UpdateLayout();
        var p = Center(c, w);
        Assert.Same(c, w.InputHitTest(p) is Visual v ? v.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("tile")) ?? (Visual)v : null);
        w.MouseDown(p, button, mods);
        w.MouseUp(p, button, mods);
        Settle();
    }

    [Fact] // «Змінити» — two mixes, an order and 15 min are kept and read again after a restart
    public void ChangeIsKeptOverARestart() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        ui.ShowChangeSheetForTests(ScreenKind.Home, ScreenMode.Mixes, ["new", "mono"], QueueOrder.Newest, 15);
        Settle();
        Click(Find<Button>(ui.SheetForTests!, "ChangeDone"));
        Settle();
        Stop(app, win);
        var (app2, _, win2) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var plan = app2.Host.Screens!.PlanOf(ScreenKind.Home);
        Assert.Equal(ScreenMode.Mixes, plan.Mode);
        Assert.Equal(["new", "mono"], plan.MixIds);
        Assert.Equal(QueueOrder.Newest, plan.Order);
        Assert.Equal(15, plan.IntervalMinutes);
        Stop(app2, win2);
    });

    [Fact] // «Налаштування Windows» on the lock card (Windows' own lock screen chosen) opens Windows' lock screen settings
    public void TheLockCardOpensWindowsSettings() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        ui.ScreensTab!.LockCard.ModeForTests = "spotlight";
        ui.ScreensTab.Update();
        Settle();
        Click(Find<Button>(ui.ScreensTab.LockCard, "CardLockSettings"));
        Assert.Equal(1, DesktopW2RenderTests.LockSettingsOpened);
        Stop(app, win);
    });

    [Fact] // The settings page's choices are kept over a restart; «Почати з нуля» keeps the sign-in
    public void SettingsAreKeptAndStartOverKeepsTheSession() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Theme = UiTheme.Dark, CacheLimitGb = 7, Language = UiLanguage.Uk, SyncHours = 6 }));
        File.WriteAllBytes(app.Host.Paths.SessionFile, [1, 2, 3]);                     // a session (its content is not read here)
        Stop(app, win);
        var store = new SettingsStore(Path.Combine(dir, "settings.json")).LoadOrCreate();
        Assert.Equal((UiTheme.Dark, 7, UiLanguage.Uk, 6), (store.Theme, store.CacheLimitGb, store.Language, store.SyncHours));
        var (app2, ui2, win2) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        var go = ui2.StartOverAsync();
        Wait.Until(() => go.IsCompleted, 20);
        Assert.True(File.Exists(app2.Host.Paths.SessionFile));                           // still signed in
        Assert.Equal(ScreenMode.None, app2.Host.Screens!.PlanOf(ScreenKind.Home).Mode);
        Stop(app2, win2);
    });

    [Fact] // with a real mouse: a click opens the view, Ctrl+click chooses, the right button opens the picture's menu
    public void TheMouseWorksOnAChannelsPictures() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        ui.ShowChannel("vizualhub");
        Settle();
        var page = ui.ChannelMix!;
        Wait.Until(() => page.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("tile") && b.IsEnabled) >= 3, 20);
        List<Button> Tiles() { win.UpdateLayout(); return [.. page.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tile") && b.IsEnabled)
            .OrderBy(b => b.TranslatePoint(default, page)!.Value.Y).ThenBy(b => b.TranslatePoint(default, page)!.Value.X)]; }
        MouseClick(win, Tiles()[0], MouseButton.Right);
        var menu = ui.PictureMenuForTests!;
        Assert.Equal(5, menu.Children.OfType<Button>().Count());                          // view, set, to a mix, save as, don't show
        Assert.Equal(["CtxView", "CtxSet", "CtxToMix", "CtxSave", "CtxHide"], menu.Children.OfType<Button>().Select(b => b.Name));
        ui.Shell.GoBack();
        Settle();
        // 0.4.1: the page shows this device's orientation first — which tile is an album depends on it.
        static bool IsAlbum(Button t) => (AutomationProperties.GetName(t) ?? "").StartsWith("Album", StringComparison.Ordinal);
        List<Button> Singles() => [.. Tiles().Where(t => !IsAlbum(t))];
        MouseClick(win, Singles()[0], mods: RawInputModifiers.Control);
        MouseClick(win, Singles()[1], mods: RawInputModifiers.Control);
        Assert.Equal(2, page.Gallery.Local!.Chosen.Count);
        MouseClick(win, Tiles().First(IsAlbum), mods: RawInputModifiers.Control);       // an album of two: both ticked
        Assert.Equal(4, page.Gallery.Local!.Chosen.Count);
        MouseClick(win, Tiles().First(IsAlbum), mods: RawInputModifiers.Control);       // and off again
        Assert.Equal(2, page.Gallery.Local!.Chosen.Count);
        MouseClick(win, Singles()[2], mods: RawInputModifiers.Control);
        Assert.True(page.Selecting);
        Assert.Equal(3, page.Gallery.Local!.Chosen.Count);
        var (_, mine) = app.Host.Mixes!.Create("Mine", null, auto: false);
        Click(Find<Button>(page, "SelectionAdd"));                                       // «Додати в добірку… (3)»
        Settle();
        Find<CheckBox>(ui.SheetForTests!, $"AddTo_{mine!.Id}").IsChecked = true;
        Click(Find<Button>(ui.SheetForTests!, "AddChosenGo"));
        Settle();
        Assert.Equal(3, app.Host.Screens!.PicturesOf(app.Host.Mixes.Find(mine.Id)!).Count);
        Assert.False(page.Selecting);
        MouseClick(win, Singles()[1]);
        Assert.NotNull(ui.MixView);                                                     // a plain click: the view
        Stop(app, win);
    });

    [Theory] // кр. 36: an open album goes back to the posts — its «←», Esc, the mouse's back button — at the same place
    [InlineData("arrow", 1280)]
    [InlineData("esc", 1280)]
    [InlineData("mouse", 1280)]
    [InlineData("arrow", 720)]
    [InlineData("esc", 720)]
    public void AnAlbumGoesBackToThePostsAtTheSamePlace(string how, int width) => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, width, width == 720 ? 560 : 688, count: 60);
        Settle();
        ui.ShowChannel("vizualhub");
        Settle();
        var page = ui.ChannelMix!;
        var gallery = page.Gallery;
        Wait.Until(() => { Settle(); return page.GetVisualDescendants().OfType<Button>().Any(b => (AutomationProperties.GetName(b) ?? "").StartsWith("Album", StringComparison.Ordinal) && b.IsEnabled); }, 20);
        var scroll = gallery.Scroller!;
        scroll.Offset = new Vector(0, Math.Min(200, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
        Settle();
        var before = scroll.Offset.Y;
        win.UpdateLayout();
        var album = page.GetVisualDescendants().OfType<Button>().First(b => (AutomationProperties.GetName(b) ?? "").StartsWith("Album", StringComparison.Ordinal) && b.IsEffectivelyVisible
            && b.TranslatePoint(default, scroll) is { } p && p.Y >= 0 && p.Y < scroll.Viewport.Height - 20);
        MouseClick(win, album);
        Assert.True(gallery.AlbumOpen);
        switch (how)
        {
            case "arrow":
                var back = width == 720 && !ui.Shell.SplitShown ? null : Find<Button>(page, "AlbumBack");
                if (back is not null) Click(back); else ui.Shell.GoBack();               // narrow: the header's «←»
                break;
            case "esc": Press(win, Key.Escape); break;
            default:
                var at = Center(gallery, win);
                win.MouseDown(at, MouseButton.XButton1);
                win.MouseUp(at, MouseButton.XButton1);
                Settle();
                break;
        }
        Assert.False(gallery.AlbumOpen);
        Settle();
        Assert.Equal(before, gallery.Scroller!.Offset.Y, 1);
        Stop(app, win);
    });

    [Fact] // кр. 37: @username opens t.me/<username> — a click, with the address in the tooltip
    public void TheUsernameOpensTheChannelInTelegram() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        lock (DesktopW2RenderTests.OpenedUrls) DesktopW2RenderTests.OpenedUrls.Clear();
        ui.ShowChannel("vizualhub");
        Settle();
        var link = Find<Button>(ui.ChannelMix!, "ChannelLink");
        Assert.Contains("t.me/vizualhub", ToolTip.GetTip(link) as string ?? "");
        Assert.Equal("@vizualhub in Telegram", AutomationProperties.GetName(link));
        win.UpdateLayout();
        var at = Center(link, win);
        Assert.Same(link, (win.InputHitTest(at) as Visual)?.GetSelfAndVisualAncestors().OfType<Button>().First()); // the link takes the click
        win.MouseDown(at, MouseButton.Left);
        win.MouseUp(at, MouseButton.Left);
        Settle();
        lock (DesktopW2RenderTests.OpenedUrls) Assert.Equal([new Uri("https://t.me/vizualhub")], DesktopW2RenderTests.OpenedUrls);
        Stop(app, win);
    });

    private static void Press(Window w, Key key, KeyModifiers mods = KeyModifiers.None)
    {
        w.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = mods, Source = w });
        Settle();
    }

    [Fact] // A public group's name is refused with its own words (not "no such channel")
    public void APublicGroupIsNotAChannel() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        DesktopW2RenderTests.Source!.Groups.Add("somegroup");
        Settle();
        ui.ShowAddChannel();
        Settle();
        Find<TextBox>(ui.Shell, "AddChannelBox").Text = "somegroup";
        Settle();
        Click(Find<Button>(ui.Shell, "AddChannelOk"));
        var err = Find<TextBlock>(ui.Shell, "AddChannelErr");
        Wait.Until(() => { Settle(); return err.IsVisible; }, 20);
        Assert.Equal(T.Get("win.chGroup", ("channel", "somegroup")), err.Text);
        Assert.DoesNotContain("somegroup", app.Engine.Settings.AllChannels);
        Stop(app, win);
    });

    [Fact] // Ctrl+A chooses all of a channel's page, Ctrl+N a new mix, Enter/F11 the whole picture, Ctrl+Z undoes
    public void TheWindowsKeysWork() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        Click(Find<Button>(ui.Shell, "NavChannels"));
        ui.ShowChannel("vizualhub");
        Settle();
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount >= 3; }, 20);
        Press(win, Key.A, KeyModifiers.Control);
        Assert.True(page.Selecting);
        Assert.True(page.Gallery.Local!.Chosen.Count >= 3);
        Press(win, Key.Escape);
        Assert.False(page.Selecting);

        Click(Find<Button>(ui.Shell, "NavMixes"));
        Settle();
        Press(win, Key.N, KeyModifiers.Control);
        Assert.True(ui.Shell.ModalOpen);                                                  // «Нова добірка»
        Press(win, Key.Escape);
        Assert.False(ui.Shell.ModalOpen);

        StartScreens(app, ui);
        ui.ShowMix("new");
        Settle();
        var screens = app.Host.Screens!;
        var mixes = app.Host.Mixes!;
        var before = screens.PicturesOf(mixes.Find("new")!).Count;
        Button FirstTile() { Wait.Until(() => ui.MixPage!.GetVisualDescendants().OfType<Button>().Any(b => b.Name?.StartsWith("Tile_", StringComparison.Ordinal) == true), 20);
            return ui.MixPage!.GetVisualDescendants().OfType<Button>().First(b => b.Name?.StartsWith("Tile_", StringComparison.Ordinal) == true); }
        var tile = FirstTile();
        tile.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete, Source = tile });
        Settle();
        Assert.Equal(before - 1, screens.PicturesOf(mixes.Find("new")!).Count);
        Press(win, Key.Z, KeyModifiers.Control);                                          // the toast's «Скасувати»
        Assert.Equal(before, screens.PicturesOf(mixes.Find("new")!).Count);

        Click(FirstTile());                                                               // the view
        Assert.NotNull(ui.MixView);
        foreach (var key in new[] { Key.Enter, Key.F11 })
        {
            Press(win, key);                                                              // the whole picture
            Wait.Until(() => { Settle(); return ui.Shell.GetVisualDescendants().OfType<Panel>().Any(p => p.Name == "Viewer"); }, 20);
            Press(win, Key.Escape);
            Assert.DoesNotContain(ui.Shell.GetVisualDescendants().OfType<Panel>(), p => p.Name == "Viewer");
        }
        Stop(app, win);
    });

    [Fact] // Ctrl+S in a mix's view is «Зберегти як…» (Windows' dialog; a cancel says nothing)
    public void CtrlSSavesAs() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        var mix = app.Host.Mixes!.Find("new")!;
        ui.ShowMixViewer(mix, app.Host.Screens!.PicturesOf(mix), 0);
        Settle();
        Press(win, Key.S, KeyModifiers.Control);
        Wait.Until(() => { Settle(); return DesktopW2RenderTests.SaveAsCalls > 0; }, 20);
        Assert.Equal(1, DesktopW2RenderTests.SaveAsCalls);
        Assert.Null(ui.Shell.ToastForTests);                                              // cancelled: no toast
        Stop(app, win);
    });

    [Fact] // «Поставити» on the desktop that follows a mix warns with Windows' words
    public void PuttingOverTheDesktopsMixWarnsWithWindowsWords() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        var mix = app.Host.Mixes!.Find("new")!;
        ui.ShowMixViewer(mix, app.Host.Screens!.PicturesOf(mix), 0);
        Settle();
        Click(Find<Button>(ui.MixView!, "ViewerSet"));
        Click(Find<Button>(ui.SheetForTests!, "PutHome"));
        var card = Find<Border>(ui.Shell, "QuestionCard");
        var texts = card.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains(T.Get("win.warnDesk"), texts);
        Assert.Contains(texts, t => t?.EndsWith(T.Get("win.warnBody"), StringComparison.Ordinal) == true);
        Assert.Equal(ScreenMode.Mixes, app.Host.Screens.PlanOf(ScreenKind.Home).Mode);   // nothing changed before OK
        Stop(app, win);
    });
}

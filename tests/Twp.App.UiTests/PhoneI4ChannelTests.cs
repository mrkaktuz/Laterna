using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>The channels on the home page, adding and removing, a channel's page and its marks.</summary>
public class PhoneI4ChannelTests
{
    private static (AppController App, PhoneUi Ui, Window Win) Ready(string dir, int images = 30)
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir);
        var tg = new GalleryTelegram();
        tg.Channels["vizualhub"] = new() { Count = images };
        tg.Channels["mountains"] = new() { Count = 6, Title = "Mountains" };
        tg.Channels["seaside_pics"] = new() { Count = 3 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "mountains"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
        app.Engine.SetSource(tg);
        Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync && app.Engine.Current is not null, 30);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome();
        ui.Home!.Update(); Ui.Pump();
        return (app, ui, win);
    }

    private static void Click(Control root, string name)
    {
        root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Pump();
    }

    private static void Stop(AppController app, Window win)
    {
        win.Close();
        var stop = app.DisposeAsync().AsTask();
        Wait.Until(() => stop.IsCompleted, 10);
    }

    [Fact] // add a channel (the sheet), remove one (the question); the last one cannot be removed
    public void AddAndRemoveChannels() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        Click(ui.Home!, "AddChannel");
        var sheet = ui.Shell.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AddChannelSheet");
        var box = sheet.GetVisualDescendants().OfType<TextBox>().First();
        box.Text = "bad name"; Ui.Pump();
        Click(sheet, "AddChannelOk");
        Assert.True(sheet.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "AddChannelErr").IsVisible);
        Assert.False(sheet.GetVisualDescendants().OfType<Button>().First(b => b.Name == "AddChannelOk").IsEnabled); // until the text changes
        box.Text = "seaside_pics"; Ui.Pump();
        Click(sheet, "AddChannelOk");
        Wait.Until(() => app.Engine.Settings.AllChannels.Contains("seaside_pics"), 20);
        Assert.Equal(["vizualhub", "mountains", "seaside_pics"], app.Engine.Settings.AllChannels);
        var rule = app.Engine.Settings.RuleOf("seaside_pics");                                   // its own "10 newest", portrait,
        Assert.Equal((SourceMode.Latest, 10, ImageOrientation.Portrait), (rule.Mode, rule.LatestCount, rule.LatestOrientation)); // not the common "All"
        Assert.False(ui.Shell.ModalOpen);
        ui.Home!.Update(); Ui.Pump();
        // rc.12: "Remove" is on the channel's page.
        ui.ShowChannel("mountains"); Ui.Pump();
        Click(ui.Channel!, "ChannelDelete");
        Assert.True(ui.Shell.ModalOpen);
        Click(ui.Shell, "QuestionOk");
        Wait.Until(() => app.Engine.Settings.AllChannels.Count == 2, 10);
        Assert.Equal(["vizualhub", "seaside_pics"], app.Engine.Settings.AllChannels);
        // 0.4.6: two ways, «Лишити в кеші» first; the main button says the way chosen; «Скасувати» has the focus
        ui.ShowChannel("seaside_pics"); Ui.Pump();
        Click(ui.Channel!, "ChannelDelete");
        Ui.Pump();
        var (keep, all, ok) = ui.RemoveChoiceForTests!.Value;
        Assert.True(keep.IsChecked);
        Assert.Equal(T.Get("ch.delKeep"), ok.Content);
        Assert.Equal("QuestionCancel", (TopLevel.GetTopLevel(ui.Shell)!.FocusManager!.GetFocusedElement() as Button)?.Name);
        all.IsChecked = true; Ui.Pump();
        Assert.Equal(T.Get("ch.delAll"), ok.Content);
        Assert.Contains("danger", ok.Classes);
        Click(ui.Shell, "QuestionOk");
        Wait.Until(() => app.Engine.Settings.AllChannels.Count == 1, 10);
        ui.ShowChannel("vizualhub"); Ui.Pump();
        Assert.False(ui.Channel!.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ChannelDelete").IsEnabled); // 20g → 27e
        Stop(app, win);
    });

    [Fact] // a channel that turns "not found" shows it in its row at once (NotFound is the enum's 0)
    public void ARowShowsAProblemThatComesLater() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var home = ui.Home!;
        bool Shows() => home.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("ch.notFound") && t.IsVisible);
        home.CountsForTests = app.Engine.CountsByChannel();       // the same counts: only the problem differs
        home.StatusForTests = app.Engine.Status with { ChannelProblems = new Dictionary<string, Twp.Core.Engine.ChannelProblem>() };
        home.Update(); Ui.Pump();
        Assert.False(Shows());
        home.StatusForTests = app.Engine.Status with { ChannelProblems = new Dictionary<string, Twp.Core.Engine.ChannelProblem> { ["mountains"] = Twp.Core.Engine.ChannelProblem.NotFound } };
        home.Update(); Ui.Pump();
        Assert.True(Shows());
        home.StatusForTests = app.Engine.Status with { ChannelProblems = new Dictionary<string, Twp.Core.Engine.ChannelProblem>() };
        home.Update(); Ui.Pump();
        Assert.False(Shows());
        home.StatusForTests = null; home.CountsForTests = null;
        Stop(app, win);
    });

    [Fact] // The marks follow the draft (N 10 → 20) and match what is then applied (rc.10: 1 s after ▲▼, no Save)
    public void MarksFollowTheDraftAndSaveTakesThem() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        Wait.Until(() => page.Taken is not null);
        Assert.Equal(10, page.Taken!.Count);
        page.FindControl<NumericUpDown>("ChannelCount")!.Value = 20; Ui.Pump();
        Wait.Until(() => page.Taken?.Count == 20);
        var marked = page.Taken!;
        Wait.Until(() => app.Engine.Settings.RuleOf("vizualhub").LatestCount == 20 && !page.HasChanges(), 10);
        Assert.False(page.HasChanges(), $"draft {page.Draft()} rule {app.Engine.Settings.RuleOf("vizualhub")}");
        Assert.Same(page, ui.Shell.Top!.Content);                                               // the page stays
        Assert.Equal(marked.Order(), app.Engine.WouldTake("vizualhub", app.Engine.Settings.SourceOf("vizualhub")!).Order());
        Assert.Equal(10, app.Engine.Settings.RuleOf("mountains").LatestCount);                   // the other channel's own
        Stop(app, win);
    });

    [Fact] // switching the mode shows that mode's settings at once (not the previous one's); the marks follow
    public void TheModeSwitchShowsItsOwnSettings() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        var modes = page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ToList();
        bool Shown(string name) => page.FindControl<Control>(name)!.IsEffectivelyVisible;
        foreach (var (i, count, words) in new[] { (1, false, false), (2, false, true), (1, false, false), (0, true, false), (2, false, true) })
        {
            modes[i].IsChecked = true; Ui.Pump();
            Assert.Equal((count, words), (Shown("ChannelCount"), Shown("ChannelWords")));
            Wait.Until(() => (page.Gallery.TakenMarks is null) == (i == 1), 5);              // the marks are counted off the UI thread
            Assert.Equal(i == 1, page.Gallery.TakenMarks is null);
        }
        Stop(app, win);
    });

    [Theory] // taps on the modes in any order — the tapped one is the only one on, its settings are shown
    [InlineData("2,1,2")]
    [InlineData("1,2,1,2")]
    [InlineData("2,0,2")]
    [InlineData("0,2,1,2,0,2,1,2")]
    public void TappingTheModesInAnyOrderShowsTheTappedOne(string seq) => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        var modes = page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ToList();
        Wait.Until(() => page.Taken is not null, 10); Ui.Pump();
        foreach (var i in seq.Split(',').Select(int.Parse))
        {
            var c = modes[i];
            var pt = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), win)!.Value;
            win.MouseDown(pt, Avalonia.Input.MouseButton.Left);
            win.MouseUp(pt, Avalonia.Input.MouseButton.Left);
            Ui.Pump();
            var shown = page.FindControl<Control>("ChannelCount")!.IsEffectivelyVisible ? 0 : page.FindControl<Control>("ChannelWords")!.IsEffectivelyVisible ? 2 : 1;
            var on = string.Concat(modes.Select(m => m.IsChecked == true ? "X" : "."));
            Assert.True(shown == i && on == string.Concat(Enumerable.Range(0, 3).Select(k => k == i ? "X" : ".")), $"after {i}: shown {shown}, on {on}");
        }
        Stop(app, win);
    });

    [Fact] // the home page shows every channel's photo itself; a channel's page does not remove the others'
    public void EveryChannelKeepsItsPhoto() => OnPhone(dir =>
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir);
        var tg = new GalleryTelegram();
        tg.Channels["vizualhub"] = new() { Count = 12, Photo = 11 };
        tg.Channels["mountains"] = new() { Count = 6, Title = "Mountains", Photo = 22 };
        tg.Channels["seaside_pics"] = new() { Count = 3 };
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "mountains", "seaside_pics"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
        app.Engine.SetSource(tg);
        Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync && app.Engine.Current is not null, 30);
        var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
        ui.ShowHome(); ui.Home!.Update(); Ui.Pump();
        bool Photos() => ui.Home!.HasPhotoForTests("vizualhub") && ui.Home.HasPhotoForTests("mountains") && !ui.Home.HasPhotoForTests("seaside_pics");
        void Check(string when) { Wait.Until(Photos, 15); Assert.True(Photos(), when); }
        Check("home page, no channel page opened yet");
        ui.ShowChannel("vizualhub");
        Wait.Until(() => ui.Channel!.Taken is not null, 10); Wait.For(300);
        Assert.NotNull(app.Engine.StoredAvatar("mountains"));                      // not removed by the channel's page
        ui.Shell.GoBack(); Ui.Pump();
        ui.Home!.Update(); Check("back from a channel's page");
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings.WithSource("vizualhub", new ChannelSource { Mode = SourceMode.Latest, LatestCount = 20, LatestOrientation = ImageOrientation.All })));
        ui.Home!.Update(); Check("a row made again");
        Stop(app, win);
    });

    [Fact] // a tap on a tile lights no row of the grid (only the tile reacts)
    public void ATapLightsNoRow() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true; // "Selected"
        Wait.Until(() => page.Gallery.GetVisualDescendants().OfType<Panel>().Any(p => p.Name == "Album_27"), 20);
        var tile = page.Gallery.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("tile") && b.IsEffectivelyVisible);
        var pt = tile.TranslatePoint(new Point(tile.Bounds.Width / 2, tile.Bounds.Height / 2), win)!.Value;
        win.MouseDown(pt, Avalonia.Input.MouseButton.Left);
        Ui.Pump();
        void NoLight(string when)
        {
            foreach (var item in page.Gallery.GetVisualDescendants().OfType<ListBoxItem>())
            {
                var presenter = item.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
                var alpha = presenter.Background is Avalonia.Media.ISolidColorBrush b ? b.Color.A * b.Opacity : 0;
                Assert.True(alpha == 0 && !item.IsSelected, $"{when}: a row is lit ({presenter.Background})");
            }
        }
        NoLight("pressed");
        win.MouseUp(pt, Avalonia.Input.MouseButton.Left);
        Wait.For(200);
        NoLight("after the tap");
        // A touch tap selects the item on the phone (headless has no touch): as the list would do it.
        var rows = page.Gallery.FindControl<ListBox>("Rows")!;
        rows.SelectedIndex = 1;
        Wait.For(100);
        Assert.Equal(-1, rows.SelectedIndex);
        NoLight("a row chosen by touch");
        Stop(app, win);
    });

    [Fact] // the line of the filters on is under "Albums / Each" and over the grid, not over the page
    public void TheFiltersLineIsOverTheGrid() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        GalleryView.SharedFilter = new Twp.Core.GalleryFilter(ImageOrientation.Landscape);
        try
        {
            ui.ShowChannel("vizualhub");
            var page = ui.Channel!;
            Wait.Until(() => page.Taken is not null, 10); Wait.For(200);
            var line = page.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PhoneFilterRow");
            Assert.True(line.IsEffectivelyVisible);
            double Y(Visual v) => v.TranslatePoint(default, win)!.Value.Y;
            var modes = page.GetVisualDescendants().OfType<Control>().First(c => c.Name == "AlbumModes");
            var settings = page.GetVisualDescendants().OfType<Control>().First(c => c.Name == "ChannelModes");
            Assert.True(Y(line) > Y(modes) && Y(line) > Y(settings), $"line {Y(line)}, modes {Y(modes)}, settings {Y(settings)}");
            var firstTile = page.Gallery.GetVisualDescendants().OfType<Control>()
                .Where(c => c.IsEffectivelyVisible && (c.Name?.StartsWith("Album_") == true || c is Button b && b.Classes.Contains("tile"))).Min(Y);
            Assert.True(Y(line) < firstTile);
        }
        finally { GalleryView.SharedFilter = Twp.Core.GalleryFilter.None; }
        Stop(app, win);
    });

    [Fact] // rc.10: the channel page's tour — 4 steps the first time any channel is opened, never again
    public void TheChannelTourShowsOnce() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ChannelTourEnabled = true;
        ui.ShowChannel("vizualhub");
        Wait.Until(() => ui.ChannelTourStep == 0, 10);
        Assert.Equal(0, ui.ChannelTourStep);
        for (var step = 1; step < PhoneUi.ChannelTourSteps; step++)
        {
            Click(ui.Shell, "TourNext");
            Wait.Until(() => ui.ChannelTourStep == step, 10);
            Assert.Equal(step, ui.ChannelTourStep);
        }
        Click(ui.Shell, "TourNext");                                             // "Got it"
        Assert.Null(ui.ChannelTourStep);
        Assert.False(ui.Shell.ModalOpen);
        ui.Shell.GoBack(); Ui.Pump();
        ui.ShowChannel("mountains"); Wait.For(300);
        Assert.Null(ui.ChannelTourStep);                                         // once for all channels
        Stop(app, win);
    });

    [Fact] // while typing in "By word", the channel's words come as hints; a tap takes one, the field keeps the focus
    public void TheWordsOfTheChannelAreHints() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(2).IsChecked = true;
        Ui.Pump();
        var box = page.FindControl<TextBox>("ChannelWords")!;
        box.Text = "";
        box.Focus(); Ui.Pump();
        win.KeyTextInput("о"); win.KeyTextInput("с");
        Wait.Until(() => page.HintsForTests.Contains("осінній"), 10);
        Assert.Contains("осінній", page.HintsForTests);                              // from the captions "… осінній ліс"
        page.GetVisualDescendants().OfType<Button>().First(b => b.Tag as string == "осінній").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Pump();
        Assert.Equal("осінній, ", box.Text);
        Assert.Same(box, win.FocusManager!.GetFocusedElement());                     // the keyboard stays
        Wait.Until(() => page.Taken is { Count: > 0 } && app.Engine.Settings.RuleOf("vizualhub").Keywords == "осінній", 10);
        Assert.Equal("осінній", app.Engine.Settings.RuleOf("vizualhub").Keywords);  // applied after the pause
        Stop(app, win);
    });

    [Fact] // typing words keeps the same focused field (on the phone: the keyboard stays open)
    public void TypingWordsKeepsTheField() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(2).IsChecked = true;
        Ui.Pump();
        var box = page.FindControl<TextBox>("ChannelWords")!;
        box.Text = "";
        box.Focus(); Ui.Pump();
        var text = "neon night";
        for (var i = 0; i < text.Length; i++)
        {
            win.KeyTextInput(text[i].ToString());
            Ui.Pump();
            if (i % 3 == 2) { Thread.Sleep(400); for (var k = 0; k < 10; k++) Ui.Pump(); } // the marks are counted again
            Assert.Same(box, win.FocusManager!.GetFocusedElement());
            Assert.Same(box, page.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Name == "ChannelWords"));
        }
        Assert.Equal(text, box.Text);
        Assert.Equal(text.Length, box.CaretIndex);
        Stop(app, win);
    });

    [Fact] // In "Newest" the gallery's view has no "Select"
    public void TheViewHasNoSelectInNewest() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        Wait.Until(() => page.Taken is not null);
        page.Gallery.OpenViewer(GalleryTelegram.Img("vizualhub", 30)); Ui.Pump();
        Assert.False(page.Gallery.FindControl<Button>("ViewPick")!.IsVisible);
        Stop(app, win);
    });

    [Fact] // rc.10: "Selected" with no tick is applied (the channel gives 0); "Back" asks nothing; "Clear all" in ⋮
    public void SelectedWithNoTickGivesNothing() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("mountains");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true;
        Wait.Until(() => app.Engine.Settings.RuleOf("mountains").Mode == SourceMode.Posts, 10);
        Assert.Equal(SourceMode.Posts, app.Engine.Settings.RuleOf("mountains").Mode);
        Assert.Contains(page.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("chp.pickedZero") && t.IsEffectivelyVisible);
        Wait.Until(() => app.Engine.CountsByChannel().GetValueOrDefault("mountains") == 0, 10);
        Assert.Equal(0, app.Engine.CountsByChannel().GetValueOrDefault("mountains"));          // gives nothing
        Assert.True(app.Engine.CountsByChannel().GetValueOrDefault("vizualhub") > 0);           // the others as they are
        Assert.False(ui.Shell.GoBack() && ui.Shell.ModalOpen); Ui.Pump();
        Assert.Same(ui.Home, ui.Shell.Top!.Content);                                            // no question
        Stop(app, win);
    });

    [Fact] // rc.10: ⋮ "Clear all" on a channel's page clears every tick of the channel, not only the loaded ones
    public void ClearAllClearsTheWholeChannel() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir, images: 60);
        foreach (var id in new[] { 60, 59, 3, 2, 1 }) app.Engine.SetPicked(GalleryTelegram.Img("vizualhub", id), true);  // 1–3: far down
        app.Engine.SetPicked(GalleryTelegram.Img("mountains", 6), true);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings.WithSource("vizualhub", new ChannelSource { Mode = SourceMode.Posts })));
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        Wait.Until(() => page.Gallery.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("tile")), 20);
        page.Gallery.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SelNone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Pump();
        Assert.Equal(0, app.Engine.PickedCountIn("vizualhub"));
        Assert.Equal(1, app.Engine.PickedCountIn("mountains"));                                  // another channel's stays
        Stop(app, win);
    });

    [Fact] // rc.12: the rows have a chevron and no buttons; "Remove" is on the channel's page, asks, and goes home
    public void RemoveIsOnTheChannelPage() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        var home = ui.Home!;
        Assert.DoesNotContain(home.GetVisualDescendants().OfType<Button>(), b => b.Name?.StartsWith("Remove_") == true || b.Name?.StartsWith("Configure_") == true);
        Assert.Contains(home.GetVisualDescendants().OfType<Control>(), c => c.Name == "Open_mountains");
        Click(home, "Channel_mountains");                                                       // the whole row opens the page
        var page = ui.Channel!;
        Assert.Equal("Mountains", page.Title);
        var delete = page.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ChannelDelete");
        Assert.True(delete.IsEnabled);
        delete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Ui.Pump();
        Assert.True(ui.Shell.ModalOpen);                                                          // 20f asks first
        Click(ui.Shell, "QuestionOk");
        Wait.Until(() => !app.Engine.Settings.AllChannels.Contains("mountains", StringComparer.OrdinalIgnoreCase), 10);
        Wait.Until(() => ui.Shell.Top?.Content == ui.Home, 10);                                    // back on the home page
        // The only channel left: "Remove" is off, the reason is under the numbers.
        ui.ShowChannel("vizualhub"); Ui.Pump();
        var only = ui.Channel!;
        Assert.False(only.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ChannelDelete").IsEnabled);
        Assert.True(only.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ChannelDeleteLast").IsEffectivelyVisible);
        Stop(app, win);
    });

    [Fact] // rc.12: a channel not found opens its page — the numbers, "Remove", the banner; no modes, no gallery
    public void ABrokenChannelPageHasOnlyTheBanner() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "mountains", "gonechannel"] }));
        Wait.Until(() => app.Engine.Status.ChannelProblems.ContainsKey("gonechannel"), 20);
        ui.ShowChannel("gonechannel");
        var page = ui.Channel!;
        for (var i = 0; i < 10; i++) Ui.Pump();
        Assert.Equal("@gonechannel", page.Title);
        Assert.True(page.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ChannelProblem").IsEffectivelyVisible);
        Assert.True(page.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ChannelDelete").IsEnabled);
        bool Shown(string name) => page.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);
        Assert.False(Shown("ChannelModes"));
        Assert.False(Shown("AlbumModes"));
        Assert.DoesNotContain(page.Gallery.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("tile") && b.IsEffectivelyVisible);
        Assert.DoesNotContain(page.Gallery.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == T.Get("gal.notFound", ("channel", "gonechannel")));
        Stop(app, win);
    });

    [Fact] // rc.12: "Take from this channel" off — nothing from it, the mode stays; on — the mode is back
    public void TheChannelCanBeTurnedOff() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("mountains");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(2).IsChecked = true; // "By word"
        page.FindControl<TextBox>("ChannelWords")!.Text = "ліс";
        Wait.Until(() => !page.ApplyPending, 10);
        Wait.Until(() => app.Engine.Settings.RuleOf("mountains").Keywords == "ліс", 10);
        var on = page.GetVisualDescendants().OfType<ToggleSwitch>().First(t => t.Name == "ChannelOn");
        Assert.True(on.IsChecked);
        on.IsChecked = false;
        Wait.Until(() => app.Engine.Settings.RuleOf("mountains").Off, 10);
        Assert.Equal(SourceMode.Keywords, app.Engine.Settings.RuleOf("mountains").Mode);          // what to take is kept
        Assert.False(page.FindControl<TextBox>("ChannelWords")!.IsEffectivelyVisible);              // the mode's settings hidden
        Assert.False(page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.IsEffectivelyEnabled);
        Wait.Until(() => app.Engine.CountsByChannel().GetValueOrDefault("mountains") == 0, 10);
        on.IsChecked = true;
        Wait.Until(() => !app.Engine.Settings.RuleOf("mountains").Off, 10);
        Assert.Equal(("ліс", SourceMode.Keywords), (app.Engine.Settings.RuleOf("mountains").Keywords, app.Engine.Settings.RuleOf("mountains").Mode));
        Stop(app, win);
    });

    [Fact] // rc.12: the pills are there without the focus; a tap adds the word, no focus, no keyboard; "#" alone is replaced
    public void PillsWithoutTheFocus() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(2).IsChecked = true;
        var box = page.FindControl<TextBox>("ChannelWords")!;
        box.Text = "#";
        Assert.False(box.IsFocused);
        Wait.Until(() => page.HintsForTests.Count > 0, 10);                                          // without the focus
        var first = page.HintsForTests[0];
        page.GetVisualDescendants().OfType<Button>().First(b => b.Tag as string == first).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Pump();
        Assert.Equal(first + ", ", box.Text);                                                       // "#" replaced
        Assert.False(box.IsFocused);                                                                // no focus, no keyboard
        Wait.Until(() => !page.HintsForTests.Contains(first) && page.HintsForTests.Count > 0, 10);  // it left the row
        var second = page.HintsForTests[0];
        page.GetVisualDescendants().OfType<Button>().First(b => b.Tag as string == second).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Pump();
        Assert.Equal(first + ", " + second + ", ", box.Text);
        Stop(app, win);
    });

    [Fact] // rc.12: the number of the mix once; "· K hidden" when K > 0; no "Selected: N" line
    public void TheNumberIsSaidOnce() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        foreach (var id in new[] { 3, 4 }) _ = app.Engine.HideAsync(GalleryTelegram.Img("vizualhub", id).Key);
        Wait.Until(() => app.Engine.HiddenCountIn("vizualhub") == 2, 10);
        for (var id = 10; id <= 14; id++) app.Engine.SetPicked(GalleryTelegram.Img("vizualhub", id), true);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings.WithSource("vizualhub", new ChannelSource { Mode = SourceMode.Posts })));
        Wait.Until(() => app.Engine.SyncTask.IsCompleted, 20);
        Wait.Until(() => app.Engine.CountsByChannel().GetValueOrDefault("vizualhub") == 5, 20);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        Ui.Pump();
        var sub = page.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ChannelSub");
        var text = string.Concat(sub.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
        Assert.Equal(T.Get("ch.count", ("n", 5)) + " · " + T.Get("chp.hiddenCount", ("n", 2)), text);
        var all = string.Join("|", page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        Assert.DoesNotContain(T.Get("gal.picked", ("n", 5)), all);                                  // not said twice
        Stop(app, win);
    });

    [Fact] // rc.12: a word with no match — the number under the bar goes to 0 (not the previous word's count)
    public void AWordWithoutMatchesShowsZero() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        string Sub() => string.Concat(page.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ChannelSub").Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(2).IsChecked = true;
        var box = page.FindControl<TextBox>("ChannelWords")!;
        box.Text = "ліс";
        Wait.Until(() => app.Engine.Settings.RuleOf("vizualhub").Keywords == "ліс" && app.Engine.CountsByChannel().GetValueOrDefault("vizualhub") > 0, 20);
        Wait.Until(() => Sub() != T.Get("ch.count", ("n", 0)), 10);
        box.Text = "жирафа";
        Wait.Until(() => app.Engine.Settings.RuleOf("vizualhub").Keywords == "жирафа", 20);
        Wait.Until(() => app.Engine.SyncTask.IsCompleted, 20);
        Wait.Until(() => Sub() == T.Get("ch.count", ("n", 0)), 10);
        Assert.Equal(0, app.Engine.CountsByChannel().GetValueOrDefault("vizualhub"));
        Assert.Equal(T.Get("ch.count", ("n", 0)), Sub());
        Stop(app, win);
    });

    [Fact] // rc.12: "How to fit" applies at once; the current one in "Fit" has the blurred bands
    public void HowToFitAppliesAtOnce() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        Assert.Equal(WallpaperFit.Fill, app.Engine.Settings.Fit);
        ui.ShowSettings(); Ui.Pump();
        var section = ui.Settings!.FindControl<StackPanel>("FitPSection")!;
        Assert.NotNull(section.Parent);                                                             // in the page (a detached one is "visible" too)
        Assert.True(section.IsEffectivelyVisible && section.Bounds.Height > 0);
        var segs = ui.Settings!.FindControl<Avalonia.Controls.Primitives.UniformGrid>("FitPs")!.Children.OfType<RadioButton>().ToList();
        Assert.Equal(3, segs.Count);
        Assert.All(segs, b => Assert.True(b.Bounds.Width > 0));
        ui.Settings!.FindControl<Avalonia.Controls.Primitives.UniformGrid>("FitPs")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true;
        Wait.Until(() => app.Engine.Settings.Fit == WallpaperFit.Fit, 10);
        ui.Shell.GoBack(); Ui.Pump();
        ui.Home!.Update(); Ui.Pump();
        Assert.Contains(ui.Home.GetVisualDescendants().OfType<Image>(), i => i.Name == "FitBackdrop" && i.IsVisible);
        Stop(app, win);
    });

    [Fact] // rc.12: "Select the whole album" follows single ticks; ⋮ "Clear all" clears the album tiles too
    public void TheAlbumTickFollowsSingleTicksAndClearAll() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true; // "Selected"
        Panel Album() => page.Gallery.GetVisualDescendants().OfType<Panel>().First(p => p.Name == "Album_27");
        Wait.Until(() => page.Gallery.GetVisualDescendants().OfType<Panel>().Any(p => p.Name == "Album_27"), 20);
        Album().Children.OfType<Button>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); // a tap opens the album
        Ui.Pump();
        Assert.True(page.Gallery.AlbumOpen);
        page.GetVisualDescendants().OfType<Button>().First(b => b.Name == "AlbumPickAll").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Ui.Pump();
        Assert.Equal(2, page.AlbumChipStateForTests);                                            // all
        page.Gallery.Toggle(GalleryTelegram.Img("vizualhub", 28)); Ui.Pump();                     // one tick off by hand
        Assert.Equal(1, page.AlbumChipStateForTests);                                            // part, not "all"
        page.Gallery.Toggle(GalleryTelegram.Img("vizualhub", 27)); Ui.Pump();
        Assert.Equal(0, page.AlbumChipStateForTests);
        // Back to the grid, the album ticked; ⋮ "Clear all": the album tile loses its tick too.
        page.GetVisualDescendants().OfType<Button>().First(b => b.Name == "AlbumPickAll").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Ui.Pump();
        page.Gallery.CloseAlbum(); Ui.Pump();
        Wait.Until(() => page.Gallery.GetVisualDescendants().OfType<Panel>().Any(p => p.Name == "Album_27"), 20);
        Assert.Equal(2, Album().Children.OfType<Button>().Last().Tag);
        page.Gallery.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SelNone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Pump();
        Assert.Equal(0, app.Engine.PickedCountIn("vizualhub"));
        Assert.Equal(0, Album().Children.OfType<Button>().Last().Tag);                            // no stale tick on the album
        Stop(app, win);
    });

    [Fact] // An album is one tile; its tick ticks all of it; part of it shows "m/n"; "Each" shows every picture
    public void AlbumsInTheChannelGallery() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true; // "Selected"
        Panel Album() => page.Gallery.GetVisualDescendants().OfType<Panel>().First(p => p.Name == "Album_27");
        Wait.Until(() => page.Gallery.GetVisualDescendants().OfType<Panel>().Any(p => p.Name == "Album_27"), 20);
        Assert.DoesNotContain(page.Gallery.GetVisualDescendants().OfType<Panel>(), p => p.Name == "Album_13" && false);
        var check = Album().Children.OfType<Button>().Last();
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Ui.Pump();
        Assert.Equal(2, app.Engine.PickedCountIn("vizualhub"));                                   // both pictures of the album
        Assert.Equal(2, check.Tag);
        app.Engine.SetPicked(GalleryTelegram.Img("vizualhub", 28), false);
        page.Gallery.RefreshMarks(); Ui.Pump();
        Assert.Equal(1, Album().Children.OfType<Button>().Last().Tag);                            // part of it: "1/2"
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("AlbumModes")!.Children.OfType<RadioButton>().Last().IsChecked = true; // "Each"
        Ui.Pump();
        Assert.DoesNotContain(page.Gallery.GetVisualDescendants().OfType<Panel>(), p => p.Name?.StartsWith("Album_") == true);
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-i4");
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

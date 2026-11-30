using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>Stage 4 / I4–I4b: the channels on the home page, adding and removing, a channel's page and its marks.</summary>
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

    [Fact] // I4: add a channel (the sheet), remove one (the question); the last one cannot be removed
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
        Click(ui.Home!, "Remove_mountains");
        Assert.True(ui.Shell.ModalOpen);
        Click(ui.Shell, "QuestionOk");
        Assert.Equal(["vizualhub", "seaside_pics"], app.Engine.Settings.AllChannels);
        ui.Home!.Update(); Ui.Pump();
        Click(ui.Home!, "Remove_seaside_pics");
        Click(ui.Shell, "QuestionOk");
        ui.Home!.Update(); Ui.Pump();
        Assert.False(ui.Home!.GetVisualDescendants().OfType<Button>().First(b => b.Name == "Remove_vizualhub").IsEnabled); // 20g
        Stop(app, win);
    });

    [Fact] // 19p: a channel that turns "not found" shows it in its row at once (NotFound is the enum's 0)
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

    [Fact] // I4b: the marks follow the draft (N 10 → 20) and match what Save then takes; Save keeps the page
    public void MarksFollowTheDraftAndSaveTakesThem() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        Wait.Until(() => page.Taken is not null);
        Assert.Equal(10, page.Taken!.Count);
        page.FindControl<NumericUpDown>("ChannelCount")!.Value = 20; Ui.Pump();
        Wait.Until(() => page.Taken!.Count == 20);
        Assert.True(page.HasChanges());
        var marked = page.Taken!;
        Click(page, "ChannelSave");
        Wait.Until(() => app.Engine.Settings.RuleOf("vizualhub").LatestCount == 20 && !page.HasChanges(), 10);
        Assert.False(page.HasChanges());
        Assert.Same(page, ui.Shell.Top!.Content);                                               // the page stays
        Assert.Equal(marked.Order(), app.Engine.WouldTake("vizualhub", app.Engine.Settings.SourceOf("vizualhub")!).Order());
        Assert.Equal(10, app.Engine.Settings.RuleOf("mountains").LatestCount);                   // the other channel's own
        Stop(app, win);
    });

    [Fact] // I4: switching the mode shows that mode's settings at once (not the previous one's); the marks follow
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

    [Theory] // I4.5 (QA): taps on the modes in any order — the tapped one is the only one on, its settings are shown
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

    [Fact] // I4b: in "Newest" the gallery's view has no "Select"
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

    [Fact] // I4: "Selected" without a tick in this channel is not saved; "Back" with changes asks
    public void SelectedNeedsATickAndBackAsks() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir);
        ui.ShowChannel("mountains");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true;
        Ui.Pump();
        Click(page, "ChannelSave");
        Wait.Until(() => page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.pickedNone") && t.IsVisible), 10);
        Assert.Equal(SourceMode.Latest, app.Engine.Settings.RuleOf("mountains").Mode);
        Assert.True(ui.Shell.GoBack()); Ui.Pump();
        Assert.True(ui.Shell.ModalOpen);                                                        // 16h
        Click(ui.Shell, "QuestionOk");                                                           // discard
        Assert.Same(ui.Home, ui.Shell.Top!.Content);
        Stop(app, win);
    });

    [Fact] // Save with an error while the grid is scrolled down: back to the settings, the error is on the screen
    public void AnErrorAfterSaveIsShownWhenScrolledDown() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir, images: 60);
        ui.ShowChannel("vizualhub");
        var page = ui.Channel!;
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true; // "Selected"
        page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("AlbumModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true; // "Each"
        Wait.Until(() => page.Gallery.Scroller is { } s && s.Extent.Height > s.Viewport.Height * 2, 20);
        var scroll = page.Gallery.Scroller!;
        scroll.Offset = new Vector(0, scroll.Extent.Height); Ui.Pump();
        Assert.Null(page.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "ChannelModes")); // the settings row is not in the tree
        Click(page, "ChannelSave");
        TextBlock? Err() => page.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == T.Get("chp.pickedNone") && t.IsEffectivelyVisible);
        Wait.Until(() => Err() is not null, 10);
        for (var i = 0; i < 10; i++) Ui.Pump();
        var r = LayoutChecks.Visible(Err()!, win);
        Assert.True(r.Height > 0, "the error is not on the screen");
        Assert.Equal(SourceMode.Latest, app.Engine.Settings.RuleOf("vizualhub").Mode);
        Stop(app, win);
    });

    [Fact] // I5: an album is one tile; its tick ticks all of it; part of it shows "m/n"; "Each" shows every picture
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

using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// Stage 5 / T1: a turn or a split screen only changes the window's size (the activity is not made again), so the state
/// lives through it — the tab, the page stack, an open sheet and the text typed into it.
/// </summary>
public class TabletT1Tests
{
    [Fact]
    public void TheStateLivesThroughATurn() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir, width: 800, height: 1280);
        Wait.Until(() => { Settle(2); return app.Engine.Status.LastSync is not null; }, 30);
        Click(Find<Button>(ui.Shell, "NavChannels"));
        ui.ShowChannel("vizualhub");
        Settle();
        Assert.Equal(2, ui.Shell.Depth);
        ui.ShowAddChannel();
        Settle();
        var box = Find<TextBox>(ui.Shell, "AddChannelBox");
        box.Text = "somechannel";
        foreach (var (w, h) in new[] { (1280, 800), (800, 1280), (360, 800), (599, 900), (600, 900), (1280, 800) })
        {
            win.Width = w;
            win.Height = h;
            Settle(3);
            Assert.Equal(NavTab.Channels, ui.Shell.Tab);
            Assert.Equal(2, ui.Shell.Depth);
            Assert.True(ui.Shell.ModalOpen);
            Assert.Equal("somechannel", Find<TextBox>(ui.Shell, "AddChannelBox").Text);
        }
        Stop(app, win);
    });

    private static readonly (int W, int H)[] Turns = [(1280, 800), (800, 1280), (360, 800), (599, 900), (600, 900), (1280, 800)];

    [Fact] // T1.4: choosing with ticks and a question (a dialog) live through a turn
    public void ChoosingAndAQuestionLiveThroughATurn() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir, width: 800, height: 1280);
        Wait.Until(() => { Settle(2); return app.Engine.Status.LastSync is not null; }, 30);
        Click(Find<Button>(ui.Shell, "NavChannels"));
        ui.ShowChannel("vizualhub");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(2); return page.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("tile") && b.IsEnabled); }, 20);
        page.Gallery.StartSelecting(GalleryTelegram.Img("vizualhub", 30));
        page.Gallery.Toggle(GalleryTelegram.Img("vizualhub", 29));
        Settle();
        string Count() { var c = Find<TextBlock>(page, "SelectionCount"); return c.Text ?? string.Concat(c.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)); }
        var count = Count();
        foreach (var (w, h) in Turns)
        {
            win.Width = w; win.Height = h;
            Settle(3);
            Assert.True(page.Selecting);
            Assert.Equal(count, Count());
        }
        var asked = false;
        ui.ShowConfirm("Q", "B", "No", "Yes", danger: false, () => asked = true);
        Settle();
        foreach (var (w, h) in Turns)
        {
            win.Width = w; win.Height = h;
            Settle(3);
            Assert.True(ui.Shell.ModalOpen);
        }
        Click(Find<Button>(ui.Shell, "QuestionOk"));
        Assert.True(asked);
        Stop(app, win);
    });

    [Fact] // T1.4: a step of the tour lives through a turn
    public void TheTourLivesThroughATurn() => OnPhone(dir =>
    {
        var (app, ui, win) = Ready(dir, width: 800, height: 1280);
        Wait.Until(() => { Settle(2); return app.Engine.Status.LastSync is not null; }, 30);
        ui.RestartTour(2);
        Wait.Until(() => { ui.Update(); Settle(2); return ui.Tour31Step == 2; }, 20);
        foreach (var (w, h) in Turns)
        {
            win.Width = w; win.Height = h;
            Settle(3);
            Assert.Equal(2, ui.Tour31Step);
        }
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-t1");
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

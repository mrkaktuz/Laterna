using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.3.0 (В4, stage 3): the "Channels" tab — counters, a channel's page, a picture's menu, choosing several.</summary>
public class PhoneChannelsTests
{
    private static (AppController App, PhoneUi Ui, Window Win) Started(string dir)
    {
        var (app, ui, win) = Ready(dir);
        StartScreens(app, ui);
        Wait.Until(() => app.Host.Screens!.CurrentOf(ScreenKind.Home) is not null, 20);
        Click(Find<Button>(ui.Shell, "NavChannels"));
        Settle();
        return (app, ui, win);
    }

    private static List<Button> Tiles(ChannelMixPageView page)
    {
        Wait.Until(() => page.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("tile") && b.IsEnabled), 20);
        return [.. page.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tile") && b.IsEnabled)];
    }

    [Fact] // 31s → 31t → 31t2 → 31t7: the counter, the page, a picture's menu, "Add to mix…" for one picture
    public void AChannelShowsWhatItGivesTheMixes() => OnPhone(dir =>
    {
        var (app, ui, win) = Started(dir);
        var list = ui.ChannelsTab!;
        var row = Find<Button>(list, "Channel_vizualhub");
        Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == ChannelsView.InMixesText(6, 2));
        Click(row);
        var page = ui.ChannelMix!;
        Settle();
        Assert.True(page.HintShown);
        Click(Find<Button>(ui.Shell, "ChannelMenu"));                          // п. 6: "Delete" in ⋮, off for the only channel
        Assert.False(Find<Button>(ui.MixMenuForTests!, "ChannelDeleteItem").IsEffectivelyEnabled);
        Assert.True(ui.Shell.GoBack());
        Assert.Equal(ChannelsView.InMixesText(6, 2), Find<TextBlock>(page, "ChannelInMixes").Text);
        var tile = Tiles(page)[0];
        Click(tile);
        Assert.Equal("PictureMenu", ui.PictureMenuForTests?.Name);
        Click(Find<Button>(ui.PictureMenuForTests!, "CtxToMix"));
        Assert.Equal("ToMixSheet", ui.SheetForTests!.Name);
        Assert.True(ui.Shell.GoBack());
        // п. 13: "View" opens the same carousel as a mix's, through the channel's pictures.
        Click(Tiles(page)[0]);
        Click(Find<Button>(ui.PictureMenuForTests!, "CtxView"));
        Assert.NotNull(ui.MixView);
        Assert.Null(ui.MixView!.Mix);
        Assert.True(ui.MixView.Pictures.Count > 1);
        Stop(app, win);
    });

    [Fact] // 31t5 → 31t3 → 31t6: a long press chooses, "Add to mix…" adds to "Favourites", "Undo" takes them out again
    public void SeveralAreChosenAndAdded() => OnPhone(dir =>
    {
        var (app, ui, win) = Started(dir);
        ui.ShowChannel("vizualhub");
        var page = ui.ChannelMix!;
        Settle();
        Tiles(page);
        var gallery = page.Gallery;
        var first = GalleryTelegram.Img("vizualhub", 30);
        gallery.StartSelecting(first);
        Settle();
        Assert.True(page.Selecting);
        Assert.False(ui.Shell.NavShown);                                    // the tabs give way to "Add to mix…"
        Assert.True(Find<Grid>(page, "SelectionBar").IsEffectivelyVisible);
        Assert.False(page.HintShown);
        gallery.Toggle(GalleryTelegram.Img("vizualhub", 29));
        Settle();
        var count = Find<TextBlock>(page, "SelectionCount");                // 32p: the number in its own run (Accent)
        Assert.Equal(T.Get("sel.count", ("n", 2)), count.Text ?? string.Concat(count.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)));
        Click(Find<Button>(page, "SelectionAdd"));
        Assert.Equal("AddChosenSheet", ui.SheetForTests!.Name);
        Assert.False(Find<Button>(ui.SheetForTests!, "AddChosenGo").IsEffectivelyEnabled);
        Find<CheckBox>(ui.SheetForTests!, "AddTo_favorites").IsChecked = true;
        Settle();
        Click(Find<Button>(ui.SheetForTests!, "AddChosenGo"));
        var fav = app.Host.Mixes!.Find("favorites")!;
        Assert.Equal(2, fav.Manual.Count);
        Assert.False(page.Selecting);                                       // "Add" ends choosing
        Assert.True(ui.Shell.NavShown, $"modal {ui.Shell.ModalOpen} top {ui.Shell.Top?.Content?.GetType().Name} depth {ui.Shell.Depth}");
        Assert.Equal(T.Get("sel.added", ("name", T.Get("mig.fav"))), ui.Shell.ToastForTests);
        Click(ui.Shell.ToastActionForTests);
        Assert.Empty(app.Host.Mixes!.Find("favorites")!.Manual);
        // Choosing ends by itself when the last tick goes; "Back" ends it too.
        gallery.StartSelecting(first);
        gallery.Toggle(first);
        Settle();
        Assert.False(page.Selecting);
        gallery.StartSelecting(first);
        Assert.True(ui.Shell.GoBack());
        Assert.False(page.Selecting);
        Stop(app, win);
    });

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-030c");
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

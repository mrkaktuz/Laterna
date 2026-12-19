using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Sharing;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.4.8 on the phone: a shared rule for landscape pictures is offered turned; a words field says what it does not take.</summary>
public class Phone048Tests
{
    private static void On(Action<AppController, PhoneUi, Window, GalleryTelegram> body, string lang = "uk", string theme = "light", int width = 412, int height = 915,
        List<string>? issues = null, bool holdPages = false)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-p048");
        var orient = TwpSettings.PlatformOrientation;
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    GalleryTelegram.MakeImage();
                    var app = Fakes.Controller(dir.FullName, screens: true, notificationsAllowed: () => false, askNotifications: () => { });
                    var tg = new GalleryTelegram { HoldPages = holdPages ? new TaskCompletionSource() : null };
                    tg.Channels["vizualhub"] = new() { Count = 30 };
                    tg.Channels["second_pics"] = new() { Count = 20 };
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "second_pics"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
                    app.Engine.SetSource(tg);
                    var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, width, height, controller: app);
                    ui.ShowHome();
                    Settle();
                    body(app, ui, win, tg);
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; }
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

    [Fact] // a rule of landscape pictures imported on a phone: «take portrait ones» offered and ticked; untick — as it was
    public void ARuleForTheOtherScreenIsOfferedTurned() => On((app, ui, win, _) =>
    {
        ui.Shell.SwitchTab(NavTab.Mixes);
        Settle();
        var rule = new MixRule { AllChannels = false, Channels = ["vizualhub"], Take = MixTake.Latest, Count = 5, Orientation = ImageOrientation.Landscape };
        foreach (var (tick, expected, name) in new[] { (true, ImageOrientation.Portrait, "Turned"), (false, ImageOrientation.Landscape, "Kept") })
        {
            ui.OpenLink(MixLink.Encode(new MixShare(name, WallpaperFit.Fill, [], rule)));
            Wait.Until(() => { Settle(); return ui.ImportForTests.Plan is not null; }, 10);
            var turn = Find<CheckBox>(ui.Shell, "ImportTurn");
            Assert.True(turn.IsChecked);
            Assert.Equal(T.Get("imp.turnPort"), ((TextBlock)turn.Content!).Text);
            turn.IsChecked = tick;
            Click(ui.ImportForTests.Add!);
            Settle();
            Assert.Equal(expected, app.Host.Mixes!.All.Single(m => m.Name == name).Rule!.Orientation);
        }
        // a rule for portrait ones fits the phone: nothing offered
        ui.OpenLink(MixLink.Encode(new MixShare("Fits", WallpaperFit.Fill, [], new MixRule { AllChannels = false, Channels = ["vizualhub"], Orientation = ImageOrientation.Portrait })));
        Wait.Until(() => { Settle(); return ui.ImportForTests.Plan is not null; }, 10);
        Assert.DoesNotContain(ui.Shell.GetVisualDescendants().OfType<CheckBox>(), c => c.Name == "ImportTurn");
    });

    [Fact] // the rule's words: more than the field takes — it says why, and the rule keeps its last words
    public void TheWordsFieldSaysWhatItDoesNotTake() => On((app, ui, win, _) =>
    {
        ui.Shell.SwitchTab(NavTab.Mixes);
        var (_, mix) = app.Host.Mixes!.Create("Слова", new MixRule { AllChannels = true, Take = MixTake.Keywords, Keywords = "море" }, auto: true);
        Settle();
        ui.ShowMix(mix!.Id);
        Settle();
        Click(Find<Button>(ui.Shell, "RuleRow"));
        Settle();
        var page = ui.RulePage!;
        var words = Find<TextBox>(page, "RuleWords");
        var err = Find<TextBlock>(page, "RuleWordsErr");
        Assert.False(err.IsVisible);
        words.Text = string.Join(",", Enumerable.Range(0, 20).Select(i => new string('ж', 16) + i));  // ≈ 700 bytes
        Settle();
        Assert.True(err.IsVisible);
        Assert.Equal(T.Get("set.src.wordTooLong"), err.Text);
        Assert.Equal("море", page.Current.Keywords);
        words.Text = string.Join(",", Enumerable.Range(0, 21).Select(i => $"w{i}"));
        Settle();
        Assert.Equal(T.Get("set.src.wordTooMany", ("n", KeywordMatcher.MaxKeywords)), err.Text);
        words.Text = "море, гори";
        Settle();
        Assert.False(err.IsVisible);
        Assert.Equal("море, гори", page.Current.Keywords);
    });
}

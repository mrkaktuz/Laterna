using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.3.0 (В4, stage 3): the "Channels" tab's states (31s–31t12) through the layout checks, uk/en × light/dark, 360 and 412.</summary>
public class PhoneChannelsRenderTests
{
    [Theory]
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheChannelsTabPassesTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-030cr");
        var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    T.DeviceKey = "app.deviceAndroid";
                    var (app, ui, win) = Ready(dir.FullName, width: width, height: height);
                    var prefix = $"phone030c-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    FirstChoiceOpen(app, ui);
                    Click(Find<Button>(ui.SheetForTests!, "FirstGo"));
                    Wait.Until(() => app.Host.Screens!.CurrentOf(ScreenKind.Home) is not null, 20);
                    Click(Find<Button>(ui.Shell, "NavChannels"));
                    Check("31s");
                    Click(Find<Button>(ui.ChannelsTab!, "Channel_vizualhub"));
                    var page = ui.ChannelMix!;
                    Wait.Until(() => page.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("tile") && b.IsEnabled), 20);
                    Check("31t");
                    Click(page.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("tile") && b.IsEnabled));
                    Check("31t2");
                    Click(Find<Button>(ui.PictureMenuForTests!, "CtxSet"));
                    Check("31t2b");
                    ui.Shell.GoBack();
                    page.Gallery.StartSelecting(GalleryTelegram.Img("vizualhub", 30));
                    page.Gallery.Toggle(GalleryTelegram.Img("vizualhub", 29));
                    Check("31t5");
                    Click(Find<Button>(page, "SelectionAdd"));
                    Check("31t3");
                    ui.Shell.GoBack();
                    Click(Find<Button>(page, "SelectionMenu"));
                    Check("31t12");
                    Click(Find<Button>(ui.MixMenuForTests!, "SelNone"));
                    Stop(app, win);
                }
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
        Assert.True(issues.Count == 0, string.Join("\n", issues.Distinct().Take(60)));
    }
}

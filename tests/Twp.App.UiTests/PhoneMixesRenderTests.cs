using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.3.0: the "Mixes" tab's states through the layout checks, uk/en × light/dark, 360 and 412.</summary>
public class PhoneMixesRenderTests
{
    [Theory]
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheMixesTabPassesTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-030mr");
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
                    var prefix = $"phone030m-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    StartScreens(app, ui);
                    var screens = app.Host.Screens!;
                    Wait.Until(() => screens.CurrentOf(ScreenKind.Home) is not null, 20);
                    app.Host.Mixes!.Create(lang == "uk" ? "Море й гори на заході сонця" : "Sea and hills at sunset", null, auto: false);
                    Click(Find<Button>(ui.Shell, "NavMixes"));
                    Check("31k");
                    Click(Find<Button>(ui.MixesTab!, "MixAdd"));
                    Click(Find<Button>(ui.Shell, "MixCreate"));                              // 0.4.6: «Створити нову»
                    Check("31k2");
                    Find<TextBox>(ui.SheetForTests!, "NewMixName").Text = "x";
                    Find<TextBox>(ui.SheetForTests!, "NewMixName").Text = "";
                    Check("31k2e");
                    Find<TextBox>(ui.SheetForTests!, "NewMixName").Text = lang == "uk" ? "Ніч" : "Night";
                    Settle();
                    Click(Find<Button>(ui.SheetForTests!, "NewMixGo"));
                    Check("31l");
                    ui.Shell.GoBack();                                   // the question: do not create
                    Check("31l2");
                    Click(Find<Button>(ui.Shell, "QuestionOk"));
                    ui.ShowMix("new");
                    Check("31m");
                    Click(Find<Button>(ui.MixPage!, "FitRow"));
                    Check("31m7");
                    ui.Shell.GoBack();
                    Click(Find<Button>(ui.MixPage!, "ColorFilter"));
                    Click(Find<Button>(ui.SheetForTests!, "Color_Mono"));
                    Check("31t9");
                    Click(Find<Button>(ui.SheetForTests!, "ColorDone"));
                    Check("31m8");
                    ui.ShowMix("favorites");
                    Check("31m2");
                    ui.Shell.GoBack();
                    ui.Shell.GoBack();
                    ui.ShowMix("new");
                    Settle();
                    Click(ui.MixPage!.GetVisualDescendants().OfType<Button>().First(b => b.Name?.StartsWith("Tile_") == true));
                    Check("31n");
                    Click(Find<Button>(ui.MixView!, "ViewerSet"));
                    Check("31o");
                    Click(Find<Button>(ui.SheetForTests!, "PutHome"));
                    Check("31o2");
                    ui.Shell.GoBack();
                    Click(Find<Button>(ui.MixView!, "ViewerToMix"));
                    Check("31p");
                    ui.Shell.GoBack();
                    Click(Find<Button>(ui.MixView!, "ViewerMore"));
                    Check("31q");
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

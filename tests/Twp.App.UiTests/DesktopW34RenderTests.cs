using Avalonia.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows 0.4.0: «Канали», a channel's page, «Добірки», a mix's page and its view in the window — layout checks and frames.</summary>
public class DesktopW34RenderTests
{
    public static IEnumerable<object[]> Variants() =>
        from lang in new[] { "uk", "en" }
        from theme in new[] { "light", "dark" }
        from size in new[] { (720, 560), (1920, 1032) }
        select new object[] { lang, theme, size.Item1, size.Item2 };

    [Theory]
    [MemberData(nameof(Variants))]
    public void ChannelsAndMixesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-w34r");
        var orient = TwpSettings.PlatformOrientation;
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    var (app, ui, win) = DesktopW2RenderTests.Desktop(dir.FullName, width, height);
                    var prefix = $"win-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    StartScreens(app, ui);
                    ui.Shell.SwitchTab(NavTab.Channels);
                    Check("W3a-list");
                    ui.ShowChannel("vizualhub");
                    Settle();
                    Check("W3a");
                    ui.Shell.SwitchTab(NavTab.Mixes);
                    Check("W4a");
                    ui.ShowMix("new");
                    Settle();
                    Check("W4m");
                    var mix = app.Host.Mixes!.Find("new")!;
                    ui.ShowMixViewer(mix, app.Host.Screens!.PicturesOf(mix), 0);
                    Settle();
                    Check("W4f");
                    // The dialogs on the run's main path: «Поставити…» and the warning over a screen's mixes.
                    Click(Find<Button>(ui.MixView!, "ViewerSet"));
                    Check("W4g");
                    Click(Find<Button>(ui.SheetForTests!, "PutHome"));
                    Check("W4h");
                    ui.Shell.GoBack();
                    Settle();
                    if (ui.Shell.ModalOpen) { ui.Shell.GoBack(); Settle(); }
                    ui.Shell.SwitchTab(NavTab.Wallpapers);
                    Settle();
                    ui.ScreensTab!.RaiseChange(Twp.Core.Mixes.ScreenKind.Home);
                    Check("W2m");
                    ui.Shell.GoBack();
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
            Assert.True(issues.Count == 0, string.Join("\n", issues));
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }
}

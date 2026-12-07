using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Engine;

namespace Twp.Core.Tests.Windows;

/// <summary>
/// Windows 0.4.0: a Windows profile of 0.2.0-rc.13 (its settings.json as rc.13 wrote it, its ticks in
/// selection.json) read by 0.4.0 — the same channels, interval, cache limit, language and update switch; nothing of
/// rc.13 deleted; its ticks do not become a mix; both screens "not set up".
/// </summary>
public class W5Rc13MoveTests
{
    // The fields rc.13's TwpSettings wrote (c8687a0), camelCase, a custom interval and limit.
    private const string Rc13Settings = """
        {"channel":"vizualhub","channels":["vizualhub","wallpapers","androidwalls"],"mode":"Posts","latestCount":30,
         "latestOrientation":"Landscape","keywords":"","keywordOrientation":"Landscape","intervalMinutes":45,"cacheLimitGb":7,
         "language":"Uk","fit":"Fit","target":"Both","syncNetwork":"Any","syncHours":6,"theme":"Dark","autoUpdate":false}
        """;
    private const string Rc13Selection = """{"version":1,"picked":["vizualhub:120","vizualhub:118","wallpapers:9"]}""";

    [Fact]
    public async Task AnRc13ProfileIsReadAsANewInstallWithItsOwnSettings()
    {
        var f = new EngineFixture();
        await using var _f = f;
        File.WriteAllText(f.Paths.SettingsFile, Rc13Settings);
        File.WriteAllText(f.Paths.SelectionFile, Rc13Selection);
        var files = Directory.GetFiles(f.Paths.Root).ToDictionary(p => p, File.ReadAllBytes);

        var settings = new SettingsStore(f.Paths.SettingsFile).LoadOrCreate();
        Assert.Equal(["vizualhub", "wallpapers", "androidwalls"], settings.AllChannels);   // not the Windows starting set
        Assert.Equal(45, settings.IntervalMinutes);
        Assert.Equal(7, settings.CacheLimitGb);
        Assert.Equal(UiLanguage.Uk, settings.Language);
        Assert.False(settings.AutoUpdate);

        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(mixes.All);                                                           // the ticks are no mix
        Assert.Equal(ScreenMode.None, screens.PlanOf(ScreenKind.Home).Mode);
        Assert.Equal(ScreenMode.None, screens.PlanOf(ScreenKind.Lock).Mode);
        await screens.ChangeIfDueAsync();
        Assert.Empty(f.Wallpaper.Set);                                                     // nothing set before a choice

        foreach (var (path, bytes) in files)                                               // rc.13's files are all there, unchanged
        {
            Assert.True(File.Exists(path), path);
            if (path == f.Paths.SelectionFile) Assert.Equal(bytes, File.ReadAllBytes(path));
        }
    }
}

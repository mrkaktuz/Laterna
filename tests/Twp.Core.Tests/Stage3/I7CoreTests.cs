using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage3;

/// <summary>Stage 3 / I7: the network of the automatic sync and the question before the first wallpaper (Android).</summary>
public class I7CoreTests
{
    private static string Temp() => Path.Combine(Path.GetTempPath(), $"laterna-i7-{Guid.NewGuid():N}.json");

    [Theory]
    [InlineData("""{"channel":"vizualhub"}""", SyncNetwork.WifiOnly)]                       // rc.7 file: no field
    [InlineData("""{"channel":"vizualhub","syncNetwork":"satellite"}""", SyncNetwork.WifiOnly)] // unknown value
    [InlineData("""{"channel":"vizualhub","syncNetwork":7}""", SyncNetwork.WifiOnly)]
    [InlineData("""{"channel":"vizualhub","syncNetwork":null}""", SyncNetwork.WifiOnly)]
    [InlineData("""{"channel":"vizualhub","syncNetwork":"Any"}""", SyncNetwork.Any)]
    [InlineData("""{"channel":"vizualhub","syncNetwork":"WifiOnly"}""", SyncNetwork.WifiOnly)]
    public void TheNetworkReadsAsWifiOnlyUnlessAnyIsWritten(string json, SyncNetwork expected)
    {
        var file = Temp();
        try
        {
            File.WriteAllText(file, json);
            Assert.Equal(expected, new SettingsStore(file).Load().SyncNetwork);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void TheNetworkIsSavedAndReadBackAndANewInstallIsWifiOnly()
    {
        var file = Temp();
        try
        {
            var store = new SettingsStore(file);
            Assert.Equal(SyncNetwork.WifiOnly, store.LoadOrCreate().SyncNetwork);
            store.Save(store.Load() with { SyncNetwork = SyncNetwork.Any });
            Assert.Equal(SyncNetwork.Any, new SettingsStore(file).Load().SyncNetwork);
            Assert.Contains("\"syncNetwork\": \"Any\"", File.ReadAllText(file));
        }
        finally { File.Delete(file); }
    }

    private static async Task<EngineFixture> Synced()
    {
        var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, 6).Select(i => Img(i)).ToArray());
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        return f;
    }

    [Fact]
    public async Task AnyNetworkSyncsOnMobileDataWithoutTheWifiNote()
    {
        await using var f = await Synced();
        f.Engine.AutoSyncAllowedProbe = () => false;                        // metered all the time
        f.Engine.ApplySettings(f.Engine.Settings with { SyncNetwork = SyncNetwork.Any });
        await f.Engine.WhenIdleAsync();
        f.Clock.Advance(TimeSpan.FromHours(7));
        Assert.False(f.Engine.WaitingForUnmetered);                         // no 14k note
        var history = f.Telegram.HistoryCalls.Count;
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.True(f.Telegram.HistoryCalls.Count > history);              // the automatic sync ran
        f.Engine.ApplySettings(f.Engine.Settings with { SyncNetwork = SyncNetwork.WifiOnly });
        f.Clock.Advance(TimeSpan.FromHours(7));
        Assert.True(f.Engine.WaitingForUnmetered);                          // back to waiting for Wi-Fi
        history = f.Telegram.HistoryCalls.Count;
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Equal(history, f.Telegram.HistoryCalls.Count);
        await f.SyncAsync();                                                 // "Update": anywhere
        Assert.True(f.Telegram.HistoryCalls.Count > history);
    }

    private static EngineFixture Asking()
    {
        var f = new EngineFixture();
        f.Wallpaper.Screens.UnionWith([WallpaperScreen.Lock, WallpaperScreen.Both]);
        f.Engine.FirstChoiceFile = f.Paths.FirstChoiceFile;
        File.WriteAllText(f.Paths.FirstChoiceFile, "");
        f.Telegram.Post(Enumerable.Range(1, 3).Select(i => Img(i)).ToArray());
        return f;
    }

    [Fact]
    public async Task ANewInstallSetsNothingUntilThePersonChooses()
    {
        await using var f = Asking();
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.Equal(3, f.Engine.Status.ImageCount);                        // the cache is filled
        Assert.True(f.Engine.AwaitingFirstChoice);
        Assert.NotNull(f.Engine.FirstCandidate);
        f.Clock.Advance(TimeSpan.FromHours(2));
        await f.Engine.TickAsync();                                          // the schedule
        Assert.False(await f.Engine.RotateIfDueAsync(TimeSpan.FromMinutes(5))); // the background job
        Assert.False(await f.Engine.NextAsync());                            // "Next"
        Assert.Empty(f.Wallpaper.Set);
        Assert.Null(f.Engine.Current);

        var candidate = f.Engine.FirstCandidate!;
        f.Engine.ApplySettings(f.Engine.Settings with { Target = WallpaperScreen.Lock });
        Assert.Empty(f.Wallpaper.Set);                                       // "Save" while asking sets nothing
        Assert.True(f.Engine.AwaitingFirstChoice);
        Assert.True(await f.Engine.ChooseFirstAsync());
        Assert.Equal([WallpaperScreen.Lock], f.Wallpaper.SetScreens);
        Assert.Equal(candidate.Key, f.Engine.Current?.Key);                  // the picture of the preview
        Assert.False(f.Engine.AwaitingFirstChoice);
        Assert.False(File.Exists(f.Paths.FirstChoiceFile));
        Assert.Equal(WallpaperScreen.Lock, new SettingsStore(f.Paths.SettingsFile).Load().Target);

        f.Clock.Advance(TimeSpan.FromHours(2));
        await f.Engine.TickAsync();                                          // the schedule goes on, to the lock screen
        Assert.Equal(2, f.Wallpaper.Set.Count);
        Assert.Equal(WallpaperScreen.Lock, f.Wallpaper.SetScreens[^1]);
    }

    [Fact]
    public async Task NotNowSurvivesARestart()
    {
        await using var f = Asking();
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.RestartAsync();
        f.Engine.FirstChoiceFile = f.Paths.FirstChoiceFile;
        Assert.True(f.Engine.AwaitingFirstChoice);
        f.Clock.Advance(TimeSpan.FromHours(2));
        Assert.False(await f.Engine.RotateIfDueAsync(TimeSpan.FromMinutes(5)));
        Assert.Empty(f.Wallpaper.Set);
    }

    [Fact]
    public async Task WithoutTheMarkerTheFirstWallpaperIsSetAsBefore()
    {
        await using var f = new EngineFixture();                              // an update from rc.7, or Windows
        f.Engine.FirstChoiceFile = f.Paths.FirstChoiceFile;                   // no file there
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.False(f.Engine.AwaitingFirstChoice);
        Assert.Null(f.Engine.FirstCandidate);
        Assert.Single(f.Wallpaper.Set);
    }

    [Fact]
    public void OnlyAStartWithoutSettingsIsANewInstall()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-i7-new");
        try
        {
            var paths = new AppPaths(Path.Combine(dir.FullName, "app"));
            Assert.True(FirstChoice.MarkIfNewInstall(paths));                   // no settings.json: asks
            Assert.True(File.Exists(paths.FirstChoiceFile));
            new SettingsStore(paths.SettingsFile).LoadOrCreate();
            File.Delete(paths.FirstChoiceFile);                                 // chosen
            Assert.False(FirstChoice.MarkIfNewInstall(paths));                  // settings there (an update): not asked
            Assert.False(File.Exists(paths.FirstChoiceFile));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task ThePictureOfTheQuestionStaysWhileTheSyncGoesOnAndIsTheOneSet()
    {
        await using var f = Asking();
        f.Engine.ApplySettings(f.Engine.Settings with { LatestCount = 100 }); // all the new posts stay in the rotation
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var shown = f.Engine.FirstCandidate!;
        for (var round = 0; round < 3; round++)
        {
            f.Telegram.Post(Enumerable.Range(10 + round * 10, 10).Select(i => Img(i)).ToArray());
            await f.SyncAsync();                                                 // more pictures under the question
            Assert.Equal(shown.Key, f.Engine.FirstCandidate!.Key);
        }
        Assert.True(await f.Engine.ChooseFirstAsync());
        Assert.Equal(shown.Key, f.Engine.Current?.Key);                          // exactly the picture of the preview
        Assert.Single(f.Wallpaper.Set);
    }
}

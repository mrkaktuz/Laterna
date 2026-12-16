using System.Globalization;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.App.Tests;

/// <summary>Windows 0.4.0: the tray's first line and tooltip with screens.</summary>
[Collection("UI language")] // the UI language is one for the process: tests that set it never run side by side
public class W1TrayTests
{
    private sealed class NoWallpaper : IWallpaperSetter
    {
        public bool Supports(WallpaperScreen screen) => true;
        public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static EngineStatus St(EngineState state = EngineState.Ok) => new(state, DateTimeOffset.Now, null, 10, "k", true, false, false, false);

    private static (WallpaperEngine Engine, MixStore Mixes, Screens Desk) Desk()
    {
        var paths = new AppPaths(Directory.CreateTempSubdirectory("laterna-tray").FullName);
        paths.EnsureCreated();
        var engine = new WallpaperEngine(paths, new NoWallpaper());
        var mixes = new MixStore(paths.MixesFile);
        return (engine, mixes, new Screens(engine, mixes, new NoWallpaper(), paths.ScreensFile));
    }

    private static void InEnglish(Action<WallpaperEngine, MixStore, Screens> check)
    {
        var (engine, mixes, desk) = Desk();
        try
        {
            lock (typeof(T))
            {
                var old = T.Culture;
                T.Culture = CultureInfo.GetCultureInfo("en");
                try { check(engine, mixes, desk); }
                finally { T.Culture = old; }
            }
        }
        finally { engine.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
    }

    [Fact]
    public void TheFirstLineSaysWhatTheDesktopDoes() => InEnglish((engine, mixes, desk) =>
    {
        Assert.Equal("Desktop isn’t set up yet", TrayController.DeskStatus(St(), desk));
        var night = mixes.Create("Night", new MixRule { Count = 10 }, auto: true).Mix!;
        var day = mixes.Create("Day", new MixRule { Count = 10 }, auto: true).Mix!;
        desk.FollowMixes(ScreenKind.Home, [night.Id], 60, QueueOrder.Newest);
        Assert.Equal("Desktop: “Night”, every hour", TrayController.DeskStatus(St(), desk));
        desk.FollowMixes(ScreenKind.Home, [night.Id, day.Id], 180, QueueOrder.Newest);
        Assert.Equal($"Desktop: “Night and 1 more”, {T.Every(180)}", TrayController.DeskStatus(St(), desk));
        desk.Pause(ScreenKind.Home, true);
        Assert.Equal("Desktop is paused", TrayController.DeskStatus(St(), desk));
        desk.SetMode(ScreenKind.Home, ScreenMode.Off);
        Assert.Equal("Desktop: Laterna leaves it alone", TrayController.DeskStatus(St(), desk));
    });

    [Fact]
    public void AProblemComesFirst() => InEnglish((engine, mixes, desk) =>
    {
        var night = mixes.Create("Night", new MixRule { Count = 10 }, auto: true).Mix!;
        desk.FollowMixes(ScreenKind.Home, [night.Id], 60, QueueOrder.Newest);
        Assert.Equal(T.Get("tray.st.login"), TrayController.DeskStatus(St(EngineState.Login), desk));
        Assert.Equal(T.Get("tray.st.offline"), TrayController.DeskStatus(St(EngineState.Offline), desk));
    });

    [Fact]
    public void TheTipHasTwoLinesAndFitsWindows() => InEnglish((engine, mixes, desk) =>
    {
        var night = mixes.Create("Night", new MixRule { Count = 10 }, auto: true).Mix!;
        desk.FollowMixes(ScreenKind.Home, [night.Id], 60, QueueOrder.Newest);
        var tip = TrayController.DeskTip(TrayController.DeskStatus(St(), desk), desk);
        Assert.StartsWith("Laterna\n", tip);
        Assert.Contains("next at", tip);                                  // a mix runs: when the next one comes
        Assert.True(TrayController.DeskTip(new string('x', 300), desk).Length <= 127);
    });
}

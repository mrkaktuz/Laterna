#if TWP_TEST_EXE
using Twp.App;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.0 — test builds only: <c>Laterna.exe --selftest-desktop</c> fills the cache from
/// <see cref="TestSource"/> through the engine's own sync; a mix on the "Desktop" screen changes the wallpaper through
/// the real setter ("Fill", then "Fit") and Windows' current wallpaper is read back (HKCU\Control Panel\Desktop\WallPaper);
/// a paused screen does not change. Logs "Desktop self-check ok|failed (…)"; exit code 0 / 1.
/// No window, no tray; the CI step runs it on a Windows runner instead of an early check on a laptop at hand.
/// </summary>
internal static class DesktopSelfCheck
{
    public const string Arg = "--selftest-desktop";

    public static int Run() => RunAsync().GetAwaiter().GetResult();

    private static async Task<int> RunAsync()
    {
        string result;
        var ok = false;
        try
        {
            var host = AppHost.Current;
            var engine = host.Engine;
            if (engine.HasSource) throw new InvalidOperationException("signed in");
            var source = new TestSource();
            engine.OnNetworkChanged(true);
            engine.SetSource(source, syncNow: false);
            try
            {
                await engine.SyncNowAsync();
                await engine.WhenIdleAsync();
                for (var wait = 0; wait < 60 && !engine.Settings.AllChannels.All(engine.IsReady); wait++)
                {
                    await engine.DeepTask;
                    await Task.Delay(500);
                }
                // The screens change the wallpapers; a new installation sets nothing before the first choice.
                var screens = host.Screens ?? throw new InvalidOperationException("no screens");
                var mixes = host.Mixes ?? throw new InvalidOperationException("no mixes");
                // A new Windows installation: the desktop not set up, the lock screen "off" — nothing set before a choice.
                var setBeforeChoice = screens.PlanOf(ScreenKind.Home).Mode != ScreenMode.None || screens.PlanOf(ScreenKind.Lock).Mode is not (ScreenMode.None or ScreenMode.Off)
                    || screens.CurrentOf(ScreenKind.Home) is not null || screens.CurrentOf(ScreenKind.Lock) is not null;
                var mix = mixes.Create("Self-check", new MixRule { Count = 10, Orientation = ImageOrientation.Landscape }, auto: true).Mix
                    ?? throw new InvalidOperationException("mix not made");
                screens.FollowMixes(ScreenKind.Home, [mix.Id], 30, QueueOrder.Newest);
                await engine.SyncNowAsync();
                await engine.WhenIdleAsync();
                await engine.MasterTask;
                var count = screens.PicturesOf(mix).Count(i => engine.PathOf(i) is not null);
                // "Fill": Windows shows the picture's cache file itself.
                var changed = await screens.NextAsync(ScreenKind.Home);
                var ours = screens.CurrentOf(ScreenKind.Home) is { } c ? engine.PathOf(c) : null;
                var shown = host.Wallpaper.CurrentPath();
                var fillOk = changed && ours is not null && string.Equals(Path.GetFullPath(ours), shown, StringComparison.OrdinalIgnoreCase);
                // "Fit": a picture made for the desktop frame (the whole picture over a blurred copy), not the original.
                mixes.SetFit(mix.Id, WallpaperFit.Fit);
                var fitChanged = await screens.NextAsync(ScreenKind.Home);
                var fitShown = host.Wallpaper.CurrentPath();
                var fitOk = fitChanged && fitShown is not null && Path.GetFileName(fitShown).StartsWith("fit-", StringComparison.Ordinal) && File.Exists(fitShown);
                // Paused, a due change changes nothing.
                screens.Pause(ScreenKind.Home, true);
                var pausedChanged = await screens.ChangeIfDueAsync(TimeSpan.FromDays(1));
                screens.Pause(ScreenKind.Home, false);
                // The lock screen — its own mix, then "like the desktop" (when the system lets this user change it).
                var lockText = "lock not supported here";
                var lockOk = true;
                if (host.Wallpaper.Supports(WallpaperScreen.Lock))
                {
                    screens.FollowMixes(ScreenKind.Lock, [mix.Id], 60, QueueOrder.Random);
                    var lockChanged = await screens.NextAsync(ScreenKind.Lock);
                    var lockOurs = host.Wallpaper.IsOurs(WallpaperScreen.Lock);
                    var homeKept = screens.CurrentOf(ScreenKind.Home)?.Key;
                    screens.SetMode(ScreenKind.Lock, ScreenMode.LikeHome);
                    var likeChanged = await screens.NextAsync(ScreenKind.Home);
                    var likeOurs = host.Wallpaper.IsOurs(WallpaperScreen.Lock);
                    var same = screens.CurrentOf(ScreenKind.Lock)?.Key == screens.CurrentOf(ScreenKind.Home)?.Key && homeKept is not null;
                    lockOk = lockChanged && lockOurs == true && likeChanged && likeOurs == true && same;
                    lockText = lockOk ? "lock own and like desktop" : $"lock own {lockChanged}/{lockOurs}, like desktop {likeChanged}/{likeOurs}/{same}, failure {screens.FailureOf(ScreenKind.Lock)?.Reason ?? "-"}";
                }
                ok = count >= 2 && !setBeforeChoice && fillOk && fitOk && !pausedChanged && host.Wallpaper.IsOurs(WallpaperScreen.Home) == true && lockOk;
                result = ok ? $"ok ({count} images, fill {Path.GetFileName(shown)}, fit {Path.GetFileName(fitShown)}, pause held, {lockText})"
                    : $"failed (images {count}, set before choice {setBeforeChoice}, fill {fillOk} [{Path.GetFileName(ours) ?? "-"} / {Path.GetFileName(shown) ?? "-"}], " +
                      $"fit {fitOk} [{Path.GetFileName(fitShown) ?? "-"}], paused changed {pausedChanged}, {lockText})";
            }
            finally
            {
                if (engine.SourceIs(source)) engine.SetSource(null, syncNow: false);
            }
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name}: {ex.Message})"; }
        AppLog.Key($"Desktop self-check {result}");
        return ok ? 0 : 1;
    }
}
#endif

#if TWP_TEST_APK
using Android.App;
using Android.App.Job;
using Android.Content;
using Twp.App;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.Android.Platform;

/// <summary>
/// Test APKs only (I3, checked by tools/android-smoke.sh in logcat), one line each, "… self-check ok (…)" or
/// "… failed (…)": the background jobs are planned as intended and a new interval replaces them (I3.3); the cache filled
/// from <see cref="TestSource"/> and "Next" within 3 s (I3.8); the rotation job changes the wallpaper (I3.4); a huge
/// image goes onto every screen through the real setter without running out of memory (I3.1, I3.2).
/// </summary>
internal static class SelfChecks
{
    /// <summary>The seed check leaves this file: the next rotation job counts as due (the smoke test forces it).</summary>
    private static string RotateNowMarker => Path.Combine(AppHost.Current.Paths.Root, "selfcheck-rotate-now");

    /// <summary>At every start: the jobs are planned for the settings (nothing is scheduled again here).</summary>
    public static void Jobs(Context context, Twp.Core.Settings.TwpSettings settings)
    {
        string result;
        try
        {
            var scheduler = (JobScheduler)context.GetSystemService(Context.JobSchedulerService)!;
            result = Planned(scheduler, settings) ?? "ok";
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name})"; }
        Log($"Jobs self-check {result}");
    }

    /// <summary>
    /// Intent extra laterna.selftest=jobs (I3.3): 15 min, then 1 h — exactly one rotation job each time, with that period;
    /// then back to the settings. Only on request: replacing the jobs at every start would cancel a job being started.
    /// </summary>
    public static void JobsReplace(Context context)
    {
        var settings = AppHost.Current.Engine.Settings;
        string result;
        try
        {
            var scheduler = (JobScheduler)context.GetSystemService(Context.JobSchedulerService)!;
            result = Planned(scheduler, settings) ?? "ok";
            if (result == "ok")
            {
                BackgroundJobs.Schedule(context, settings with { IntervalMinutes = 15 });
                result = Planned(scheduler, settings with { IntervalMinutes = 15 }) ?? "ok";
                if (result == "ok")
                {
                    BackgroundJobs.Schedule(context, settings with { IntervalMinutes = 60 });
                    result = Planned(scheduler, settings with { IntervalMinutes = 60 }) ?? "ok";
                }
                if (result == "ok")
                {
                    // I7: the other network choice replaces the sync job (one, the other constraint), the rotation stays.
                    // From the 1 h plan just made: only the network differs, so the rotation must stay as it is.
                    var other = settings with { IntervalMinutes = 60, SyncNetwork = settings.SyncNetwork == SyncNetwork.Any ? SyncNetwork.WifiOnly : SyncNetwork.Any };
                    var period = scheduler.GetPendingJob(BackgroundJobs.RotationJob)?.IntervalMillis;
                    BackgroundJobs.Schedule(context, other);
                    result = Planned(scheduler, other)
                        ?? (scheduler.GetPendingJob(BackgroundJobs.RotationJob)?.IntervalMillis != period ? "failed (rotation re-planned on a network change)" : "ok");
                }
                BackgroundJobs.Schedule(context, settings);
                result = result == "ok" ? Planned(scheduler, settings) ?? "ok" : result;
            }
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name})"; }
        Log($"Jobs replace self-check {result}");
    }

    /// <summary>Null when the jobs are as they should be for this interval, else why not.</summary>
    private static string? Planned(JobScheduler scheduler, TwpSettings settings)
    {
        var intervalMinutes = settings.IntervalMinutes;
        var unmetered = BackgroundWork.SyncNeedsUnmetered(settings);
        var all = scheduler.AllPendingJobs.ToList();
        var rotations = all.Count(j => j.Id == BackgroundJobs.RotationJob);
        var syncs = all.Count(j => j.Id == BackgroundJobs.SyncJob);
        var rotation = scheduler.GetPendingJob(BackgroundJobs.RotationJob);
        var sync = scheduler.GetPendingJob(BackgroundJobs.SyncJob);
        var wanted = (long)TimeSpan.FromMinutes(Math.Max(15, intervalMinutes)).TotalMilliseconds;
        return rotation is null || sync is null ? "failed (not planned)"
            : rotations != 1 || syncs != 1 ? $"failed ({rotations} rotation and {syncs} sync jobs)"
            : !rotation.IsPersisted || !sync.IsPersisted ? "failed (not kept over a reboot)"
            : rotation.IntervalMillis != wanted ? $"failed (rotation every {rotation.IntervalMillis / 60000} min, not {intervalMinutes})"
            : sync.IntervalMillis != (long)settings.SyncInterval.TotalMilliseconds ? $"failed (sync every {sync.IntervalMillis / 3600000} h, not {settings.SyncInterval.TotalHours:0})"
            : sync.RequiredNetwork is null ? "failed (sync without a network constraint)"
            : BackgroundJobs.Unmetered(sync) != unmetered ? $"failed (sync {(unmetered ? "without" : "with")} the Wi-Fi constraint)"
            : rotation.RequiredNetwork is not null ? "failed (rotation needs a network)"
            : null;
    }

    /// <summary>
    /// Intent extra laterna.selftest=seed (not signed in): fills the cache from <see cref="TestSource"/> through the engine's
    /// own sync, times "Next" (I3.8: ≤ 3 s for a picture of about 5 MB), drops the stand-in and leaves the marker for
    /// the rotation job.
    /// </summary>
    public static async Task SeedAsync()
    {
        var engine = AppHost.Current.Engine;
        string result;
        try
        {
            if (engine.HasSource) { Log("Seed self-check skipped (signed in)"); return; }
            var source = new TestSource();
            engine.OnNetworkChanged(true);
            engine.SetSource(source, syncNow: false);
            try
            {
                await engine.SyncNowAsync();
                await engine.WhenIdleAsync();
                // 0.3.2: a channel is used once its first pictures are here (all of them, when it has fewer than 50 and
                // its index reached its start — the deep run after the sync tells that).
                for (var wait = 0; wait < 60 && !engine.Settings.AllChannels.All(engine.IsReady); wait++)
                {
                    await engine.DeepTask;
                    await Task.Delay(500);
                }
                // 0.3.0: the engine only syncs and downloads; the screens change the wallpapers. A clean install sets
                // nothing by itself (both screens "not set up" until the first choice).
                var screens = AppHost.Current.Screens ?? throw new InvalidOperationException("no screens");
                var wm = global::Android.App.WallpaperManager.GetInstance(global::Android.App.Application.Context)!;
                var setBeforeChoice = !screens.NothingSetUp || screens.CurrentOf(Twp.Core.Mixes.ScreenKind.Home) is not null;
                // 0.3.1: no built-in mixes — the check makes its own (what 0.3.0's «Нове з каналів» was) and follows it.
                var mixes = AppHost.Current.Mixes ?? throw new InvalidOperationException("no mixes");
                var seed = mixes.All.FirstOrDefault(m => m.Name == "Self-check")
                    ?? mixes.Create("Self-check", new Twp.Core.Mixes.MixRule { Count = 10 }, auto: true).Mix ?? throw new InvalidOperationException("mix not made");
                screens.FollowMixes(Twp.Core.Mixes.ScreenKind.Home, [seed.Id], 30, Twp.Core.Mixes.QueueOrder.Newest);
                await engine.SyncNowAsync();
                await engine.WhenIdleAsync();
                var count = screens.PicturesOf(seed).Count(i => engine.PathOf(i) is not null);
                // The best of three: a CI emulator has slow moments of its own (one Next took 6 s there, the next ones 1–2 s).
                var changed = true;
                var best = TimeSpan.MaxValue;
                for (var i = 0; i < 3; i++)
                {
                    var idBefore = wm.GetWallpaperId(global::Android.App.WallpaperManagerFlags.System);
                    var one = System.Diagnostics.Stopwatch.StartNew();
                    changed &= await screens.NextAsync(Twp.Core.Mixes.ScreenKind.Home);
                    one.Stop();
                    changed &= wm.GetWallpaperId(global::Android.App.WallpaperManagerFlags.System) != idBefore;
                    if (one.Elapsed < best) best = one.Elapsed;
                }
                var clock = new { Elapsed = best };
                // Stage 4 (I2.9), per screen now: paused, a due background change changes nothing; "Play" lets it change again.
                bool pauseHeld;
                screens.Pause(Twp.Core.Mixes.ScreenKind.Home, true);
                try
                {
                    var idBefore = wm.GetWallpaperId(global::Android.App.WallpaperManagerFlags.System);
                    var pausedChanged = await BackgroundWork.RotateAsync(AppHost.Current, TimeSpan.FromDays(2));
                    pauseHeld = !pausedChanged && wm.GetWallpaperId(global::Android.App.WallpaperManagerFlags.System) == idBefore;
                }
                finally { screens.Pause(Twp.Core.Mixes.ScreenKind.Home, false); } // never leave the test APK paused
                var size = screens.CurrentOf(Twp.Core.Mixes.ScreenKind.Home) is { } current && engine.PathOf(current) is { } path ? new FileInfo(path).Length / 1024.0 / 1024 : 0;
                result = count < 2 ? $"failed ({count} images)"
                    : setBeforeChoice ? "failed (a wallpaper was set before the first choice)"
                    : !pauseHeld ? "failed (the paused screen changed the wallpaper)"
                    : !changed ? "failed (Next did not change)"
                    : clock.Elapsed > TimeSpan.FromSeconds(3) ? $"failed (Next took {clock.Elapsed.TotalSeconds:0.0} s)"
                    : $"ok ({count} images, Next {clock.Elapsed.TotalSeconds:0.0} s, {size:0.0} MB, first choice waited, pause held)";
            }
            finally
            {
                if (engine.SourceIs(source)) engine.SetSource(null, syncNow: false);
            }
            File.WriteAllText(RotateNowMarker, "");
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name})"; }
        Log($"Seed self-check {result}");
    }

    /// <summary>The rotation job of a test APK: as in a real one, due at once after the seed check; logs the ids.</summary>
    public static async Task RotationJobAsync(Context context, TimeSpan? early)
    {
        var due = File.Exists(RotateNowMarker);
        if (due) File.Delete(RotateNowMarker);
        var wm = WallpaperManager.GetInstance(context)!;
        var before = wm.GetWallpaperId(WallpaperManagerFlags.System);
        var changed = await BackgroundWork.RotateAsync(AppHost.Current, due ? TimeSpan.FromDays(2) : early);
        var after = wm.GetWallpaperId(WallpaperManagerFlags.System);
        Log($"Rotation job: {(changed ? "changed" : "not due")}, wallpaper id {before} -> {after}");
    }

    /// <summary>
    /// Intent extra laterna.selftest=keepalive / keepalive-off (0.3.6): «Працювати постійно» is off by default; on — the
    /// foreground service comes up; the alarm's one-off job is asked for (its own line in logcat says it ran); off — the
    /// service goes. The smoke script looks at the service and the alarm from outside as well.
    /// </summary>
    public static async Task KeepAliveAsync(Context context, bool on)
    {
        var name = on ? "Keep alive" : "Keep alive off";
        string result;
        try
        {
            var engine = AppHost.Current.Engine;
            for (var i = 0; i < 40 && !MainActivity.Resumed; i++) await Task.Delay(250); // it starts only with the app on screen
            var before = engine.Settings.KeepAlive;
            var errors = engine.ApplySettings(engine.Settings with { KeepAlive = on });
            for (var i = 0; i < 60 && KeepAliveService.Current is null == on; i++) await Task.Delay(250);
            var running = KeepAliveService.Current is not null;
            if (on) BackgroundBoost.RunNow(context);
            result = before == on ? $"failed (it was {(before ? "on" : "off")} already)"
                : errors.Count > 0 ? "failed (settings not applied)"
                : running != on ? $"failed (the service is {(running ? "still there" : "not there")})"
                : "ok";
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name})"; }
        Log($"{name} self-check {result}");
    }

    /// <summary>
    /// Intent extra laterna.selftest=tablet (stage 5, T0): the facts of this device in one line — the smallest width and
    /// the window in dp, the display in px, the density, what the launcher asks for (DesiredMinimum), the orientation —
    /// then a probe picture (four coloured quarters, a frame, 1600×1000) set once with "Fill" on both screens; the smoke
    /// script takes the home screen in portrait and in landscape after it (does the system keep the middle?).
    /// </summary>
    public static async Task TabletProbeAsync(Context context, string way = "app")
    {
        string result;
        var file = Path.Combine(AppHost.Current.Paths.Root, "selfcheck-tablet-probe.png");
        try
        {
            var c = context.Resources!.Configuration!;
            var m = context.Resources.DisplayMetrics!;
            var wm = WallpaperManager.GetInstance(context)!;
            var facts = $"sw {c.SmallestScreenWidthDp} dp, window {c.ScreenWidthDp}x{c.ScreenHeightDp} dp, display {m.WidthPixels}x{m.HeightPixels} px, density {m.Density:0.##}, "
                + $"desired {wm.DesiredMinimumWidth}x{wm.DesiredMinimumHeight}, orientation {c.Orientation}, requested {MainActivity.Current?.RequestedOrientation}, "
                + $"manifest {Manifest(context)}";
            // T2: a coded grid, 2400×1000 (wider than the screen either way): 12 columns × 5 rows of 200 px, the colour is
            // the place — red 20 + 20·column, green 20 + 40·row, blue 200 — so a screenshot tells which part of the picture
            // each position shows and at what scale (tools/android-tablet.sh reads it).
            var (gw, gh) = way switch { "app-tall" => (1000, 2400), "app-169" => (1920, 1080), "app-916" => (1080, 1920), _ => (2400, 1000) };
            using (var bmp = ProbeGrid(gw, gh))
            {
                await using var fs = File.Create(file);
                bmp.Compress(global::Android.Graphics.Bitmap.CompressFormat.Png!, 100, fs);
            }
            switch (way)
            {
                case "whole": // the whole picture, no crop hint
                    await using (var s = File.OpenRead(file)) wm.SetStream(s, null, false, WallpaperManagerFlags.System | WallpaperManagerFlags.Lock);
                    break;
                case "cover": // T2 plan: cut to at most the screen's landscape proportions, scaled to cover a square of the longer side
                {
                    var b = WindowBounds(context);
                    int l = Math.Max(b.W, b.H), sh = Math.Min(b.W, b.H);
                    using var src = global::Android.Graphics.BitmapFactory.DecodeFile(file)!;
                    var maxAspect = (double)l / sh;
                    int cw = src.Width, ch = src.Height;
                    if ((double)cw / ch > maxAspect) cw = (int)Math.Round(ch * maxAspect);
                    else if ((double)ch / cw > maxAspect) ch = (int)Math.Round(cw * maxAspect);
                    var scale = Math.Max((float)l / cw, (float)l / ch);
                    using var matrix = new global::Android.Graphics.Matrix();
                    matrix.SetScale(scale, scale);
                    using var cut = global::Android.Graphics.Bitmap.CreateBitmap(src, (src.Width - cw) / 2, (src.Height - ch) / 2, cw, ch, matrix, true)!;
                    using var jpeg = new MemoryStream();
                    cut.Compress(global::Android.Graphics.Bitmap.CompressFormat.Jpeg!, 95, jpeg);
                    jpeg.Position = 0;
                    wm.SetStream(jpeg, null, false, WallpaperManagerFlags.System | WallpaperManagerFlags.Lock);
                    facts += $", cover {cut.Width}x{cut.Height}";
                    break;
                }
                default: // "app", "app-tall", "app-169", "app-916" — Fill; "app-fit", "app-stretch": as the app sets it (T2a)
                    var fit = way switch { "app-fit" => Twp.Core.Settings.WallpaperFit.Fit, "app-stretch" => Twp.Core.Settings.WallpaperFit.Stretch, _ => Twp.Core.Settings.WallpaperFit.Fill };
                    if (AppHost.Current.Wallpaper is AndroidWallpaperSetter setter) setter.Fit = fit;
                    try { await AppHost.Current.Wallpaper.SetAsync(file, WallpaperScreen.Both); }
                    finally { if (AppHost.Current.Wallpaper is AndroidWallpaperSetter back) back.Fit = Twp.Core.Settings.WallpaperFit.Fill; }
                    break;
            }
            result = $"ok ({way}; {facts})";
        }
        catch (Exception ex) { result = $"failed ({way}; {ex.GetType().Name})"; }
        finally { try { File.Delete(file); } catch (Exception) { } }
        Log($"Tablet probe {result}");
    }

    /// <summary>
    /// The grid (T2a): steps of 200 px — red 20 + 20·step along the long side (≤ 12 steps), green 20 + 40·step along the
    /// short side (≤ 6), blue 200; a tall one is the same turned. Read back by tools/probe-grid.py.
    /// </summary>
    private static global::Android.Graphics.Bitmap ProbeGrid(int width, int height)
    {
        var bmp = global::Android.Graphics.Bitmap.CreateBitmap(width, height, global::Android.Graphics.Bitmap.Config.Argb8888!)!;
        var canvas = new global::Android.Graphics.Canvas(bmp);
        using var paint = new global::Android.Graphics.Paint();
        var tall = height > width;
        for (var x = 0; x < width; x += 200)
            for (var y = 0; y < height; y += 200)
            {
                int a = (tall ? y : x) / 200, b = (tall ? x : y) / 200;
                paint.Color = global::Android.Graphics.Color.Rgb(20 + 20 * a, 20 + 40 * b, 200);
                canvas.DrawRect(x, y, x + 200, y + 200, paint);
            }
        return bmp;
    }

    /// <summary>
    /// Intent extra laterna.selftest=ready with laterna.probe=prepare | set (T2a.6, review): the ready file per position —
    /// "prepare" makes a heavy picture (a 2400×1600 PNG) ready for this position ahead; "set" sets it and says how many
    /// decodes that took and whether a ready file was used. The tablet script: prepare, set (0 decodes, ready), turn, set
    /// (1: made for the new position), set again (0).
    /// </summary>
    public static async Task ReadyAsync(string step)
    {
        string result;
        try
        {
            var host = AppHost.Current;
            // A name the cache would own (ready files are made only for those), in a folder of its own, not the cache.
            var dir = Directory.CreateDirectory(Path.Combine(host.Paths.Root, "selfcheck-ready")).FullName;
            var file = Path.Combine(dir, "selfcheck_1_1.png");
            if (step == "prepare" || !File.Exists(file))
                await using (var fs = File.Create(file)) TestSource.WritePicture(fs, 11, 2400, 1600, noise: 8);
            int made = AndroidWallpaperSetter.ReadyMade, sets = AndroidWallpaperSetter.ReadySets;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (step == "prepare") await host.Wallpaper.PrepareAsync(file);
            else await host.Wallpaper.SetAsync(file, WallpaperScreen.Home);
            clock.Stop();
            var (fw, fh) = AndroidWallpaperSetter.DisplaySize();
            result = $"{step} ok ({clock.Elapsed.TotalSeconds:0.00} s; decoded {AndroidWallpaperSetter.ReadyMade - made}, set from a ready file {AndroidWallpaperSetter.ReadySets - sets}, frame {fw}x{fh})";
        }
        catch (Exception ex) { result = $"{step} failed ({ex.GetType().Name})"; }
        Log($"Ready self-check {result}");
    }

    /// <summary>
    /// Intent extra laterna.selftest=next (T2a.6, after "seed"): one "Next" on the home screen, timed; the tablet script
    /// reads the log around it (a ready file used, or a decode) in each position.
    /// </summary>
    public static async Task NextAsync()
    {
        string result;
        try
        {
            var screens = AppHost.Current.Screens ?? throw new InvalidOperationException("no screens");
            int made = AndroidWallpaperSetter.ReadyMade, sets = AndroidWallpaperSetter.ReadySets;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var changed = await screens.NextAsync(Twp.Core.Mixes.ScreenKind.Home);
            clock.Stop();
            var (fw, fh) = AndroidWallpaperSetter.DisplaySize();
            var counts = $"decoded {AndroidWallpaperSetter.ReadyMade - made}, set from a ready file {AndroidWallpaperSetter.ReadySets - sets}, frame {fw}x{fh}";
            result = changed ? $"ok ({clock.Elapsed.TotalSeconds:0.00} s; {counts})" : $"failed (not changed; {counts})";
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name})"; }
        Log($"Next self-check {result}");
    }

    private static (int W, int H) WindowBounds(Context context)
    {
        var wmgr = global::Android.Runtime.Extensions.JavaCast<global::Android.Views.IWindowManager>(context.GetSystemService(Context.WindowService))!;
        var r = wmgr.MaximumWindowMetrics.Bounds;
        return (r.Width(), r.Height());
    }

    /// <summary>
    /// The orientation the system took from the manifest. CI 03.12: an @integer from values / values-sw600dp gave a tablet
    /// the phone's portrait (resolved without the screen's width); the manifest now asks none — "Unspecified" everywhere.
    /// </summary>
    private static string Manifest(Context context)
    {
        try
        {
            var info = context.PackageManager!.GetActivityInfo(new ComponentName(context, Java.Lang.Class.FromType(typeof(MainActivity))),
                global::Android.Content.PM.PackageManager.ComponentInfoFlags.Of(0));
            return info.ScreenOrientation.ToString();
        }
        catch (Java.Lang.Exception ex) { return ex.GetType().Name; }
    }

    /// <summary>Started by the test intent extra laterna.selftest=wallpaper (the smoke script; changes the wallpaper).</summary>
    public static async Task WallpaperAsync(Context context)
    {
        var host = AppHost.Current;
        var file = Path.Combine(host.Paths.Root, "selfcheck-6000x3990.png");
        string result;
        try
        {
            // A noisy picture: as big on disk as a real 6000×3990 photo as PNG and decoded like one (I3.2: 35 MB).
            await using (var fs = File.Create(file)) TestSource.WritePicture(fs, 7, 6000, 3990, noise: 8);
            var wm = WallpaperManager.GetInstance(context)!;
            var failures = new List<string>();
            var slowest = TimeSpan.Zero;
            // T2a.8 (review): the peak PSS sampled every 100 ms while the pictures are set (a dumpsys from outside takes
            // about a second and misses a decode's peak).
            long peakKb = 0;
            using var sampling = new CancellationTokenSource();
            var sampler = Task.Run(async () =>
            {
                while (!sampling.IsCancellationRequested)
                {
                    peakKb = Math.Max(peakKb, global::Android.OS.Debug.Pss);
                    try { await Task.Delay(100, sampling.Token); } catch (OperationCanceledException) { }
                }
            });
            // I3.1: "Home" changes the home screen and leaves the lock screen, "Lock" the other way round, "Both"
            // both. A lock screen that mirrored the home one (id −1) gets the old home image moved to it by the system:
            // a new id, the same picture — not a change by Laterna.
            try
            {
            foreach (var screen in new[] { WallpaperScreen.Both, WallpaperScreen.Home, WallpaperScreen.Lock })
            {
                int home = wm.GetWallpaperId(WallpaperManagerFlags.System), lockId = wm.GetWallpaperId(WallpaperManagerFlags.Lock);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                await host.Wallpaper.SetAsync(file, screen);
                clock.Stop();
                if (clock.Elapsed > slowest) slowest = clock.Elapsed;
                int homeAfter = wm.GetWallpaperId(WallpaperManagerFlags.System), lockAfter = wm.GetWallpaperId(WallpaperManagerFlags.Lock);
                var homeChanged = homeAfter != home;
                var lockChanged = lockAfter != lockId && !(screen == WallpaperScreen.Home && lockId < 0);
                if (screen != WallpaperScreen.Lock && !homeChanged) failures.Add($"{screen}: home unchanged");
                if (screen == WallpaperScreen.Lock && homeChanged) failures.Add("Lock: home changed");
                if (screen == WallpaperScreen.Lock && lockAfter == lockId) failures.Add("Lock: lock unchanged");
                if (screen == WallpaperScreen.Home && lockChanged) failures.Add("Home: lock changed");
                if (host.Wallpaper.CurrentPath() != file) failures.Add($"{screen}: not recognised as ours");
            }
            }
            finally
            {
                sampling.Cancel(); // review: stopped before the token source goes
                await sampler;
            }
            if (slowest > TimeSpan.FromSeconds(10)) failures.Add($"slowest {slowest.TotalSeconds:0.0} s");                // I3.2
            var size = new FileInfo(file).Length / 1024.0 / 1024;
            var sample = (host.Wallpaper as AndroidWallpaperSetter)?.LastSampleSize ?? 0;
            var peak = $"peak PSS {peakKb / 1024} MB";
            result = failures.Count == 0 ? $"ok (6000×3990 PNG {size:0} MB, decoded at 1/{sample}, slowest {slowest.TotalSeconds:0.0} s, {peak})" : $"failed ({string.Join("; ", failures)}; {peak})";
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name})"; }
        finally
        {
            try { File.Delete(file); } catch (Exception) { }
        }
        Log($"Wallpaper self-check {result}");
    }

    /// <summary>
    /// Intent extra laterna.selftest=gallery (I4.3, not signed in): the gallery page over a stand-in with 1000 previews per
    /// channel scrolls to the end without a crash, the process stays under <see cref="GalleryPssLimitMb"/> (PSS), few
    /// pictures are held at once; "Back" goes from the view to the grid and from the grid to the page before.
    /// </summary>
    public static async Task GalleryAsync()
    {
        var engine = AppHost.Current.Engine;
        string result;
        try
        {
            if (engine.HasSource) { Log("Gallery self-check skipped (signed in)"); return; }
            var phone = Twp.App.App.PhoneController?.Phone;
            if (phone is null) { Log("Gallery self-check failed (no pages)"); return; }
            var source = new TestSource(1000);
            engine.OnNetworkChanged(true);
            engine.SetSource(source, syncNow: false);
            try
            {
                Twp.App.Views.GalleryView? view = null;
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { phone.ShowGallery(); view = phone.Gallery; });
                if (view is null) { Log("Gallery self-check failed (no gallery)"); return; }
                var maxLive = 0;
                var loaded = 0;
                long peakPss = 0, step = 0;
                var until = DateTime.UtcNow.AddMinutes(4);
                while (DateTime.UtcNow < until)
                {
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        view.ScrollToEnd();
                        maxLive = Math.Max(maxLive, view.LiveBitmaps);
                        loaded = view.LoadedCount;
                    });
                    if (loaded >= 1000) break;
                    if (step++ % 10 == 0) peakPss = Math.Max(peakPss, global::Android.OS.Debug.Pss); // the peak while scrolling (QA, I4)
                    await Task.Delay(40);
                }
                await Task.Delay(1000);
                GC.Collect();
                var pssMb = Math.Max(peakPss, global::Android.OS.Debug.Pss) / 1024;
                var backOk = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    var first = view.LiveTiles.FirstOrDefault(t => t.Image is not null)?.Image;
                    if (first is null) return false;
                    view.OpenViewer(first);
                    var top = phone.Shell.Top;
                    var viewerClosed = phone.Shell.GoBack() && !view.ViewerOpen && phone.Shell.Top == top;
                    var pageClosed = phone.Shell.GoBack() && phone.Gallery is null;
                    return viewerClosed && pageClosed;
                });
                var cols = Twp.App.Views.GalleryView.PhoneColumns;
                result = loaded < 1000 ? $"failed ({loaded} of 1000 loaded)"
                    : pssMb > GalleryPssLimitMb ? $"failed (PSS {pssMb} MB > {GalleryPssLimitMb})"
                    : maxLive > cols * 12 ? $"failed ({maxLive} pictures at once)"
                    : !backOk ? "failed (Back)"
                    : $"ok (1000 previews, at most {maxLive} pictures, peak PSS {pssMb} MB)";
            }
            finally
            {
                if (engine.SourceIs(source)) engine.SetSource(null, syncNow: false);
            }
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name})"; }
        Log($"Gallery self-check {result}");
    }

    /// <summary>The memory bound of I4.3 (the executor's choice): the whole process after scrolling 1000 previews.</summary>
    public const long GalleryPssLimitMb = 450;

    private static void Log(string line)
    {
        global::Android.Util.Log.Info("Laterna", line);
        AppLog.Info(line + ".");
    }
}
#endif

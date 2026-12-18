using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace Twp.Android;

/// <summary>
/// The one Activity: the shared UI in a single view. A phone keeps portrait; a tablet —
/// the smallest width of its display ≥ 600 dp — turns with the system (and keeps the system's rotation lock). Which one is
/// decided at the start and again at every change of the configuration (a foldable opened or closed).
/// </summary>
// Declared whole in Properties/AndroidManifest.xml (the orientation from a resource, which [Activity] cannot
// give); here only the Java name.
[global::Android.Runtime.Register("yydev.laterna.MainActivity")]
public sealed partial class MainActivity : AvaloniaMainActivity
{
    [System.Text.RegularExpressions.GeneratedRegex("^channel:[A-Za-z0-9_]{1,64}$")]
    private static partial System.Text.RegularExpressions.Regex ChannelOpen();

    /// <summary>The activity on screen (one at a time), for window flags such as FLAG_SECURE.</summary>
    internal static MainActivity? Current { get; private set; }

    /// <summary>FLAG_SECURE wanted by the page on screen (a number or a code shown).</summary>
    internal static bool SecureWanted { get; set; }

    private static Action? _startPages;
    private static bool _created;

    /// <summary>
    /// The pages' start (session, sync, timers): run at the first activity. Avalonia builds the app in every process,
    /// also in one the system started only for a background job, where nothing of the pages must run.
    /// </summary>
    internal static void StartPagesWith(Action start)
    {
        bool now;
        lock (typeof(MainActivity))
        {
            _startPages = start;
            now = _created;
        }
        if (now) RunStart();
    }

    private static void RunStart()
    {
        Action? start;
        lock (typeof(MainActivity))
        {
            start = _startPages;
            _startPages = null;
        }
        start?.Invoke();
    }

    /// <summary>An activity is in the foreground.</summary>
    internal static bool Resumed { get; private set; }

    protected override void OnResume()
    {
        base.OnResume();
        Resumed = true;
        Twp.App.AppForeground.Set(true);
        Platform.KeepAlive.Apply(this); // 0.3.6: «Працювати постійно» starts only with the app on screen
    }

    protected override void OnPause()
    {
        if (Current == this) // a closing activity's pause is not the new one's
        {
            Resumed = false;
            Twp.App.AppForeground.Set(false); // rc.13: no preparing ahead / small copies while nobody looks
        }
        base.OnPause();
    }

    /// <summary>
    /// A tablet — the display's shorter side ≥ 600 dp. The display (the largest window it can give), not this
    /// window — in a split screen or a free window the configuration's smallest width is the window's, and a tablet
    /// would be taken for a phone (a portrait asked on the way out of the split screen).
    /// </summary>
    private int DisplaySmallestDp()
    {
        var bounds = WindowManager!.MaximumWindowMetrics.Bounds;
        var dp = Twp.Core.Platform.ScreenClass.ShorterSideDp(bounds.Width(), bounds.Height(), Resources!.DisplayMetrics!.Density);
        return dp > 0 ? dp : Resources.Configuration!.SmallestScreenWidthDp;
    }

    private bool? _tablet;

    /// <summary>A phone keeps portrait, a tablet follows the system (its rotation lock too).</summary>
    private void ApplyOrientation(global::Android.Content.Res.Configuration? c)
    {
        int sw;
        try { sw = DisplaySmallestDp(); }
        catch (Java.Lang.Exception) { sw = c?.SmallestScreenWidthDp ?? 0; }
        var tablet = Twp.Core.Platform.ScreenClass.IsTablet(sw);
        if (_tablet == tablet) return;
        _tablet = tablet;
        var wanted = tablet ? ScreenOrientation.Unspecified : ScreenOrientation.Portrait;
        // The orientation of what is made new follows the class at that moment (a foldable: open — landscape).
        Twp.Core.Settings.TwpSettings.PlatformOrientation = tablet ? Twp.Core.ImageOrientation.Landscape : Twp.Core.ImageOrientation.Portrait;
        if (RequestedOrientation != wanted) RequestedOrientation = wanted; // the manifest asks for none (a tablet: nothing to change)
        Twp.Core.AppLog.Info($"Device class: {(tablet ? "tablet" : "phone")} (display {sw} dp, window {c?.SmallestScreenWidthDp} dp).");
    }

    public override void OnConfigurationChanged(global::Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        ApplyOrientation(newConfig);
    }

    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        ApplyOrientation(Resources?.Configuration);
        // 0.3.6 (emulators API 34–36): "Back" finishes the activity, and a start right after it makes a new one before the
        // old one is destroyed; the one shared UI was still in the old one's view and the app crashed. The old one lets it go.
        if (Current is { } old && old != this)
        {
            old.Content = null;
            Twp.Core.AppLog.Info($"The UI moves from another activity (closing: {old.IsFinishing}).");
        }
        Current = this;
        // rc.13: a recreated activity (a wallpaper change re-tints the system's colours) is told apart in the log.
        if (savedInstanceState is not null)
        {
            Twp.Core.AppLog.Info("Activity created again (a configuration change).");
#if TWP_TEST_APK
            global::Android.Util.Log.Info("Laterna", "Activity created again"); // the tablet script reads logcat
#endif
        }
        base.OnCreate(savedInstanceState);
        ApplySecure(); // a recreated activity (multi-window, a configuration change) gets the protection too
        lock (typeof(MainActivity)) _created = true;
        RunStart();
        OpenFrom(Intent);
        if (savedInstanceState is null) SelfTest(Intent);
    }

    /// <summary>adb shell am start -n yydev.laterna/yydev.laterna.MainActivity --es laterna.selftest wallpaper (tools/android-smoke.sh).</summary>
    private void SelfTest(global::Android.Content.Intent? intent)
    {
#if TWP_TEST_APK
        var selfTest = intent?.GetStringExtra("laterna.selftest");
        intent?.RemoveExtra("laterna.selftest");
        if (selfTest == "wallpaper") _ = Task.Run(() => Platform.SelfChecks.WallpaperAsync(this));
        if (selfTest == "seed") _ = Task.Run(Platform.SelfChecks.SeedAsync);
        if (selfTest == "next") _ = Task.Run(Platform.SelfChecks.NextAsync);
        if (selfTest == "jobs") _ = Task.Run(() => Platform.SelfChecks.JobsReplace(this));
        if (selfTest == "gallery") _ = Task.Run(Platform.SelfChecks.GalleryAsync);
        var probe = intent?.GetStringExtra("laterna.probe"); // How a picture set one way shows in both positions
        intent?.RemoveExtra("laterna.probe");
        if (selfTest == "tablet") _ = Task.Run(() => Platform.SelfChecks.TabletProbeAsync(this, probe ?? "app"));
        if (selfTest == "ready") _ = Task.Run(() => Platform.SelfChecks.ReadyAsync(probe ?? "set"));
        if (selfTest is "keepalive" or "keepalive-off") _ = Task.Run(() => Platform.SelfChecks.KeepAliveAsync(this, selfTest == "keepalive"));
#endif
    }

    /// <summary>0.3.1: a tapped notification brings the activity back with the page to open.</summary>
    protected override void OnNewIntent(global::Android.Content.Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent; // the latest start's extras (singleTask)
        OpenFrom(intent);
        SelfTest(intent); // 0.3.6: a second start of the test APK comes here (singleTask)
    }

    private static void OpenFrom(global::Android.Content.Intent? intent)
    {
        // 0.4.4: laterna://mix/… from a browser, a camera, another app — the import page (the link checked there).
        if (intent?.Action == global::Android.Content.Intent.ActionView && intent.DataString is { Length: > 0 and <= 12000 } link
            && link.StartsWith("laterna://", StringComparison.OrdinalIgnoreCase))
        {
            intent.SetData(null);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Twp.App.AppHost.Current.RequestOpen("link:" + link));
            return;
        }
        var open = intent?.GetStringExtra("laterna.open");
        // 0.3.7: "channels" and "channel:<name>" too (a channel's name: letters, digits, "_"; the page checks it is in the list).
        if (open is null || open is not ("wallpapers" or "update" or "channels") && !ChannelOpen().IsMatch(open)) return;
        intent!.RemoveExtra("laterna.open");
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Twp.App.AppHost.Current.RequestOpen(open)); // 0.3.7: kept for the pages on a cold start
    }

    /// <summary>0.3.1: the answer to POST_NOTIFICATIONS.</summary>
    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == Platform.AndroidNotifications.PermissionRequest)
            Platform.AndroidNotifications.OnAnswer(grantResults.Length > 0 && grantResults[0] == Permission.Granted);
    }

    internal void ApplySecure()
    {
        if (Window is not { } w) return;
        if (SecureWanted) w.AddFlags(global::Android.Views.WindowManagerFlags.Secure);
        else w.ClearFlags(global::Android.Views.WindowManagerFlags.Secure);
    }

    protected override void OnDestroy()
    {
        if (Current == this) Current = null;
        base.OnDestroy();
    }
}

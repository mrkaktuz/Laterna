using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace Twp.Android;

/// <summary>The one Activity: the shared UI in a single view, portrait only (stage 3).</summary>
[Activity(Name = "yydev.laterna.MainActivity", Theme = "@style/TwpTheme", Icon = "@mipmap/icon", MainLauncher = true,
    ScreenOrientation = ScreenOrientation.Portrait,
    // 0.3.6 (the API 33 emulator): one shared UI can live in one activity only — a second start (a launcher, adb, a
    // notification) comes to this one (OnNewIntent) instead of making a second activity that took the UI from the first.
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.Density)]
public sealed partial class MainActivity : AvaloniaMainActivity
{
    [System.Text.RegularExpressions.GeneratedRegex("^channel:[A-Za-z0-9_]{1,64}$")]
    private static partial System.Text.RegularExpressions.Regex ChannelOpen();

    /// <summary>The activity on screen (one at a time), for window flags such as FLAG_SECURE.</summary>
    internal static MainActivity? Current { get; private set; }

    /// <summary>FLAG_SECURE wanted by the page on screen (a number or a code shown, privacy review В1).</summary>
    internal static bool SecureWanted { get; set; }

    private static Action? _startPages;
    private static bool _created;

    /// <summary>
    /// The pages' start (session, sync, timers): run at the first activity. Avalonia builds the app in every process,
    /// also in one the system started only for a background job, where nothing of the pages must run (review I3).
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

    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        // 0.3.6 (emulators API 34–36): "Back" finishes the activity, and a start right after it makes a new one before the
        // old one is destroyed; the one shared UI was still in the old one's view and the app crashed. The old one lets it go.
        if (Current is { } old && old != this)
        {
            old.Content = null;
            Twp.Core.AppLog.Info($"The UI moves from another activity (closing: {old.IsFinishing}).");
        }
        Current = this;
        // rc.13 (В0): a recreated activity (a wallpaper change re-tints the system's colours) is told apart in the log.
        if (savedInstanceState is not null) Twp.Core.AppLog.Info("Activity created again (a configuration change).");
        base.OnCreate(savedInstanceState);
        ApplySecure(); // a recreated activity (multi-window, a configuration change) gets the protection too
        lock (typeof(MainActivity)) _created = true;
        RunStart();
        OpenFrom(Intent);
        if (savedInstanceState is null) SelfTest(Intent);
    }

    /// <summary>I3: adb shell am start -n yydev.laterna/yydev.laterna.MainActivity --es laterna.selftest wallpaper (tools/android-smoke.sh).</summary>
    private void SelfTest(global::Android.Content.Intent? intent)
    {
#if TWP_TEST_APK
        var selfTest = intent?.GetStringExtra("laterna.selftest");
        intent?.RemoveExtra("laterna.selftest");
        if (selfTest == "wallpaper") _ = Task.Run(() => Platform.SelfChecks.WallpaperAsync(this));
        if (selfTest == "seed") _ = Task.Run(Platform.SelfChecks.SeedAsync);
        if (selfTest == "jobs") _ = Task.Run(() => Platform.SelfChecks.JobsReplace(this));
        if (selfTest == "gallery") _ = Task.Run(Platform.SelfChecks.GalleryAsync);
        if (selfTest is "keepalive" or "keepalive-off") _ = Task.Run(() => Platform.SelfChecks.KeepAliveAsync(this, selfTest == "keepalive"));
#endif
    }

    /// <summary>0.3.1 (В10): a tapped notification brings the activity back with the page to open.</summary>
    protected override void OnNewIntent(global::Android.Content.Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent; // the latest start's extras (singleTask)
        OpenFrom(intent);
        SelfTest(intent); // 0.3.6: a second start of the test APK comes here (singleTask)
    }

    private static void OpenFrom(global::Android.Content.Intent? intent)
    {
        var open = intent?.GetStringExtra("laterna.open");
        // 0.3.7: "channels" and "channel:<name>" too (a channel's name: letters, digits, "_"; the page checks it is in the list).
        if (open is null || open is not ("wallpapers" or "update" or "channels") && !ChannelOpen().IsMatch(open)) return;
        intent!.RemoveExtra("laterna.open");
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Twp.App.AppHost.Current.RequestOpen(open)); // 0.3.7: kept for the pages on a cold start
    }

    /// <summary>0.3.1 (В10): the answer to POST_NOTIFICATIONS.</summary>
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

using Android.App;
using Android.App.Job;
using Android.Content;
using Android.OS;
using Twp.App;
using Twp.Core;
using Twp.Core.Mixes;

namespace Twp.Android.Platform;

/// <summary>
/// 0.3.6 (owner's log 03.12: no change from 23:53 to 06:09 though the phone was used). The periodic job alone is held back
/// by Android for hours when the app is not opened (its standby bucket, Doze). Without a notification, as much as Android
/// allows: an alarm that may go off in Doze (<c>setAndAllowWhileIdle</c>, inexact, at the screens' next change) asks for
/// an expedited job that changes them; it is armed again after every change. And «Без обмежень батареї» — Android's own
/// dialog; once allowed, the jobs and alarms are not held back.
/// </summary>
internal static class BackgroundBoost
{
    private const int AlarmRequest = 3110;

    /// <summary>How soon a change that is due but did not happen is tried again.</summary>
    internal static readonly TimeSpan Overdue = TimeSpan.FromMinutes(15);

    /// <summary>The alarm at the earliest next change of the screens (none when no screen follows mixes, or all pause).</summary>
    public static void ArmRotation(Context context)
    {
        try
        {
            var am = (AlarmManager)context.GetSystemService(Context.AlarmService)!;
            var pending = AlarmIntent(context);
            DateTimeOffset? next = null;
            if (AppHost.Current.Screens is { } screens)
                foreach (var s in new[] { ScreenKind.Home, ScreenKind.Lock })
                    if (screens.NextAt(s) is { } at && (next is null || at < next)) next = at;
            if (next is null) { am.Cancel(pending); return; }
            // Review: a change that is already due and did not happen (no picture downloaded yet, setting it
            // failed) is tried again in 15 min — not every 30 s (the alarm runs after each run of the job).
            var now = DateTimeOffset.UtcNow;
            // One still ahead goes on time (the alarm not sooner than in 30 s).
            var when = next.Value <= now ? now + Overdue : next.Value < now.AddSeconds(30) ? now.AddSeconds(30) : next.Value;
            am.SetAndAllowWhileIdle(AlarmType.RtcWakeup, when.ToUnixTimeMilliseconds(), pending);
        }
        catch (Java.Lang.Exception ex) { AppLog.Warn($"Rotation alarm not set ({ex.GetType().Name})."); }
        catch (InvalidOperationException) { } // no host yet
    }

    private static PendingIntent AlarmIntent(Context context) =>
        PendingIntent.GetBroadcast(context, AlarmRequest, new Intent(context, typeof(RotationAlarmReceiver)), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    /// <summary>The alarm went off: an expedited job changes the screens (the job is what may run the work in Doze).</summary>
    internal static void RunNow(Context context)
    {
        try
        {
            var scheduler = (JobScheduler)context.GetSystemService(Context.JobSchedulerService)!;
            var job = new JobInfo.Builder(BackgroundJobs.RotationNowJob, new ComponentName(context, Java.Lang.Class.FromType(typeof(BackgroundJobService))))
                .SetExpedited(true)!
                .Build()!;
            if (scheduler.Schedule(job) != JobScheduler.ResultSuccess)
            {
                // Out of the expedited quota: an ordinary one-off job (it may wait for the next maintenance window).
                scheduler.Schedule(new JobInfo.Builder(BackgroundJobs.RotationNowJob, new ComponentName(context, Java.Lang.Class.FromType(typeof(BackgroundJobService)))).Build()!);
            }
        }
        catch (Java.Lang.Exception ex) { AppLog.Warn($"Rotation job not asked for ({ex.GetType().Name})."); }
    }

    // ---- «Без обмежень батареї» ------------------------------------------------------------------------------------

    public static bool Unrestricted(Context context) =>
        context.GetSystemService(Context.PowerService) is PowerManager pm && pm.IsIgnoringBatteryOptimizations(context.PackageName);

    /// <summary>Android's dialog for this app (else its list of apps).</summary>
    public static void AskUnrestricted(Context context)
    {
        var activity = (Context?)MainActivity.Current ?? context;
        try
        {
            var ask = new Intent(global::Android.Provider.Settings.ActionRequestIgnoreBatteryOptimizations, global::Android.Net.Uri.Parse("package:" + context.PackageName));
            if (activity == context) ask.AddFlags(ActivityFlags.NewTask);
            activity.StartActivity(ask);
            AppLog.Info("Battery limits: Android's dialog opened.");
        }
        catch (ActivityNotFoundException)
        {
            try
            {
                var list = new Intent(global::Android.Provider.Settings.ActionIgnoreBatteryOptimizationSettings);
                list.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(list);
            }
            catch (ActivityNotFoundException) { AppLog.Warn("No battery settings page."); }
        }
    }
}

/// <summary>0.3.6: the rotation alarm (not exported: only our PendingIntent sends it).</summary>
[BroadcastReceiver(Name = "yydev.laterna.RotationAlarmReceiver", Exported = false)]
public sealed class RotationAlarmReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null) return;
        AppLog.Debug("Rotation alarm.");
        BackgroundBoost.RunNow(context);
    }
}

/// <summary>
/// 0.3.6: after a reboot — the alarm again (alarms do not survive it; the jobs do) and «Працювати постійно» if it is on
/// (Android lets a boot receiver start this kind of foreground service).
/// </summary>
[BroadcastReceiver(Name = "yydev.laterna.BootReceiver", Exported = true)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action is not (Intent.ActionBootCompleted or Intent.ActionMyPackageReplaced)) return;
        AppLog.Info($"Started by Android ({(intent.Action == Intent.ActionBootCompleted ? "boot" : "update")}).");
        BackgroundBoost.ArmRotation(context);
        KeepAlive.Apply(context, fromBoot: true);
    }
}

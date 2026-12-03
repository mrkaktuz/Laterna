using Android.App;
using Android.App.Job;
using Android.Content;
using Twp.App;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.Android.Platform;

/// <summary>
/// The background work of a phone (stage 3, I3) through the system's JobScheduler (no extra library): the rotation every
/// interval (15 min – 24 h; no network needed) and the sync every 1–12 h (settings, stage 4) on Wi-Fi or any network (settings, I7), both kept over a
/// reboot. The system defers them in Doze and runs a missed periodic job once afterwards (never a backlog). Scheduling
/// again with the same id replaces the job: there is always exactly one of each.
/// </summary>
internal static class BackgroundJobs
{
    public const int RotationJob = 1, SyncJob = 2, RotationNowJob = 3; // 3: 0.3.6, the alarm's one-off (expedited) job

    /// <summary>
    /// Plans both jobs for these settings. A job already planned the same way is left alone: scheduling it again would
    /// restart its period, and would stop it if the system had just started this process to run it.
    /// </summary>
    public static void Schedule(Context context, TwpSettings settings)
    {
        try
        {
            var scheduler = (JobScheduler)context.GetSystemService(Context.JobSchedulerService)!;
            var changed = false;
            foreach (var wanted in new[] { Rotation(context, settings), Sync(context, settings) })
            {
                if (Same(scheduler.GetPendingJob(wanted.Id), wanted)) continue;
                scheduler.Schedule(wanted);
                changed = true;
            }
            if (changed)
            {
                var line = $"Background work scheduled: rotation every {Minutes(settings)} min, sync every {settings.SyncInterval.TotalHours:0} h on {(BackgroundWork.SyncNeedsUnmetered(settings) ? "Wi-Fi" : "any network")}";
                AppLog.Info(line + ".");
                global::Android.Util.Log.Info("Laterna", line); // the smoke test: never in a job's own process
            }
        }
        catch (Java.Lang.Exception ex) { AppLog.Warn($"Background work not scheduled ({ex.GetType().Name})."); }
    }

    private static int Minutes(TwpSettings settings) => Math.Max(15, settings.IntervalMinutes);

    private static ComponentName Service(Context context) => new(context, Java.Lang.Class.FromType(typeof(BackgroundJobService)));

    /// <summary>The rotation job as wanted (the builder applies the system's limits to the flex, as for the planned one).</summary>
    internal static JobInfo Rotation(Context context, TwpSettings settings)
    {
        var interval = (long)TimeSpan.FromMinutes(Minutes(settings)).TotalMilliseconds;
        var flex = (long)BackgroundWork.Early(settings).TotalMilliseconds;
        return new JobInfo.Builder(RotationJob, Service(context)).SetPeriodic(interval, flex)!.SetPersisted(true)!.Build()!;
    }

    /// <summary>The sync job as wanted: Wi-Fi only (unmetered) or any network, as the settings say (I7).</summary>
    internal static JobInfo Sync(Context context, TwpSettings settings) =>
        new JobInfo.Builder(SyncJob, Service(context))
            .SetPeriodic((long)settings.SyncInterval.TotalMilliseconds)!
            .SetRequiredNetworkType(BackgroundWork.SyncNeedsUnmetered(settings) ? NetworkType.Unmetered : NetworkType.Any)!
            .SetPersisted(true)!
            .Build()!;

    private static bool Same(JobInfo? planned, JobInfo wanted) =>
        planned is not null && planned.IsPersisted == wanted.IsPersisted
        && planned.IntervalMillis == wanted.IntervalMillis && planned.FlexMillis == wanted.FlexMillis
        && Unmetered(planned) == Unmetered(wanted) && (planned.RequiredNetwork is null) == (wanted.RequiredNetwork is null)
        && planned.Service?.ClassName == wanted.Service?.ClassName;

    internal static bool Unmetered(JobInfo job) =>
        job.RequiredNetwork?.HasCapability(global::Android.Net.NetCapability.NotMetered) == true;
}

/// <summary>Runs the jobs of <see cref="BackgroundJobs"/> off the main thread; the process may have been started for it.</summary>
[Service(Name = "yydev.laterna.BackgroundJobService", Permission = "android.permission.BIND_JOB_SERVICE", Exported = false)]
public sealed class BackgroundJobService : JobService
{
    public override bool OnStartJob(JobParameters? args)
    {
        if (args is null) return false;
        var id = args.JobId;
        _ = Task.Run(async () =>
        {
            try
            {
#if TWP_TEST_APK
                if (id == BackgroundJobs.RotationJob) await SelfChecks.RotationJobAsync(this, Early(this));
#else
                if (id == BackgroundJobs.RotationJob) await BackgroundWork.RotateAsync(AppHost.Current, Early(this));
#endif
                else if (id == BackgroundJobs.RotationNowJob) // 0.3.6: the alarm
                {
                    await BackgroundWork.RotateAsync(AppHost.Current);
#if TWP_TEST_APK
                    global::Android.Util.Log.Info("Laterna", "Rotation-now job ran"); // the smoke test reads logcat
#endif
                }
                else if (id == BackgroundJobs.SyncJob)
                {
                    await BackgroundWork.SyncAsync(AppHost.Current);
#if TWP_TEST_APK
                    global::Android.Util.Log.Info("Laterna", "Background sync job ran"); // the smoke test reads logcat
#endif
                }
            }
            catch (Exception ex) { AppLog.Error($"Background job {id} failed", ex); }
            finally
            {
                if (id is BackgroundJobs.RotationJob or BackgroundJobs.RotationNowJob) BackgroundBoost.ArmRotation(this); // 0.3.6: the next alarm
                JobFinished(args, false); // periodic: the next run comes by itself
            }
        });
        return true; // still working (on the thread pool)
    }

    /// <summary>
    /// How early this run may come: the planned job's flex (the system may raise it to 5 % of the interval), so a run at
    /// the start of its window is not "not due" for a whole period.
    /// </summary>
    internal static TimeSpan? Early(Context context)
    {
        try
        {
            var scheduler = (JobScheduler)context.GetSystemService(Context.JobSchedulerService)!;
            return scheduler.GetPendingJob(BackgroundJobs.RotationJob) is { FlexMillis: > 0 } job ? TimeSpan.FromMilliseconds(job.FlexMillis) : null;
        }
        catch (Java.Lang.Exception) { return null; }
    }

    /// <summary>
    /// Stopped by the system (Wi-Fi gone, time limit): a sync it started ends now — no mobile data, nothing left running
    /// in a cached process — unless the person has the app open (then the sync may be theirs). True: plan it again.
    /// </summary>
    public override bool OnStopJob(JobParameters? args)
    {
        if (args?.JobId != BackgroundJobs.SyncJob) return false;
        if (!AppHost.Current.PagesVisible()) AppHost.Current.Engine.CancelSync();
        AppLog.Info("Background sync stopped by the system.");
        return true;
    }
}

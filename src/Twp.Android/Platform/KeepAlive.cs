using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Twp.App;
using Twp.Core;
using Twp.Core.Mixes;

namespace Twp.Android.Platform;

/// <summary>
/// 0.3.6 (owner, 03.12): «Працювати постійно» — off by default. A foreground service (type specialUse, declared in the
/// manifest with its subtype) keeps the process with a quiet notification «Laterna працює»; Laterna is then among
/// Android's "active apps". While it runs: the screens change on time (a timer to the next change), at once after an
/// unlock when a change is due (USER_PRESENT — only a running process can hear it), and the download's progress is
/// shown in this notification instead of a second one (<see cref="DownloadNotice"/>). Android lets it start only with
/// the app on screen or from the boot receiver.
/// </summary>
internal static class KeepAlive
{
    internal const int Id = 3104;
    internal const string Channel = "laterna.keep";

    /// <summary>Starts or stops the service as the setting says (start: only on screen or at boot).</summary>
    public static void Apply(Context context, bool fromBoot = false)
    {
        bool on;
        try { on = AppHost.Current.Engine.Settings.KeepAlive; }
        catch (InvalidOperationException) { return; }
        var running = KeepAliveService.Current is not null;
        try
        {
            if (on && !running && (fromBoot || MainActivity.Resumed))
            {
                EnsureChannel(context);
                context.StartForegroundService(new Intent(context, typeof(KeepAliveService)));
                AppLog.Info("Keep running: on.");
            }
            else if (!on && running)
            {
                KeepAliveService.Current?.StopForeground(StopForegroundFlags.Remove);
                KeepAliveService.Current?.StopSelf();
                AppLog.Info("Keep running: off.");
            }
        }
        catch (Java.Lang.Exception ex) { AppLog.Warn($"Keep running not started ({ex.GetType().Name})."); }
    }

    internal static void EnsureChannel(Context context)
    {
        if (context.GetSystemService(Context.NotificationService) is not NotificationManager nm) return;
        nm.CreateNotificationChannel(new NotificationChannel(Channel, T.Get("nt.keep"), NotificationImportance.Min)
            { Description = T.Get("nt.chKeepDesc"), LockscreenVisibility = NotificationVisibility.Secret });
    }

    /// <summary>The notification: «Laterna працює», or the download's progress while pictures come.</summary>
    internal static Notification Build(Context context, string? title = null, string? text = null, (int Done, int Total)? progress = null)
    {
        var intent = new Intent(context, typeof(MainActivity));
        intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        intent.PutExtra("laterna.open", "wallpapers");
        var pending = PendingIntent.GetActivity(context, Id, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var b = new Notification.Builder(context, Channel)
            .SetSmallIcon(Resource.Drawable.ic_stat_laterna)
            .SetContentTitle(title ?? T.Get("nt.keepTitle"))
            .SetContentText(text ?? T.Get("nt.keepText"))
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetShowWhen(false)
            .SetContentIntent(pending)
            .SetVisibility(NotificationVisibility.Secret)
            .SetForegroundServiceBehavior((int)NotificationForegroundService.Immediate);
        if (progress is { } p) b.SetProgress(Math.Max(1, p.Total), Math.Min(p.Done, Math.Max(1, p.Total)), p.Total <= 0);
        return b.Build()!;
    }
}

/// <summary>0.3.6: the service of <see cref="KeepAlive"/> (declared in AndroidManifest.xml with its specialUse subtype).</summary>
[Register("yydev.laterna.KeepAliveService")]
public sealed class KeepAliveService : Service
{
    internal static KeepAliveService? Current { get; private set; }

    private BroadcastReceiver? _unlock;
    private CancellationTokenSource? _cts;
    private string _shown = "";

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            KeepAlive.EnsureChannel(this);
            var n = KeepAlive.Build(this);
            if (OperatingSystem.IsAndroidVersionAtLeast(34)) StartForeground(KeepAlive.Id, n, ForegroundService.TypeSpecialUse);
            else StartForeground(KeepAlive.Id, n);
        }
        catch (Java.Lang.Exception ex)
        {
            AppLog.Warn($"Keep running: not in the foreground ({ex.GetType().Name}).");
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        if (Current is null)
        {
            Current = this;
            _unlock = new UnlockReceiver();
            var filter = new IntentFilter(Intent.ActionUserPresent);
            filter.AddAction(Intent.ActionScreenOn);
            RegisterReceiver(_unlock, filter, ReceiverFlags.NotExported);
            _cts = new CancellationTokenSource();
            _ = TimerAsync(_cts.Token);
        }
        return StartCommandResult.Sticky; // Android brings it back if it kills the process
    }

    /// <summary>Shows the download's progress (or, with none, «Laterna працює»).</summary>
    internal void Show(string? text, (int Done, int Total)? progress)
    {
        var key = $"{text}|{progress}";
        if (key == _shown) return;
        _shown = key;
        try
        {
            var n = text is null ? KeepAlive.Build(this) : KeepAlive.Build(this, T.Get("dl.title"), text, progress);
            if (GetSystemService(NotificationService) is NotificationManager nm) nm.Notify(KeepAlive.Id, n);
        }
        catch (Java.Lang.Exception) { }
    }

    /// <summary>Wakes at the screens' next change (a sleeping phone wakes it late; the unlock catches up).</summary>
    private static async Task TimerAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var wait = TimeSpan.FromMinutes(15);
            try
            {
                if (AppHost.Current.Screens is { } screens)
                    foreach (var s in new[] { ScreenKind.Home, ScreenKind.Lock })
                        if (screens.NextAt(s) is { } at && at - DateTimeOffset.UtcNow < wait) wait = at - DateTimeOffset.UtcNow;
            }
            catch (InvalidOperationException) { }
            // Review (Khrystia): due already and not done (no picture yet) — not every 5 s; the unlock and the alarm catch up.
            // A change still ahead by under 5 s waits those 5 s.
            if (wait <= TimeSpan.Zero) wait = BackgroundBoost.Overdue;
            else if (wait < TimeSpan.FromSeconds(5)) wait = TimeSpan.FromSeconds(5);
            try { await Task.Delay(wait, ct); } catch (System.OperationCanceledException) { return; }
            await RotateAsync("timer");
        }
    }

    internal static async Task RotateAsync(string why)
    {
        try
        {
            if (Twp.App.AppForeground.IsOn) return; // the app's own pages change the screens while on screen
            // The screen's signals leave nothing in the log unless a wallpaper changes (no record of when the phone was used).
            await BackgroundWork.RotateAsync(AppHost.Current, quiet: why != "timer");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Keep running: rotation failed ({ex.GetType().Name})."); }
    }

    public override void OnDestroy()
    {
        _cts?.Cancel();
        if (_unlock is not null) { try { UnregisterReceiver(_unlock); } catch (Java.Lang.Exception) { } }
        if (Current == this) Current = null;
        base.OnDestroy();
    }

    private sealed class UnlockReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            // The unlock (or the screen on for a phone without a lock): a change that is due goes now.
            if (intent?.Action is Intent.ActionUserPresent or Intent.ActionScreenOn) _ = RotateAsync(intent.Action == Intent.ActionUserPresent ? "unlock" : "screen on");
        }
    }
}

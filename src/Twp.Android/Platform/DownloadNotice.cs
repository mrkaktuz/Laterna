using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Twp.App;
using Twp.Core;
using Twp.Core.Engine;

namespace Twp.Android.Platform;

/// <summary>
/// 0.3.5: the background download is also an ongoing notification in the shade — «Докачую
/// картинки», «N з M · @канал» and a bar — seen from anywhere. 0.4.6: it says what Laterna is doing now, as the status
/// line on «Канали» (<see cref="StatusNow"/>: a backup, a channel read, originals looked for, the downloads). It is a foreground service (type dataSync): while it runs,
/// Android keeps the process, so the download goes on with the app in the background. It runs only while pictures come
/// (or Telegram asks to wait a little); waiting for Wi-Fi, a full cache or low storage stop it (no notification that
/// could hang for hours). Android does not let a foreground service start from the background: it starts while the app
/// is on screen, and goes on after. Android 15 limits dataSync to 6 h a day: at the limit it stops until the next download.
/// </summary>
internal static class DownloadNotice
{
    internal const int Id = 3103;
    private const string Channel = "laterna.download";
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(2);

    private static Context? _context;
    private static WallpaperEngine? _engine;
    private static Timer? _timer;
    private static string _shownKey = "";
    private static bool _timedOut, _starting;
    private static int _busy;

    public static void Start(Context context, WallpaperEngine engine)
    {
        _context = context.ApplicationContext ?? context;
        _engine = engine;
        try
        {
            if (_context.GetSystemService(Context.NotificationService) is NotificationManager nm)
                nm.CreateNotificationChannel(new NotificationChannel(Channel, T.Get("nt.work"), NotificationImportance.Low)
                    { Description = T.Get("nt.chWorkDesc"), LockscreenVisibility = NotificationVisibility.Private });
        }
        catch (Java.Lang.Exception) { AppLog.Warn("Download notification channel not made."); }
        _timer = new Timer(_ => Tick(), null, Period, Period);
    }

    /// <summary>Whether the service should run: something works, or a short wait of Telegram's.</summary>
    private static bool Wanted(StatusNow s, FillStatus f) => s.Look == StatusLook.Work || s.Look == StatusLook.Paused && f.State == FillState.Flood;

    private static StatusNow Now(WallpaperEngine engine) =>
        StatusNow.Of(engine.Activity, engine.Fill, AppHost.Current?.BackupSending == true, engine.Settings.CacheLimitGb);

    private static void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            if (_engine is not { } engine || _context is not { } context) return;
            var f = engine.Fill;
            var now = Now(engine);
            var wanted = Wanted(now, f);
            if (f.State == FillState.Done) _timedOut = false; // the next download may run again
            var running = DownloadService.Current is not null;
            // 0.3.6: «Працювати постійно» is on — the progress goes into its notification, no second one.
            if (KeepAliveService.Current is { } keep)
            {
                if (running) Stop();
                keep.Show(wanted ? now.Text : null, wanted ? now.Second : null, wanted && now.Share is not null ? (f.Done, f.Total) : null);
                return;
            }
            if (!wanted)
            {
                if (running) Stop();
                return;
            }
            if (!running)
            {
                // Only from the screen (Android 12+ refuses it from the background); not again after the daily limit.
                if (_timedOut || _starting || !MainActivity.Resumed) return;
                _starting = true;
                try
                {
                    context.StartForegroundService(new Intent(context, typeof(DownloadService)));
                    AppLog.Info("Download notification on.");
                }
                catch (Java.Lang.Exception ex) { _starting = false; AppLog.Warn($"Download notification not started ({ex.GetType().Name})."); }
                return;
            }
            var key = Key(now);
            if (key == _shownKey) return;
            _shownKey = key;
            if (context.GetSystemService(Context.NotificationService) is NotificationManager nm) nm.Notify(Id, Build(context, now, f));
        }
        catch (Exception ex) { AppLog.Warn($"Download notification not updated ({ex.GetType().Name})."); }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private static string Key(StatusNow s) => $"{s.Look}|{s.Text}|{s.Second}|{s.Share}";

    private static void Stop()
    {
        if (DownloadService.Current is not { } s) return;
        _shownKey = "";
        try
        {
            s.StopForeground(StopForegroundFlags.Remove);
            s.StopSelf();
            AppLog.Info("Download notification off.");
        }
        catch (Java.Lang.Exception ex) { AppLog.Warn($"Download notification not stopped ({ex.GetType().Name})."); }
    }

    /// <summary>The service came up (its first notification is up).</summary>
    internal static void Started() => _starting = false;

    /// <summary>Android's daily limit for dataSync: off until this download ends.</summary>
    internal static void TimedOut()
    {
        _timedOut = true;
        _starting = false;
        AppLog.Info("Download notification: Android's time limit — off until the next download.");
    }

    internal static Notification Build(Context context)
    {
        var f = _engine?.Fill ?? new FillStatus(FillState.Running, null, 0, 0, null);
        var now = _engine is { } e ? Now(e) : new StatusNow(StatusLook.Work, T.Get("now.sync"), "Icon.refresh");
        _shownKey = Key(now);
        return Build(context, now, f);
    }

    private static Notification Build(Context context, StatusNow now, FillStatus f)
    {
        var intent = new Intent(context, typeof(MainActivity));
        intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        intent.PutExtra("laterna.open", "channels"); // 0.4.6: where the status line is
        var pending = PendingIntent.GetActivity(context, Id, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var icon = Resource.Drawable.ic_stat_laterna;
        var publicVersion = new Notification.Builder(context, Channel).SetSmallIcon(icon).SetContentTitle(T.Raw("app.name")).Build();
        return new Notification.Builder(context, Channel)
            .SetSmallIcon(icon)
            .SetContentTitle(now.Text)
            .SetContentText(now.Second ?? "")
            .SetProgress(now.Share is null ? 0 : Math.Max(1, f.Total), now.Share is null ? 0 : Math.Min(f.Done, Math.Max(1, f.Total)), false)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetShowWhen(false)
            .SetCategory(Notification.CategoryProgress)
            .SetForegroundServiceBehavior((int)NotificationForegroundService.Immediate)
            .SetContentIntent(pending)
            .SetVisibility(NotificationVisibility.Private)
            .SetPublicVersion(publicVersion)
            .Build()!;
    }
}

/// <summary>0.3.5: the foreground service that carries <see cref="DownloadNotice"/> (it does no work of its own).</summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeDataSync)]
internal sealed class DownloadService : Service
{
    internal static DownloadService? Current { get; private set; }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            StartForeground(DownloadNotice.Id, DownloadNotice.Build(this), ForegroundService.TypeDataSync);
            Current = this;
        }
        catch (Java.Lang.Exception ex)
        {
            AppLog.Warn($"Download service not in the foreground ({ex.GetType().Name}).");
            StopSelf();
        }
        finally { DownloadNotice.Started(); }
        return StartCommandResult.NotSticky; // not brought back by the system: the next download starts it
    }

    /// <summary>Android 15: dataSync ran its 6 h of the day.</summary>
    public override void OnTimeout(int startId, ForegroundService fgsType)
    {
        DownloadNotice.TimedOut();
        try { StopForeground(StopForegroundFlags.Remove); } catch (Java.Lang.Exception) { }
        StopSelf();
    }

    public override void OnDestroy()
    {
        if (Current == this) Current = null;
        base.OnDestroy();
    }
}

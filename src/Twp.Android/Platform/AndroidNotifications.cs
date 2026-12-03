using Android.App;
using Android.Content;
using Android.OS;
using Twp.App;

namespace Twp.Android.Platform;

/// <summary>
/// 0.3.1 (RC14 В10, HANDOFF 16.10): two local notification channels — «Нові шпалери» and «Нові версії» — with no server.
/// The permission (POST_NOTIFICATIONS) is asked only from the offer card or a switch, never at start. A notification
/// is private on the lock screen (its public version says only "Laterna"); a tap opens the app (an immutable
/// PendingIntent). The small icon is Laterna's silhouette.
/// </summary>
internal static class AndroidNotifications
{
    private const string NewChannel = "laterna.new";
    private const string UpdateChannel = "laterna.updates";
    private const int NewId = 3101, UpdateId = 3102;
    internal const int PermissionRequest = 3100;

    /// <summary>The channels (names in the app's language); creating them again only renames them.</summary>
    public static void EnsureChannels(Context context)
    {
        if (context.GetSystemService(Context.NotificationService) is not NotificationManager nm) return;
        var news = new NotificationChannel(NewChannel, T.Get("nt.new"), NotificationImportance.Default) { Description = T.Get("nt.chNewDesc"), LockscreenVisibility = NotificationVisibility.Private };
        var upd = new NotificationChannel(UpdateChannel, T.Get("nt.upd"), NotificationImportance.Default) { Description = T.Get("nt.chUpdDesc"), LockscreenVisibility = NotificationVisibility.Private };
        nm.CreateNotificationChannel(news);
        nm.CreateNotificationChannel(upd);
    }

    /// <summary>Allowed by the system (the permission and the app's switch in Android).</summary>
    public static bool Allowed(Context context) =>
        context.CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) == global::Android.Content.PM.Permission.Granted
        && context.GetSystemService(Context.NotificationService) is NotificationManager nm && nm.AreNotificationsEnabled();

    /// <summary>Asked before and refused (Android will not ask again by itself): the switches send to its settings.</summary>
    public static bool Refused(Context context) =>
        !Allowed(context) && File.Exists(AskedMarker(context));

    private static string AskedMarker(Context context) => System.IO.Path.Combine(context.FilesDir!.AbsolutePath, "Laterna", "notify-asked");

    /// <summary>Asks the system for the permission (from the activity on screen); the answer comes to <see cref="Answered"/>.</summary>
    public static void Ask(Context context)
    {
        if (MainActivity.Current is not { } activity) return;
        activity.RequestPermissions([global::Android.Manifest.Permission.PostNotifications], PermissionRequest);
        try { File.WriteAllBytes(AskedMarker(context), []); } catch (IOException) { } // asked for real (review: not before)
    }

    /// <summary>The system's answer (the activity passes it on).</summary>
    public static event Action<bool>? Answered;

    internal static void OnAnswer(bool granted) => Answered?.Invoke(granted);

    /// <summary>Android's own page of this app's notifications.</summary>
    public static void OpenSettings(Context context)
    {
        var intent = new Intent(global::Android.Provider.Settings.ActionAppNotificationSettings);
        intent.PutExtra(global::Android.Provider.Settings.ExtraAppPackage, context.PackageName);
        intent.AddFlags(ActivityFlags.NewTask);
        try { context.StartActivity(intent); } catch (ActivityNotFoundException) { Twp.Core.AppLog.Warn("No notification settings page."); }
    }

    /// <summary>«+N нових у K каналах» (or @channel), one notification for the sync (it replaces the previous one).</summary>
    public static void ShowNew(Context context, IReadOnlyDictionary<string, int> byChannel)
    {
        var n = byChannel.Values.Sum();
        if (n <= 0 || !Allowed(context)) return;
        var chans = byChannel.Count == 1 ? "@" + byChannel.Keys.First() : T.Plural("nt.chans", byChannel.Count);
        // 0.3.7 (owner): a tap opens that channel (one) or «Канали» (several).
        Post(context, NewChannel, NewId, T.Get("nt.new"), T.Plural("nt.newBody", n, ("chans", chans)), byChannel.Count == 1 ? "channel:" + byChannel.Keys.First() : "channels");
    }

    /// <summary>«Laterna 0.3.2 — a new version is ready» (once per version; the caller keeps which).</summary>
    public static void ShowUpdate(Context context, string version)
    {
        if (!Allowed(context)) return;
        Post(context, UpdateChannel, UpdateId, T.Get("nt.updTitle", ("app", T.Raw("app.name")), ("version", version)), T.Get("nt.updBody"), "update");
    }

    private static void Post(Context context, string channel, int id, string title, string text, string open)
    {
        if (context.GetSystemService(Context.NotificationService) is not NotificationManager nm) return;
        var intent = new Intent(context, typeof(MainActivity));
        intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        intent.PutExtra("laterna.open", open);
        var pending = PendingIntent.GetActivity(context, id, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var icon = Resource.Drawable.ic_stat_laterna;
        // On the lock screen only "Laterna" (the channels' names stay private).
        var publicVersion = new Notification.Builder(context, channel).SetSmallIcon(icon).SetContentTitle(T.Raw("app.name")).Build();
        var notification = new Notification.Builder(context, channel)
            .SetSmallIcon(icon)
            .SetContentTitle(title)
            .SetContentText(text)
            .SetContentIntent(pending)
            .SetAutoCancel(true)
            .SetVisibility(NotificationVisibility.Private)
            .SetPublicVersion(publicVersion)
            .Build();
        try { nm.Notify(id, notification); }
        catch (Java.Lang.SecurityException) { Twp.Core.AppLog.Warn("Notification not allowed."); }
    }
}

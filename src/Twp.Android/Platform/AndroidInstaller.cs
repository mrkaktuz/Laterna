using Android.App;
using Android.Content;
using Android.Content.PM;

namespace Twp.Android.Platform;

/// <summary>
/// 0.3.0: self-update — the downloaded, checked APK goes to the system's package installer. The first time Android asks
/// for "Install unknown apps" for Laterna (the permission sheet, then the system's page); then each update asks to
/// confirm, or not at all on Android 12+ once Laterna installed itself (it is then its own installer of record).
/// </summary>
internal static class AndroidInstaller
{
    public const string StatusAction = "yydev.laterna.INSTALL_STATUS";

    /// <summary>Whether Laterna may install packages (the "Install unknown apps" switch for it).</summary>
    public static bool CanInstall(Context context) => context.PackageManager?.CanRequestPackageInstalls() == true;

    /// <summary>The system's page with the switch for Laterna.</summary>
    public static void OpenPermission(Context context)
    {
        var intent = new Intent(global::Android.Provider.Settings.ActionManageUnknownAppSources, global::Android.Net.Uri.Parse("package:" + context.PackageName));
        intent.AddFlags(ActivityFlags.NewTask);
        context.StartActivity(intent);
    }

    /// <summary>Hands the APK to the installer (a session; the result comes to <see cref="InstallStatusReceiver"/>).</summary>
    public static void Install(Context context, string apkPath)
    {
        var installer = context.PackageManager!.PackageInstaller;
        var p = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) p.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);
        var id = installer.CreateSession(p);
        using var session = installer.OpenSession(id);
        try
        {
            var length = new FileInfo(apkPath).Length;
            using (var output = session.OpenWrite("laterna.apk", 0, length))
            using (var input = File.OpenRead(apkPath))
            {
                input.CopyTo(output);
                session.Fsync(output);
            }
            var status = new Intent(context, typeof(InstallStatusReceiver)).SetAction(StatusAction);
            // Mutable: the installer adds the status and, if needed, the confirmation intent to it.
            var flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            var pending = PendingIntent.GetBroadcast(context, id, status, flags)!;
            session.Commit(pending.IntentSender!);
        }
        catch
        {
            session.Abandon(); // no half-written session is left with the installer
            throw;
        }
        Twp.Core.AppLog.Info("Update handed to the installer.");
    }
}

/// <summary>The installer's answer: a confirmation to show, success (the app restarts as the new version) or a failure (logged).</summary>
[BroadcastReceiver(Exported = false)]
internal sealed class InstallStatusReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null) return;
        var status = intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        if (status == (int)PackageInstallStatus.PendingUserAction)
        {
            var confirm = OperatingSystem.IsAndroidVersionAtLeast(33)
                ? (Intent?)intent.GetParcelableExtra(Intent.ExtraIntent, Java.Lang.Class.FromType(typeof(Intent)))
#pragma warning disable CA1422 // the API 33 form above; this one for older systems
                : (Intent?)intent.GetParcelableExtra(Intent.ExtraIntent);
#pragma warning restore CA1422
            if (confirm is null) return;
            confirm.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(confirm);
            return;
        }
        if (status == (int)PackageInstallStatus.Success) Twp.Core.AppLog.Info("Update installed.");
        else Twp.Core.AppLog.Warn($"Update not installed (status {status}).");
    }
}

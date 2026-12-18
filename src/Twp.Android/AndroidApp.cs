using System.Globalization;
using System.Reflection;
using Android.App;
using Android.Content;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Twp.Android.Platform;
using Twp.App;
using Twp.Core;
using Twp.Core.Settings;
using Twp.Shared;
using Twp.Telegram;

namespace Twp.Android;

/// <summary>
/// The Android application: the platform services (AppHost) once per process, then the shared Avalonia app (Twp.App).
/// </summary>
[Application]
public sealed class AndroidApp : AvaloniaAndroidApplication<Twp.App.App>
{
    public AndroidApp(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

    public override void OnCreate()
    {
        try { AppHost.Current = CreateHost(this); }
        catch (Exception ex) { global::Android.Util.Log.Error("Laterna", $"Host not created: {ex.GetType().Name}"); throw; }
        base.OnCreate();
        // The background work follows the settings: scheduled at every start (an update, a cleared job), re-planned on
        // a new interval. The same job ids replace the old jobs.
        var engine = AppHost.Current.Engine;
        var host = AppHost.Current;
        engine.AutoSyncAllowedProbe = () => !host.NetworkMetered();
        Platform.NetworkWatch.Start(this, engine.NetworkRuleMayHaveChanged);
        // 0.3.1: originals become master copies for this screen; the old cache waits while the tour runs.
        engine.MakeMaster = Platform.AndroidMasterCopy.Make;
        engine.MasterNeed = AndroidWallpaperSetter.MasterSize; // A tablet — a square of the longer side
        engine.MastersHeld = () => host.TourRunning?.Invoke() == true;
        Notifications(engine, host);
        Platform.DownloadNotice.Start(this, engine); // 0.3.5: the download in the shade
        // 0.3.6: the alarm at the screens' next change (re-armed on every change), «Працювати постійно» as set.
        Platform.BackgroundBoost.ArmRotation(this);
        engine.SettingsApplied += _ => Platform.KeepAlive.Apply(this);
        // 0.3.0: the rotation job runs at the shortest interval of the screens that follow mixes.
        BackgroundJobs.Schedule(this, BackgroundWork.SchedulingSettings(host));
        engine.SettingsApplied += _ => BackgroundJobs.Schedule(this, BackgroundWork.SchedulingSettings(host));
        if (host.Screens is { } screens) screens.Changed += () => { BackgroundJobs.Schedule(this, BackgroundWork.SchedulingSettings(host)); Platform.BackgroundBoost.ArmRotation(this); };
#if TWP_TEST_APK
        SelfChecks.Jobs(this, engine.Settings);
#endif
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).WithInterFont();

    /// <summary>
    /// 0.3.1: «Нові шпалери» after a sync with new posts — not while the app is on screen, not in the first run after
    /// an update (its first sync may bring a lot that is not new to the person); «Нова версія» once per version.
    /// </summary>
    private void Notifications(Twp.Core.Engine.WallpaperEngine engine, AppHost host)
    {
        try { Platform.AndroidNotifications.EnsureChannels(this); }
        catch (Java.Lang.Exception) { Twp.Core.AppLog.Warn("Notification channels not made."); }
        Platform.AndroidNotifications.Answered += granted => host.NotificationsAnswered?.Invoke(granted);
        var dir = host.Paths.Root;
        var versionFile = System.IO.Path.Combine(dir, "notify-version");
        var updatedNow = !File.Exists(versionFile) || File.ReadAllText(versionFile).Trim() != host.Version;
        try { File.WriteAllText(versionFile, host.Version); } catch (IOException) { }
        // The first *completed sync* after an install or an update is quiet (not the first announcement).
        var startSync = engine.Status.LastSync;
        DateTimeOffset? quietSync = null;
        engine.StatusChanged += st => { if (updatedNow && quietSync is null && st.LastSync is { } ls && ls != startSync) { quietSync = ls; updatedNow = false; } };
        engine.NewPictures += counts =>
        {
            if (updatedNow || engine.Status.LastSync == quietSync) return; // that first sync
            if (host.TourRunning?.Invoke() == true) return;              // not during the tour
            if (!engine.Settings.NotifyNew || MainActivity.Resumed) return;
            var active = engine.Settings.AllChannels.Where(c => !engine.Settings.RuleOf(c).Off).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var shown = counts.Where(kv => active.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
            if (shown.Count > 0) Platform.AndroidNotifications.ShowNew(this, shown);
        };
        if (host.Updater is { } updater)
            updater.Changed += st =>
            {
                if (st.State != Twp.Core.Update.UpdateState.Available || st.Version is not { } v || !engine.Settings.NotifyUpdates || MainActivity.Resumed) return;
                var marker = System.IO.Path.Combine(dir, "notify-update-" + string.Concat(v.Where(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-')));
                if (File.Exists(marker)) return;
                try { File.WriteAllBytes(marker, []); } catch (IOException) { }
                Platform.AndroidNotifications.ShowUpdate(this, v);
            };
    }

    private static AppHost CreateHost(Context context)
    {
        // Internal storage of the app: not readable by other apps, no storage permission, excluded from backups
        // (data_extraction_rules.xml, allowBackup=false).
        var paths = new AppPaths(Path.Combine(context.FilesDir!.AbsolutePath, "Laterna"));
        paths.EnsureCreated();
        AppLog.Init(paths.LogDir);
        var build = typeof(AndroidApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var version = build.Split('+')[0];
        var release = global::Android.OS.Build.VERSION.Release;
        var api = (int)global::Android.OS.Build.VERSION.SdkInt;
        AppLog.Detail = AppLog.DetailFor(build); // 0.3.5: dev — everything, beta — events, stable — the needed and errors
        AppLog.Key($"Start Laterna {build} on Android {release} (API {api}); log: {AppLog.Detail.ToString().ToLowerInvariant()}.");
        // A phone: portrait images and at least 15 minutes by default. a
        // tablet — landscape, for what is new only (a channel, a rule, a new installation's set); kept up to date by the
        // activity when the device class changes (a foldable opened or closed).
        TwpSettings.PlatformOrientation = AndroidWallpaperSetter.Tablet(out _, out _, fresh: true) ? ImageOrientation.Landscape : ImageOrientation.Portrait;
        TwpSettings.PlatformMinInterval = 15;
        // A new installation (no settings yet) asks before the first wallpaper; an update from rc.7 does not.
        FirstChoice.MarkIfNewInstall(paths);
        var settings = new SettingsStore(paths.SettingsFile).LoadOrCreate();
        Localization.Apply(settings.Language);
#if TWP_TEST_APK
        KeystoreSelfCheck(paths);
#endif
        Twp.App.SmallCopies.PlatformEncode = Platform.AndroidSmallCopy.Encode; // rc.13: no full unpacking of a PNG for a thumbnail
        return new AppHost
        {
            Paths = paths,
            AsksFirstWallpaper = true, // 0.3.0: the screens' first choice replaces it
            DeviceForBackups = Twp.App.AppHost.DeviceName(global::Android.OS.Build.Manufacturer, global::Android.OS.Build.Model), // never the phone's own name
            UsesScreens = true,        // 0.3.0: mixes and two screens
            CanInstallPackages = () => Platform.AndroidInstaller.CanInstall(context),
            OpenInstallPermission = () => Platform.AndroidInstaller.OpenPermission(context),
            InstallPackage = path => Platform.AndroidInstaller.Install(context, path),
            NotificationsAllowed = () => Platform.AndroidNotifications.Allowed(context),
            NotificationsRefused = () => Platform.AndroidNotifications.Refused(context),
            AskNotifications = () => Platform.AndroidNotifications.Ask(context),
            OpenNotificationSettings = () => Platform.AndroidNotifications.OpenSettings(context),
            BatteryUnrestricted = () => Platform.BackgroundBoost.Unrestricted(context),
            AskBatteryUnrestricted = () => Platform.BackgroundBoost.AskUnrestricted(context),
            SaveToGallery = (path, name, mime) => Task.Run(() => Platform.AndroidGallery.Save(context, path, name, mime)),
            AnimationScale = () => global::Android.Provider.Settings.Global.GetFloat(context.ContentResolver, global::Android.Provider.Settings.Global.AnimatorDurationScale, 1f),
            Protector = new KeystoreProtector(),
            Wallpaper = new AndroidWallpaperSetter(context, paths),
            AutoStart = new NoAutoStart(),
            TelegramFor = keys => Telegram(keys, version),
            OpenFolder = _ => { },   // no file manager hand-off on a phone (no "Open folder")
            Version = version,
            OpenUrl = uri =>
            {
                if (uri.Scheme != Uri.UriSchemeHttps) return; // only the fixed https addresses of About
                var intent = new Intent(Intent.ActionView, global::Android.Net.Uri.Parse(uri.AbsoluteUri));
                intent.AddFlags(ActivityFlags.NewTask);
                try { context.StartActivity(intent); }
                catch (ActivityNotFoundException) { AppLog.Warn("No browser to open a link."); }
            },
            // 0.4.4: the QR scanner (only with a camera).
            ScanQr = context.PackageManager?.HasSystemFeature(global::Android.Content.PM.PackageManager.FeatureCameraAny) == true ? () =>
            {
                var scan = new Intent(context, typeof(ScannerActivity));
                scan.AddFlags(ActivityFlags.NewTask);
                try { context.StartActivity(scan); }
                catch (ActivityNotFoundException) { AppLog.Warn("Scanner not started."); }
            } : null,
            // 0.4.4: «Надіслати» — the system's share sheet with the mix's text (its link inside).
            ShareText = text =>
            {
                var send = new Intent(Intent.ActionSend);
                send.SetType("text/plain");
                send.PutExtra(Intent.ExtraText, text);
                var chooser = Intent.CreateChooser(send, (string?)null)!;
                chooser.AddFlags(ActivityFlags.NewTask);
                try { context.StartActivity(chooser); }
                catch (ActivityNotFoundException) { AppLog.Warn("Nothing to share a mix with."); }
            },
            // the calling code of the SIM's country, else of the network, else of the system region (no permission).
            CountryIso = () =>
            {
                try
                {
                    var tm = (global::Android.Telephony.TelephonyManager?)context.GetSystemService(Context.TelephonyService);
                    var iso = tm?.SimCountryIso is { Length: 2 } sim ? sim : tm?.NetworkCountryIso is { Length: 2 } net ? net : Java.Util.Locale.Default.Country;
                    return string.IsNullOrEmpty(iso) ? null : iso.ToUpperInvariant();
                }
                catch (Java.Lang.Exception) { return null; }
            },
            SecureScreen = on =>
            {
                MainActivity.SecureWanted = on; // a recreated activity applies it again
                MainActivity.Current?.ApplySecure();
            },
#if TWP_TEST_APK
            SecureCheck = () =>
            {
                if (MainActivity.Current?.Window is not { } w) return false;
                w.AddFlags(global::Android.Views.WindowManagerFlags.Secure);
                var took = (w.Attributes!.Flags & global::Android.Views.WindowManagerFlags.Secure) != 0;
                MainActivity.Current.ApplySecure(); // back to what the page wants
                return took;
            },
#endif
            DeviceLog = line => global::Android.Util.Log.Info("Laterna", line),
            // The pages start with the first activity, not in a process started for a background job.
            StartWithActivity = MainActivity.StartPagesWith,
            PagesVisible = () => MainActivity.Resumed,
            NetworkMetered = () =>
            {
                try
                {
                    var cm = (global::Android.Net.ConnectivityManager?)context.GetSystemService(Context.ConnectivityService);
                    return cm?.IsActiveNetworkMetered ?? false;
                }
                catch (Java.Lang.Exception) { return false; }
            },
            OpenTelegramLink = uri =>
            {
                if (uri.Scheme != "tg") return;
                var intent = new Intent(Intent.ActionView, global::Android.Net.Uri.Parse(uri.AbsoluteUri));
                intent.AddFlags(ActivityFlags.NewTask);
                try { context.StartActivity(intent); }
                catch (ActivityNotFoundException) { AppLog.Warn("No Telegram app for a tg:// link."); }
            },
#if TWP_TEST_APK
            LoginProbe = true, // The tg://login probe button on the sign-in page
#endif
            // "is there a newer version" — reported on the home page and in About, never downloaded. Test APKs
            // and builds without the built-in keys ask nothing (the same rule as on Windows).
            Updater = CreateUpdater(paths, version, settings.AutoUpdate),
            ThirdPartyNotices = () =>
            {
                try
                {
                    using var s = context.Assets!.Open("THIRD-PARTY-NOTICES.txt");
                    using var r = new StreamReader(s);
                    return r.ReadToEnd();
                }
                catch (Java.IO.IOException) { return null; }
            },
#if TWP_OWN_KEYS
            OwnKeysEnabled = true,
#endif
        };
    }

#if TWP_TEST_APK
    /// <summary>
    /// Test APKs only (checked by tools/android-smoke.sh in logcat): a session written through SecureSessionStream
    /// with the Keystore protector has no plain text in the file and reads back with a fresh protector (the key from the
    /// store). One line "Keystore self-check ok" / "failed (…)"; the files are removed.
    /// </summary>
    private static void KeystoreSelfCheck(AppPaths paths)
    {
        var file = Path.Combine(paths.Root, "keystore-selfcheck.dat");
        string result;
        try
        {
            var marker = System.Text.Encoding.UTF8.GetBytes("Laterna-SELFCHECK-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)));
            using (var write = new SecureSessionStream(file, new KeystoreProtector())) write.Write(marker, 0, marker.Length);
            var onDisk = File.ReadAllBytes(file);
            using var read = new SecureSessionStream(file, new KeystoreProtector());
            var back = new byte[marker.Length + 1];
            var n = read.Read(back, 0, back.Length);
            result = onDisk.AsSpan().IndexOf(marker) >= 0 ? "failed (plain text in the file)"
                : read.LoadFailed || !back.AsSpan(0, n).SequenceEqual(marker) ? "failed (did not read back)" : "ok";
        }
        catch (Exception ex) { result = $"failed ({ex.GetType().Name})"; }
        finally
        {
            try { SecureSessionStream.Delete(file); } catch (Exception) { }
        }
        global::Android.Util.Log.Info("Laterna", $"Keystore self-check {result}");
        AppLog.Info($"Keystore self-check {result}.");
    }
#endif

    /// <summary>The phone's update check — reports a newer APK, downloads nothing; test builds ask nothing.</summary>
    private static Twp.Core.Update.Updater CreateUpdater(AppPaths paths, string version, bool enabled)
    {
        Twp.Core.Update.SemVer.TryParse(version, out var current);
        var builtIn = BuiltInKeys.Get();
        var hasKeys = ApiKeyResolver.Resolve(CustomApiKeys.None, null, null, builtIn.Id, builtIn.Hash) is { Source: ApiKeySource.BuiltIn };
        return new Twp.Core.Update.Updater(paths.UpdateDir, current, "android", new Twp.Core.Update.GitHubReleaseFeed(version), enabled,
            Twp.Core.Update.Updater.IsTestBuild(version, hasKeys), downloads: false);
    }

    /// <summary>Telegram options: own keys (Advanced, if built in) → built into the official build. Null without keys.</summary>
    private static TelegramOptions? Telegram(CustomApiKeys custom, string version)
    {
        var builtIn = BuiltInKeys.Get();
        var keys = ApiKeyResolver.Resolve(custom, null, null, builtIn.Id, builtIn.Hash);
        if (keys is null) { AppLog.Info("Telegram API keys: none."); return null; }
        AppLog.Info($"Telegram API keys: {keys.Source}."); // which level only, never the values
        return new TelegramOptions
        {
            ApiId = keys.ApiId,
            ApiHash = keys.ApiHash,
            DeviceModel = AppNames.DeviceAndroid,
            AppVersion = version,
            LangCode = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? "uk" : "en",
        };
    }
}

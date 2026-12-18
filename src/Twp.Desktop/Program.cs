using Twp.Shared;
using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Twp.App;
using Twp.Core;
using Twp.Core.Settings;
using Twp.Core.Update;
using Twp.Desktop.Platform;

namespace Twp.Desktop;

internal static class Program
{
    /// <summary>One running app per Windows user (no "Telegram" in it: Telegram API Terms 2.3).</summary>
    internal const string SingleInstance = @"Local\Laterna-single-instance";

    /// <summary>The data folder's name under %LocalAppData%.</summary>
    internal const string DataFolder = "Laterna";

    [STAThread]
    public static int Main(string[] args)
    {
        // CI check of an official build (prints nothing): exit 0 when keys are built in and unmask to valid values.
        if (args is ["--has-builtin-keys"])
        {
            var (id, hash) = BuiltInKeys.Get();
            return ApiKeyResolver.Resolve(CustomApiKeys.None, null, null, id, hash) is { Source: ApiKeySource.BuiltIn } ? 0 : 3;
        }
        // 0.4.4: started by a laterna:// link — only `--link <link>`, nothing else is read (a link with quotes in it must
        // never smuggle in another flag, e.g. --finish-update with a path of its own).
        args = MixLinkProtocol.Sanitize(args);
        // Started by an update (the downloaded exe installing itself, or the installed one): the previous process is
        // still ending, so wait for its single-instance lock a little.
        var afterUpdate = args.Contains(ExeSwap.AfterUpdateArg);
        var finishAt = Array.IndexOf(args, ExeSwap.FinishArg);
        var finishing = finishAt >= 0 && finishAt + 1 < args.Length;
        var paths = new AppPaths(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DataFolder));
        if (afterUpdate || finishing)
        {
            // Logged before the wait: if it never gets the lock, the log says so.
            paths.EnsureCreated();
            AppLog.Init(paths.LogDir);
            AppLog.Info($"{(finishing ? "Installing the update" : "Started after an update")} (pid {Environment.ProcessId}); waiting for the previous process to end.");
        }
        using var single = new Mutex(initiallyOwned: false, SingleInstance);
        bool owned;
        try { owned = single.WaitOne(afterUpdate || finishing ? TimeSpan.FromSeconds(60) : TimeSpan.Zero); } // quitting may wait for a sign-out (≤ 20 s)
        catch (AbandonedMutexException) { owned = true; } // the previous process ended without releasing it
        if (!owned)
        {
            if (afterUpdate || finishing) AppLog.Warn("The previous process is still running after 60 s; the update goes on at the next start.");
            // Windows 0.4.0: started again by hand — the running app brings its window up.
            // 0.4.1: the desktop menu's «Next picture» — the running one changes the desktop, no window.
            else if (args.Contains(DesktopMenu.NextArg)) NextSignal.Raise();
            else if (MixLinkProtocol.LinkOf(args) is { } handed) MixLinkProtocol.HandOver(paths.Root, handed); // 0.4.4
            else if (!args.Contains(RunKeyAutoStart.AutostartArg)) ShowSignal.Raise();
            return 0; // already running (tray)
        }

        paths.EnsureCreated();
        AppLog.Init(paths.LogDir);
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        // Full version for the log (e.g. 0.0.1-test.12+commit), so a test build can be told apart.
        var build = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? version;
        AppLog.Detail = AppLog.DetailFor(build); // 0.3.5
        var reason = Twp.Core.Platform.StartReason.Of(args.Contains(RunKeyAutoStart.AutostartArg), afterUpdate, args.Contains(DesktopMenu.NextArg));
        AppLog.Key($"Start Laterna {build} on {Environment.OSVersion.VersionString} ({reason}); log: {AppLog.Detail.ToString().ToLowerInvariant()}.");
        // A new installation (no settings.json yet, or a damaged one) starts with the default channel list; an
        // existing file, also one of 0.1.0 without "channels", keeps its own channels.
        TwpSettings.PlatformDefaultChannels = TwpSettings.WindowsDefaultChannels; // landscape pictures
        var settings = new SettingsStore(paths.SettingsFile).LoadOrCreate();

        // ---- Self-update: a verified new version downloaded earlier is put in place now. ----
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, Updater.ExeName);
        var canReplace = ExeSwap.CanReplace(exe);
        var swapMark = Path.Combine(paths.UpdateDir, "swapped.txt");
        var updater = CreateUpdater(paths, build.Split('+')[0], settings.AutoUpdate, args);
        var window = args.Contains(ExeSwap.WindowArg); // 0.4.3: the window was open before an update
        if (finishing) return FinishUpdate(updater, build.Split('+')[0], exe, args[finishAt + 1], swapMark, window);
        // Not when started by the finisher itself (--after-update): a version that cannot install itself must not loop.
        // 0.4.3: started by hand (a click) with an update ready: the new version opens its window too.
        var byHand = !args.Contains(RunKeyAutoStart.AutostartArg) && !args.Contains(DesktopMenu.NextArg) && !afterUpdate;
        if (canReplace && !afterUpdate && updater.Status.State == UpdateState.Ready && updater.Ready() is { } ready
            && updater.BeginInstall(ready.Version) && ExeSwap.StartFinisher(ready, exe, window: byHand))
        {
            // The downloaded exe puts itself in place once this process has ended (the lock is kept until then).
            AppLog.Info($"Installing {ready.Version}: the new version takes over; this one (pid {Environment.ProcessId}) ends now.");
            return 0;
        }
        if (afterUpdate) AppLog.Key($"Running after an update: Laterna {build.Split('+')[0]}.");

        Localization.Apply(settings.Language);
        var autoStart = new RunKeyAutoStart();
        var wallpaper = new WindowsWallpaperSetter(Path.Combine(paths.Root, "fit"));
        try { autoStart.Refresh(); } // An rc.x entry gets the autostart argument
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { AppLog.Warn($"Autostart entry not refreshed ({ex.GetType().Name})."); }
        AppHost.Current = new AppHost
        {
            Paths = paths,
            Protector = new DpapiProtector(),
            Wallpaper = wallpaper,
            DeviceForBackups = BiosModel(), // 0.4.4: «Windows · maker model», never the computer's name
            UsesScreens = true, // Windows 0.4.0: mixes and screens, as on a phone
            ScreensHoldAfterFailure = true, // A refused lock screen change is tried again after its interval
            AutoStart = autoStart,
            WindowLayout = true, // The phone's pages in one window
            DesktopRatio = WindowsMonitors.PrimaryRatio,
            DesktopPixels = WindowsMonitors.Primary,
            LockScreenBlocked = WindowsLockScreen.PolicyBlocks,
            LockScreenOtherMode = () => WindowsLockScreen.Mode() switch
            {
                WindowsLockScreen.LockMode.Spotlight => "spotlight",
                WindowsLockScreen.LockMode.Slideshow => "slideshow",
                _ => null,
            },
            OpenLockScreenSettings = () => Process.Start(new ProcessStartInfo("ms-settings:lockscreen") { UseShellExecute = true }),
            DesktopOtherMode = WindowsDesktopMode.OtherName,
            DesktopSwitchedFrom = WindowsDesktopMode.SwitchedFrom,
            AckDesktopSwitched = WindowsDesktopMode.AckSwitched,
            OpenBackgroundSettings = () => Process.Start(new ProcessStartInfo("ms-settings:personalization-background") { UseShellExecute = true }),
            LockLikeDesktopFailedAt = () => wallpaper.LockFailure?.At,
            SaveAs = App.App.SaveAsAsync, // «Зберегти як…»
            // 0.4.3: after an update the window opens again when it was open (0.4.2 left it in the tray).
            StartedByHand = !args.Contains(RunKeyAutoStart.AutostartArg) && !args.Contains(DesktopMenu.NextArg) && (!afterUpdate || window),
            DesktopMenu = new DesktopMenu(),
            NextOnStart = args.Contains(DesktopMenu.NextArg),
            LinkOnStart = MixLinkProtocol.LinkOf(args), // 0.4.4: laterna:// with no Laterna running
            TelegramFor = keys => ApiKeys.For(keys, version),
            OpenFolder = dir => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = false }),
            TrayIcon = WindowsTheme.TrayIcon,
            TaskbarIsLight = WindowsTheme.TaskbarIsLight,
            Version = build.Split('+')[0], // without the commit hash
            OpenUrl = uri =>
            {
                if (uri.Scheme != Uri.UriSchemeHttps) return; // only the fixed https addresses of About and t.me
                var target = TelegramLink.Target(uri, TelegramLink.TelegramInstalled()); // 0.4.2: a channel straight in Telegram
                Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
            },
            ThirdPartyNotices = ThirdPartyNotices.Read,
            Updater = updater,
            // Tray "Update to X and restart": the new file in place, the new process started; the app then quits.
            InstallUpdateNow = windowOpen =>
            {
                if (canReplace && updater.Ready() is { } r && updater.BeginInstall(r.Version) && ExeSwap.StartFinisher(r, exe, windowOpen))
                {
                    AppLog.Info(InstallLine(r.Version.ToString(), windowOpen));
                    return true;
                }
                updater.ReportInstallFailed();
                return false;
            },
            // The old exe of an update goes only once the new version has run fine (until then it is the way back).
            StartedFine = () => _ = Task.Run(async () =>
            {
                updater.InstallSucceeded(); // attempts done, the downloaded exe (ended by now) removed
                for (var i = 0; i < 12 && !ExeSwap.CleanOld(exe, swapMark); i++) await Task.Delay(TimeSpan.FromSeconds(10));
            }),
#if TWP_OWN_KEYS
            OwnKeysEnabled = true,
#endif
        };

        // originals become master copies covering the monitors (a square of the desktop's longer side).
        AppHost.Current.Engine.MakeMaster = WindowsMasterCopy.Make;
        AppHost.Current.Engine.MasterNeed = WindowsMasterCopy.Need;

#if TWP_TEST_EXE
        if (args.Contains(DesktopSelfCheck.Arg)) return DesktopSelfCheck.Run(); // CI smoke, no window
#endif
        ShowSignal.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(App.App.ShowFromSecondStart));
        NextSignal.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(App.App.NextFromDesktopMenu));
        MixLinkProtocol.Register();
        MixLinkProtocol.Listen(paths.Root, link => Avalonia.Threading.Dispatcher.UIThread.Post(() => App.App.OpenLink(link)));
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            AppLog.Error("Fatal", ex);
            throw;
        }
    }

    /// <summary>0.4.3: the log says where the update was started from (the window or the tray).</summary>
    internal static string InstallLine(string version, bool windowOpen) =>
        $"Installing {version} from the {(windowOpen ? "window" : "tray")}: the new version takes over after this one quits{(windowOpen ? " and opens its window" : "")}.";

    /// <summary>
    /// The downloaded exe, started from update\ with --finish-update: once the previous process has ended (the lock),
    /// it checks that it is the staged version, puts itself in place of Laterna.exe, starts it and ends. On any problem the
    /// existing Laterna.exe is started as it is, so the app keeps running.
    /// </summary>

    private static int FinishUpdate(Updater updater, string version, string self, string target, string swapMark, bool window)
    {
        var targetOk = Path.GetFileName(target).Equals(Updater.ExeName, StringComparison.OrdinalIgnoreCase) && File.Exists(target);
        if (!targetOk) { AppLog.Warn("Update not installed: the target is not a Laterna.exe."); return 0; }
        if (SemVer.TryParse(version, out var own) && updater.StagedAs(own) is { } staged
            && string.Equals(Path.GetFullPath(staged.ExePath), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase))
        {
            if (ExeSwap.Replace(staged, target, swapMark))
            {
                updater.Forget(); // this exe itself stays until the new version's clean-up (it is running now)
                AppLog.Info($"Updated to {own}; starting it.");
            }
            // A failure here may be passing (an antivirus holding a file): the start counter gives up after two.
        }
        else AppLog.Warn($"Update {version} not installed (only the staged exe in the update folder installs itself); starting the current version.");
        return ExeSwap.StartAfterUpdate(target, window) ? 0 : 1;
    }

    /// <summary>
    /// The updater: GitHub Releases of the official repository (a constant). Test builds (-test.*, no built-in keys)
    /// never ask. Builds made for the update test on CI (TWP_UPDATE_TEST_FEED, never a release) take a local folder
    /// from --update-feed instead.
    /// </summary>
    private static Updater CreateUpdater(AppPaths paths, string version, bool enabled, string[] args)
    {
        SemVer.TryParse(version, out var current);
#if TWP_UPDATE_TEST_FEED
        var feedAt = Array.IndexOf(args, "--update-feed");
        if (feedAt >= 0 && feedAt + 1 < args.Length)
            return new Updater(paths.UpdateDir, current, "win-x64", new FolderReleaseFeed(args[feedAt + 1]), enabled, testBuild: false);
#endif
        var (id, hash) = BuiltInKeys.Get();
        var hasKeys = ApiKeyResolver.Resolve(CustomApiKeys.None, null, null, id, hash) is { Source: ApiKeySource.BuiltIn };
        return new Updater(paths.UpdateDir, current, "win-x64", new GitHubReleaseFeed(version), enabled, Updater.IsTestBuild(version, hasKeys));
    }

    // Also used by the Avalonia designer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App.App>().UsePlatformDetect().WithInterFont().LogToTrace();

    /// <summary>0.4.4: «Windows · maker model» from the BIOS (no admin rights needed); «Windows» when it says nothing useful.</summary>
    private static string BiosModel()
    {
        if (!OperatingSystem.IsWindows()) return "Windows";
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            var maker = (key?.GetValue("SystemManufacturer") as string)?.Trim() ?? "";
            var model = (key?.GetValue("SystemProductName") as string)?.Trim() ?? "";
            static bool Filler(string v) => v.Length == 0 || v.Contains("To be filled", StringComparison.OrdinalIgnoreCase) || v.Contains("System Product", StringComparison.OrdinalIgnoreCase)
                || v.Contains("Default string", StringComparison.OrdinalIgnoreCase) || v.Contains("O.E.M", StringComparison.OrdinalIgnoreCase);
            var text = string.Join(' ', new[] { maker, model }.Where(v => !Filler(v)));
            text = new string([.. text.Where(c => !char.IsControl(c))]);
            if (text.Length > 60) text = text[..60];
            return text.Length == 0 ? "Windows" : $"Windows · {text}";
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return "Windows"; }
    }
}

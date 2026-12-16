using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Telegram;

namespace Twp.App;

public enum TrayIconKind { Normal, Sync, Offline, Error, Paused, Update }

/// <summary>Platform services provided by the head project (Windows, later Android/iOS).</summary>
public sealed class AppHost
{
    public required AppPaths Paths { get; init; }
    public required ISecretProtector Protector { get; init; }
    public required IWallpaperSetter Wallpaper { get; init; }
    public required IAutoStart AutoStart { get; init; }
    /// <summary>Telegram client options for the user's own keys (empty = built-in), or null when there are no keys at all.</summary>
    public required Func<Twp.Core.Settings.CustomApiKeys, TelegramOptions?> TelegramFor { get; init; }
    public required Action<string> OpenFolder { get; init; }
    /// <summary>
    /// Tray icon for a state; <c>lightTaskbar</c> selects the dark glyph for a light taskbar; the last argument is the
    /// frame of the turning sync icon (0–<see cref="SyncIndicator.Frames"/> − 1, ignored for the other states).
    /// </summary>
    public Func<TrayIconKind, bool, int, Stream>? TrayIcon { get; init; }
    /// <summary>True when the taskbar/notification area uses the light theme.</summary>
    public Func<bool> TaskbarIsLight { get; init; } = () => false;

    /// <summary>
    /// "Your own API keys" in Advanced (keys.dat). Off in normal builds: the built-in Laterna
    /// keys are used and a keys.dat left on disk is ignored. On only in builds made with <c>-p:TwpOwnKeys=true</c>.
    /// </summary>
    public bool OwnKeysEnabled { get; init; }

    /// <summary>Version shown in "About" (informational version without the commit hash).</summary>
    public string Version { get; init; } = "0.0.0";
    /// <summary>Opens a web page in the default browser (only fixed https addresses are passed).</summary>
    public Action<Uri> OpenUrl { get; init; } = _ => { };
    /// <summary>
    /// The sign-in pages are shown: no screenshot of them in "Recents" (the number or the code would be saved to disk,
    ///  — Android: FLAG_SECURE on while true.
    /// </summary>
    public Action<bool> SecureScreen { get; init; } = _ => { };
    /// <summary>Test APKs' self-check: the protection is set once, read back from the window and put back; true = it took.</summary>
    public Func<bool>? SecureCheck { get; init; }
    /// <summary>A line in the system log (Android logcat; test APKs' self-checks the emulator test reads).</summary>
    public Action<string> DeviceLog { get; init; } = _ => { };
    /// <summary>Opens a tg://login link in Telegram (test APKs only).</summary>
    public Action<Uri> OpenTelegramLink { get; init; } = _ => { };
    /// <summary>The tg://login probe button on the phone's sign-in page (test APKs only).</summary>
    public bool LoginProbe { get; init; }
    /// <summary>The country of the SIM (ISO 3166 alpha-2) for the calling code in front of the number; null = unknown.</summary>
    public Func<string?> CountryIso { get; init; } = () =>
    {
        try { return System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName; }
        catch (ArgumentException) { return null; }
    };
    /// <summary>THIRD-PARTY-NOTICES text (next to the app or built in), null when there is none.</summary>
    public Func<string?> ThirdPartyNotices { get; init; } = () => null;

    /// <summary>Self-update (null where the platform updates the app itself, and in tests).</summary>
    public Twp.Core.Update.Updater? Updater { get; init; }
    /// <summary>0.3.0 (a phone): whether the app may install packages ("Install unknown apps"); null — no self-install here.</summary>
    public Func<bool>? CanInstallPackages { get; init; }
    /// <summary>0.3.0 (a phone): the system's page with that switch.</summary>
    public Action OpenInstallPermission { get; init; } = () => { };
    /// <summary>0.3.0 (a phone): hands a downloaded, checked package to the system's installer.</summary>
    public Action<string> InstallPackage { get; init; } = _ => { };
    /// <summary>
    /// 0.3.0 (a phone): copies an original to the system's pictures (Pictures/Laterna) under a new name — never over
    /// an older copy. The file, the name to give it and its type; false when it could not be written. Null: no such place.
    /// </summary>
    public Func<string, string, string, Task<bool>>? SaveToGallery { get; init; }

    /// <summary>
    /// Windows 0.4.0: «Зберегти як…» — the system's "Save as" for the original (the file, a suggested name, its
    /// type); true saved, false failed, null — the person cancelled.
    /// </summary>
    public Func<string, string, string, Task<bool?>>? SaveAs { get; init; }

    /// <summary>0.3.1: the system lets notifications through (Android: the permission and the app's switch).</summary>
    public Func<bool>? NotificationsAllowed { get; init; }

    /// <summary>0.3.1: asked once and refused — Android will not ask again; the switches send to its settings.</summary>
    public Func<bool>? NotificationsRefused { get; init; }

    /// <summary>0.3.1: asks the system for the permission; the answer comes to <see cref="NotificationsAnswered"/>.</summary>
    public Action? AskNotifications { get; init; }

    /// <summary>0.3.1: the system's answer to <see cref="AskNotifications"/> (the platform raises it).</summary>
    public Action<bool>? NotificationsAnswered { get; set; }

    /// <summary>0.3.1: a notification was tapped — the page it opens ("wallpapers", "update"); set by the pages.</summary>
    public Action<string>? OpenRequested { get; set; }

    /// <summary>
    /// 0.3.7: a notification tapped while the app was not running — its page waits here until the pages set
    /// <see cref="OpenRequested"/> (a cold start: the activity comes before the UI is ready).
    /// </summary>
    public string? PendingOpen
    {
        // Not for long — a tap kept through a sign-in (a new account even) would open a page nobody asked for then.
        get => _pendingOpen is { } p && Environment.TickCount64 - _pendingAt <= 120_000 ? p : null;
        set { _pendingOpen = value; _pendingAt = Environment.TickCount64; }
    }

    private string? _pendingOpen;
    private long _pendingAt;

    /// <summary>Hands a tapped notification's page to the pages now, or keeps it for them for 2 min (on the UI thread).</summary>
    public void RequestOpen(string open)
    {
        if (OpenRequested is { } open1) { PendingOpen = null; open1(open); }
        else PendingOpen = open;
    }

    /// <summary>0.3.1: Android's page of this app's notifications.</summary>
    public Action? OpenNotificationSettings { get; init; }

    /// <summary>0.3.6: Android does not hold back the app's background work (battery optimisation off for it).</summary>
    public Func<bool>? BatteryUnrestricted { get; init; }

    /// <summary>0.3.6: asks Android (its own dialog) to stop holding back the app's background work.</summary>
    public Action? AskBatteryUnrestricted { get; init; }

    /// <summary>0.3.1: the tour is running (the old cache's master copies wait; set by the phone's pages).</summary>
    public Func<bool>? TourRunning { get; set; }
    /// <summary>Puts the downloaded version in place and starts it (true: the app should quit now).</summary>
    /// <summary>0.4.3: the argument — the window is open (the new version opens it too; else it stays in the tray).</summary>
    public Func<bool, bool> InstallUpdateNow { get; init; } = _ => false;
    /// <summary>Called once, after the first tick that went fine (the head removes what an update left behind).</summary>
    public Action StartedFine { get; init; } = () => { };

    public bool HasTray => TrayIcon is not null;

    private readonly Lock _engineGate = new();
    private Twp.Core.Engine.WallpaperEngine? _engine;

    /// <summary>
    /// The one engine of this process: the pages (AppController) and a phone's background work use the same instance,
    /// so a sync or a change never runs twice at once.
    /// </summary>
    public Twp.Core.Engine.WallpaperEngine Engine
    {
        get
        {
            lock (_engineGate)
            {
                if (_engine is not null) return _engine;
                _engine = new Twp.Core.Engine.WallpaperEngine(Paths, Wallpaper)
                {
                    FirstChoiceFile = AsksFirstWallpaper && !UsesScreens ? Paths.FirstChoiceFile : null,
                };
                // 0.3.0 (a phone): the two screens take over before the engine syncs (it never sets by itself then).
                if (UsesScreens)
                {
                    _mixes = new Twp.Core.Mixes.MixStore(Paths.MixesFile, kind => T.Get(kind switch
                    {
                        Twp.Core.Mixes.MixKind.New => "mig.new",
                        Twp.Core.Mixes.MixKind.Favorites => "mig.fav",
                        _ => "mig.bw",
                    }));
                    var newScreens = !File.Exists(Paths.ScreensFile);
                    var screens = _screens = new Twp.Core.Mixes.Screens(_engine, _mixes, Wallpaper, Paths.ScreensFile) { HoldAfterFailure = ScreensHoldAfterFailure };
                    // Windows 0.4.0: a new installation and the move from rc.x — the lock screen "off"
                    // (Laterna leaves it alone until the person sets it up); a phone keeps "not set up yet".
                    if (WindowLayout && newScreens) screens.SetMode(Twp.Core.Mixes.ScreenKind.Lock, Twp.Core.Mixes.ScreenMode.Off);
                    // The person's own lock screen in Windows (spotlight, slideshow) after Laterna's picture — no automatic change.
                    // 0.4.1: the same for the desktop — a slideshow, spotlight or colour chosen after Laterna's picture holds
                    // the schedule; "Next", "Back" or «Повернути Laterna» put "Picture" back and go on.
                    var lockOther = LockScreenOtherMode;
                    var deskOther = DesktopOtherMode;
                    if (lockOther is not null || deskOther is not null)
                        screens.AutoHeld = s => screens.CurrentOf(s) is not null && (s == Twp.Core.Mixes.ScreenKind.Lock ? lockOther?.Invoke() : deskOther?.Invoke()) is not null;
                }
                return _engine;
            }
        }
    }

    private Twp.Core.Mixes.MixStore? _mixes;
    private Twp.Core.Mixes.Screens? _screens;

    /// <summary>0.3.0: a phone has mixes and two screens (Windows keeps one rotation of the settings).</summary>
    public bool UsesScreens { get; init; }

    /// <summary>
    /// Windows 0.4.0: the phone's pages in a desktop window — the tabs on a rail, the two screen cards side
    /// by side on a wide window. Off on Android (no tablet layout yet).
    /// </summary>
    public bool WindowLayout { get; init; }

    /// <summary>Windows 0.4.0: the app was started by a person (not by Windows' autostart): the window comes up at once.</summary>
    public bool StartedByHand { get; init; }

    /// <summary>Windows 0.4.1: the desktop menu's «Next picture» item (null: none, Android).</summary>
    public IDesktopMenu? DesktopMenu { get; init; }

    /// <summary>Windows 0.4.1: started by that item while not running — the next picture once the screens are up.</summary>
    public bool NextOnStart { get; init; }

    /// <summary>Windows 0.4.0: the main monitor's width / height (the cards' pictures); null — 16:9.</summary>
    public Func<double>? DesktopRatio { get; init; }

    /// <summary>0.4.1 (Windows): the main monitor in pixels — the scale of "Tile" and "Center" in the way's preview.</summary>
    public Func<(int W, int H)>? DesktopPixels { get; init; }

    /// <summary>Windows 0.4.0: a policy of this PC forbids changing the lock screen (the card says so); null — never.</summary>
    public Func<bool>? LockScreenBlocked { get; init; }

    /// <summary>
    /// Windows 0.4.0: the person chose another lock screen in Windows — "spotlight" or
    /// "slideshow" (null: "Picture"). Chosen again after Laterna's picture, Laterna leaves the lock screen alone until the
    /// person presses "Next" or chooses "Picture".
    /// </summary>
    public Func<string?>? LockScreenOtherMode { get; init; }

    /// <summary>
    /// Windows 0.4.1: the desktop's mode in Windows when it is not "Picture" — "slideshow", "spotlight" or "solid"
    /// (null: "Picture"). Laterna sets "Picture" back with every picture it gives the desktop.
    /// </summary>
    public Func<string?>? DesktopOtherMode { get; init; }

    /// <summary>Windows 0.4.1: the mode Laterna switched the desktop from to "Picture" (null — none, or seen).</summary>
    public Func<string?>? DesktopSwitchedFrom { get; init; }

    /// <summary>Windows 0.4.1: «Зрозуміло» on that block.</summary>
    public Action? AckDesktopSwitched { get; init; }

    /// <summary>Windows 0.4.1: opens Settings → Personalization → Background (ms-settings:personalization-background).</summary>
    public Action? OpenBackgroundSettings { get; init; }

    /// <summary>Windows: opens Settings → Personalization → Lock screen (ms-settings:lockscreen).</summary>
    public Action? OpenLockScreenSettings { get; init; }

    /// <summary>Windows: when the lock screen last refused the desktop's picture in "Same as desktop" (null: it took it).</summary>
    public Func<DateTimeOffset?>? LockLikeDesktopFailedAt { get; init; }

    /// <summary>Windows 0.4.0: a refused automatic change waits a whole interval (the app's timer would retry every 15 s).</summary>
    public bool ScreensHoldAfterFailure { get; init; }

    /// <summary>0.3.0: the mixes (a phone); null on Windows.</summary>
    public Twp.Core.Mixes.MixStore? Mixes { get { _ = Engine; return _mixes; } }

    /// <summary>0.3.0: the home and lock screens (a phone); null on Windows.</summary>
    public Twp.Core.Mixes.Screens? Screens { get { _ = Engine; return _screens; } }

    /// <summary>The system's animation scale (Android ANIMATOR_DURATION_SCALE; 0 = no motion).</summary>
    public Func<double> AnimationScale { get; init; } = () => 1;

    /// <summary>A phone asks before the first wallpaper of a new installation (the marker in <see cref="AppPaths.FirstChoiceFile"/>).</summary>
    public bool AsksFirstWallpaper { get; init; }

    /// <summary>A phone: whether the current network is metered (mobile data); the automatic sync waits for Wi-Fi.</summary>
    public Func<bool> NetworkMetered { get; init; } = () => false;

    /// <summary>
    /// A phone: Avalonia builds the app in every process, also in one the system started only for a
    /// background job. The pages start (session, sync, timers) only when the head calls the given action — when an
    /// activity is created. Null: start at once (Windows, UI tests).
    /// </summary>
    public Action<Action>? StartWithActivity { get; init; }

    /// <summary>A phone: an activity is in the foreground (a job's stop must not cancel a sync the person started).</summary>
    public Func<bool> PagesVisible { get; init; } = () => false;

    public static AppHost Current { get; set; } = null!;
}

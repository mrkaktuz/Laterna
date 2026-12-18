using System.Net.NetworkInformation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Telegram;

namespace Twp.App;

/// <summary>
/// Wires the engine, the Telegram session, the tray and the windows together (one instance per app run).
/// </summary>
public sealed partial class AppController : IAsyncDisposable
{
    public static readonly TimeSpan TickPeriod = TimeSpan.FromSeconds(15);

    private readonly AppHost _host;
    private readonly Action _shutdown;
    private readonly DispatcherTimer _timer;
    private TrayController? _tray;
    private LoginWindow? _login;
    private SignOutWindow? _signOut;
    private SettingsWindow? _settings;
    private WTelegramSource? _source;
    private SecureSessionStream? _session;
    private bool _ticking;
    private Task _signOutTask = Task.CompletedTask;
    private bool _disposed;

    public AppController(AppHost host, Action shutdown)
    {
        _host = host;
        _shutdown = shutdown;
        Engine = host.Engine; // one per process (a phone's background work uses it too)
        // 0.3.0: a picture's colour label comes with its small copy.
        var engine = Engine;
        SmallCopies.Classified = (original, info) => engine.SetColor(original, info);
        SmallCopies.NeedsColor = original => !engine.HasColor(original);
        // 0.3.0: a post's colour label from the tiny thumbnail that comes inside it with the sync (no request of its own).
        engine.ClassifyInline = SmallCopies.ClassifyBytes;
        Keys = new ApiKeyStore(host.Paths.ApiKeysFile, host.Protector);
        if (host.OwnKeysEnabled)
        {
            CurrentKeys = Keys.Load();
            KeysUnreadable = Keys.LastLoadFailed;
        }
        else
        {
            CurrentKeys = CustomApiKeys.None; // feature off: keys.dat is never read
            // A file from an older build: say why a session made with those keys may need a new sign-in.
            if (File.Exists(host.Paths.ApiKeysFile)) AppLog.Info("keys.dat ignored in this build (own API keys are off).");
        }
        Telegram = host.TelegramFor(CurrentKeys);
        Engine.StatusChanged += _ => { if (Interlocked.Exchange(ref _uiPosted, 1) == 0) Dispatcher.UIThread.Post(ThrottledUpdateUi); };
        try { Motion.Scale = host.AnimationScale(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Animation scale not read ({ex.GetType().Name})."); }
        Motion.StopSpinners(Avalonia.Application.Current?.Styles);
        // The theme follows the settings at once (no restart); "System" leaves the app's variant as it is.
        _theme = Engine.Settings.Theme;
        if (_theme != UiTheme.System) ApplyTheme(_theme);
        Engine.SettingsApplied += s => Dispatcher.UIThread.Post(() =>
        {
            if (s.Theme == _theme) return;
            _theme = s.Theme;
            ApplyTheme(s.Theme);
        });
        if (host.Updater is { } updater) updater.Changed += _ => Dispatcher.UIThread.Post(UpdateUi);
        _timer = new DispatcherTimer { Interval = TickPeriod };
        _timer.Tick += async (_, _) => await TickAsync();
        var since = System.Diagnostics.Stopwatch.StartNew();
        Sync = new SyncIndicator(new DispatcherTicker(SyncIndicator.FrameTime), () => since.Elapsed);
        Sync.Changed += OnSyncIndicator;
    }

    public WallpaperEngine Engine { get; }

    /// <summary>
    /// The phone's pages: set by the single-view head; Windows 0.4.0: also on Windows, inside
    /// <see cref="Window"/> (the sign-in, "About" and the update stay windows of their own there).
    /// </summary>
    internal PhoneUi? Phone { get; set; }

    /// <summary>Windows 0.4.0: the app's window (the pages); null on a phone and on Windows before 0.4.0.</summary>
    internal Views.DesktopWindow? Window { get; set; }

    /// <summary>A phone (the pages are the whole app): not Windows' window of pages.</summary>
    internal bool OnPhone => Phone is not null && Window is null;

    /// <summary>"Updating…" in the window and the turning tray icon.</summary>
    internal SyncIndicator Sync { get; }

    private bool _syncShown;

    private void OnSyncIndicator()
    {
        if (_disposed) return;
        try
        {
            if (Sync.Shown == _syncShown) { _tray?.ShowSyncFrame(); return; } // 10 times a second: the icon only
            _syncShown = Sync.Shown;
            _tray?.Update(Engine.Status);
            _settings?.UpdateStatus();    // the card's first line
            Phone?.Update();
        }
        catch (Exception ex) { AppLog.Error("UI update failed", ex); }
    }

    /// <summary>The user's own API keys (Advanced), stored encrypted.</summary>
    public ApiKeyStore Keys { get; }

    /// <summary>Own keys as read at start (or last saved); the settings window shows these.</summary>
    public CustomApiKeys CurrentKeys { get; internal set; }

    /// <summary>A keys file exists but cannot be read: nothing may touch the session until the user decides.</summary>
    public bool KeysUnreadable { get; private set; }

    /// <summary>Telegram options for the current keys (own → environment → built-in), or null without any keys.</summary>
    public TelegramOptions? Telegram { get; private set; }
    public AppHost Host => _host;
    public bool SignedIn => _source is not null && Engine.Status.State != EngineState.Login;

    /// <summary>A sign-out is running (up to 15 s): no new sign-in until it has finished.</summary>
    public bool SigningOut => !_signOutTask.IsCompleted;

    public async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        _ = _host.Backups; // 0.4.4: the automatic backup follows the syncs from now on
        // From now on the pages own the session file (a background sync that has it open hands it over).
        BackgroundWork.PagesStarted(); // a short lock: the job opens its session outside it
        _timer.Start(); // rotation from the cache runs whatever happens below
        if (_host.HasTray) _tray = new TrayController(this);
        if (_host.WindowLayout) { FinishInterruptedCacheMove(); WatchCacheFolder(); } // Windows 0.4.1: a cache move the process's end cut; a gone drive
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
        NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
        Engine.OnNetworkChanged(NetworkStatus.IsOnline());

        // A QR sign-in that never finished (app quit while the QR was shown): not a session, throw it away.
        try { SecureSessionStream.Delete(_host.Paths.PendingSessionFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Unfinished sign-in file not deleted ({ex.GetType().Name})."); }

        var hasSession = File.Exists(_host.Paths.SessionFile) && new FileInfo(_host.Paths.SessionFile).Length > 0;
        if (KeysUnreadable && hasSession)
        {
            // Own keys exist but cannot be read now: never try the session with other keys (that would destroy it).
            // The sign-in window shows the problem and lets the user retry or forget the keys; no automatic QR.
            AppLog.Warn("Own API keys unreadable: the saved session is kept until the user decides.");
            ShowLogin(LoginBanner.None);
        }
        else if (Telegram is not null && hasSession)
        {
            // Signed in before: start in the tray; a revoked session turns into the "sign in again" state.
            if (TryCreateSource() && !_session!.LoadFailed)
            {
                // A phone syncs at start by the automatic rules (due, not on mobile data); Windows at once, as before.
                Engine.SetSource(_source, syncNow: !OnPhone);
            }
            else if (_lastCreateError is IOException or UnauthorizedAccessException)
            {
                // The file could not be read now (locked): keep it; the user can sign in or restart later.
                AppLog.Warn("Saved session could not be read now; it is kept.");
                // A phone says so and offers "Try again" (a new sign-in there would delete the session).
                ShowLogin(OnPhone ? LoginBanner.SessionKept : LoginBanner.None);
            }
            else
            {
                // Unreadable here (other Windows user, other API keys): a new sign-in is needed.
                AppLog.Warn("Saved session cannot be used; sign-in needed.");
                await DisposeSourceAsync(deleteSession: true);
                ShowLogin(LoginBanner.None);
            }
        }
        else
        {
            ShowLogin(LoginBanner.None);
        }
        if (Phone is { } phone && phone.Shell.Depth == 0) phone.ShowHome(); // a saved session: the home page is the root
        // Windows 0.4.0: started by Windows (autostart) — the tray only; the window comes up from the tray. A start by
        // hand with a saved session shows it (the person opened Laterna).
        if (Window is { } window && SignedIn && _host.StartedByHand) window.ShowUp();
        RefreshDesktopMenu();
        if (_host.NextOnStart && SignedIn) NextFromDesktopMenu();
        if (_host.LinkOnStart is { } link) OpenLink(link);
        await TickAsync();
    }

    /// <summary>Windows 0.4.1: the marker of a desktop menu item the person turned off (the item is not put back).</summary>
    internal string DesktopMenuOffFile => Path.Combine(_host.Paths.Root, "desktop-menu.off");

    /// <summary>Windows 0.4.4: the window's place and size between starts (<see cref="WindowPlacement"/>).</summary>
    internal string WindowFile => Path.Combine(_host.Paths.Root, "window.json");

    /// <summary>
    /// Windows 0.4.1: the desktop menu's item is there unless the person turned it off — written again at every start
    /// (this exe's path, the app's language).
    /// </summary>
    internal void RefreshDesktopMenu()
    {
        if (_host.DesktopMenu is not { } menu || File.Exists(DesktopMenuOffFile)) return;
        try { menu.SetEnabled(true, T.Get("win.ctxNext")); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Desktop menu item not written ({ex.GetType().Name})."); }
    }

    /// <summary>Windows 0.4.1: the settings' switch of the desktop menu item; false when Windows refused.</summary>
    internal bool SetDesktopMenu(bool on)
    {
        if (_host.DesktopMenu is not { } menu) return false;
        try
        {
            // The marker first: off — it is there before the key goes (a start in between does not put the item back).
            if (!on) File.WriteAllText(DesktopMenuOffFile, "");
            try { menu.SetEnabled(on, T.Get("win.ctxNext")); }
            catch { if (!on) File.Delete(DesktopMenuOffFile); throw; }
            if (on) File.Delete(DesktopMenuOffFile);
            AppLog.Info($"Desktop menu item {(on ? "on" : "off")}.");
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Desktop menu item not changed ({ex.GetType().Name}).");
            return false;
        }
    }

    /// <summary>Windows 0.4.1: «Next picture» from the desktop's context menu — as the tray's «Next» (the desktop).</summary>
    /// <summary>0.4.4: a shared mix's link from outside: the window comes up with the import page (or why not).</summary>
    private (string Link, long At) _lastLink;

    public void OpenLink(string link)
    {
        // The same link again within 10 s (a page opening it over and over) — once.
        if (_lastLink.Link == link && Environment.TickCount64 - _lastLink.At < 10_000) return;
        _lastLink = (link, Environment.TickCount64);
        AppLog.Info("A mix's link opened from outside.");
        Window?.ShowUp();
        if (!SignedIn || Phone is not { } phone) { AppLog.Info("A mix's link before signing in: said so."); Phone?.Shell.ShowToast(T.Get("imp.signInT")); return; }
        phone.OpenLink(link);
    }

    public void NextFromDesktopMenu()
    {
        // Signed out, or the desktop is not on a mix: nothing to go next to — the window on «Шпалери» says what to do.
        if (!SignedIn || _host.Screens is not { } screens || screens.PlanOf(Twp.Core.Mixes.ScreenKind.Home).Mode != Twp.Core.Mixes.ScreenMode.Mixes)
        {
            AppLog.Info("Desktop menu: the desktop is not on a mix — the window opens.");
            Window?.ShowUp();
            if (Phone is { } phone) { phone.Shell.SwitchTab(Views.NavTab.Wallpapers); phone.Shell.PopToRoot(); }
            return;
        }
        AppLog.Info("Next picture from the desktop menu.");
        _ = Task.Run(() => screens.NextAsync(Twp.Core.Mixes.ScreenKind.Home));
    }

    private async Task TickAsync()
    {
        if (_ticking) return;
        _ticking = true;
        try
        {
            await Engine.TickAsync();
            // Windows 0.4.0: the screens change the wallpapers in the app's own process (a phone has its jobs):
            // each screen whose interval passed changes once — after a sleep, once, not for every missed interval.
            if (!OnPhone && _host.Screens is not null) await BackgroundWork.RotateAsync(_host, ExactEarly, quiet: true);
            UpdateUi();
            if (!_startedFine) { _startedFine = true; _host.StartedFine(); }
            ScheduleExactChange();
        }
        catch (Exception ex)
        {
            AppLog.Error("Tick failed", ex);
        }
        finally
        {
            _ticking = false;
            CheckForUpdate(); // also when the tick fails: an update may be what fixes it
        }
    }

    private DispatcherTimer? _exact;

    /// <summary>
    /// The regular tick is every 15 s: a change due between two ticks would come up to 15 s late (a 1-minute interval
    /// took ~75 s). When the next change is due before the next tick, a one-shot timer wakes up for it exactly.
    /// </summary>
    private void ScheduleExactChange()
    {
        _exact?.Stop();
        if (_disposed || NextChangeAt() is not { } at) return;
        var wait = at - DateTimeOffset.UtcNow;
        if (wait <= TimeSpan.Zero || wait >= TickPeriod) return;
        _exact ??= new DispatcherTimer();
        _exact.Interval = wait + TimeSpan.FromMilliseconds(50); // just after it is due
        _exact.Tick -= OnExact;
        _exact.Tick += OnExact;
        _exact.Start();
    }

    /// <summary>A timer may wake a few milliseconds before the change is due; this much early still counts as due.</summary>
    internal static readonly TimeSpan ExactEarly = TimeSpan.FromSeconds(1);

    /// <summary>The next automatic change: of the screens (Windows 0.4.0) or of the engine's own rotation.</summary>
    private DateTimeOffset? NextChangeAt()
    {
        if (OnPhone || _host.Screens is not { } screens) return Engine.NextChangeAt;
        DateTimeOffset? home = screens.NextAt(Twp.Core.Mixes.ScreenKind.Home), lockAt = screens.NextAt(Twp.Core.Mixes.ScreenKind.Lock);
        return home is { } h && lockAt is { } l ? (h < l ? h : l) : home ?? lockAt;
    }

    private async void OnExact(object? sender, EventArgs e)
    {
        _exact?.Stop();
        await TickAsync();
    }

    private void OnNetworkChanged(object? sender, NetworkAvailabilityEventArgs e) => Engine.OnNetworkChanged(NetworkStatus.IsOnline());
    private void OnNetworkAddressChanged(object? sender, EventArgs e) => Engine.OnNetworkChanged(NetworkStatus.IsOnline());

    private Task _updateCheck = Task.CompletedTask;
    private bool _startedFine;

    /// <summary>At start and once a day (the updater keeps the time), online only, in the background.</summary>
    private void CheckForUpdate()
    {
        if (_host.Updater is not { } updater || !_updateCheck.IsCompleted) return;
        updater.Enabled = Engine.Settings.AutoUpdate;
        var online = NetworkStatus.IsOnline();
        _updateCheck = Task.Run(async () =>
        {
            try { await updater.CheckIfDueAsync(online); }
            catch (Exception ex) { AppLog.Warn($"Update check: {ex.GetType().Name}."); }
        });
    }

    /// <summary>Tray "Update to X and restart": the new version is put in place and started, this one quits.</summary>
    public void InstallUpdateAndRestart()
    {
        if (_host.InstallUpdateNow(Window?.IsVisible == true)) Quit();
        else UpdateUi();
    }

    private bool _started;

    /// <summary>Tests: the pages are on (a harness that builds them without <see cref="StartAsync"/>).</summary>
    internal void MarkStartedForTests() => _started = true;

    /// <summary>
    /// 0.3.2: the engine raises a change for every file and every page of the index —
    /// the pages follow it at most once per <see cref="UiInterval"/> (the first change at once, the last one never lost).
    /// </summary>
    internal static TimeSpan UiInterval { get; set; } = TimeSpan.FromSeconds(1);
    private int _uiPosted;
    private long _uiLast = long.MinValue / 2;
    private bool _uiTrailing;

    private void ThrottledUpdateUi()
    {
        Volatile.Write(ref _uiPosted, 0);
        if (_uiTrailing) return; // the trailing update is planned
        var since = Environment.TickCount64 - _uiLast;
        var wait = (long)UiInterval.TotalMilliseconds - since;
        if (wait <= 0) { _uiLast = Environment.TickCount64; UpdateUi(); return; }
        // A delay, not a DispatcherTimer (it does not tick in a headless session).
        _uiTrailing = true;
        _ = Task.Delay(TimeSpan.FromMilliseconds(wait)).ContinueWith(_ => Dispatcher.UIThread.Post(() =>
        {
            _uiTrailing = false;
            _uiLast = Environment.TickCount64;
            UpdateUi();
        }), TaskScheduler.Default);
    }

    internal void UpdateUi()
    {
        if (_disposed || (OnPhone && !_started)) return; // a phone process started for a background job: no pages
        if (_host.Updater is { } u) u.Enabled = Engine.Settings.AutoUpdate; // switched in the settings
        try
        {
            Sync.Update(Engine.Status.State);
            _tray?.Update(Engine.Status);
            _login?.OnEngineStatus(Engine.Status);
            _settings?.UpdateStatus();
            Phone?.Update();
        }
        catch (Exception ex)
        {
            AppLog.Error("UI update failed", ex);
        }
    }

    // ---- Sign-in ----------------------------------------------------------------------------------------

    /// <summary>Opens the sign-in window (or brings it to the front).</summary>
    public void ShowLogin(LoginBanner banner)
    {
        if (OnPhone && Phone is { } phone) { phone.ShowLogin(banner); return; } // Windows: the QR window
        if (_login is null)
        {
            _login = new LoginWindow(this, banner);
            _login.Closed += (_, _) => _login = null;
            _login.Show();
        }
        else
        {
            _login.Reopen(banner);
            if (!_login.IsVisible) _login.Show();
            _login.WindowState = WindowState.Normal;
            _login.Activate();
        }
    }

    /// <summary>Left click on the tray icon: sign-in before signing in, "What to show" after (0.4.0: the window).</summary>
    public void OnTrayClicked()
    {
        if (!SignedIn) ShowSignIn();
        else if (Window is { } w) w.ShowUp();
        else ShowSettings();
    }

    private AboutWindow? _about;

    /// <summary>"About Laterna" (one window; brought to the front if open). Available before sign-in too.</summary>
    public void ShowAbout()
    {
        if (OnPhone && Phone is { } phone) { phone.ShowAbout(); return; } // Windows: its own window
        if (_about is null)
        {
            _about = new AboutWindow(this);
            _about.Closed += (_, _) => _about = null;
            _about.Show();
        }
        else
        {
            _about.WindowState = WindowState.Normal;
        }
        _about.Activate();
    }

    private GalleryWindow? _gallery;

    /// <summary>The gallery (one window, brought to the front if open).</summary>
    public void ShowGallery()
    {
        if (Phone is { } phone) { Window?.ShowUp(); phone.ShowGallery(); return; } // a page over "What to show"
        if (_gallery is null)
        {
            _gallery = new GalleryWindow(this);
            _gallery.Closed += (_, _) => { _gallery = null; _settings?.UpdateStatus(); };
            _gallery.Show();
        }
        else
        {
            _gallery.WindowState = WindowState.Normal;
        }
        _gallery.Activate();
    }

    /// <summary>The open gallery (tests).</summary>
    internal GalleryWindow? OpenGallery => _gallery;

    /// <summary>The open "What to show" window (tests).</summary>
    internal SettingsWindow? OpenSettings => _settings;

    /// <summary>"What to show" (one window; brought to the front if open).</summary>
    public void ShowSettings()
    {
        if (Phone is { } phone) { Window?.ShowUp(); phone.ShowSettings(); return; } // 0.4.0: a page of the window
        if (_settings is null)
        {
            _settings = new SettingsWindow(this);
            _settings.Closed += (_, _) => _settings = null;
            _settings.Show();
        }
        else
        {
            if (!_settings.IsVisible) _settings.Show();
            _settings.WindowState = WindowState.Normal;
        }
        _settings.Activate();
    }

    private UiTheme _theme;

    /// <summary>light, dark or the system's colours for the whole app.</summary>
    public static void ApplyTheme(UiTheme theme)
    {
        if (Avalonia.Application.Current is not { } app) return;
        app.RequestedThemeVariant = theme switch
        {
            UiTheme.Light => Avalonia.Styling.ThemeVariant.Light,
            UiTheme.Dark => Avalonia.Styling.ThemeVariant.Dark,
            _ => Avalonia.Styling.ThemeVariant.Default,
        };
    }

    /// <summary>New UI language: texts are read again (tray menu rebuilt; open windows closed, reopen shows the new language).</summary>
    public void ApplyLanguage(UiLanguage language)
    {
        Localization.Apply(language);
        Phone?.ApplyLanguage();
        _tray?.RefreshTexts(); // same icon, new texts (re-creating the icon may move it to the overflow)
        _login?.Close();
        _about?.Close(); // the next opening shows the new language
        _gallery?.Close();
        UpdateUi();
    }

    /// <summary>
    /// The user's own API keys changed. A session belongs to the keys it was created with, so the current one is
    /// ended (server if possible) and a new sign-in is shown.
    /// </summary>
    public async Task ApplyApiKeysAsync(CustomApiKeys keys)
    {
        CurrentKeys = keys;
        KeysUnreadable = false; // new keys were just saved and are readable
        // The settings window has already saved them (keys.dat).
        var options = _host.TelegramFor(keys);
        if (options?.ApiId == Telegram?.ApiId && options?.ApiHash == Telegram?.ApiHash) return;
        AppLog.Info("API keys changed; a new sign-in is needed.");
        _login?.StopForNewKeys();  // a sign-in in progress uses the old keys
        Telegram = options;        // SignOutAsync takes the old source before awaiting
        if (_source is not null) await SignOutAsync();
        ShowLogin(LoginBanner.KeysChanged);
    }

    /// <summary>Sign-in window; with the "session ended in Telegram" banner when a session was revoked.</summary>
    public void ShowSignIn() =>
        ShowLogin(Engine.SessionRevoked ? LoginBanner.Revoked : LoginBanner.None);

    /// <summary>"Try again" on the unreadable-keys screen. True when the keys could be read and the session resumed.</summary>
    internal bool RetryKeys()
    {
        // A file set aside as damaged is gone: that is not "no own keys", so stay in this state (only "Forget" leaves it).
        if (!File.Exists(_host.Paths.ApiKeysFile)) return false;
        var keys = Keys.Load();
        if (Keys.LastLoadFailed) return false;
        KeysUnreadable = false;
        CurrentKeys = keys;
        Telegram = _host.TelegramFor(keys);
        var hasSession = File.Exists(_host.Paths.SessionFile) && new FileInfo(_host.Paths.SessionFile).Length > 0;
        if (Telegram is not null && hasSession && TryCreateSource() && !_session!.LoadFailed)
        {
            Engine.SetSource(_source);
            UpdateUi();
            return true;
        }
        return false;
    }

    /// <summary>The saved session after "Try again" (phone, <see cref="LoginBanner.SessionKept"/>).</summary>
    internal enum SavedSession { Resumed, StillUnreadable, Gone }

    /// <summary>
    /// "Try again" on the phone's sign-in page when the saved session could not be opened at start: resumed; still not
    /// readable now (kept, the banner stays); or unusable for good (another key) — then it is removed and a new sign-in
    /// follows.
    /// </summary>
    internal async Task<SavedSession> RetrySavedSessionAsync()
    {
        var hasSession = File.Exists(_host.Paths.SessionFile) && new FileInfo(_host.Paths.SessionFile).Length > 0;
        if (Telegram is null || KeysUnreadable || !hasSession) return SavedSession.Gone;
        await DisposeSourceAsync(deleteSession: false);
        // Off the UI thread: the Keystore can hang for a while (keystore2 busy), the page must not freeze (ANR).
        if (await Task.Run(() => TryCreateSource() && !_session!.LoadFailed))
        {
            Engine.SetSource(_source);
            UpdateUi();
            AppLog.Info("Saved session opened on retry.");
            return SavedSession.Resumed;
        }
        if (_lastCreateError is IOException or UnauthorizedAccessException) return SavedSession.StillUnreadable;
        AppLog.Warn("Saved session cannot be used; sign-in needed.");
        await DisposeSourceAsync(deleteSession: true);
        return SavedSession.Gone;
    }

    /// <summary>
    /// test APKs only: the QR sign-in token opened as a tg://login link in Telegram on the same phone. The result is
    /// logged (accepted / password asked / refused); a password is not asked here — it only shows Telegram accepted.
    /// </summary>
    internal async Task ProbeTelegramLoginAsync(Action<string> show)
    {
        WTelegramSource? source = null;
        try
        {
            source = await PrepareLoginSourceAsync();
            if (source is null) { show("no Telegram client"); return; }
            var ui = new ProbeLoginUi(_host);
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            await Task.Run(() => source.LoginWithQrAsync(ui, cts.Token));
            OnSignedIn(source);
            AppLog.Info("Probe tg://login: accepted, signed in.");
            show("accepted: signed in");
        }
        catch (OperationCanceledException) when (source is not null)
        {
            var asked = ProbeLoginUi.PasswordAsked;
            AppLog.Info($"Probe tg://login: {(asked ? "accepted (cloud password asked)" : "no answer in 3 min")}.");
            show(asked ? "accepted: password asked" : "no answer in 3 min");
        }
        catch (Exception ex)
        {
            AppLog.Info($"Probe tg://login: failed ({ex.GetType().Name}).");
            show($"failed: {ex.GetType().Name}");
        }
        finally
        {
            if (source is not null && !SignedIn) await AbandonLoginSourceAsync(source);
        }
    }

    private sealed class ProbeLoginUi(AppHost host) : Twp.Core.Abstractions.ILoginUi
    {
        public static bool PasswordAsked;
        private bool _opened;
        public void ShowQr(string loginUrl, DateTime expires)
        {
            if (_opened) return; // one link per probe
            _opened = true;
            PasswordAsked = false;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => host.OpenTelegramLink(new Uri(loginUrl)));
        }
        public string? AskPassword(bool isRetry) { PasswordAsked = true; return null; }
    }

    /// <summary>"Forget my keys": back to the built-in keys; a new sign-in follows (the old session cannot be used).</summary>
    internal void ForgetKeys()
    {
        try { File.Delete(_host.Paths.ApiKeysFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Keys file not deleted ({ex.GetType().Name})."); }
        KeysUnreadable = false;
        CurrentKeys = CustomApiKeys.None;
        Telegram = _host.TelegramFor(CustomApiKeys.None);
        AppLog.Info("Own API keys forgotten by the user.");
    }

    /// <summary>A fresh source for a QR login (an old, revoked session is thrown away).</summary>
    internal async Task<WTelegramSource?> PrepareLoginSourceAsync()
    {
        if (Telegram is null || KeysUnreadable) return null; // never delete a session while its keys are unreadable
        await _signOutTask; // never open the session file a running sign-out is about to delete
        Engine.SetSource(null);
        // A QR sign-in always starts from a fresh session file (an old one may be revoked or unreadable).
        await DisposeSourceAsync(deleteSession: true);
        return TryCreateSource(pending: true) ? _source : throw new InvalidOperationException("Telegram client could not be created.");
    }

    /// <summary>The login window finished a QR login with this source.</summary>
    internal void OnSignedIn(WTelegramSource source)
    {
        if (source != _source) return;
        // Only now the session file becomes "the" session (an unfinished QR sign-in leaves only the pending file).
        try { _session?.Promote(_host.Paths.SessionFile); _sessionFile = _host.Paths.SessionFile; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            AppLog.Warn($"Session not saved as signed in ({ex.GetType().Name}); a new sign-in may be needed after a restart.");
        }
        // 0.3.5 (a tester's log 02.12): a client made for the sign-in was not watched — when it broke, no new one was
        // made and every call failed until the app was restarted («не може відобразити картинки»).
        Watch(source);
        // broken already during the sign-in (its one Broken went to nobody) — replace it now.
        if (source.IsBroken) Dispatcher.UIThread.Post(() => _ = RenewSourceAsync(source));
        Engine.SetSource(source);
        Phone?.ShowHome();
        Window?.ShowUp(); // 0.4.0: after the sign-in the window shows the first load and the offer
        UpdateUi();
    }

    /// <summary>The login window gave up on this source (error/closed): drop it, keep nothing half-made.</summary>
    internal async Task AbandonLoginSourceAsync(WTelegramSource source)
    {
        if (source != _source || Engine.Status.State != EngineState.Login) return;
        await DisposeSourceAsync(deleteSession: true);
    }

    /// <summary>Opens the session and creates the client. The client may reject a session it cannot decrypt.</summary>
    private Exception? _lastCreateError;

    private bool TryCreateSource(bool pending = false)
    {
        SecureSessionStream? session = null;
        _lastCreateError = null;
        try
        {
            // The background sync has the saved session open right now (the process started for it): take it over.
            if (!pending && BackgroundWork.TakeOver(Telegram!) is { Source: WTelegramSource source0, Session: SecureSessionStream session0 })
            {
                _session = session0;
                _source = source0;
                _sessionFile = _host.Paths.SessionFile; // not an earlier sign-in's pending file
                Watch(source0);
                return true;
            }
            session = new SecureSessionStream(pending ? _host.Paths.PendingSessionFile : _host.Paths.SessionFile, _host.Protector);
            _sessionFile = pending ? _host.Paths.PendingSessionFile : _host.Paths.SessionFile;
            var source = new WTelegramSource(Telegram!, session);
            _session = session;
            _source = source;
            if (!pending) Watch(source);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Telegram client not created ({ex.GetType().Name}).");
            _lastCreateError = ex;
            session?.Dispose();
            _session = null;
            _source = null;
            return false;
        }
    }

    /// <summary>
    /// 0.3.2: a client that cannot save its session any more is replaced by a new one on
    /// the saved session (what a restart of the app did by hand) — at most once a minute.
    /// </summary>
    private void Watch(WTelegramSource source) => source.Broken += () => Dispatcher.UIThread.Post(() => _ = RenewSourceAsync(source));

    private DateTime _renewedAt = DateTime.MinValue;

    /// <summary>The file of the current session (the pending one until a sign-in is promoted).</summary>
    private string? _sessionFile;
    private bool _renewing;

    private async Task RenewSourceAsync(WTelegramSource broken)
    {
        if (_disposed || _renewing || !ReferenceEquals(_source, broken)) return;
        // At most once a minute — a second break within it is put off (not dropped), so it is never left dead.
        var wait = _renewedAt + TimeSpan.FromMinutes(1) - DateTime.UtcNow;
        _renewing = true;
        try
        {
            if (wait > TimeSpan.Zero) await Task.Delay(wait);
            if (_disposed || !ReferenceEquals(_source, broken) || SigningOut) return;
            _renewedAt = DateTime.UtcNow;
            // The new client first (on the session file as last saved), then the engine moves to it, then the broken one
            // goes; the old one stays the app's own until then (a sign-out meanwhile still signs it out).
            var (session, source) = await Task.Run(() =>
            {
                // The file the live session is in (a sign-in whose promotion failed is still pending).
                var store = new SecureSessionStream(_sessionFile ?? _host.Paths.SessionFile, _host.Protector);
                if (store.LoadFailed) { store.Dispose(); return ((SecureSessionStream?)null, (WTelegramSource?)null); }
                try { return (store, new WTelegramSource(Telegram!, store)); }
                catch { store.Dispose(); throw; }
            });
            if (source is null || session is null || _disposed || SigningOut || !ReferenceEquals(_source, broken))
            {
                if (source is not null) await source.DisposeAsync();
                session?.Dispose();
                if (source is null) { AppLog.Warn("A new Telegram client could not be made; trying again in a minute."); RetryRenew(broken); }
                return;
            }
            var oldSession = _session;
            _source = source;
            _session = session;
            Watch(source);
            Engine.SetSource(source);
            AppLog.Info("A new Telegram client is made on the saved session.");
            try { await broken.DisposeAsync(); } catch (Exception ex) { AppLog.Warn($"Client dispose failed: {ex.GetType().Name}"); }
            oldSession?.Dispose();
            UpdateUi();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"A new Telegram client could not be made ({ex.GetType().Name}); trying again in a minute.");
            RetryRenew(broken);
        }
        finally
        {
            _renewing = false;
            // The new one broke while this was finishing — its one Broken was put aside; go again.
            if (_source is WTelegramSource now && !ReferenceEquals(now, broken) && now.IsBroken) RetryRenew(now);
        }
    }

    private void RetryRenew(WTelegramSource broken) =>
        _ = Task.Delay(TimeSpan.FromMinutes(1)).ContinueWith(_ => Dispatcher.UIThread.Post(() => _ = RenewSourceAsync(broken)), TaskScheduler.Default);

    private async Task DisposeSourceAsync(bool deleteSession)
    {
        var source = _source;
        var session = _session;
        _source = null;
        _session = null;
        try { if (source is not null) await source.DisposeAsync(); }
        catch (Exception ex) { AppLog.Warn($"Client dispose failed: {ex.GetType().Name}"); }
        session?.Dispose();
        if (deleteSession)
        {
            try
            {
                SecureSessionStream.Delete(_host.Paths.SessionFile);
                SecureSessionStream.Delete(_host.Paths.PendingSessionFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Session file not deleted ({ex.GetType().Name})."); }
        }
    }

    // ---- Sign-out ---------------------------------------------------------------------------------------

    /// <summary>Sign-out confirmation; modal over "What to show" when started from there.</summary>
    public void ShowSignOut(Window? owner = null)
    {
        if (Phone is { } phone) { phone.ShowSignOut(); return; }
        if (_signOut is null)
        {
            _signOut = new SignOutWindow(this);
            _signOut.Closed += (_, _) => _signOut = null;
            if (owner is not null) _ = _signOut.ShowDialog(owner);
            else _signOut.Show();
        }
        _signOut.Activate();
    }

    /// <summary>Closes "What to show" (after a sign-out the sign-in window takes over).</summary>
    internal void CloseSettings() { _settings?.Close(); _gallery?.Close(); Phone?.CloseSettings(); }

    /// <summary>Ends the session (server if possible) and deletes it locally. Never throws.</summary>
    internal async Task<SignOutResult> SignOutAsync()
    {
        var source = _source;
        var session = _session;
        if (source is null || session is null) return SignOutResult.Done;
        Engine.SetSource(null);
        _source = null;
        _session = null;
        var task = Task.Run(() => SignOut.RunAsync(source, session, _host.Paths.SessionFile, pendingSessionFile: _host.Paths.PendingSessionFile));
        _signOutTask = task;
        UpdateUi();
        var result = await task;
        AppLog.Info($"Sign out: {result}.");
        UpdateUi();
        return result;
    }

    public void OpenCacheFolder() => _host.OpenFolder(_host.Paths.CacheDir);

    public void OpenCacheFolderOf(string file) => _host.OpenFolder(Path.GetDirectoryName(file) ?? _host.Paths.Root);

    /// <summary>Tray "Quit": clean up (engine, client) first, then end the app.</summary>
    public async void Quit()
    {
        // Let a running sign-out finish (≤ 15 s), so neither the device nor the session file is left behind.
        try { await _signOutTask.WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (Exception ex) { AppLog.Warn($"Sign-out before quit: {ex.GetType().Name}"); }
        try { await DisposeAsync(); }
        catch (Exception ex) { AppLog.Warn($"Cleanup on quit: {ex.GetType().Name}"); }
        _shutdown();
    }

    /// <summary>UI part of the shutdown (UI thread, synchronous).</summary>
    public void StopUi()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _exact?.Stop();
        _goneWatch?.Stop();
        _cacheMoveStop?.Cancel(); // a cache move stops; what was copied goes (now or at the next start)
        Sync.Stop();
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
        NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
        _tray?.Dispose();
        _tray = null;
    }

    /// <summary>Background part of the shutdown: no UI thread needed, safe to wait for from it.</summary>
    public async Task DisposeBackgroundAsync()
    {
        await Engine.DisposeAsync().ConfigureAwait(false);
        await DisposeSourceAsync(deleteSession: false).ConfigureAwait(false);
        AppLog.Info("Stopped.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        StopUi();
        await DisposeBackgroundAsync();
    }
}

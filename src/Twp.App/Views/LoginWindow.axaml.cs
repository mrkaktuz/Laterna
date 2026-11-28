using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using QRCoder;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Telegram;

namespace Twp.App.Views;

/// <summary>Why the sign-in window is shown (banner above the title: HANDOFF 1d, 1f, 1g).</summary>
public enum LoginBanner { None, Revoked, SignedOut, SignedOutLocalOnly, KeysChanged, SessionKept }

/// <summary>Sign-in window: QR (1a–1g), cloud password (2a–2d), first wallpaper (3a–3c).</summary>
public partial class LoginWindow : Window, ILoginUi
{
    private const int OfflineRetrySeconds = 10;

    private enum Screen { Qr, Offline, Error, Password, First }

    private readonly AppController _app;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Screen _screen;
    private LoginBanner _banner;
    private WTelegramSource? _source;
    private CancellationTokenSource? _loginCts;
    private TaskCompletionSource<string?>? _password;
    private bool _loginRunning;
    private bool _passwordAsked; // in the current attempt: a FLOOD_WAIT then belongs to the password screen
    private bool _offlineLogged; // the offline WARN of this outage is written; reset in ShowQr
    private bool _restartWhenStopped; // "Back to QR" / reopen while a login is still unwinding
    private DateTime _qrIssued, _qrExpires;
    private DateTime _offlineRetryAt, _floodUntil;
    private bool _passwordVisible;
    private string? _previewKey;

    public LoginWindow() : this(null!, LoginBanner.None) { } // designer

    public LoginWindow(AppController app, LoginBanner banner)
    {
        _app = app;
        _banner = banner;
        InitializeComponent();
        // The name only: the full "Laterna — unofficial …" does not fit the fixed 440 px title bar (design review, rename); the
        // window's header (name + tagline) and the "unofficial" line say it in full.
        Title = T.Get("app.name");
        AppName.Text = T.Get("app.name");
        Tagline.Text = T.Get("app.tagline");
        QrTitle.Text = T.Get("login.title");
        QrLoadingText.Text = T.Get("login.qrLoading");
        Step1.Text = T.Get("login.step1");
        Step2.Text = T.Get("login.step2");
        Step3.Text = T.Get("login.step3");
        QrAuto.Text = T.Get("login.qrAuto");
        OfflineTitle.Text = T.Get("offline.title");
        OfflineRetryText.Text = T.Get("offline.retry");
        ErrorRetryText.Text = T.Get("login.retry");
        PwdTitle.Text = T.Get("pwd.title");
        PwdLead.Text = T.Get("pwd.lead");
        PwdLabel.Text = T.Get("pwd.label");
        PwdSubmitText.Text = T.Get("pwd.submit");
        PwdBackText.Text = T.Get("pwd.back");
        PwdForgot.Text = T.Get("pwd.forgot");
        ToolTip.SetTip(PwdEye, T.Get("pwd.show"));
        Avalonia.Automation.AutomationProperties.SetName(PwdEye, T.Get("pwd.show"));
        FirstTitle.Text = T.Get("first.title");
        FirstS1.Text = T.Get("first.s1");
        FirstS3.Text = T.Get("first.s3");
        DoneTitle.Text = T.Get("first.doneTitle");
        FirstSettings.Content = T.Get("first.settings");
        FirstOk.Content = T.Get("first.ok");
        EmptyOk.Content = T.Get("first.ok");
        EmptySettings.Content = T.Get("first.settings");
        EmptyTitle.Text = T.Get("first.title");
        Privacy.Text = T.Get("login.privacy");
        Unofficial.Text = T.Get("app.unofficial");

        OfflineRetry.Click += (_, _) => StartLogin();
        ErrorRetry.Click += (_, _) =>
        {
            if (_app.KeysUnreadable) { RetryKeys(); return; }
            if (_app.Telegram is not null && _floodUntil <= DateTime.UtcNow) StartLogin();
        };
        ErrorAlt.Click += (_, _) =>
        {
            if (!_app.KeysUnreadable) return;
            _app.ForgetKeys();
            ErrorAlt.IsVisible = ErrorNote.IsVisible = false;
            if (_app.Telegram is null) ShowError(T.Get("login.errTitle"), T.Get("app.noKeys"), retry: false);
            else StartLogin();
        };
        ErrorAlt.Content = T.Get("login.keysForget");
        ErrorNote.Text = T.Get("login.keysForgetNote");
        PwdSubmit.Click += (_, _) => SubmitPassword();
        PwdBack.Click += (_, _) => BackToQr();
        PwdEye.Click += (_, _) => TogglePasswordVisible();
        PwdBox.TextChanged += (_, _) =>
        {
            if (_screen != Screen.Password || _floodUntil > DateTime.UtcNow || PwdSpinner.IsVisible) return;
            PwdErrorRow.IsVisible = false;
            PwdBox.Classes.Set("error", false);
        };
        FirstOk.Click += (_, _) => Close();
        FirstSettings.Click += (_, _) => { Close(); _app.ShowSettings(); };
        EmptyOk.Click += (_, _) => Close();
        EmptySettings.Click += (_, _) => { Close(); _app.ShowSettings(); };
        _clock.Tick += (_, _) => OnClock();
        Opened += (_, _) => Begin();
        Closed += (_, _) => OnClosedWindow();
    }

    // ---- flow -------------------------------------------------------------------------------------------

    private void Begin()
    {
        _clock.Start();
        if (_app.KeysUnreadable)
        {
            ShowKeysUnreadable();
            return;
        }
        if (_app.Telegram is null)
        {
            ShowError(T.Get("login.errTitle"), T.Get("app.noKeys"), retry: false);
            PrivacyRow.IsVisible = false; // nothing is connected without keys
            return;
        }
        if (_app.SignedIn) ShowFirst();
        else StartLogin();
    }

    public void SetBanner(LoginBanner banner)
    {
        _banner = banner;
        if (_screen is Screen.Qr or Screen.Offline) ShowBanner();
    }

    private async void StartLogin()
    {
        if (_loginRunning) return;
        if (_floodUntil > DateTime.UtcNow)
        {
            // Telegram asked to wait: any new attempt (Back, tray, retry) shows the countdown instead.
            ShowQrFlood((int)Math.Ceiling((_floodUntil - DateTime.UtcNow).TotalSeconds));
            return;
        }
        _loginRunning = true;
        ShowQrLoading();
        _passwordAsked = false;
        var cts = new CancellationTokenSource();
        _loginCts = cts;
        WTelegramSource? source = null;
        try
        {
            source = await _app.PrepareLoginSourceAsync();
            _source = source;
            if (source is null) return;
            // Off the UI thread: the password callback blocks while this window asks the user.
            await Task.Run(() => source.LoginWithQrAsync(this, cts.Token));
            _app.OnSignedIn(source);
            _banner = LoginBanner.None;
            ClearPassword();
            ShowFirst();
        }
        catch (OperationCanceledException)
        {
            // back to QR / window closed: handled by the caller
        }
        catch (FloodWaitException ex)
        {
            AppLog.Warn($"Login: Telegram asks to wait {ex.Seconds} s.");
            if (_passwordAsked) ShowPasswordFlood(ex.Seconds);
            else ShowQrFlood(ex.Seconds); // no 2FA involved: error screen with a countdown, not the password screen
        }
        catch (Exception ex) when (NetworkErrors.IsNetwork(ex))
        {
            // Auto-retry runs every 10 s: log the first failure of a row only.
            if (!_offlineLogged) AppLog.Warn($"Login: no connection ({ex.GetType().Name}); retrying every {OfflineRetrySeconds} s.");
            _offlineLogged = true;
            ShowOffline();
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Login failed: {ex.GetType().Name}: {ex.Message}");
            ShowError(T.Get("login.errTitle"), T.Get("login.errBody"), retry: true);
        }
        finally
        {
            if (_loginCts == cts) _loginCts = null;
            cts.Dispose();
            // Drop a half-made session before a new attempt may open the same file.
            if (source is not null && !_app.SignedIn) await _app.AbandonLoginSourceAsync(source);
            _loginRunning = false;
            if (_restartWhenStopped && IsVisible)
            {
                _restartWhenStopped = false;
                StartLogin();
            }
        }
    }

    private void CancelLogin()
    {
        _loginCts?.Cancel();
        Interlocked.Exchange(ref _password, null)?.TrySetResult(null);
    }

    private void BackToQr()
    {
        ClearPassword();
        _banner = LoginBanner.None; // a new sign-in has started: the old sign-out banner is no longer news
        if (_loginRunning)
        {
            _restartWhenStopped = true; // the running login ends first, then a new QR
            CancelLogin();
        }
        else
        {
            StartLogin();
        }
    }

    /// <summary>The API keys changed: stop a sign-in with the old keys; a new one starts when the window is shown again.</summary>
    internal void StopForNewKeys()
    {
        if (!_loginRunning) return;
        _restartWhenStopped = true;
        CancelLogin();
    }

    /// <summary>The banner this window holds (shown on the QR / offline screens).</summary>
    internal LoginBanner CurrentBanner => _banner;

    /// <summary>
    /// The window is asked for again (tray "Sign in…", signed out, session revoked) while it is open on another
    /// screen: start a new sign-in unless one is running.
    /// </summary>
    internal void Reopen(LoginBanner banner)
    {
        // Bringing the window to the front (tray click) keeps the news it shows ("You signed out…").
        if (banner != LoginBanner.None) SetBanner(banner);
        if (_app.Telegram is null || _app.SignedIn || _app.KeysUnreadable) return;
        if (_screen is Screen.First or Screen.Error) StartLogin();
    }

    private void OnClosedWindow()
    {
        _clock.Stop();
        _restartWhenStopped = false;
        PwdBox.Text = "";
        if (!_app.SignedIn) CancelLogin(); // the app stays in the tray in the "sign in" state (6d)
    }

    // ---- ILoginUi (background thread) ---------------------------------------------------------------

    void ILoginUi.ShowQr(string loginUrl, DateTime expires)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(loginUrl, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8, [0x1E, 0x1C, 0x19, 0xFF], [0xFF, 0xFF, 0xFF, 0xFF], drawQuietZones: false); // the white card is the quiet zone
        Dispatcher.UIThread.Post(() =>
        {
            // The old code stays until the new one is here: no empty frame.
            var old = QrImage.Source as IDisposable;
            QrImage.Source = new Bitmap(new MemoryStream(png));
            old?.Dispose();
            _qrIssued = DateTime.UtcNow;
            _qrExpires = expires.ToUniversalTime() > _qrIssued ? expires.ToUniversalTime() : _qrIssued.AddSeconds(30);
            QrLoading.IsVisible = false;
            QrTrack.IsVisible = true;
            _offlineLogged = false; // a QR arrived: the network works again
            ShowScreen(Screen.Qr);
        });
    }

    string? ILoginUi.AskPassword(bool isRetry)
    {
        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cts = _loginCts;
        Dispatcher.UIThread.Post(() =>
        {
            if (cts is null || cts.IsCancellationRequested || !IsVisible)
            {
                tcs.TrySetResult(null); // cancelled meanwhile: do not leave the login thread waiting
                return;
            }
            _password = tcs;
            _passwordAsked = true;
            ShowPassword(isRetry ? T.Get("pwd.wrong") : null);
        });
        return tcs.Task.GetAwaiter().GetResult();
    }

    // ---- screens ------------------------------------------------------------------------------------------

    private void ShowScreen(Screen s)
    {
        _screen = s;
        QrPanel.IsVisible = s == Screen.Qr;
        OfflinePanel.IsVisible = s == Screen.Offline;
        ErrorPanel.IsVisible = s == Screen.Error;
        PasswordPanel.IsVisible = s == Screen.Password;
        if (s != Screen.First) First3a.IsVisible = First3b.IsVisible = First3c.IsVisible = false;
        Footer.IsVisible = s is Screen.Qr or Screen.Offline or Screen.Error;
        PwdFooter.IsVisible = s == Screen.Password;
        ShowBanner();
    }

    private void ShowBanner()
    {
        var show = _screen is Screen.Qr or Screen.Offline && _banner is not (LoginBanner.None or LoginBanner.SessionKept); // the last one: phone only
        Banner.IsVisible = show;
        QrLead.IsVisible = _banner is not (LoginBanner.SignedOut or LoginBanner.SignedOutLocalOnly);
        QrLead.Text = T.Get("login.lead", ("channel", _app.Engine.Settings.Channel));
        if (!show) return;
        var (bg, fg, icon, text) = _banner switch
        {
            LoginBanner.Revoked => ("WarnSoft", "Warn", "Icon.warn", T.Get("login.revoked")),
            LoginBanner.SignedOut => ("AccentSoft", "Ok", "Icon.okc", T.Get("logout.done")),
            LoginBanner.KeysChanged => ("AccentSoft", "Accent", "Icon.info", T.Get("set.keysRelogin")),
            _ => ("WarnSoft", "Warn", "Icon.warn", T.Get("logout.localOnly")),
        };
        Banner.Background = Res<IBrush>(bg);
        BannerIcon.Foreground = Res<IBrush>(fg);
        BannerText.Foreground = Res<IBrush>(_banner is LoginBanner.SignedOut or LoginBanner.KeysChanged ? "Text" : "Warn");
        BannerIcon.Data = Res<Geometry>(icon);
        BannerText.Text = text;
    }

    private void ShowQrLoading()
    {
        QrLoading.IsVisible = true;
        QrTrack.IsVisible = false;
        ShowScreen(Screen.Qr);
    }

    private void ShowQrFlood(int seconds)
    {
        _floodUntil = DateTime.UtcNow.AddSeconds(seconds);
        ShowError(T.Get("login.errTitle"), T.Get("pwd.flood", ("min", Math.Max(1, (int)Math.Ceiling(seconds / 60.0)))), retry: true);
        ErrorRetry.IsEnabled = false;
    }

    private void ClearPassword()
    {
        PwdBox.Text = "";
        if (_passwordVisible) TogglePasswordVisible();
    }

    /// <summary>Own keys cannot be read: no automatic sign-in (it would destroy the session made with them).</summary>
    private void ShowKeysUnreadable()
    {
        ShowError(T.Get("login.keysErrTitle"), T.Get("login.keysErrBody"), retry: true);
        ErrorAlt.IsVisible = ErrorNote.IsVisible = true;
    }

    private void RetryKeys()
    {
        if (_app.RetryKeys()) { ShowFirst(); return; }
        if (!_app.KeysUnreadable) StartLogin(); // keys fine now but no usable session: sign in
    }

    private void ShowOffline()
    {
        ClearPassword();
        _offlineRetryAt = DateTime.UtcNow.AddSeconds(OfflineRetrySeconds);
        UpdateOfflineText();
        ShowScreen(Screen.Offline);
    }

    private void UpdateOfflineText()
    {
        var s = Math.Max(0, (int)Math.Ceiling((_offlineRetryAt - DateTime.UtcNow).TotalSeconds));
        OfflineBody.Text = T.Get("offline.body", ("s", s));
    }

    private void ShowError(string title, string body, bool retry)
    {
        ClearPassword();
        ErrorAlt.IsVisible = ErrorNote.IsVisible = false;
        ErrorTitle.Text = title;
        ErrorBody.Text = body;
        ErrorRetry.IsVisible = retry;
        ErrorRetry.IsEnabled = true;
        QrImage.Source = null; // a code from a failed attempt is not valid
        ShowScreen(Screen.Error);
    }

    private void ShowPassword(string? error)
    {
        ShowScreen(Screen.Password);
        SetPasswordBusy(false);
        PwdErrorRow.IsVisible = error is not null;
        PwdError.Text = error ?? "";
        PwdBox.Classes.Set("error", error is not null);
        PwdBox.Focus();
        if (error is not null) PwdBox.SelectAll();
    }

    private void ShowPasswordFlood(int seconds)
    {
        _floodUntil = DateTime.UtcNow.AddSeconds(seconds);
        ShowPassword(T.Get("pwd.flood", ("min", Math.Max(1, (int)Math.Ceiling(seconds / 60.0)))));
        PwdSubmit.IsEnabled = false;
    }

    private void SetPasswordBusy(bool busy)
    {
        PwdSpinner.IsVisible = busy;
        PwdSubmitText.Text = T.Get(busy ? "pwd.checking" : "pwd.submit");
        PwdSubmit.IsEnabled = !busy && _floodUntil <= DateTime.UtcNow;
        PwdBox.IsEnabled = true;
    }

    private void SubmitPassword()
    {
        if (string.IsNullOrEmpty(PwdBox.Text)) return;
        if (_floodUntil > DateTime.UtcNow) return;
        var tcs = Interlocked.Exchange(ref _password, null);
        if (tcs is null) return;
        SetPasswordBusy(true);
        // The text stays while it is checked (2b) and is selected on "wrong password" (2c); cleared once signed in.
        tcs.TrySetResult(PwdBox.Text);
    }

    private void TogglePasswordVisible()
    {
        _passwordVisible = !_passwordVisible;
        PwdBox.PasswordChar = _passwordVisible ? '\0' : '•';
        PwdEyeIcon.Data = Res<Geometry>(_passwordVisible ? "Icon.eyeOff" : "Icon.eye");
    }

    private void ShowFirst()
    {
        FirstS2.Text = T.Get("first.s2", ("channel", _app.Engine.Settings.Channel));
        ShowScreen(Screen.First);
        OnEngineStatus(_app.Engine.Status);
    }

    /// <summary>Engine status changes (UI thread): drives 3a → 3b / 3c and the "session revoked" banner.</summary>
    internal void OnEngineStatus(EngineStatus st)
    {
        if (_screen != Screen.First) return;
        var current = _app.Engine.Current;
        var empty = current is null && (st.NothingFound || st.ProtectedChannel || st.ChannelNotFound
            || (st.State == EngineState.Empty && st.LastSync is not null));
        var done = current is not null;

        First3a.IsVisible = !done && !empty;
        First3b.IsVisible = done;
        First3c.IsVisible = empty;

        SetStep(FirstS1Icon, FirstS1, StepState.Done);
        SetStep(FirstS2Icon, FirstS2, StepState.Active);
        SetStep(FirstS3Icon, FirstS3, st.ImageCount > 0 ? StepState.Active : StepState.Pending);
        if (st.ImageCount > 0) SetStep(FirstS2Icon, FirstS2, StepState.Done);

        EmptyText.Text = T.Get("first.empty", ("channel", _app.Engine.Settings.Channel));
        DoneBody.Text = T.Get("first.doneBody", ("interval", T.Every(_app.Engine.Settings.IntervalMinutes)));

        if (done && current!.Key != _previewKey)
        {
            _previewKey = current.Key;
            _ = LoadPreviewAsync(Path.Combine(_app.Host.Paths.CacheDir, current.CacheFileName), current.Key);
        }
    }

    /// <summary>Decodes the preview off the UI thread; channel content is untrusted, so any failure just hides it.</summary>
    private async Task LoadPreviewAsync(string path, string key)
    {
        Bitmap? bitmap = null;
        try
        {
            bitmap = await Task.Run(() =>
            {
                using var fs = File.OpenRead(path);
                return Bitmap.DecodeToWidth(fs, 760);
            });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Preview not shown ({ex.GetType().Name}).");
        }
        if (bitmap is null) return;
        if (_previewKey != key) { bitmap.Dispose(); return; }
        var old = PreviewImage.Source as IDisposable;
        PreviewImage.Source = bitmap;
        old?.Dispose();
    }

    private enum StepState { Pending, Active, Done }

    private void SetStep(LineIcon icon, TextBlock text, StepState state)
    {
        text.Foreground = Res<IBrush>(state == StepState.Pending ? "Muted" : "Text");
        icon.Data = Res<Geometry>(state switch { StepState.Done => "Icon.check", StepState.Active => "Icon.loader", _ => "Icon.pending" });
        icon.Foreground = Res<IBrush>(state switch { StepState.Done => "Ok", StepState.Active => "Accent", _ => "Muted" });
        icon.Classes.Set("spin", state == StepState.Active);
    }

    private void OnClock()
    {
        var now = DateTime.UtcNow;
        if (_screen == Screen.Qr && !QrLoading.IsVisible && _qrExpires > _qrIssued)
            QrFill.Width = QrTrack.Bounds.Width * Math.Clamp((_qrExpires - now).TotalSeconds / (_qrExpires - _qrIssued).TotalSeconds, 0, 1);
        if (_screen == Screen.Error && _floodUntil > DateTime.MinValue && now >= _floodUntil)
        {
            _floodUntil = DateTime.MinValue;
            ErrorRetry.IsEnabled = true;
        }
        if (_screen == Screen.Offline)
        {
            UpdateOfflineText();
            if (now >= _offlineRetryAt) StartLogin();
        }
        if (_screen == Screen.Password && _floodUntil > DateTime.MinValue && now >= _floodUntil)
        {
            // The pause is over; that login attempt has ended, so a new one starts with a fresh QR.
            _floodUntil = DateTime.MinValue;
            PwdBox.Text = "";
            StartLogin();
        }
    }

    private TRes Res<TRes>(string key) where TRes : class =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is TRes t ? t : throw new InvalidOperationException($"Resource {key} missing.");
}

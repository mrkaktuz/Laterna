using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.Threading;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.App.Views;

/// <summary>
/// The phone sign-in page (HANDOFF 9, П. 2: 15a–15r): shows the state of <see cref="PhoneLoginFlow"/> and passes the
/// person's input to it. Nothing typed here is logged or stored; the fields are cleared when the sign-in is done.
/// </summary>
public partial class PhoneLoginView : UserControl
{
    private const int OfflineRetrySeconds = 10;
    private readonly PhoneLoginFlow _flow;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private LoginBanner _banner;
    private bool _passwordVisible;
    private DateTimeOffset _offlineRetryAt;
    private string _lastSubmitted = "";
    private bool _formatting;
    private readonly string _prefix;
    private bool _sensitive;

    public PhoneLoginView() { InitializeComponent(); _flow = null!; _prefix = "+"; } // designer

    public PhoneLoginView(PhoneLoginFlow flow, LoginBanner banner, string countryPrefix, bool probe)
    {
        _flow = flow;
        _banner = banner;
        _prefix = countryPrefix;
        InitializeComponent();
        AppName.Text = T.Raw("app.name");
        Tagline.Text = T.Get("app.tagline");
        Avalonia.Automation.AutomationProperties.SetName(LoginAbout, T.Get("tray.about"));
        NumberTitle.Text = T.Get("login.title");
        NumberLead.Text = T.Get("login.leadPhone");
        PhoneLabel.Text = T.Get("login.phoneLabel");
        PhoneHelp.Text = T.Get("login.phoneHelp");
        Avalonia.Automation.AutomationProperties.SetName(PhoneBox, T.Get("login.phoneLabel"));
        Avalonia.Automation.AutomationProperties.SetName(PhoneClear, T.Get("set.cancel"));
        PhonePrivacy.Text = T.Get("login.phonePrivacy");
        Unofficial.Text = T.Get("app.unofficial");
        ChangePhone.Content = T.Get("code.changePhone");
        CodePasteText.Text = T.Get("code.paste");
        Avalonia.Automation.AutomationProperties.SetName(CodeBox, T.Get("code.label"));
        PwdLead.Text = T.Get("pwd.lead");
        PwdLabel.Text = T.Get("pwd.label");
        Avalonia.Automation.AutomationProperties.SetName(PwdEye, T.Get("pwd.show"));
        PwdBackPhoneText.Text = T.Get("pwd.backPhone");
        PwdForgot.Text = T.Get("pwd.forgot");
        BannerRetry.Content = T.Get("login.retry");
        BannerRetry.Click += (_, _) => { if (!_flow.Busy && !RetryRunning) RetrySavedRequested?.Invoke(); };
        ProbeButton.Content = "tg://login (I2.1)";
        ProbeButton.IsVisible = probe;

        // The phone keyboard (digits; the "+" and the calling code are put in front, 15a); the code: digits only.
        TextInputOptions.SetContentType(PhoneBox, TextInputContentType.Digits);
        TextInputOptions.SetContentType(CodeBox, TextInputContentType.Digits);
        TextInputOptions.SetContentType(PwdBox, TextInputContentType.Password);
        TextInputOptions.SetIsSensitive(PwdBox, true);
        TextInputOptions.SetShowSuggestions(PhoneBox, false);
        TextInputOptions.SetShowSuggestions(CodeBox, false);
        // No personalised learning of the keyboard for the number and the code (privacy review В2).
        TextInputOptions.SetIsSensitive(PhoneBox, true);
        TextInputOptions.SetIsSensitive(CodeBox, true);

        PhoneBox.Text = string.IsNullOrEmpty(flow.Phone) ? countryPrefix : flow.Phone;
        PhoneBox.TextChanged += (_, _) => OnPhoneTyped();
        PhoneBox.AddHandler(TextBox.PastingFromClipboardEvent, async (_, e) =>
        {
            // 15a: a pasted number is cleaned and, when it is a whole number, replaces the field.
            e.Handled = true;
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb && await cb.TryGetTextAsync() is { } text)
                SetPhone(PhoneNumbers.Paste(PhoneBox.Text ?? "+", text));
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: false);
        PhoneClear.Click += (_, _) => { SetPhone(countryPrefix); PhoneBox.Focus(); };
        PhoneBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter && Primary.IsEnabled) { e.Handled = true; await PrimaryAsync(); } };
        CodeBox.TextChanged += async (_, _) => await OnCodeTypedAsync();
        CodePaste.Click += async (_, _) => await PasteCodeAsync();
        ChangePhone.Click += async (_, _) => await _flow.OtherNumberAsync();
        ResendButton.Click += async (_, _) => await _flow.ResendAsync();
        PwdEye.Click += (_, _) => TogglePassword();
        PwdBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter && Primary.IsEnabled) { e.Handled = true; await PrimaryAsync(); } };
        PwdBox.TextChanged += (_, _) => Update();
        PwdBackPhone.Click += async (_, _) => await _flow.OtherNumberAsync();
        Primary.Click += async (_, _) => await PrimaryAsync();
        Secondary.Click += async (_, _) => await _flow.OtherNumberAsync();
        flow.Changed += () => Dispatcher.UIThread.Post(Update);
        _clock.Tick += (_, _) => OnClock();
        AttachedToVisualTree += (_, _) => _clock.Start();
        DetachedFromVisualTree += (_, _) => _clock.Stop();
        Update();
    }

    /// <summary>
    /// A number, a code or a password is on screen (more than the calling code in the field, or past the number): the
    /// page asks for no "Recents" screenshot then (FLAG_SECURE, privacy review В1). An empty field with "+380" is not that.
    /// </summary>
    public bool Sensitive => _flow.Step != LoginStep.Number || PhoneNumbers.Digits(PhoneBox.Text).Length > PhoneNumbers.Digits(_prefix).Length;

    /// <summary><see cref="Sensitive"/> changed.</summary>
    public event Action<bool>? SensitiveChanged;

    /// <summary>"About" (the info button of the header).</summary>
    public event Action? AboutRequested
    {
        add => LoginAbout.Click += (_, _) => value?.Invoke();
        remove { }
    }

    /// <summary>"Try again" of the saved-sign-in banner.</summary>
    public event Action? RetrySavedRequested;

    /// <summary>The tg://login probe button (test APKs).</summary>
    public event Action? ProbeRequested;

    /// <summary>The page bar is hidden on the number (15a has its own header) and on the centred screens' root.</summary>
    public bool BarHidden => _flow.Step is LoginStep.Number;

    /// <summary>The page bar's title.</summary>
    public string PageTitle => _flow.Step switch
    {
        LoginStep.Code => T.Get("code.title"),
        LoginStep.Password => T.Get("pwd.title"),
        _ => T.Get("login.title"),
    };

    public event Action? PageChanged;

    /// <summary>The system "Back" (HANDOFF 18, table): on the number the app closes; elsewhere back to the number.</summary>
    public bool HandleBack()
    {
        if (_flow.Step is LoginStep.Number) return false;
        if (_flow.Busy) return true;
        _ = _flow.OtherNumberAsync();
        return true;
    }

    /// <summary>The room taken at the bottom (navigation bar or keyboard): the footer keeps its 12 above it.</summary>
    public void SetBottomInset(double inset)
    {
        Footer.Padding = new Thickness(16, 12, 16, 12 + inset);
        // With the keyboard open the privacy lines go behind it (15b): the field and "Next" stay.
        Bottom.IsVisible = _flow.Step == LoginStep.Number && inset < 120;
    }

    internal void SetBanner(LoginBanner banner)
    {
        _banner = banner;
        Update();
    }

    private void SetPhone(string text)
    {
        _formatting = true;
        PhoneBox.Text = text;
        PhoneBox.CaretIndex = text.Length;
        _formatting = false;
        Update();
    }

    /// <summary>Typing keeps the "+" and the grouping (15a); the caret stays at the end.</summary>
    private void OnPhoneTyped()
    {
        if (_formatting) return;
        var formatted = PhoneNumbers.Format(PhoneBox.Text ?? "");
        if (formatted != PhoneBox.Text) SetPhone(formatted);
        else Update();
    }

    private async Task OnCodeTypedAsync()
    {
        var digits = PhoneNumbers.Digits(CodeBox.Text);
        Update();
        if (_flow.Sent?.Channel == CodeChannel.Word) return; // a word is sent with "Sign in" only
        // All digits typed: sent at once (15e); "Sign in" stays for clarity.
        var length = _flow.Sent?.Length is > 0 and var l ? l : 5;
        if (digits.Length == length && digits != _lastSubmitted && !_flow.Busy) await SubmitCodeAsync(digits);
    }

    private async Task SubmitCodeAsync(string digits)
    {
        _lastSubmitted = digits;
        await _flow.SubmitCodeAsync(digits);
    }

    /// <summary>15e: the clipboard is read only after the tap (no "Laterna pasted from your clipboard" without it).</summary>
    private async Task PasteCodeAsync()
    {
        var text = TopLevel.GetTopLevel(this)?.Clipboard is { } cb ? await cb.TryGetTextAsync() : null;
        if (_flow.Sent?.Channel == CodeChannel.Word && !string.IsNullOrWhiteSpace(text))
        {
            CodeBox.Text = text.Trim(); // a word code: pasted as it is, sent with "Sign in"
            return;
        }
        var digits = PhoneNumbers.Digits(text);
        var length = _flow.Sent?.Length is > 0 and var l ? l : 5;
        if (text is not null && digits.Length == length && text.All(ch => char.IsAsciiDigit(ch) || ch is ' ' or '-'))
        {
            CodeBox.Text = digits; // sends itself (OnCodeTypedAsync)
            return;
        }
        ShowCodeError(T.Get("code.pasteNone"));
        var shown = CodeErr.Text;
        DispatcherTimer.RunOnce(() => { if (CodeErr.Text == shown) Update(); }, TimeSpan.FromSeconds(3));
    }

    private void TogglePassword()
    {
        _passwordVisible = !_passwordVisible;
        PwdBox.PasswordChar = _passwordVisible ? '\0' : '•';
        if (this.TryFindResource(_passwordVisible ? "Icon.eyeOff" : "Icon.eye", out var g) && g is Geometry geometry) PwdEyeIcon.Data = geometry;
    }

    private async Task PrimaryAsync()
    {
        switch (_flow.Step)
        {
            // With a saved sign-in kept (it could not be opened now), the first "Next" says what a new sign-in does
            // to it (it stays in Telegram → Devices); the second one goes on (review I2).
            case LoginStep.Number when RetryRunning: break;
            case LoginStep.Number when _banner == LoginBanner.SessionKept && !_keptWarned:
                _keptWarned = true;
                _keptText = "login.sessionKeptNew";
                Update();
                break;
            case LoginStep.Number: await _flow.SendAsync(PhoneBox.Text ?? ""); break;
            case LoginStep.Code:
                await SubmitCodeAsync(_flow.Sent?.Channel == CodeChannel.Word ? CodeBox.Text ?? "" : PhoneNumbers.Digits(CodeBox.Text));
                break;
            case LoginStep.Password: await _flow.SubmitPasswordAsync(PwdBox.Text ?? ""); break;
            case LoginStep.NoAccount: await _flow.OtherNumberAsync(); break;
            case LoginStep.EmailRequired or LoginStep.Offline: await _flow.RetryAsync(); break;
        }
    }

    private LoginStep _shownStep = (LoginStep)(-1);

    /// <summary>The screen for the flow's state (UI thread).</summary>
    internal void Update()
    {
        if (Sensitive != _sensitive && !_selfChecking) { _sensitive = Sensitive; SensitiveChanged?.Invoke(_sensitive); }
        var step = _flow.Step;
        var stepChanged = step != _shownStep;
        _shownStep = step;
        NumberPanel.IsVisible = step == LoginStep.Number;
        Head.IsVisible = step == LoginStep.Number;
        CodePanel.IsVisible = step == LoginStep.Code;
        PasswordPanel.IsVisible = step == LoginStep.Password;
        CenterPanel.IsVisible = step is LoginStep.NoAccount or LoginStep.EmailRequired or LoginStep.Offline;
        Bottom.IsVisible = step == LoginStep.Number && Bottom.IsVisible | stepChanged;
        UpdateBanner(step);

        var busy = _flow.Busy;
        var flood = _flow.FloodActive;
        Secondary.IsVisible = step == LoginStep.EmailRequired;
        Grid.SetColumn(Primary, Secondary.IsVisible ? 2 : 0);
        Grid.SetColumnSpan(Primary, Secondary.IsVisible ? 1 : 3);
        PrimarySpinner.IsVisible = busy;
        PrimaryRetryIcon.IsVisible = step == LoginStep.Offline && !busy; // 15r as 1c
        switch (step)
        {
            case LoginStep.Number:
                PrimaryText.Text = T.Get(busy ? "login.phoneSending" : "login.phoneNext");
                // "Empty" includes the calling code alone (15a: Next inactive until a number is typed, I2.6).
                // …and not while "Try again" of a saved sign-in runs (a new sign-in would remove that session meanwhile).
                Primary.IsEnabled = !busy && !flood && !RetryRunning && PhoneNumbers.Digits(PhoneBox.Text).Length > PhoneNumbers.Digits(_prefix).Length;
                PhoneBox.IsEnabled = !busy;
                var err = flood ? T.Get("login.flood", ("wait", Wait(_flow.FloodUntil!.Value))) : ErrorText(_flow.Error) ?? (_flow.Failed ? T.Get("login.errBody") : null);
                PhoneErrRow.IsVisible = err is not null;
                PhoneErr.Text = err ?? "";
                PhoneHelp.IsVisible = err is null;
                PhoneBox.Classes.Set("error", err is not null && !flood);
                if (!string.IsNullOrEmpty(_flow.Phone) && stepChanged) SetPhoneQuiet(_flow.Phone);
                break;
            case LoginStep.Code:
                var sent = _flow.Sent;
                CodeLead.Text = sent?.Channel switch
                {
                    CodeChannel.Sms => T.Get("code.leadSms", ("phone", _flow.Phone)),
                    CodeChannel.Email => T.Get("code.leadEmail", ("email", sent.EmailPattern ?? "")),
                    _ => T.Get("code.leadApp"),
                };
                CodePhone.Text = T.Get("code.phone", ("phone", _flow.Phone));
                var word = sent?.Channel == CodeChannel.Word;
                var length = sent?.Length is > 0 and var l ? l : 5;
                CodeBox.PlaceholderText = word ? "" : string.Concat(Enumerable.Repeat("•", length));
                CodeBox.MaxLength = word ? 64 : length + 4; // spaces/dashes of a typed code
                TextInputOptions.SetContentType(CodeBox, word ? TextInputContentType.Normal : TextInputContentType.Digits);
                CodeBox.Classes.Set("code", !word);
                if (stepChanged) { CodeBox.Text = ""; _lastSubmitted = ""; }
                if (_flow.Error == PhoneLoginError.CodeExpired && !busy) { CodeBox.Text = ""; _lastSubmitted = ""; }
                PrimaryText.Text = T.Get(busy ? "pwd.checking" : "pwd.submit");
                Primary.IsEnabled = !busy && !flood && (word ? !string.IsNullOrWhiteSpace(CodeBox.Text) : PhoneNumbers.Digits(CodeBox.Text).Length > 0);
                CodeBox.IsEnabled = !busy;
                var codeErr = flood ? T.Get("login.flood", ("wait", Wait(_flow.FloodUntil!.Value))) : ErrorText(_flow.Error) ?? (_flow.Failed ? T.Get("login.errBody") : null);
                ShowCodeError(codeErr);
                UpdateResend();
                break;
            case LoginStep.Password:
                PwdHint.Text = _flow.PasswordHint is { Length: > 0 } hint ? T.Get("pwd.hint", ("hint", hint)) : "";
                PwdHint.IsVisible = PwdHint.Text.Length > 0;
                PrimaryText.Text = T.Get(busy ? "pwd.checking" : "pwd.submit");
                Primary.IsEnabled = !busy && !flood && !string.IsNullOrEmpty(PwdBox.Text);
                PwdBox.IsEnabled = !busy;
                var pwdErr = flood ? T.Get("pwd.flood", ("min", Math.Max(1, (int)Math.Ceiling((_flow.FloodUntil!.Value - DateTimeOffset.UtcNow).TotalMinutes))))
                    : ErrorText(_flow.Error) ?? (_flow.Failed ? T.Get("login.errBody") : null);
                PwdErrRow.IsVisible = pwdErr is not null;
                PwdErr.Text = pwdErr ?? "";
                PwdBox.Classes.Set("error", pwdErr is not null && !flood);
                if (stepChanged) { PwdBox.Text = ""; Dispatcher.UIThread.Post(() => PwdBox.Focus(), DispatcherPriority.Input); }
                break;
            case LoginStep.NoAccount:
                Center("Icon.alert", "Danger", "login.noAccountTitle", "login.noAccountBody", _flow.Phone);
                PrimaryText.Text = T.Get("login.otherNumber");
                Primary.IsEnabled = true;
                break;
            case LoginStep.EmailRequired:
                Center("Icon.warn", "Warn", "login.emailTitle", "login.emailBody", null);
                Secondary.Content = T.Get("login.otherNumber");
                PrimaryText.Text = T.Get(busy ? "login.phoneSending" : "login.retry");
                Primary.IsEnabled = !busy;
                break;
            case LoginStep.Offline:
                if (stepChanged) _offlineRetryAt = DateTimeOffset.UtcNow.AddSeconds(OfflineRetrySeconds);
                Center("Icon.wifiOff", "Warn", "offline.title", null, null);
                CenterBody.Text = T.Get("offline.body", ("s", Math.Max(0, (int)Math.Ceiling((_offlineRetryAt - DateTimeOffset.UtcNow).TotalSeconds))));
                PrimaryText.Text = T.Get("offline.retry");
                Primary.IsEnabled = !busy;
                break;
        }
        if (stepChanged)
        {
            if (step == LoginStep.Code) Dispatcher.UIThread.Post(() => CodeBox.Focus(), DispatcherPriority.Input); // the keyboard opens itself (15e)
            PageChanged?.Invoke();
        }
    }

    private void SetPhoneQuiet(string text)
    {
        if (PhoneBox.Text == text) return;
        _formatting = true;
        PhoneBox.Text = text;
        PhoneBox.CaretIndex = text.Length; // Н1: the caret at the end
        _formatting = false;
    }

    private void UpdateBanner(LoginStep step)
    {
        (string Bg, string Fg, string Icon, string Text, string TextBrush)? b = _banner switch
        {
            LoginBanner.SignedOut => ("AccentSoft", "Ok", "Icon.okc", "logout.done", "Text"),
            LoginBanner.SignedOutLocalOnly => ("WarnSoft", "Warn", "Icon.warn", "logout.localOnlyPhone", "Warn"),
            LoginBanner.Revoked => ("WarnSoft", "Warn", "Icon.warn", "login.revoked", "Warn"),
            LoginBanner.SessionKept => ("WarnSoft", "Warn", "Icon.warn", "login.sessionKept", "Warn"),
            _ => null,
        };
        Banner.IsVisible = b is not null && step == LoginStep.Number;
        // 15s, 15t: the lead is hidden so everything fits.
        NumberLead.IsVisible = !Banner.IsVisible;
        if (b is not { } bn) return;
        Banner.Background = Res(bn.Bg);
        BannerIcon.Foreground = Res(bn.Fg);
        if (this.TryFindResource(bn.Icon, out var g) && g is Geometry geometry) BannerIcon.Data = geometry;
        BannerText.Text = T.Get(bn.Text);
        BannerText.Foreground = Res(bn.TextBrush);
        BannerRetry.IsVisible = _banner == LoginBanner.SessionKept;
        BannerRetry.IsEnabled = !_flow.Busy && !RetryRunning;
        if (_banner == LoginBanner.SessionKept && _keptText is { } kept) BannerText.Text = T.Get(kept);
    }

    /// <summary>"Try again" of the saved sign-in is running (the button waits).</summary>
    internal bool RetryRunning { get; set; }

    private string? _keptText;
    private bool _keptWarned;

    /// <summary>"Try again" did not open the saved sign-in: the banner says so (and that a new sign-in is the other way).</summary>
    internal void SavedRetryFailed()
    {
        _keptText = "login.sessionKeptFailed";
        Update();
    }

    private void ShowCodeError(string? text)
    {
        CodeErrRow.IsVisible = text is not null;
        CodeErr.Text = text ?? "";
        CodeBox.Classes.Set("error", text is not null && text != T.Get("code.pasteNone"));
    }

    private void UpdateResend()
    {
        var at = _flow.ResendAt;
        var now = DateTimeOffset.UtcNow;
        if (at is null) { ResendIn.IsVisible = ResendButton.IsVisible = false; return; }
        var waiting = at.Value > now;
        ResendIn.IsVisible = waiting;
        ResendIn.Text = T.Get("code.resendIn", ("s", Math.Max(1, (int)Math.Ceiling((at.Value - now).TotalSeconds))));
        ResendButton.IsVisible = !waiting;
        ResendButton.IsEnabled = _flow.CanResend;
        ResendButton.Content = T.Get(_flow.Sent?.Next == CodeChannel.Sms ? "code.resendSms" : "code.resend");
    }

    private void Center(string icon, string brush, string title, string? body, string? phone)
    {
        if (this.TryFindResource(icon, out var g) && g is Geometry geometry) CenterIcon.Data = geometry;
        CenterIcon.Foreground = Res(brush);
        CenterTitle.Text = T.Get(title);
        if (body is not null) CenterBody.Text = T.Get(body);
        CenterPhone.Text = phone ?? "";
        CenterPhone.IsVisible = !string.IsNullOrEmpty(phone);
    }

    private static string? ErrorText(PhoneLoginError? error) => error switch
    {
        PhoneLoginError.PhoneInvalid => T.Get("login.phoneInvalid"),
        PhoneLoginError.PhoneBanned => T.Get("login.phoneBanned"),
        PhoneLoginError.CodeInvalid => T.Get("code.wrong"),
        PhoneLoginError.CodeExpired => T.Get("code.expired"),
        PhoneLoginError.PasswordInvalid => T.Get("pwd.wrong"),
        _ => null,
    };

    /// <summary>15i {wait}: under an hour "12 min", else whole hours rounded up "3 h" (no break inside).</summary>
    internal static string Wait(DateTimeOffset until)
    {
        var left = until - DateTimeOffset.UtcNow;
        var minutes = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes));
        return minutes < 60
            ? $"{minutes} {T.Get("set.int.unitMin")}"
            : $"{(int)Math.Ceiling(minutes / 60.0)} {T.Get("set.int.unitHour")}";
    }

    private void OnClock()
    {
        if (_flow.Step == LoginStep.Code) UpdateResend();
        if (_flow.FloodActive || _flow.FloodUntil is not null) Update(); // the countdown, then "Next" again
        if (_flow.Step == LoginStep.Offline && !_flow.Busy)
        {
            if (DateTimeOffset.UtcNow >= _offlineRetryAt) { _offlineRetryAt = DateTimeOffset.UtcNow.AddSeconds(OfflineRetrySeconds); _ = _flow.RetryAsync(); }
            else Update();
        }
    }

    /// <summary>
    /// Test APKs (I2.6 on the emulator, read from logcat): with the field emptied "Next" is inactive; a pasted number is
    /// cleaned into the field and "Next" becomes active; the field is put back. Nothing is sent. "ok" or what failed.
    /// </summary>
    private bool _selfChecking;

    /// <summary>Test APKs: the platform sets its screen protection once and says whether it took (restores it after).</summary>
    internal Func<bool>? SecureCheck { get; set; }

    internal string SelfCheck()
    {
        var before = PhoneBox.Text ?? "";
        _selfChecking = true; // the real screen protection is not switched by the check (a screenshot may be taken now)
        try
        {
            SetPhone("");
            if (Primary.IsEnabled) return "failed (Next active with an empty field)";
            SetPhone(PhoneNumbers.Paste("+380", "067 123-45-67"));
            if (PhoneBox.Text != "+380 67 123 45 67") return "failed (paste not cleaned)";
            if (!Primary.IsEnabled) return "failed (Next inactive with a number)";
            if (!Sensitive) return "failed (no screen protection with a number)";
            if (SecureCheck?.Invoke() == false) return "failed (FLAG_SECURE not applied)";
            return "ok";
        }
        finally { SetPhone(before); _selfChecking = false; }
    }

    /// <summary>The probe button raises <see cref="ProbeRequested"/>.</summary>
    internal void WireProbe() => ProbeButton.Click += (_, _) => ProbeRequested?.Invoke();

    private IBrush Res(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Transparent;
}

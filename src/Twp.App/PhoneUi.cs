using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.App.Views;

namespace Twp.App;

/// <summary>
/// The phone's pages (stage 3, I1; HANDOFF 9): what the windows and the tray are on Windows. Before sign-in the root is
/// the sign-in page, after it the home page; "What to show", "About" and the sign-out card open over them.
/// </summary>
internal sealed class PhoneUi
{
    private readonly AppController _app;
    private PhonePage? _home;
    private PhoneHomeView? _homeView;
    private PhonePage? _settings;
    private SettingsView? _settingsView;
    private PhonePage? _about;
    private PhonePage? _gallery;
    private GalleryView? _galleryView;
    private PhonePage? _login;

    public PhoneUi(AppController app)
    {
        _app = app;
        Shell = new PhoneShell();
    }

    public PhoneShell Shell { get; }

    internal PhoneHomeView? Home => _homeView;
    internal SettingsView? Settings => _settingsView;
    internal GalleryView? Gallery => _galleryView;

    /// <summary>The gallery (17a–17l) over "What to show"; one at a time.</summary>
    public void ShowGallery()
    {
        if (_gallery is not null) { if (Shell.Top != _gallery) Shell.Push(_gallery); return; }
        var view = new GalleryView(_app, phone: true);
        _galleryView = view;
        view.ModalRequested += sheet =>
        {
            Shell.ModalBack = () => { view.CloseFilterSheet(); return true; };
            Shell.ShowModal(sheet, view.CloseFilterSheet);
        };
        view.ModalClosed += () => { Shell.ModalBack = null; Shell.CloseModal(); };
        view.BarChanged += Shell.RefreshBar;
        PhonePage? page = null;
        var opened = false;
        page = new PhonePage
        {
            Content = view,
            Title = () => T.Get("gal.title"),
            Actions = view.PhoneActions,
            BarHidden = () => view.PhoneViewerOpen,
            Dark = () => view.PhoneViewerOpen,
            Back = view.HandleBack,
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                if (opened) return;
                opened = true;
                view.CloseRequested += () => { if (page is not null && Shell.Top == page) Shell.Close(page); };
                view.OnOpened();
            },
            Closed = () =>
            {
                view.OnClosed();
                if (_gallery == page) { _gallery = null; _galleryView = null; }
                _settingsView?.UpdateGalleryLine(); // ticks changed
                _settingsView?.UpdateStatus();
                _homeView?.Update();
            },
        };
        _gallery = page;
        Shell.Push(page);
    }

    /// <summary>
    /// The sign-in (the root before sign-in). A session ended in Telegram keeps the home page with its 14i card instead:
    /// the rotation goes on and the settings can be changed without a session.
    /// </summary>
    public void ShowLogin(LoginBanner banner)
    {
        if (banner == LoginBanner.None && _app.Engine.SessionRevoked) { ShowHome(); return; }
        _home = null;
        _homeView = null;
        _settings = null;
        _settingsView = null;
        _login = LoginPage(banner);
        Shell.ResetTo(_login);
    }

    /// <summary>The home page as the root (after sign-in, or with a saved session at start).</summary>
    public void ShowHome()
    {
        if (_home is not null && Shell.Depth > 0 && Shell.Top == _home) { _homeView?.Update(); return; }
        _login = null;
        var view = new PhoneHomeView(_app);
        _homeView = view;
        view.OpenSettings += ShowSettings;
        view.SetFirstRequested += ShowFirstWallpaper;
        view.SignIn += () => ShowLogin(_app.Engine.SessionRevoked ? LoginBanner.Revoked : LoginBanner.None);
        var initialized = false;
        _home = new PhonePage
        {
            Content = view,
            Title = () => T.Raw("app.name"),
            Brand = true,
            BottomInset = inset => view.Body.Margin = new Thickness(16, 8, 16, 24 + inset),
            Shown = () =>
            {
                if (!initialized) { initialized = true; view.Init(); }
                view.Update();
            },
            Closed = view.OnClosed,
        };
        Shell.ResetTo(_home);
    }

    /// <summary>"What to show" (16a), scrolled to a block when opened from a row of the home page.</summary>
    public void ShowSettings(SettingsBlock block = SettingsBlock.Top)
    {
        if (_settings is not null && _settingsView is not null)
        {
            if (Shell.Top != _settings) Shell.Push(_settings);
            _settingsView.ScrollTo(block);
            return;
        }
        var view = new SettingsView(_app, phone: true);
        _settingsView = view;
        // 16h over everything (the page bar and the system bars too), like the sign-out card.
        view.ModalRequested += card => { Shell.ModalBack = () => { view.DiscardDismissed(); return false; }; Shell.ShowModal(card); };
        view.ModalClosed += () => { Shell.ModalBack = null; Shell.CloseModal(); };
        PhonePage? page = null;
        var initialized = false;
        page = new PhonePage
        {
            Content = view,
            Title = () => view.PageTitle,
            Back = view.HandleBack,
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                if (!initialized)
                {
                    initialized = true;
                    view.Init(view);
                    view.CloseRequested += () => { if (page is not null) Shell.Close(page); };
                    view.PageTitleChanged += Shell.RefreshBar;
                    view.OnOpened();
                }
                view.ScrollTo(block);
            },
            Closed = () =>
            {
                view.OnClosed();
                if (_settings == page) { _settings = null; _settingsView = null; }
                _homeView?.Update(); // saved settings show in the rows
            },
        };
        _settings = page;
        Shell.Push(page);
    }

    /// <summary>"About" (16k): from "Advanced", and from the sign-in page's info button.</summary>
    public void ShowAbout()
    {
        if (_about is not null && Shell.Top == _about) return;
        var view = new AboutView(_app, phone: true);
        PhonePage? page = null;
        page = new PhonePage
        {
            Content = view,
            Title = () => view.PageTitle,
            Back = view.HandleBack,
            Closed = () => { view.OnClosed(); if (_about == page) _about = null; },
        };
        view.PageTitleChanged += Shell.RefreshBar;
        _about = page;
        Shell.Push(page);
    }

    /// <summary>The sign-out confirmation as a modal card over the settings page (16i); "Back" while signing out does nothing.</summary>
    public void ShowSignOut()
    {
        var view = new SignOutView(_app, phone: true);
        var card = new Border
        {
            Name = "SignOutCard",
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(16, 24),
            MaxWidth = 400,
            VerticalAlignment = VerticalAlignment.Center,
            Child = view,
        };
        Dyn(card, Border.BackgroundProperty, "Surface");
        Dyn(card, Border.BorderBrushProperty, "ModalBorder");
        view.CloseRequested += () => { Shell.ModalBack = null; Shell.CloseModal(); };
        Shell.ModalBack = () => view.Busy; // 4g: nothing; otherwise "Back" = Cancel (the card closes)
        Shell.ShowModal(card);
    }

    /// <summary>After a sign-out: back to the root (the sign-in page follows).</summary>
    public void CloseSettings()
    {
        if (_settings is { } p) Shell.Close(p);
    }

    /// <summary>The engine's status changed (UI thread).</summary>
    public void Update()
    {
        _first?.Update();
        _homeView?.Update();
        _settingsView?.UpdateStatus();
    }

    /// <summary>New UI language: the pages are made again with the new texts.</summary>
    public void ApplyLanguage()
    {
        if (_login is not null) ShowLogin(LoginBanner.None);
        else { _home = null; ShowHome(); }
    }

    /// <summary>The sign-in page's view (tests).</summary>
    internal PhoneLoginView? Login { get; private set; }

    /// <summary>Tests: the sign-in flow over a scripted Telegram instead of the real client.</summary>
    internal Func<PhoneLoginFlow>? FlowForTests { get; set; }

    /// <summary>The sign-in by phone number (15a–15r) as the root before sign-in.</summary>
    private PhonePage LoginPage(LoginBanner banner)
    {
        var flow = FlowForTests?.Invoke() ?? new PhoneLoginFlow(
            async () => await _app.PrepareLoginSourceAsync(),
            login =>
            {
                _app.OnSignedIn((Twp.Telegram.WTelegramSource)login); // the home page becomes the root
                ShowFirstWallpaper();
                return Task.CompletedTask;
            },
            login => _app.AbandonLoginSourceAsync((Twp.Telegram.WTelegramSource)login));
        var view = new PhoneLoginView(flow, banner, Twp.Core.PhoneNumbers.PrefixFor(_app.Host.CountryIso()), _app.Host.LoginProbe);
        Login = view;
        view.AboutRequested += ShowAbout;
        view.PageChanged += Shell.RefreshBar;
        view.RetrySavedRequested += async () =>
        {
            view.RetryRunning = true;
            view.Update();
            try
            {
                switch (await _app.RetrySavedSessionAsync())
                {
                    case AppController.SavedSession.Resumed: ShowHome(); break;
                    case AppController.SavedSession.Gone: view.SetBanner(LoginBanner.None); break;
                    default: view.SavedRetryFailed(); break; // still not readable: the banner says so
                }
            }
            finally { view.RetryRunning = false; view.Update(); }
        };
        view.SecureCheck = _app.Host.SecureCheck;
        view.WireProbe();
        view.SensitiveChanged += on => { if (Login == view) _app.Host.SecureScreen(on); };
        view.ProbeRequested += () => _ = _app.ProbeTelegramLoginAsync(result => Twp.Core.AppLog.Info($"Probe result shown: {result}."));
        PhonePage? page = null;
        page = new PhonePage
        {
            Content = view,
            Title = () => view.PageTitle,
            BarHidden = () => view.BarHidden,
            BackOnRoot = () => !view.BarHidden, // from the code, the password and the other screens back to the number
            Back = view.HandleBack,
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                _app.Host.SecureScreen(view.Sensitive); // no "Recents" screenshot with a number or a code (В1)
                if (_app.Host.LoginProbe && !_loginSelfChecked)
                {
                    _loginSelfChecked = true;
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => _app.Host.DeviceLog($"Login self-check {view.SelfCheck()}"),
                        Avalonia.Threading.DispatcherPriority.Background);
                }
            },
            Closed = () => { _app.Host.SecureScreen(false); _ = flow.CancelAsync(); if (Login == view) Login = null; },
        };
        return page;
    }

    /// <summary>15o–15q: the first wallpaper after the sign-in, over the home page ("OK" and "Back" go home).</summary>
    private void ShowFirstWallpaper()
    {
        var view = new PhoneFirstView(_app);
        PhonePage? page = null;
        page = new PhonePage
        {
            Content = view,
            Title = () => view.PageTitle,
            BottomInset = view.SetBottomInset,
            Back = () => view.Busy,   // 15v: nothing while the wallpaper is being set
            Shown = view.Update,
            Closed = () => { view.OnClosed(); if (_first == view) _first = null; },
        };
        _first = view;
        view.PageTitleChanged += Shell.RefreshBar;
        view.Ok += () => { if (page is not null) Shell.Close(page); };
        view.Settings += () => { if (page is not null) Shell.Close(page); ShowSettings(); };
        Shell.Push(page);
    }

    private PhoneFirstView? _first;
    private bool _loginSelfChecked;

    /// <summary>A brush or icon from the app's resources that follows the theme (I1.6: a theme change with the page open).</summary>
    private static void Dyn(Control c, AvaloniaProperty property, string key) => c[!property] = c.GetResourceObservable(key).ToBinding();
}

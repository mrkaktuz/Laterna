using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Mixes;
using Screens = Twp.Core.Mixes.Screens;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// 0.3.0 (Ш): the "Wallpapers" tab — the banners, the start card until the first choice, and the two
/// screen cards (what is on each screen now, what comes next, Back / Pause / Next, "Change").
/// </summary>
public sealed class ScreensView : UserControl
{
    private readonly AppController _app;
    private readonly Screens _screens;
    private readonly MixStore _mixes;
    private readonly StackPanel _body = new() { Name = "ScreensBody", Margin = new Thickness(16, 4, 16, 16) };
    private readonly Grid _tapHint;
    private readonly ScrollViewer _scroll;
    private readonly StackPanel _banners = new() { Name = "Banners", Spacing = 12 };
    // 0.3.1: the notifications' offer card, set by the page (once).
    private readonly ContentControl _offer = new() { Name = "OfferSlot" };

    /// <summary>0.3.1: the offer card over the screens' cards (null: none).</summary>
    internal void SetOffer(Control? card) { if (_offer.Content != card) _offer.Content = card; }
    private readonly Border _intro;
    private readonly Button _introStart = new() { Name = "IntroStart", Classes = { "primary" }, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Grid _introSync = new() { Name = "IntroSync", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock _introSyncText = new() { Name = "IntroSyncText", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _introBar = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _introTrack = new() { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 0), ClipToBounds = true };
    private readonly ScreenCard _home;
    private readonly ScreenCard _lock;
    // The two cards — one under the other (a phone, M), side by side on a wide window (E/L).
    private readonly Grid _cards = new() { Name = "ScreensCards", RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnDefinitions = new ColumnDefinitions("*") };
    private readonly Avalonia.Threading.DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(20) };
    private bool _closed;

    public ScreensView(AppController app, Screens screens, MixStore mixes)
    {
        _app = app;
        _screens = screens;
        _mixes = mixes;
        Name = "ScreensView";
        // "Click a thumbnail…" in a desktop window.
        _tapHint = MixUi.Hint("ScreensTapHint", T.Get(app.Host.WindowLayout ? "win.tapHint" : "scr.tapHint"), new Thickness(4, 12, 4, 0));
        _home = new ScreenCard(this, ScreenKind.Home);
        _lock = new ScreenCard(this, ScreenKind.Lock);
        _intro = BuildIntro();
        Grid.SetRow(_lock, 1);
        _cards.Children.AddRange([_home, _lock]);
        _body.Children.AddRange([_banners, _offer, _intro, _cards, _tapHint]);
        _scroll = new ScrollViewer { Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Content = _scroll;
        _screens.Changed += OnChanged;
        _mixes.Changed += OnChanged;
        _app.CacheMoveChanged += OnChanged; // Windows 0.4.1: the cache folder gone or back
        _clock.Tick += (_, _) => Update();
        AttachedToVisualTree += (_, _) => { if (!_closed) _clock.Start(); };
        DetachedFromVisualTree += (_, _) => _clock.Stop();
    }

    internal Screens Screens => _screens;
    internal MixStore Mixes => _mixes;
    internal AppController App => _app;
    internal ScreenCard HomeCard => _home;
    internal ScreenCard LockCard => _lock;
    internal ScrollViewer Scroller => _scroll;

    /// <summary>The cards are side by side now (a window of 840 dp and wider; tests).</summary>
    internal bool CardsSideBySide => _cards.ColumnDefinitions.Count == 2;

    /// <summary>
    /// by the window's width W (the rail included, as the thresholds are): below 600 —
    /// as on a phone, to the pixel; 600–839 (M) — one column up to 640 in the middle; 840 and wider (E/L) — the two cards
    /// side by side (16 apart, the same height), the group up to 1104 in the middle; banners and hints take its width.
    /// </summary>
    private void Relayout()
    {
        // Windows 0.4.0: a desktop window only; a phone and a tablet keep one column, as in 0.3.7 (tablets postponed).
        if (!_app.Host.WindowLayout) return;
        var w = TopLevel.GetTopLevel(this)?.ClientSize.Width ?? Bounds.Width;
        var wide = w >= 840;
        if (wide != CardsSideBySide)
        {
            _cards.ColumnDefinitions = new ColumnDefinitions(wide ? "*,*" : "*");
            _cards.ColumnSpacing = wide ? 16 : 0;
            Grid.SetColumn(_lock, wide ? 1 : 0);
            Grid.SetRow(_lock, wide ? 0 : 1);
        }
        _body.MaxWidth = wide ? 1104 : w >= Twp.Core.Platform.ScreenClass.TabletDp ? 640 : double.PositiveInfinity;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Relayout();
    }

    /// <summary>"Change" / "Set up" on a card.</summary>
    public event Action<ScreenKind>? ChangeRequested;
    /// <summary>A tap on a card's picture: the picture on that screen.</summary>
    public event Action<ScreenKind>? PreviewRequested;
    /// <summary>"Start" on the start card, or the first choice opening by itself once.</summary>
    /// <summary>0.3.1: «Нова добірка» from the card of "no mixes yet".</summary>
    public event Action? AddMixRequested;
    public event Action? SignIn;
    public event Action? ChannelsRequested;
    public event Action? InstallRequested;
    public event Action<string>? ReleasePageRequested;

    /// <summary>Windows 0.4.1: «Повернути типову теку» on the banner of a gone cache folder.</summary>
    public event Action? CacheResetRequested;

    internal void RaiseChange(ScreenKind s) => ChangeRequested?.Invoke(s);
    internal void RaisePreview(ScreenKind s) => PreviewRequested?.Invoke(s);

    private void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Update);

    /// <summary>The tab's own page is gone (sign-out, a new language): no more updates.</summary>
    public void OnClosed()
    {
        _closed = true;
        _clock.Stop();
        _screens.Changed -= OnChanged;
        _mixes.Changed -= OnChanged;
        _app.CacheMoveChanged -= OnChanged;
    }

    public void ScrollToTop() => _scroll.Offset = default;

    /// <summary>0.3.2: the background download's banner at the top.</summary>
    internal void SetDownloadBanner(Control banner)
    {
        banner.Margin = banner is StatusLine ? default : new Thickness(0, 0, 0, 12); // a status line keeps its own space
        _body.Children.Insert(1, banner);
    }

    public void SetBottomInset(double inset) => _body.Margin = new Thickness(16, 4, 16, 16 + inset);

    // ---- tests --------------------------------------------------------------------------------------------------

    internal EngineStatus? StatusForTests { get; set; }
    internal bool? SyncForTests { get; set; }
    internal bool? WaitWifiForTests { get; set; }
    internal string? BannerForTests { get; set; }
    internal SelfUpdate? SelfUpdateForTests { get; set; }
    internal DateTimeOffset? NowForTests { get; set; }
    internal Func<string?>? PathForTests { get; set; }

    // ---- the self-update banner ---------------------------------------------------------------------

    public enum SelfUpdateState { Offer, Downloading, Failed }

    public sealed record SelfUpdate(SelfUpdateState State, string Version, double Progress = 0);

    private SelfUpdate? _selfUpdate;

    /// <summary>The install's banner as the download goes (null: back to the offer, when one is wanted).</summary>
    public void SetSelfUpdate(SelfUpdate? state)
    {
        _selfUpdate = state;
        Update();
    }

    // ---- update -------------------------------------------------------------------------------------------------

    public void Update()
    {
        if (_closed) return;
        var st = StatusForTests ?? _app.Engine.Status;
        var sync = SyncForTests ?? _app.Sync.Shown;
        UpdateBanners(st, sync);
        UpdateIntro(sync);
        _home.Update();
        _lock.Update();
        // 0.3.5: a thumbnail opens the screen's pictures (it does not look like a button).
        _tapHint.IsVisible = !_intro.IsVisible && (_home.HasPicture || _lock.HasPicture);
    }

    internal DateTimeOffset Now => NowForTests ?? DateTimeOffset.Now;

    internal string? PathOf(ChannelImage? image) => image is null ? null : PathForTests is { } p ? p() : _app.Engine.PathOf(image);

    /// <summary>A mix's name as people see it (0.3.1: every mix is an own one, named by the person or the tour).</summary>
    internal static string NameOf(Mix m) => m.Name;

    /// <summary>"Night", or "Night and 1 more" (the first in the screen's order).</summary>
    internal string NamesOf(IReadOnlyList<string> ids)
    {
        var mixes = ids.Select(_mixes.Find).OfType<Mix>().ToList();
        if (mixes.Count == 0) return "";
        var first = NameOf(mixes[0]);
        return mixes.Count == 1 ? first : T.Get("mix.andMore", ("name", first), ("n", mixes.Count - 1));
    }

    // ---- banners ------------------------------------------------------------------------------------------------

    private string _bannersKey = "";

    private void UpdateBanners(EngineStatus st, bool sync)
    {
        var parts = new List<Control>();
        var key = "";
        if (VersionBanner() is { } vb) { parts.Add(vb.Banner); key += vb.Key; }
        // Windows 0.4.1: the chosen cache folder's drive is gone — in the status's place (two banners at most).
        if (_app.CacheGone)
        {
            key += "|gone";
            if (key == _bannersKey) return;
            parts.Add(CacheGoneBanner.Build(_app, () => CacheResetRequested?.Invoke()));
            _bannersKey = key;
            _banners.Children.Clear();
            _banners.Children.AddRange(parts);
            _banners.Margin = new Thickness(0, 0, 0, 12);
            return;
        }
        // One status, by priority: sign-in > offline > FLOOD > channels > waiting for Wi-Fi.
        (string Text, string Icon, string Soft, string Fg, string? Action)? status = null;
        if (st.State == EngineState.Login) status = (T.Get("tray.st.login"), "Icon.alert", "DangerSoft", "Danger", "login");
        else if (st.State == EngineState.Offline) status = (TrayController.StatusText(st, _app.Engine.Settings), "Icon.wifiOff", "WarnSoft", "Warn", null);
        else if (st.State == EngineState.Flood) status = (TrayController.StatusText(st, _app.Engine.Settings), "Icon.pending", "WarnSoft", "Warn", null);
        else if (st.ChannelProblems.Count > 0) status = (TrayController.StatusText(st, _app.Engine.Settings), "Icon.warn", "WarnSoft", "Warn", "channels");
        else if (!sync && (WaitWifiForTests ?? _app.Engine.WaitingForUnmetered)) status = (T.Get("home.waitWifi"), "Icon.wifi", "Surface", "Muted", null);
        if (status is { } b)
        {
            key += "|" + b.Text + b.Action;
            parts.Add(StatusBanner(b.Text, b.Icon, b.Soft, b.Fg, b.Action));
        }
        if (key == _bannersKey) return;
        _bannersKey = key;
        _banners.Children.Clear();
        _banners.Children.AddRange(parts);
        _banners.Margin = new Thickness(0, 0, 0, parts.Count > 0 ? 12 : 0);
    }

    private Border StatusBanner(string text, string icon, string soft, string fg, string? action)
    {
        var line = new TextBlock { Name = "BannerText", Text = text, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        line[!TextBlock.ForegroundProperty] = this.GetResourceObservable(soft == "Surface" ? "Text" : fg).ToBinding();
        Avalonia.Automation.AutomationProperties.SetLiveSetting(line, action == "login" ? Avalonia.Automation.AutomationLiveSetting.Assertive : Avalonia.Automation.AutomationLiveSetting.Polite);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        grid.Children.Add(Icon(icon, 24, fg));
        Grid.SetColumn(line, 1);
        grid.Children.Add(line);
        var banner = new Border { Name = "StatusBanner", CornerRadius = new CornerRadius(12), MinHeight = 48, Padding = new Thickness(12, 6, 6, 6), Child = grid,
            BorderThickness = new Thickness(soft == "Surface" ? 1 : 0) };
        banner[!Border.BackgroundProperty] = this.GetResourceObservable(soft).ToBinding();
        banner[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        if (action == "login")
        {
            var signIn = new Button { Name = "SignInButton", Classes = { "primary" }, Content = T.Get("home.signin"), MinHeight = 44, VerticalAlignment = VerticalAlignment.Center };
            signIn.Click += (_, _) => SignIn?.Invoke();
            Grid.SetColumn(signIn, 2);
            grid.Children.Add(signIn);
        }
        else if (action == "channels")
        {
            var chev = Icon("Icon.right", 16, fg);
            chev.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(chev, 2);
            grid.Children.Add(chev);
            banner.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
            banner.Tapped += (_, _) => ChannelsRequested?.Invoke();
            Avalonia.Automation.AutomationProperties.SetName(banner, text);
        }
        return banner;
    }

    private (string Key, Control Banner)? VersionBanner()
    {
        var updater = _app.Host.Updater;
        var self = SelfUpdateForTests ?? _selfUpdate;
        // Downloaded already (Ready) but not installed — the person said "Later", or the system's dialog was cancelled: the
        // offer stays, and installing takes the file already there.
        var version = self?.Version ?? BannerForTests ?? (updater is { BannerWanted: true } || updater is { Status: { State: Twp.Core.Update.UpdateState.Ready, Version: { } } } && !updater.IsDismissed(updater.Status.Version!)
            ? updater.Status.Version : null);
        if (version is null) return null;
        var canInstall = SelfUpdateForTests is not null || BannerForTests is not null || updater?.Enabled == true;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 8 };
        var banner = new Border { Name = "UpdateBanner", CornerRadius = new CornerRadius(12), MinHeight = 48, Padding = new Thickness(12, 6, 4, 6), Child = grid };
        banner[!Border.BackgroundProperty] = this.GetResourceObservable("AccentSoft").ToBinding();
        var state = self?.State ?? SelfUpdateState.Offer;
        var fg = state == SelfUpdateState.Failed ? "Warn" : "Accent";
        if (state == SelfUpdateState.Failed) banner[!Border.BackgroundProperty] = this.GetResourceObservable("WarnSoft").ToBinding();
        grid.Children.Add(Icon(state == SelfUpdateState.Failed ? "Icon.warn" : "Icon.download", 24, fg));
        var text = new TextBlock { Name = "UpdateText", FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { text } };
        Grid.SetColumn(middle, 1);
        grid.Children.Add(middle);
        switch (state)
        {
            case SelfUpdateState.Downloading:
                var pct = (int)Math.Round(Math.Clamp(self!.Progress, 0, 1) * 100);
                text.Text = T.Get("selfupd.dl", ("version", version), ("pct", pct));
                var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
                fill[!Border.BackgroundProperty] = this.GetResourceObservable("Accent").ToBinding();
                var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 6, 8, 0), ClipToBounds = true, Child = fill,
                    Background = new SolidColorBrush(Color.FromArgb(46, 0x80, 0x80, 0x80)) };
                track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * Math.Clamp(self.Progress, 0, 1);
                middle.Children.Add(track);
                banner.Padding = new Thickness(12, 10, 12, 10);
                return ($"dl{version}{pct}", banner);
            case SelfUpdateState.Failed:
                text.Text = T.Get("selfupd.fail");
                var page = new Button { Name = "UpdatePage", Classes = { "link" }, Content = T.Get("upd.releasePage"), MinHeight = 44, VerticalAlignment = VerticalAlignment.Center };
                page.Click += (_, _) => ReleasePageRequested?.Invoke(version);
                Grid.SetColumn(page, 2);
                grid.Children.Add(page);
                return ($"fail{version}", banner);
        }
        text.Text = T.Get("upd.banner", ("version", version));
        // On Windows a downloaded update is put in place by a restart (as the tray's item).
        var restart = _app.Host.WindowLayout && updater is { Status.State: Twp.Core.Update.UpdateState.Ready };
        var act = new Button { Name = "UpdateInstall", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, Padding = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center,
            Content = T.Get(restart ? "win.updRestart" : canInstall ? "selfupd.install" : "upd.open"), FontWeight = FontWeight.SemiBold };
        act[!Button.ForegroundProperty] = act.GetResourceObservable("Accent").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(act, canInstall ? T.Get("selfupd.install") : T.Get("upd.openName", ("version", version)));
        act.Click += (_, _) => { if (canInstall) InstallRequested?.Invoke(); else ReleasePageRequested?.Invoke(version); };
        Grid.SetColumn(act, 2);
        grid.Children.Add(act);
        var dismiss = new Button { Name = "UpdateDismiss", Classes = { "ghost" }, Width = 44, Height = 44, Padding = default,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = Icon("Icon.x", 16, "Text") };
        Avalonia.Automation.AutomationProperties.SetName(dismiss, T.Get("upd.dismiss"));
        dismiss.Click += (_, _) => { _app.Host.Updater?.Dismiss(version); _bannersKey = "?"; Update(); };
        Grid.SetColumn(dismiss, 3);
        grid.Children.Add(dismiss);
        return ($"offer{version}{canInstall}", banner);
    }

    // ---- the start card -----------------------------------------------------------------------------

    private Border BuildIntro()
    {
        // 0.3.1: no mixes yet — a card that leads to "Mixes" (the new install's own first mix; C1 is gone).
        var title = new TextBlock { Text = T.Get("wall.noMixT"), FontSize = 20, LineHeight = 26, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var body = new TextBlock { Text = T.Get("wall.noMixB"), FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 16), Classes = { "muted" } };
        _introStart.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center,
            Children = { MixUi.Icon("Icon.plus", 16, "OnAccent"), new TextBlock { Text = T.Get("mix.add"), VerticalAlignment = VerticalAlignment.Center } } };
        _introStart.Click += (_, _) => AddMixRequested?.Invoke();
        var spin = Icon("Icon.loader", 16, "Accent");
        spin.Classes.Add("spin");
        _introSyncText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        spin.VerticalAlignment = VerticalAlignment.Top;
        spin.Margin = new Thickness(0, 0, 0, 0);
        Grid.SetColumn(_introSyncText, 1);
        _introSync.Children.AddRange([spin, _introSyncText]);
        _introTrack[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        _introBar[!Border.BackgroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        _introTrack.Child = _introBar;
        var card = new Border { Name = "IntroCard", CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12),
            Child = new StackPanel { Children = { title, body, _introStart, _introSync, _introTrack } } };
        card[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        return card;
    }


    private void UpdateIntro(bool sync)
    {
        // 0.3.1: shown while there is no mix at all; no first choice of its own (the tour or the person makes the mixes).
        _intro.IsVisible = _mixes.All.Count == 0;
        _introStart.IsEnabled = true;
        _introSync.IsVisible = _introTrack.IsVisible = false;
    }


    // ---- helpers ------------------------------------------------------------------------------------------------

    internal LineIcon Icon(string key, double size, string brush)
    {
        var icon = new LineIcon { Size = size, VerticalAlignment = VerticalAlignment.Center };
        icon[!LineIcon.DataProperty] = this.GetResourceObservable(key).ToBinding();
        icon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
        return icon;
    }
}

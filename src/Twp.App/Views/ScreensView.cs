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
/// 0.3.0 (Д11б, Ш; 31a–31f): the "Wallpapers" tab — the banners, the start card until the first choice, and the two
/// screen cards (what is on each screen now, what comes next, Back / Pause / Next, "Change").
/// </summary>
public sealed class ScreensView : UserControl
{
    private readonly AppController _app;
    private readonly Screens _screens;
    private readonly MixStore _mixes;
    private readonly StackPanel _body = new() { Name = "ScreensBody", Margin = new Thickness(16, 4, 16, 16) };
    private readonly ScrollViewer _scroll;
    private readonly StackPanel _banners = new() { Name = "Banners", Spacing = 12 };
    private readonly Border _intro;
    private readonly Button _introStart = new() { Name = "IntroStart", Classes = { "primary" }, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Grid _introSync = new() { Name = "IntroSync", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock _introSyncText = new() { Name = "IntroSyncText", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _introBar = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _introTrack = new() { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 0), ClipToBounds = true };
    private readonly ScreenCard _home;
    private readonly ScreenCard _lock;
    private readonly Avalonia.Threading.DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(20) };
    private bool _closed;

    public ScreensView(AppController app, Screens screens, MixStore mixes)
    {
        _app = app;
        _screens = screens;
        _mixes = mixes;
        Name = "ScreensView";
        _home = new ScreenCard(this, ScreenKind.Home);
        _lock = new ScreenCard(this, ScreenKind.Lock);
        _intro = BuildIntro();
        _body.Children.AddRange([_banners, _intro, _home, _lock]);
        _scroll = new ScrollViewer { Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Content = _scroll;
        _screens.Changed += OnChanged;
        _mixes.Changed += OnChanged;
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

    /// <summary>"Change" / "Set up" on a card (31g).</summary>
    public event Action<ScreenKind>? ChangeRequested;
    /// <summary>A tap on a card's picture: the picture on that screen (the mix's view comes with 31n).</summary>
    public event Action<ScreenKind>? PreviewRequested;
    /// <summary>"Start" on the start card, or the first choice opening by itself once (31b).</summary>
    public event Action<bool>? FirstChoiceRequested;
    public event Action? SignIn;
    public event Action? ChannelsRequested;
    public event Action? InstallRequested;
    public event Action<string>? ReleasePageRequested;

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
    }

    public void ScrollToTop() => _scroll.Offset = default;

    public void SetBottomInset(double inset) => _body.Margin = new Thickness(16, 4, 16, 16 + inset);

    // ---- tests --------------------------------------------------------------------------------------------------

    internal EngineStatus? StatusForTests { get; set; }
    internal bool? SyncForTests { get; set; }
    internal bool? WaitWifiForTests { get; set; }
    internal string? BannerForTests { get; set; }
    internal SelfUpdate? SelfUpdateForTests { get; set; }
    internal DateTimeOffset? NowForTests { get; set; }
    internal (int Home, int Mono, bool BwDone)? FirstForTests { get; set; }
    internal Func<string?>? PathForTests { get; set; }

    // ---- the self-update banner (31f, 31f3) ---------------------------------------------------------------------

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
    }

    internal DateTimeOffset Now => NowForTests ?? DateTimeOffset.Now;

    internal string? PathOf(ChannelImage? image) => image is null ? null : PathForTests is { } p ? p() : _app.Engine.PathOf(image);

    /// <summary>A mix's name as people see it (the built-in ones in the UI's language).</summary>
    internal static string NameOf(Mix m) => m.Kind switch
    {
        MixKind.New => T.Get("mix.new"),
        MixKind.Favorites => T.Get("mix.fav"),
        MixKind.Mono => T.Get("mix.bw"),
        _ => m.Name,
    };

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
        var act = new Button { Name = "UpdateInstall", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, Padding = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center,
            Content = T.Get(canInstall ? "selfupd.install" : "upd.open"), FontWeight = FontWeight.SemiBold };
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

    // ---- the start card (31a, 31a2) -----------------------------------------------------------------------------

    private Border BuildIntro()
    {
        var title = new TextBlock { Text = T.Get("intro.title"), FontSize = 20, LineHeight = 26, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var body = new TextBlock { Text = T.Get("intro.body"), FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 16), Classes = { "muted" } };
        _introStart.Content = T.Get("intro.start");
        _introStart.Click += (_, _) => FirstChoiceRequested?.Invoke(false);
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

    /// <summary>What the first choice can offer now: the home screen's pictures, the lock screen's (black and white), and whether "Black and white" is still being looked for.</summary>
    internal (int Home, int Mono, bool BwDone) FirstState(bool sync)
    {
        if (FirstForTests is { } f) return f;
        int Ready(string id) => _mixes.Find(id) is { } m ? _screens.PicturesOf(m).Count(i => _app.Engine.PathOf(i) is not null) : 0;
        var home = Ready(Screens.FirstHomeMix);
        var mono = Ready(Screens.FirstLockMix);
        // The colours come with the sync (the posts' inline thumbnails): once it is over, nothing more is looked for.
        var done = !sync;
        return (home, mono, done);
    }

    /// <summary>The first choice can be made (C1's "Start" is on); the lock screen is offered when two black-and-white pictures are there.</summary>
    internal bool FirstReady { get; private set; }
    internal bool FirstWithLock { get; private set; }

    private void UpdateIntro(bool sync)
    {
        var show = _screens.NothingSetUp;
        _intro.IsVisible = show;
        if (!show) return;
        var (home, mono, bwDone) = FirstState(sync);
        FirstWithLock = mono >= 2;
        FirstReady = home > 0 && (mono >= 2 || bwDone);
        _introStart.IsEnabled = FirstReady;
        _introSync.IsVisible = _introTrack.IsVisible = !FirstReady;
        double share;
        if (home == 0)
        {
            // The first sync counts over all channels ("3 of 10").
            var progress = (StatusForTests is null ? _app.Engine.SyncProgress.Values.ToList() : []).Where(p => p.Step is SyncStep.Loading or SyncStep.Done).ToList();
            var done = progress.Sum(p => p.Step == SyncStep.Done ? p.Total : p.Done);
            var total = progress.Sum(p => p.Total);
            _introSyncText.Text = total > 0 ? $"{T.Get("player.firstSync")} {T.Get("player.firstCount", ("m", done), ("n", total))}" : T.Get("player.firstSync");
            share = total > 0 ? (done + progress.Sum(p => p.Current)) / total : 0;
        }
        else
        {
            _introSyncText.Text = T.Get("intro.waitBw", ("m", Math.Min(mono, 2)), ("n", 2));
            share = Math.Min(mono, 2) / 2.0;
        }
        var width = _introTrack.Bounds.Width;
        if (width <= 0 && !_trackHooked) { _trackHooked = true; _introTrack.SizeChanged += OnTrack; }
        _introBar.Width = Math.Max(0, width) * Math.Clamp(share, 0, 1);
        _introShare = share;
        // C1 opens by itself once, when it can be made (the page marks it when it really opens).
        if (FirstReady && !_screens.FirstOffered) FirstChoiceRequested?.Invoke(true);
    }

    private double _introShare;
    private bool _trackHooked;

    private void OnTrack(object? sender, SizeChangedEventArgs e)
    {
        _introTrack.SizeChanged -= OnTrack;
        _trackHooked = false;
        _introBar.Width = e.NewSize.Width * Math.Clamp(_introShare, 0, 1);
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

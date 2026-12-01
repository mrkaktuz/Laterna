using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// Stage 4 (HANDOFF 11, П1–П3): the phone's home page — the wallpaper player (the current picture with pause / play and
/// "Don't show this", the previous and next ones at its sides, the count and "Next at"), a status banner only when
/// something is wrong, and the channels below.
/// </summary>
public sealed class PlayerHomeView : UserControl
{
    private readonly AppController _app;

    // Hero zone: the current wallpaper blurred behind the player.
    private readonly Border _heroBg = new() { Name = "HeroBackground" };
    private readonly Border _heroFade = new();
    private Bitmap? _heroBitmap;
    private int _bgGen;
    private bool _bgWasEmpty = true;
    private bool _closed;
    private readonly Dictionary<string, (string File, Bitmap Bitmap)> _avatars = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Bitmap> _retiredAvatars = [];
    private readonly StackPanel _hero = new() { Margin = new Thickness(0, 0, 0, 12) };
    private readonly StackPanel _player = new(); // the count row, the three pictures, "Don't show" (the tour's first hole)

    // Banners.
    private readonly Border _updateBanner = new() { Name = "UpdateBanner", CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 6, 4, 6), Margin = new Thickness(16, 8, 16, 4), IsVisible = false };
    private readonly TextBlock _updateText = new() { FontSize = 13, LineHeight = 18, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
    private readonly Button _updateOpen = new() { Name = "UpdateOpen", Classes = { "link" }, MinHeight = 44, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _updateOpenText = new() { FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _updateDismiss = new() { Name = "UpdateDismiss", Classes = { "ghost" }, Width = 44, Height = 44, Padding = default, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Border _banner = new() { Name = "StatusBanner", CornerRadius = new CornerRadius(12), MinHeight = 48, Padding = new Thickness(12, 6, 6, 6), Margin = new Thickness(16, 8, 16, 4), BorderThickness = new Thickness(1), IsVisible = false };
    private readonly LineIcon _bannerIcon = new() { Size = 20, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _bannerText = new() { Name = "BannerText", FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
    private readonly Button _signIn = new() { Name = "SignInButton", Classes = { "primary" }, MinHeight = 44, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };

    // Count row.
    private readonly TextBlock _total = new() { Name = "TotalText", FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _right = new() { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly LineIcon _rightIcon = new() { Size = 16, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _rightText = new() { Name = "NextAtText", FontSize = 13, LineHeight = 18, VerticalAlignment = VerticalAlignment.Center };

    // The stage.
    private readonly Thumb _prev, _current, _next;
    private readonly TextBlock _prevLabel = new() { FontSize = 12, LineHeight = 16, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _nextLabel = new() { FontSize = 12, LineHeight = 16, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _prevColumn, _nextColumn;
    private readonly Border _playButton = new() { Name = "PlayButton", Width = 56, Height = 56, CornerRadius = new CornerRadius(28), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 14) };
    private readonly LineIcon _playIcon = new() { Size = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    // rc.10 (Д8в): "Don't show" is an eye-off on the current picture, right of the pause (top right when it is narrow).
    private readonly Button _hide = new() { Name = "HideButton", Classes = { "free-content" }, Width = 48, Height = 48, Padding = default, Background = Brushes.Transparent,
        BorderThickness = default, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Border _settingVeil = new() { Name = "SettingVeil", IsVisible = false, IsHitTestVisible = false, Background = new SolidColorBrush(Color.FromArgb(115, 0x14, 0x12, 0x10)) };
    private readonly LineIcon _settingPillIcon = new() { Size = 16, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _hideCircle = new() { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromArgb(140, 0x14, 0x12, 0x10)) };
    private readonly Button _setNow = new() { Name = "SetNowButton", Classes = { "primary" }, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Center };

    // Channels.
    private readonly TextBlock _chStatus = new() { Name = "ChannelsStatus", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
    private readonly LineIcon _chSpinner = new() { Size = 16, Classes = { "spin" }, IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _refresh = new() { Name = "RefreshButton", Classes = { "ghost" }, MinHeight = 44, Width = double.NaN, Padding = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _rows = new() { Name = "ChannelRows" };
    private readonly TextBlock _listNote = new() { Name = "ChannelsNote", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 6, 16, 0), IsVisible = false };

    private ScrollViewer _scroll = null!;
    private readonly Grid _topBar = new() { Name = "HomeBar", ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = 56, Margin = new Thickness(4, 0, 4, 0) };
    private readonly ContentControl _gearSlot = new() { VerticalAlignment = VerticalAlignment.Center };
    // While the page is scrolled: a Bg strip under the status bar with a line under it (П1, 19o).
    private readonly Border _statusStrip = new() { Name = "StatusStrip", VerticalAlignment = VerticalAlignment.Top, BorderThickness = new Thickness(0, 0, 0, 1), IsVisible = false, IsHitTestVisible = false };
    // The hero's blurred picture and its fade: one layer from y = 0 (under the status bar) to the hero's bottom, moved
    // with the scroll (design check: no seam at the status bar).
    private readonly Border _bgLayer = new() { VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    private readonly Border _bgFade = new();
    private readonly Image _markImage = new();
    private Bitmap? _mark;
    private double _inset;

    /// <summary>The gear (general settings) in the page's own bar.</summary>
    internal void SetGear(Control gear) => _gearSlot.Content = gear;

    /// <summary>The room the status bar takes at the top: the hero reaches under it, its content starts below it.</summary>
    public void SetTopInset(double inset)
    {
        // rc.10 (Д8г): the player stays; only the list scrolls, below the "Channels" header — nothing goes under the
        // status bar but the hero's blurred picture.
        _main.Margin = new Thickness(0, inset, 0, 0);
        _statusStrip.Height = inset;
        _inset = inset;
        SizeLayer();
        Layout();
    }

    private void SizeLayer() => _bgLayer.Height = _inset + _heroBg.Bounds.Height;
    private Control _channelsBlock = null!;
    private readonly Border _headerLine = new() { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false };
    private readonly Grid _main = new() { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
    private bool _busy;
    private LineIcon _refreshIcon = null!;
    private TextBlock _refreshText = null!;
    private string? _bgKey;

    public PlayerHomeView(AppController app)
    {
        _app = app;
        Name = "PlayerHome";
        AppForeground.Changed += OnForeground; // rc.13: off in OnClosed
        _prev = new Thumb(side: true) { Name = "PrevThumb" };
        _current = new Thumb(side: false) { Name = "CurrentThumb" };
        _next = new Thumb(side: true) { Name = "NextThumb" };
        _prevColumn = SideColumn(_prev, _prevLabel, "Icon.prev", iconFirst: true);
        _nextColumn = SideColumn(_next, _nextLabel, "Icon.next", iconFirst: false);
        _prevColumn.Name = "PrevColumn";
        _prev.PreparingChanged += () => { if (!_closed) Update(); };
        _next.PreparingChanged += () => { if (!_closed) Update(); };
        _nextColumn.Name = "NextColumn";
        Content = Build();
        RegisterNames(this, _prevColumn, _nextColumn, _prev, _current, _next, _playButton, _hide);
    }

    /// <summary>A view built in code: its named parts are registered, so FindControl works (tests, automation).</summary>
    internal static void RegisterNames(Control root, params Control[] extra)
    {
        var scope = new NameScope();
        void Register(ILogical l)
        {
            if (l is Control { Name: { Length: > 0 } n } c && scope.Find(n) is null) scope.Register(n, c);
            foreach (var child in l.LogicalChildren) Register(child);
        }
        Register(root);
        foreach (var c in extra) if (c.Name is { } n && scope.Find(n) is null) scope.Register(n, c);
        NameScope.SetNameScope(root, scope);
    }

    // ---- events for the shell ----

    /// <summary>"Sign in" of the 19k banner.</summary>
    public event Action? SignIn;
    /// <summary>I7: "Set wallpaper" while the first wallpaper waits for the person's choice.</summary>
    public event Action? SetFirstRequested;
    /// <summary>A long press on a thumbnail: its picture on the whole screen (20a).</summary>
    public event Action<ChannelImage>? ViewRequested;
    /// <summary>A channel row or its sliders: the channel's page (П4).</summary>
    public event Action<string>? ChannelRequested;
    /// <summary>The eye-off on the current picture: the page asks first (26f), then <see cref="HideNowAsync"/>.</summary>
    public event Action? HideRequested;

    /// <summary>"Don't show again" confirmed: the current picture is hidden, the next one is set.</summary>
    internal Task HideNowAsync()
    {
        var key = _hideKey;
        return RunAsync(() => _app.Engine.HideAsync(key));
    }

    /// <summary>The picture the eye-off was tapped on (hidden even if a change came while the question was open).</summary>
    private string? _hideKey;

    /// <summary>"Add channel" at the end of the list (20b).</summary>
    public event Action? AddRequested;

    /// <summary>The room the system takes at the bottom.</summary>
    public void SetBottomInset(double inset)
    {
        _scroll.Margin = new Thickness(0, 0, 0, inset); // nothing to touch under the bar
        _bottomInset = inset;
        Layout();
    }

    private double _bottomInset;

    internal StackPanel Body { get; } = new() { Name = "Body" };

    // ---- renders of the states (UI tests) ----
    internal EngineStatus? StatusForTests { get; set; }
    internal bool? SyncForTests { get; set; }
    internal bool? OursForTests { get; set; }
    internal bool? WaitWifiForTests { get; set; }
    internal bool? NotSetForTests { get; set; }
    internal bool? PausedForTests { get; set; }
    internal string? BannerForTests { get; set; }
    /// <summary>Picture files for the three thumbnails (null: the engine's).</summary>
    internal (string? Prev, string? Current, string? Next)? ThumbsForTests { get; set; }

    /// <summary>Tests: the channel's row shows its photo (not the letter).</summary>
    internal bool HasPhotoForTests(string channel) => _avatarHolders.TryGetValue(channel, out var h) && h.Child is Image;

    /// <summary>Tests: which of the three cards show a decoded picture.</summary>
    internal (bool Prev, bool Current, bool Next) PicturesForTests => (_prev.HasPicture, _current.HasPicture, _next.HasPicture);
    internal DateTimeOffset? NextAtForTests { get; set; }
    internal IReadOnlyDictionary<string, int>? CountsForTests { get; set; }
    internal ScrollViewer Scroller => _scroll;
    /// <summary>The pictures the three thumbnails show now (tests).</summary>
    internal (string? Prev, string? Current, string? Next) ShownKeys => (_prev.Image?.Key, _current.Image?.Key, _next.Image?.Key);

    private Control Build()
    {
        // Banner of a newer version (19n, as 14j).
        _updateBanner[!Border.BackgroundProperty] = this.GetResourceObservable("AccentSoft").ToBinding();
        var dl = Icon("Icon.download", 20, "Accent");
        var openRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _updateOpenText, Icon("Icon.ext", 16, "Accent") } };
        _updateOpen.Content = openRow;
        _updateDismiss.Content = Icon("Icon.x", 20, "Muted");
        var ub = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
        Grid.SetColumn(_updateText, 1); Grid.SetColumn(_updateOpen, 2); Grid.SetColumn(_updateDismiss, 3);
        ub.Children.AddRange([dl, _updateText, _updateOpen, _updateDismiss]);
        _updateBanner.Child = ub;
        _updateOpen.Click += (_, _) =>
        {
            if (_updateOpen.Tag is not string v) return;
            try { _app.Host.OpenUrl(Twp.Core.Update.Updater.ReleasePage(v)); }
            catch (Exception ex) { AppLog.Warn($"Could not open the browser ({ex.GetType().Name})."); }
        };
        _updateDismiss.Click += (_, _) =>
        {
            if (_updateOpen.Tag is string v) _app.Host.Updater?.Dismiss(v);
            BannerForTests = null;
            Update();
        };

        // Status banner (19i–19m).
        var bg = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(_bannerText, 1); Grid.SetColumn(_signIn, 2);
        bg.Children.AddRange([_bannerIcon, _bannerText, _signIn]);
        _banner.Child = bg;
        _signIn.Click += (_, _) => SignIn?.Invoke();

        // Count row (32, margins 16).
        _right.Children.AddRange([_rightIcon, _rightText]);
        var count = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), MinHeight = 32, Margin = new Thickness(16, 0, 16, 8) };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Icon("Icon.images", 16, "Text"), _total } };
        Grid.SetColumn(_right, 1);
        count.Children.AddRange([left, _right]);

        // The stage: three thumbnails, the side ones centred on the current one.
        _playButton.Child = _playIcon;
        _setNow.VerticalAlignment = VerticalAlignment.Center;
        _setNow.Margin = new Thickness(0, 150, 0, 0);
        // The eye-off: a 40 circle (as the pause's), eye-off 20 white; its confirmation is the page's (26f).
        var eye = new LineIcon { Size = 20, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        eye[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.eyeOff").ToBinding();
        _hideCircle.Child = eye;
        _hide.Content = _hideCircle;
        _settingPillIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.loader").ToBinding();
        var settingText = new TextBlock { Text = T.Get("player.setting"), FontSize = 13, LineHeight = 18, FontWeight = FontWeight.Medium, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        _settingVeil.Child = new Border
        {
            Height = 36, CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 0, 14, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(184, 0x14, 0x12, 0x10)),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _settingPillIcon, settingText } },
        };
        _current.Overlay.Children.AddRange([_settingVeil, _playButton, _hide, _setNow]);
        var stage = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,*"), HorizontalAlignment = HorizontalAlignment.Center };
        Grid.SetColumn(_prevColumn, 1); Grid.SetColumn(_current, 2); Grid.SetColumn(_nextColumn, 3);
        _prevColumn.VerticalAlignment = _nextColumn.VerticalAlignment = VerticalAlignment.Center;
        stage.Children.AddRange([_prevColumn, _current, _nextColumn]);
        InitSwipe(stage);

        // "Don't show this" asks first (26f): the picture cannot be brought back in the app but by a tick in "Selected".
        Avalonia.Automation.AutomationProperties.SetName(_hide, T.Get("player.hideName"));
        _hide.AddHandler(PointerPressedEvent, (_, e) => e.Handled = true, Avalonia.Interactivity.RoutingStrategies.Bubble); // not a tap on the picture
        _hide.Click += (_, _) => { _hideKey = _current.Image?.Key ?? _app.Engine.Status.CurrentKey; HideRequested?.Invoke(); };
        _setNow.Content = T.Get("home.setNow");
        _setNow.Click += (_, _) => SetFirstRequested?.Invoke();

        // Gestures: a tap on a side = Back / Next, on the current = pause / play; a long press = the whole screen.
        Gestures(_prevColumn, () => RunAsync(_app.Engine.PreviousAsync), () => _prev.Image);
        Gestures(_nextColumn, () => RunAsync(_app.Engine.NextAsync), () => _next.Image);
        Gestures(_current, () => { TogglePause(); return Task.CompletedTask; }, () => _current.Image);

        // П1: the page's own bar (mark, name, gear) is part of the hero zone and scrolls with it.
        var mark = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), ClipToBounds = true,
            Child = _markImage };
        using (var markStream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Twp.App/Assets/app-64.png"))) _mark = new Bitmap(markStream);
        _markImage.Source = _mark;
        var name = new TextBlock { Text = T.Raw("app.name"), FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        name[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { mark, name } };
        Grid.SetColumn(_gearSlot, 1);
        _topBar.Children.AddRange([brand, _gearSlot]);
        _player.Children.AddRange([count, stage]);
        _hero.Children.AddRange([_topBar, _updateBanner, _banner, _player]);
        // The blurred picture is the zone's background brush (it never sizes the zone), the fade over it, the player on top.
        _heroFade.Child = _hero;
        _heroBg.Child = _heroFade;
        var heroLayer = _heroBg;

        // Channels (П3; the row buttons and the add panel come with I4).
        var title = new TextBlock { Text = T.Get("set.channels"), FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold };
        _chSpinner[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.loader").ToBinding();
        _chSpinner[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        var status = new StackPanel { Orientation = Orientation.Horizontal, Children = { _chSpinner, _chStatus } };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 8, 8, 4) };
        header.Children.Add(new StackPanel { Children = { title, status } });
        _refreshIcon = Icon("Icon.refresh", 16, "Accent");
        _refreshText = new TextBlock { Text = T.Get("home.refresh"), FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        _refresh.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _refreshIcon, _refreshText } };
        _refresh.Classes.Add("plain");
        Avalonia.Automation.AutomationProperties.SetName(_refresh, T.Get("home.refreshName"));
        _refresh.Click += async (_, _) => await RunAsync(_app.Engine.SyncNowAsync, busy: false);
        Grid.SetColumn(_refresh, 1);
        header.Children.Add(_refresh);
        var list = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Margin = new Thickness(16, 4, 16, 0), ClipToBounds = true, Child = _rows };
        list[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        list[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();

        _listNote[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        // rc.10 (Д8г): the hero and the "Channels" header stay; only the list scrolls under the header (a line under it
        // once scrolled, 150 ms).
        var headerHolder = new Border { Name = "ChannelsHeader", Child = new Panel { Children = { header, _headerLine } } };
        headerHolder[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        _headerLine[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        _headerLine.Margin = new Thickness(0, 0, 0, -4);
        Body.Children.AddRange([list, _listNote]);
        Body.Margin = new Thickness(0, 0, 0, 16);
        var scroll = _scroll = new ScrollViewer { Name = "Scroll", Content = Body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden }; // a phone shows no bar at rest
        _statusStrip.IsVisible = false;
        scroll.ScrollChanged += (_, _) =>
        {
            var on = scroll.Offset.Y > 0.5;
            if (on == _headerLine.IsVisible) return;
            _headerLine.IsVisible = on;
            if (on) Motion.Reveal(_headerLine, 150, 1);
        };
        _heroBg.SizeChanged += (_, _) => SizeLayer();
        Grid.SetRow(headerHolder, 1);
        Grid.SetRow(scroll, 2);
        _main.Children.AddRange([heroLayer, headerHolder, scroll]);
        // The tour's "Channels" hole: the header and the list as one area.
        var channelsArea = new Border { IsHitTestVisible = false };
        Grid.SetRow(channelsArea, 1);
        Grid.SetRowSpan(channelsArea, 2);
        _main.Children.Add(channelsArea);
        _channelsBlock = channelsArea;
        _bgLayer.Child = _bgFade;
        // "Update" in the header: a ghost button with no plate when disabled (its text turns Muted instead).
        Styles.Add(new Avalonia.Styling.Style(x => x.OfType<Button>().Class("plain").Class(":disabled").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
        {
            Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Brushes.Transparent) },
        });
        ActualThemeVariantChanged += (_, _) => { _bgKey = "\0"; Update(); }; // the fade is in the theme's Bg: built again
        SizeChanged += (_, _) => Layout();
        this[!BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        return new Panel { ClipToBounds = true, Children = { _bgLayer, _main } };
    }

    private StackPanel SideColumn(Thumb thumb, TextBlock label, string icon, bool iconFirst)
    {
        var mark = new LineIcon { Size = 16, VerticalAlignment = VerticalAlignment.Center };
        mark[!LineIcon.DataProperty] = this.GetResourceObservable(icon).ToBinding();
        mark[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        if (iconFirst) row.Children.AddRange([mark, label]); else row.Children.AddRange([label, mark]);
        return new StackPanel { Background = Brushes.Transparent, Children = { thumb, row } };
    }

    /// <summary>Texts; once the view is in the shell (the resources are found then).</summary>
    internal void Init()
    {
        _prevLabel.Text = T.Get("player.prev");
        _nextLabel.Text = T.Get("player.next");
        _signIn.Content = T.Get("home.signin");
        Avalonia.Automation.AutomationProperties.SetName(_prevColumn, T.Get("player.prevName"));
        Avalonia.Automation.AutomationProperties.SetName(_nextColumn, T.Get("player.nextName"));
        Layout();
        Update();
        _ = FetchAvatarsAsync();
    }

    // The rows' avatar holders by channel (the newest row of each), for a photo that arrives after the row was made.
    private readonly Dictionary<string, Border> _avatarHolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _avatarsCts = new();
    private DateTimeOffset? _avatarsSync;

    /// <summary>
    /// The channels' photos: the home page asks for them itself (rc.9 showed only those whose page had been opened), one
    /// after another, a new version once per photo (the engine keeps them in avatars\). Again after each sync.
    /// </summary>
    private async Task FetchAvatarsAsync()
    {
        if (_fetchingAvatars) return;
        _fetchingAvatars = true;
        try { await FetchAvatarsOnceAsync(); }
        finally { _fetchingAvatars = false; }
    }

    private bool _fetchingAvatars;

    private async Task FetchAvatarsOnceAsync()
    {
        var token = _avatarsCts.Token;
        foreach (var channel in _app.Engine.Settings.AllChannels.ToList())
        {
            if (token.IsCancellationRequested || _closed) return;
            try
            {
                var path = await _app.Engine.GetAvatarAsync(channel, token);
                if (path is null || _closed || !_avatarHolders.TryGetValue(channel, out var holder)) continue;
                if (_avatars.TryGetValue(channel, out var known) && known.File == path && holder.Child is Image) continue;
                await LoadAvatarAsync(channel, holder, path);
            }
            catch (OperationCanceledException) { return; }
            catch (FloodWaitException) { return; }
            catch (GalleryUnavailableException) { return; }
            catch (Exception ex) when (ex is IOException or TimeoutException) { AppLog.Warn($"Channel avatars not loaded ({ex.GetType().Name})."); return; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Channel avatar not loaded ({ex.GetType().Name})."); }
        }
    }

    /// <summary>Sizes by the screen's width (П1: 360 → 184×327 / 64×114 / 12; 412 → 216×384 / 72×128 / 14).</summary>
    private void Layout()
    {
        var wide = Bounds.Width >= 400;
        var (cwMax, swMax) = wide ? (216.0, 72.0) : (184.0, 64.0);
        // rc.10 (Д8г): the scene from the height too, so that a whole channel row and the edge of the next stay in sight:
        // what stays put = bar 56 + banners (+12 each) + count 40 + the zone's bottom 12 + the "Channels" header 56.
        var cw = cwMax;
        if (Bounds.Height > 0)
        {
            var h = Bounds.Height - _inset - _bottomInset;
            var banners = (_updateBanner.IsVisible ? _updateBanner.Bounds.Height + 12 : 0) + (_banner.IsVisible ? _banner.Bounds.Height + 12 : 0);
            var fixedPart = 56 + banners + 40 + 12 + 56;
            cw = Math.Clamp(Math.Floor((h - fixedPart - 100) * 9 / 16), 112, cwMax);
        }
        var sw = Math.Round(swMax * cw / cwMax);
        if (Math.Abs(cw - _sceneWidth) < 0.5 && Math.Abs(sw - _sideWidth) < 0.5) return;
        _sceneWidth = cw;
        _sideWidth = sw;
        _current.Size(cw, Math.Round(cw * 16 / 9), 16);
        _prev.Size(sw, Math.Round(sw * 16 / 9), 10);
        _next.Size(sw, Math.Round(sw * 16 / 9), 10);
        var gap = wide ? 14 : 12;
        _prevColumn.Margin = new Thickness(0, 0, gap, 0);
        _nextColumn.Margin = new Thickness(gap, 0, 0, 0);
        // The pause: 56 (icon 24) from 150 up, 48 (20) below; the eye-off right of it, or top right when narrow (< 176).
        var small = cw < 150;
        _playButton.Width = _playButton.Height = small ? 48 : 56;
        _playButton.CornerRadius = new CornerRadius(small ? 24 : 28);
        _playIcon.Size = small ? 20 : 24;
        if (cw < 176)
        {
            _hide.HorizontalAlignment = HorizontalAlignment.Right;
            _hide.VerticalAlignment = VerticalAlignment.Top;
            _hide.Margin = new Thickness(0, 4, 4, 0);
            _hideCircle.Width = _hideCircle.Height = 36;
            _hideCircle.CornerRadius = new CornerRadius(18);
        }
        else
        {
            _hide.HorizontalAlignment = HorizontalAlignment.Right;
            _hide.VerticalAlignment = VerticalAlignment.Bottom;
            _hide.Margin = new Thickness(0, 0, 4, 14 + _playButton.Height / 2 - 24); // its centre on the pause's centre
            _hideCircle.Width = _hideCircle.Height = 40;
            _hideCircle.CornerRadius = new CornerRadius(20);
        }
    }

    private double _sceneWidth, _sideWidth;

    private async Task RunAsync(Func<Task<bool>> action)
    {
        if (_busy) return;
        _busy = true; // a double tap must not queue two changes
        Update();
        // rc.10 (Д8б, п.13): the system setting the wallpaper is the slow part; "Setting…" on the current picture when it
        // takes over 150 ms, kept 400 ms at least (no blink); its duration goes to the log (numbers only).
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var shownAt = TimeSpan.Zero;
        var gen = ++_settingGen;
        _ = Task.Delay(SettingDelay).ContinueWith(_ =>
        {
            if (gen != _settingGen || !_busy) return;
            shownAt = watch.Elapsed;
            ShowSetting(true);
        }, TaskScheduler.FromCurrentSynchronizationContext());
        try { await action(); }
        catch (Exception ex) { AppLog.Warn($"Player action failed ({ex.GetType().Name})."); }
        finally
        {
            var took = watch.ElapsedMilliseconds;
            if (_settingShown)
            {
                var left = SettingMinShown - (watch.Elapsed - shownAt);
                if (left > TimeSpan.Zero) await Task.Delay(left);
            }
            _settingGen++;
            AppLog.Info($"Player change: {took} ms.");
            ShowSetting(false);
            _busy = false;
            Update();
        }
    }

    internal static TimeSpan SettingDelay { get; set; } = TimeSpan.FromMilliseconds(150);
    internal static TimeSpan SettingMinShown { get; set; } = TimeSpan.FromMilliseconds(400);
    private int _settingGen;
    private bool _settingShown;

    /// <summary>"Setting…" (26e): a dark veil on the current picture, a pill with a spinner; the pause and eye-off hidden.</summary>
    private void ShowSetting(bool on)
    {
        if (_closed) return;
        _settingShown = on;
        _settingVeil.IsVisible = on;
        _settingPillIcon.Classes.Set("spin", on && !Motion.Off);
        _playButton.IsVisible = !on && (_current.Image is not null);
        _hide.IsVisible = !on && _current.Image is not null && !_notSet;
        _prevColumn.Opacity = _nextColumn.Opacity = on ? 0.45 : 1;
        Avalonia.Automation.AutomationProperties.SetName(_current, on ? T.Get("player.settingName") : T.Get(_app.Engine.IsPaused ? "player.play" : "player.pause"));
    }

    /// <summary>Renders: "Setting…" on (26e) / off.</summary>
    internal void SettingForRenders(bool on) => ShowSetting(on);

    /// <summary>Renders: the pictures as in the middle of a swipe of <paramref name="dx"/> (26b).</summary>
    internal void SwipeForRenders(double dx) { if (dx == 0) ResetSwipe(); else DrawSwipe(dx, true); }

    /// <summary>Tests: "Setting…" is shown.</summary>
    internal bool SettingForTests => _settingShown;

    private async Task RunAsync(Func<Task> action, bool busy)
    {
        try { await action(); }
        catch (Exception ex) { AppLog.Warn($"Home action failed ({ex.GetType().Name})."); }
        finally { Update(); }
        _ = busy;
    }

    private bool _notSet;

    private void TogglePause()
    {
        if (_notSet) return;
        if (PausedForTests is { } p) { PausedForTests = !p; Update(); return; }
        if (_app.Engine.IsPaused) _app.Engine.Play(); else _app.Engine.Pause();
        Update();
    }

    // ---- rc.10 (Д8б): a swipe over the stage = Back / Next, the picture it goes to grows to the current place ----

    private Grid _stage = null!;
    private readonly TranslateTransform _stageShift = new();
    private Point? _swipeStart;
    private bool _swiping;
    private double _swipeDx, _swipeV;
    private long _swipeLastTicks;
    private double _swipeLastX;
    private Avalonia.Threading.DispatcherTimer? _swipeAnim;

    /// <summary>Tests: a swipe is being dragged (the pictures follow the finger).</summary>
    internal bool SwipingForTests => _swiping;

    private void InitSwipe(Grid stage)
    {
        _stage = stage;
        stage.Background = Brushes.Transparent; // the gaps between the pictures take the finger too
        stage.RenderTransform = _stageShift;
        stage.AddHandler(PointerPressedEvent, (_, e) =>
        {
            FinishSwipeAnimation();
            _swipeStart = e.GetPosition(this);
            _swiping = false;
            _swipeDx = _swipeV = 0;
            _swipeLastTicks = Environment.TickCount64;
            _swipeLastX = _swipeStart.Value.X;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (_swipeStart is not { } start) return;
            var pos = e.GetPosition(this);
            var d = pos - start;
            if (!_swiping)
            {
                // Horizontal once |dx| > 8 and |dx| > 1.5 |dy|; before that nothing moves.
                if (Math.Abs(d.X) <= MoveSlop || Math.Abs(d.X) <= 1.5 * Math.Abs(d.Y)) return;
                _swiping = true;
                _press?.Cancel(); // no tap, no long press
            }
            var now = Environment.TickCount64;
            if (now > _swipeLastTicks) _swipeV = (pos.X - _swipeLastX) / (now - _swipeLastTicks) * 1000; // dp/s
            _swipeLastTicks = now;
            _swipeLastX = pos.X;
            _swipeDx = d.X;
            if (!Motion.Off) DrawSwipe(_swipeDx, CanSwipe(_swipeDx < 0));
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, _) => EndSwipe(), Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => { if (_swiping) EndSwipe(); }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>The distance between the current picture's centre and a side one's.</summary>
    private double SwipeDistance => _sceneWidth / 2 + (_stage.Bounds.Width >= 0 && Bounds.Width >= 400 ? 14 : 12) + _sideWidth / 2;

    /// <summary>A swipe towards <paramref name="next"/> can change the picture now (else it is a spring).</summary>
    private bool CanSwipe(bool next) =>
        !_busy && !_settingShown && !_notSet && (next ? _nextColumn.IsEnabled : _prevColumn.IsEnabled);

    private void DrawSwipe(double dx, bool can)
    {
        var next = dx < 0;
        var d = Math.Max(1, SwipeDistance);
        if (!can)
        {
            // A direction that cannot go: the whole stage gives a little (dx × 0.25, at most 16), sizes stay.
            _stageShift.X = Math.Clamp(dx * 0.25, -16, 16);
            ResetSwipeScales();
            return;
        }
        var p = Math.Min(1, Math.Abs(dx) / d);
        _stageShift.X = Math.Clamp(dx, -d, d);
        var target = next ? _next : _prev;
        var other = next ? _prevColumn : _nextColumn;
        var grow = _sideWidth > 0 ? _sceneWidth / _sideWidth : 1;
        target.RenderTransformOrigin = RelativePoint.Center;
        target.RenderTransform = new ScaleTransform(1 + p * (grow - 1), 1 + p * (grow - 1));
        _current.RenderTransformOrigin = RelativePoint.Center;
        _current.RenderTransform = new ScaleTransform(1 - p * (1 - 1 / grow), 1 - p * (1 - 1 / grow));
        other.Opacity = 1 - p;
        _prevLabel.Opacity = _nextLabel.Opacity = _playButton.Opacity = _hide.Opacity = Math.Max(0, 1 - 2 * p);
    }

    private void ResetSwipeScales()
    {
        _prev.RenderTransform = _next.RenderTransform = _current.RenderTransform = null;
        _prevColumn.Opacity = _nextColumn.Opacity = _settingShown ? 0.45 : 1;
        _prevLabel.Opacity = _nextLabel.Opacity = _playButton.Opacity = _hide.Opacity = 1;
    }

    /// <summary>Thresholds: 0.35 of the distance, or a fling of 500 dp/s over 12 dp the same way.</summary>
    private void EndSwipe()
    {
        var start = _swipeStart;
        _swipeStart = null;
        if (!_swiping || start is null) return;
        _swiping = false;
        var dx = _swipeDx;
        var next = dx < 0;
        var d = Math.Max(1, SwipeDistance);
        var p = Math.Min(1, Math.Abs(dx) / d);
        var fling = Math.Abs(_swipeV) >= 500 && Math.Abs(dx) >= 12 && Math.Sign(_swipeV) == Math.Sign(dx);
        var go = CanSwipe(next) && (p >= 0.35 || fling);
        if (Motion.Off)
        {
            ResetSwipe();
            if (go) _ = RunAsync(next ? _app.Engine.NextAsync : _app.Engine.PreviousAsync);
            return;
        }
        if (go)
        {
            // The change happens at the release; the pictures finish their way (250 × (1 − p) ms, 120 at least).
            _ = RunAsync(next ? _app.Engine.NextAsync : _app.Engine.PreviousAsync);
            AnimateSwipe(dx, Math.Sign(dx) * d, Math.Max(120, 250 * (1 - p)), can: true, ResetSwipe);
        }
        else AnimateSwipe(dx, 0, 200, can: CanSwipe(next), ResetSwipe);
    }

    private void ResetSwipe()
    {
        FinishSwipeAnimation(run: false);
        _stageShift.X = 0;
        ResetSwipeScales();
    }

    private Action? _swipeDone;

    private void AnimateSwipe(double from, double to, double ms, bool can, Action done)
    {
        FinishSwipeAnimation();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var total = Motion.Ms(ms).TotalMilliseconds;
        _swipeDone = done;
        _swipeAnim = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _swipeAnim.Tick += (_, _) =>
        {
            var t = total <= 0 ? 1 : Math.Min(1, watch.Elapsed.TotalMilliseconds / total);
            var eased = 1 - Math.Pow(1 - t, 3); // close to cubic-bezier(0.2, 0, 0, 1)
            DrawSwipe(from + (to - from) * eased, can);
            if (t >= 1) FinishSwipeAnimation();
        };
        _swipeAnim.Start();
    }

    /// <summary>A running animation ends at once (a new finger, the page closing); its end action runs.</summary>
    private void FinishSwipeAnimation(bool run = true)
    {
        if (_swipeAnim is null) return;
        _swipeAnim.Stop();
        _swipeAnim = null;
        var done = _swipeDone;
        _swipeDone = null;
        if (run) done?.Invoke();
    }

    // ---- gestures ----

    private sealed class Press
    {
        public Point Start;
        public CancellationTokenSource Hold = new();
        public bool Held, Cancelled;
        public void Cancel() { Cancelled = true; Hold.Cancel(); }
    }

    // The press now on a thumbnail (one at a time). Moves are watched on the whole page, handled ones too, so a scroll
    // that starts on a thumbnail always cancels its tap and its long press.
    private Press? _press;
    private bool _movesWatched;


    /// <summary>Tests: the current press (null: none) and whether it was cancelled by a move.</summary>
    internal (bool Any, bool Cancelled, bool Held) PressForTests => (_press is not null, _press?.Cancelled == true, _press?.Held == true);

    private void Gestures(Control target, Func<Task> tap, Func<ChannelImage?> picture)
    {
        if (!_movesWatched)
        {
            _movesWatched = true;
            AddHandler(PointerMovedEvent, (_, e) =>
            {
                if (_press is not { } p) return;
                var d = e.GetPosition(this) - p.Start;
                if (Math.Abs(d.X) > MoveSlop || Math.Abs(d.Y) > MoveSlop) p.Cancel();
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        }
        Press? press = null;
        target.PointerPressed += (_, e) =>
        {
            if (!target.IsEnabled || !e.GetCurrentPoint(target).Properties.IsLeftButtonPressed) return;
            press?.Cancel();
            _press?.Cancel();
            var p = new Press { Start = e.GetPosition(this) };
            press = p;
            _press = p;
            e.Pointer.Capture(target); // the moves and the release come here even off the thumbnail
            var token = p.Hold.Token;
            _ = Task.Delay(HoldTime, token).ContinueWith(_ =>
            {
                if (p.Cancelled || press != p) return;
                p.Held = true;
                if (picture() is { } image) ViewRequested?.Invoke(image);
            }, token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.FromCurrentSynchronizationContext());
        };
        target.PointerMoved += (_, e) =>
        {
            if (press is not { } p) return;
            var d = e.GetPosition(this) - p.Start;
            if (Math.Abs(d.X) > MoveSlop || Math.Abs(d.Y) > MoveSlop) p.Cancel();
        };
        target.PointerReleased += async (_, _) =>
        {
            if (press is not { } p) return;
            press = null;
            if (_press == p) _press = null;
            var wasTap = !p.Held && !p.Cancelled;
            p.Cancel();
            if (wasTap) await tap();
        };
        target.PointerCaptureLost += (_, _) => { press?.Cancel(); press = null; };
    }

    /// <summary>A long press opens the whole-screen view (П1: 500 ms); a move over 8 is a scroll, not a tap.</summary>
    internal TimeSpan HoldTime { get; set; } = TimeSpan.FromMilliseconds(500);
    private const double MoveSlop = 8;

    // ---- state ----

    /// <summary>rc.10 (Д8з): what each tip of the tour points at — the stage, the current picture, the channels, the gear.</summary>
    internal Control TourTarget(int step, Control? gear) => step switch
    {
        0 => _stage,
        1 => _current,
        2 => _channelsBlock,
        _ => gear ?? (Control)_hero,
    };

    /// <summary>The engine's status changed, or a change / save happened (UI thread).</summary>
    internal void Update()
    {
        var engine = _app.Engine;
        // rc.12 (Д9е): the current one is laid out as the wallpaper will be (the screen's proportions, the chosen way).
        if (TopLevel.GetTopLevel(this)?.ClientSize is { Width: > 1, Height: > 1 } screen) Thumb.ScreenAspect = Math.Max(screen.Height, screen.Width) / Math.Min(screen.Height, screen.Width);
        _current.Placement = engine.Settings.Fit is WallpaperFit.Fit or WallpaperFit.Stretch ? engine.Settings.Fit : WallpaperFit.Fill;
        _current.ApplyPlacement();
        var st = StatusForTests ?? engine.Status;
        var sync = SyncForTests ?? _app.Sync.Shown;
        var paused = PausedForTests ?? engine.IsPaused;
        var ours = OursForTests ?? engine.CurrentIsOnScreen();
        var notSet = st.State != EngineState.Login && (NotSetForTests ?? (engine.AwaitingFirstChoice && st.CurrentKey is null));
        var external = !notSet && !ours && st.CurrentKey is not null && (OursForTests is not null || SomeoneElsesWallpaper());
        var first = !notSet && st.CurrentKey is null && st.ImageCount == 0 && sync;      // 19e
        // 19q; rc.10 (26k): also when every channel gives nothing by its settings — the picture on the phone stays, but
        // the player shows the empty state (no pause, no eye-off, no "Next at").
        var zeroAll = StatusForTests is null && !notSet && st.ImageCount == 0 && !sync && ZeroBySettings();
        var empty = !notSet && (st.CurrentKey is null || zeroAll) && st.ImageCount == 0 && !sync;

        RefreshUpdateBanner();
        RefreshBanner(st, sync);

        // Count row: the total; "Next at" or "Paused" when an automatic change will come.
        _total.Text = T.Get("player.total", ("n", st.ImageCount));
        var nextAt = NextAtForTests ?? engine.NextChangeShownAt;
        if (nextAt is { } at && at < DateTimeOffset.UtcNow && NextAtForTests is null) nextAt = null; // a late job: no time in the past
        var showRight = !first && !empty && !notSet && st.ImageCount >= 2 && (paused || nextAt is not null);
        _right.IsVisible = showRight;
        _rightIcon.Data = Geo(paused ? "Icon.pause" : "Icon.clock");
        _rightIcon.Foreground = Res("Text");
        _rightText.Text = paused ? T.Get("player.paused") : nextAt is { } t ? T.Get("player.nextAt", ("time", t.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))) : "";

        // The three pictures.
        var current = ThumbsForTests is null ? engine.Current : null;
        var prev = ThumbsForTests is null ? engine.PeekPrevious() : null;
        var next = ThumbsForTests is null ? engine.PeekNext() : null;
        var (prevPath, curPath, nextPath) = ThumbsForTests
            ?? (prev is null ? null : engine.PathOf(prev), current is null || !ours ? null : engine.PathOf(current), next is null ? null : engine.PathOf(next));
        if (zeroAll) (prevPath, curPath, nextPath) = (null, null, null);
        // rc.13: the next and the previous wallpaper are made ready for the screen while the player is open; the small
        // copies of the rest of the mix are made one at a time meanwhile.
        if (ThumbsForTests is null && !_closed && AppForeground.IsOn) // review: nothing ahead while the app is in the background
        {
            engine.PrepareAround();
            // The sweep again only when the mix changed or the app came back (review: not a scan of the mix per Update).
            var mixKey = $"{st.ImageCount}|{st.LastSync?.UtcTicks}|{_foregroundTurns}";
            if (_sweepTask is not { IsCompleted: false } && mixKey != _sweepKey)
            {
                _sweepKey = mixKey;
                _sweep ??= new CancellationTokenSource();
                _sweepTask = SmallCopies.SweepAsync(engine.MixPaths(), _sweep.Token); // ends in the background; starts again here
            }
        }
        var curShown = curPath is not null && !external;

        _current.Show(curShown ? curPath : null, current, Placeholder(notSet, external, first, empty, st),
            notSet ? "Icon.image" : external ? "Icon.info" : empty ? (AllOff() ? "Icon.power" : "Icon.images") : "Icon.loader");
        _prev.Show(prevPath, prev, prevPath is null ? (st.CurrentKey is null || zeroAll ? "" : T.Get("player.start")) : null);
        _next.Show(nextPath, next, nextPath is null ? (st.ImageCount > 0 && !first && !empty ? T.Get("player.noNext") : "") : null);
        var people = !notSet && !first && !empty;
        _prevColumn.IsEnabled = people && prevPath is not null && !_busy && !_prev.Preparing;
        _nextColumn.IsEnabled = people && nextPath is not null && !_busy && !_next.Preparing;
        // 26d: a side still being prepared says so in place of "Back" / "Next".
        _prevLabel.Text = T.Get(_prev.Preparing ? "player.preparing" : "player.prev");
        _nextLabel.Text = T.Get(_next.Preparing ? "player.preparing" : "player.next");
        Avalonia.Automation.AutomationProperties.SetName(_prevColumn, T.Get(_prev.Preparing ? "player.preparingPrev" : "player.prevName"));
        Avalonia.Automation.AutomationProperties.SetName(_nextColumn, T.Get(_next.Preparing ? "player.preparingNext" : "player.nextName"));
        _prevColumn.Opacity = _prevColumn.IsEnabled || _busy ? 1 : 0.45;
        _nextColumn.Opacity = _nextColumn.IsEnabled || _busy ? 1 : 0.45;
        _current.IsEnabled = people && (curShown || external) || notSet; // 19f: its "Set wallpaper" works, a tap does nothing
        _notSet = notSet;

        // П11.4: the first sync counts over all channels ("3 of 10") under the placeholder's text.
        if (first)
        {
            var progress = StatusForTests is null ? _app.Engine.SyncProgress.Values.ToList() : (ProgressForTests?.Values.ToList() ?? []);
            var loading = progress.Where(p => p.Step is SyncStep.Loading or SyncStep.Done).ToList();
            _current.FirstProgress(loading.Sum(p => p.Step == SyncStep.Done ? p.Total : p.Done), loading.Sum(p => p.Total), loading.Sum(p => p.Current));
        }
        else _current.FirstProgress(0, 0, 0);

        // Pause / play: an Accent circle with "play" while paused, else a dark one with "pause".
        _playButton.IsVisible = (curShown || external) && !_settingShown;
        _playButton.Background = paused ? Res("Accent") : new SolidColorBrush(Color.FromArgb(140, 0x14, 0x12, 0x10));
        _playIcon.Data = Geo(paused ? "Icon.play" : "Icon.pause");
        _playIcon.Foreground = paused ? Res("OnAccent") : Brushes.White;
        Avalonia.Automation.AutomationProperties.SetName(_current, T.Get(paused ? "player.play" : "player.pause"));
        // rc.10 (Д8ґ): "Paused" only in the count row (no chip on the picture). The eye-off only on a real picture.
        _hide.IsVisible = people && curShown && !_settingShown;
        _hide.IsEnabled = people && curShown && !_busy;
        _setNow.IsVisible = notSet;
        _setNow.IsEnabled = NotSetForTests is not null || engine.FirstCandidate is not null;

        // The hero's background: the current wallpaper, blurred (a 32 px decode stretched), fading into the page.
        SetBackground(curShown ? curPath : null);

        // A sync that ended may have learned a new photo version: ask for the photos again.
        if (StatusForTests is null && st.LastSync is { } done && done != _avatarsSync && _avatarHolders.Count > 0)
        {
            _avatarsSync = done;
            _ = FetchAvatarsAsync();
        }

        // Channels: the header's status and "Update"; the rows.
        _chSpinner.IsVisible = sync;
        _chStatus.Text = sync ? SyncHeader(StatusForTests is null ? _app.Engine.SyncProgress : ProgressForTests ?? new Dictionary<string, ChannelSync>())
            : st.LastSync is { } ls ? T.Get("set.statusTime", ("time", T.Time(ls))) : "";
        _chStatus[!TextBlock.ForegroundProperty] = this.GetResourceObservable(sync ? "Text" : "Muted").ToBinding();
        // Off only for a reason the page shows: the sync indicator, or a banner (offline, sign-in, FLOOD).
        _refresh.IsEnabled = st.State is EngineState.Ok or EngineState.Empty or EngineState.Sync && !sync;
        var refreshBrush = _refresh.IsEnabled ? "Accent" : "Muted";
        _refreshIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(refreshBrush).ToBinding();
        _refreshText[!TextBlock.ForegroundProperty] = this.GetResourceObservable(refreshBrush).ToBinding();
        UpdateRows(st);
        // A banner shown or gone changes the room for the scene (Д8г): after its layout.
        Avalonia.Threading.Dispatcher.UIThread.Post(Layout, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private string? Placeholder(bool notSet, bool external, bool first, bool empty, EngineStatus st) =>
        notSet ? T.Get("home.notSet")
        : external ? T.Get("home.external")
        : first ? T.Get("player.firstSync")
        : empty ? T.Get(AllOff() ? "player.emptyOff" : ZeroBySettings() ? "player.emptyNone" : "player.empty") // 27j / 26k / 19q
        : st.CurrentKey is null ? T.Get("player.firstSync") : null;

    private void RefreshUpdateBanner()
    {
        var updater = _app.Host.Updater;
        var version = BannerForTests ?? (updater is { BannerWanted: true } ? updater.Status.Version : null);
        _updateBanner.IsVisible = version is not null;
        if (version is null) return;
        _updateText.Text = T.Get("upd.banner", ("version", version));
        _updateOpenText.Text = T.Get("upd.open");
        Avalonia.Automation.AutomationProperties.SetName(_updateOpen, T.Get("upd.openName", ("version", version)));
        Avalonia.Automation.AutomationProperties.SetName(_updateDismiss, T.Get("upd.dismiss"));
        _updateOpen.Tag = version;
    }

    /// <summary>One banner, by priority: login > offline > flood > channels > waiting for Wi-Fi (П1).</summary>
    private void RefreshBanner(EngineStatus st, bool sync)
    {
        string? text = null, icon = null, soft = null, fg = null;
        var login = st.State == EngineState.Login;
        if (login) (text, icon, soft, fg) = (T.Get("tray.st.login"), "Icon.alert", "DangerSoft", "Danger");
        else if (st.State == EngineState.Offline) (text, icon, soft, fg) = (TrayController.StatusText(st, _app.Engine.Settings), "Icon.wifiOff", "WarnSoft", "Warn");
        else if (st.State == EngineState.Flood) (text, icon, soft, fg) = (TrayController.StatusText(st, _app.Engine.Settings), "Icon.pending", "WarnSoft", "Warn");
        else if (st.ChannelProblems.Count > 0 && st.ChannelCount > 1) (text, icon, soft, fg) = (TrayController.StatusText(st, _app.Engine.Settings), "Icon.warn", "WarnSoft", "Warn");
        else if (!sync && (WaitWifiForTests ?? _app.Engine.WaitingForUnmetered)) (text, icon, soft, fg) = (T.Get("home.waitWifi"), "Icon.wifi", "Surface", "Muted");
        _banner.IsVisible = text is not null;
        if (text is null) return;
        _bannerText.Text = text;
        _bannerIcon.Data = Geo(icon!);
        _bannerIcon.Foreground = Res(fg!);
        _banner.Background = Res(soft!);
        _banner.BorderBrush = soft == "Surface" ? Res("Border") : Brushes.Transparent;
        _bannerText.Foreground = Res(soft == "Surface" ? "Text" : fg!);
        _signIn.IsVisible = login;
        Avalonia.Automation.AutomationProperties.SetLiveSetting(_bannerText, login ? Avalonia.Automation.AutomationLiveSetting.Assertive : Avalonia.Automation.AutomationLiveSetting.Polite);
    }

    // ---- channels (rows; the buttons, the page and the add panel come with I4) ----

    private string _rowsKey = "";

    private void UpdateRows(EngineStatus st)
    {
        var s = _app.Engine.Settings;
        var counts = CountsForTests ?? (StatusForTests is null ? _app.Engine.CountsByChannel() : new Dictionary<string, int>());
        var key = string.Join("|", s.AllChannels.Select(c => $"{c}:{(counts.TryGetValue(c, out var n) ? n : 0)}:{s.RuleOf(c)}:{_app.Engine.TitleOf(c)}:{(st.ChannelProblems.TryGetValue(c, out var pr) ? pr.ToString() : "-")}")); // NotFound is the enum's 0
        if (key == _rowsKey) { UpdateRowProgress(SyncForTests ?? _app.Sync.Shown); return; }
        _rowsKey = key;
        foreach (var part in _rowParts.Values) StopRunning(part);
        _rowParts.Clear();
        _avatarHolders.Clear();
        _rows.Children.Clear();
        foreach (var channel in s.AllChannels)
        {
            if (_rows.Children.Count > 0)
            {
                var line = new Border { Height = 1 };
                line[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
                _rows.Children.Add(line);
            }
            _rows.Children.Add(Row(channel, counts.TryGetValue(channel, out var n) ? n : 0, s.RuleOf(channel), st.ChannelProblems.TryGetValue(channel, out var p) ? p : null));
        }
        var addLine = new Border { Height = 1 };
        addLine[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        _rows.Children.Add(addLine);
        _rows.Children.Add(AddRow());
        // Under the list: why "Add" or the trash is off (20h, 20g).
        // rc.12 (Д9б): no trash on the rows — "the last channel stays" is said on the channel's page now.
        _listNote.Text = s.AllChannels.Count >= TwpSettings.MaxChannels ? T.Get("set.channelsMax", ("n", TwpSettings.MaxChannels)) : "";
        _listNote.IsVisible = _listNote.Text.Length > 0;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => UpdateRowProgress(SyncForTests ?? _app.Sync.Shown), Avalonia.Threading.DispatcherPriority.Background);
    }

    private Control Row(string channel, int count, ChannelRule rule, ChannelProblem? problem)
    {
        var title = _app.Engine.TitleOf(channel);
        var avatar = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
        avatar[!Border.BackgroundProperty] = this.GetResourceObservable(problem is null ? "AccentSoft" : "DangerSoft").ToBinding();
        if (problem is not null) avatar.Child = Icon("Icon.alert", 20, "Danger", center: true);
        else
        {
            var letter = new TextBlock { Text = System.Globalization.StringInfo.GetNextTextElement(string.IsNullOrWhiteSpace(title) ? channel : title).ToUpperInvariant(), FontSize = 16, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            letter[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
            avatar.Child = letter;
            _avatarHolders[channel] = avatar;
            if (_app.Engine.StoredAvatar(channel) is { } file)
            {
                if (_avatars.TryGetValue(channel, out var known) && known.File == file) avatar.Child = new Image { Source = known.Bitmap, Stretch = Stretch.UniformToFill };
                else _ = LoadAvatarAsync(channel, avatar, file);
            }
        }
        var name = new TextBlock { Text = problem is null && !string.IsNullOrWhiteSpace(title) ? title : "@" + channel, FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
        var at = new TextBlock { Text = "@" + channel, FontSize = 12, LineHeight = 16, TextTrimming = TextTrimming.CharacterEllipsis };
        at[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var titled = problem is null && !string.IsNullOrWhiteSpace(title);
        at.IsVisible = titled;
        var n = new TextBlock { Text = (titled ? " · " : "") + T.Get("ch.count", ("n", count)), FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold };
        var second = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto") };
        at.MaxWidth = 150;
        Grid.SetColumn(n, 1);
        second.Children.AddRange([at, n]);
        var summary = new TextBlock { Text = problem switch
        {
            ChannelProblem.NotFound => T.Get("ch.notFound"),
            ChannelProblem.Protected => T.Get("ch.protected"),
            _ when rule.Off => T.Get("ch.sum.off"),          // rc.12 (Д9в)
            _ => Summary(rule, count),
        }, FontSize = 12, LineHeight = 16, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
        if (rule.Off && problem is null)
        {
            // 27i: a channel turned off — dimmed, but fully active (it opens its page).
            avatar.Opacity = 0.45;
            name[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        }
        summary[!TextBlock.ForegroundProperty] = this.GetResourceObservable(problem switch { ChannelProblem.NotFound => "Danger", ChannelProblem.Protected => "Warn", _ => "Muted" }).ToBinding();
        var texts = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Children = { name, second, summary } };
        // rc.12 (Д9б): no buttons on the row — a chevron; the whole row opens the channel's page ("Remove" is there).
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,24") };
        Grid.SetColumn(texts, 1);
        var chevron = Icon("Icon.right", 20, "Muted", center: true);
        chevron.Name = $"Open_{channel}";
        Grid.SetColumn(chevron, 2);
        grid.Children.AddRange([avatar, texts, chevron]);
        var row = new Button { Name = $"Channel_{channel}", Classes = { "channel-row" }, Content = grid, MinHeight = 76, Padding = new Thickness(14, 10, 10, 10), CornerRadius = default, BorderThickness = default, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        // "{title}, @{channel}: …"; a channel without a name — without "{title}, ".
        var rowName = T.Get("ch.rowName", ("title", titled ? title! : ""), ("channel", channel), ("n", count), ("mode", summary.Text ?? ""));
        Avalonia.Automation.AutomationProperties.SetName(row, titled ? rowName : rowName.TrimStart(',', ' '));
        row.Click += (_, _) => ChannelRequested?.Invoke(channel);
        // П11.3: a 3 px bar along the row's bottom edge while the channel syncs (determinate or running).
        var bar = new Border { Name = $"SyncBar_{channel}", Height = 3, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = new CornerRadius(0, 2, 2, 0), IsVisible = false, IsHitTestVisible = false };
        bar[!Border.BackgroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        var holder = new Panel { ClipToBounds = true, Children = { row, bar } };
        _rowParts[channel] = new RowParts(summary, summary.Text ?? "", problem is null ? "Muted" : problem == ChannelProblem.NotFound ? "Danger" : "Warn", bar, holder, problem is not null);
        return holder;
    }

    private sealed record RowParts(TextBlock Summary, string Text, string Brush, Border Bar, Panel Holder, bool Problem)
    {
        public CancellationTokenSource? Running { get; set; }
        public SyncStep? Shown { get; set; }
    }

    private readonly Dictionary<string, RowParts> _rowParts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>19h: "Updating… · 50 more downloading" while the rows load pictures.</summary>
    private static string SyncHeader(IReadOnlyDictionary<string, ChannelSync> progress)
    {
        var left = progress.Values.Where(p => p.Step == SyncStep.Loading).Sum(p => Math.Max(0, p.Total - p.Done));
        return T.Get("set.statusSync") + (left > 0 ? " · " + T.Get("player.loading", ("n", left)) : "");
    }

    /// <summary>П11.3: each row's third line and bar follow its step in the running sync (in place, no rebuild).</summary>
    private void UpdateRowProgress(bool syncing)
    {
        IReadOnlyDictionary<string, ChannelSync> progress = !syncing ? new Dictionary<string, ChannelSync>()
            : StatusForTests is null ? _app.Engine.SyncProgress : ProgressForTests ?? new Dictionary<string, ChannelSync>();
        if (_chSpinner.IsVisible) _chStatus.Text = SyncHeader(progress);
        foreach (var (channel, part) in _rowParts)
        {
            var step = part.Problem || !progress.TryGetValue(channel, out var p) ? null : p;
            var kind = step?.Step;
            if (kind is null or SyncStep.Done)
            {
                part.Summary.Text = part.Text;
                part.Summary.FontWeight = FontWeight.Normal;
                part.Summary[!TextBlock.ForegroundProperty] = this.GetResourceObservable(part.Brush).ToBinding();
                StopRunning(part);
                if (part.Shown == SyncStep.Loading && !Motion.Off)
                {
                    // Done: the bar reaches the end, stays 300 ms and fades in 300 ms.
                    Motion.WidthTo(part.Bar, part.Holder.Bounds.Width);
                    var bar = part.Bar;
                    _ = Task.Delay(Motion.Ms(500)).ContinueWith(_ => { bar.IsVisible = false; bar.Opacity = 1; }, TaskScheduler.FromCurrentSynchronizationContext());
                    bar.Transitions = [new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty, Duration = Motion.Ms(300), Delay = Motion.Ms(200) }];
                    bar.Opacity = 0;
                }
                else part.Bar.IsVisible = false;
                part.Shown = kind;
                continue;
            }
            part.Summary[!TextBlock.ForegroundProperty] = this.GetResourceObservable(kind == SyncStep.Loading ? "Text" : "Muted").ToBinding();
            part.Summary.FontWeight = kind == SyncStep.Loading ? FontWeight.Medium : FontWeight.Normal;
            part.Summary.Text = kind switch
            {
                SyncStep.Soon => T.Get("ch.syncSoon"),
                SyncStep.Checking => T.Get("ch.syncCheck"),
                _ => T.Get("ch.syncLoad", ("m", step!.Done), ("n", step.Total)),
            };
            var width = part.Holder.Bounds.Width;
            switch (kind)
            {
                case SyncStep.Soon:
                    StopRunning(part);
                    part.Bar.IsVisible = false;
                    break;
                case SyncStep.Checking:
                    part.Bar.IsVisible = !Motion.Off; // without motion: the text only
                    if (part.Running is null && !Motion.Off && width > 0) StartRunning(part, width);
                    break;
                default:
                    StopRunning(part);
                    part.Bar.IsVisible = true;
                    part.Bar.Margin = default;
                    part.Bar.CornerRadius = new CornerRadius(0, 2, 2, 0);
                    Motion.WidthTo(part.Bar, width * Math.Clamp((step!.Done + step.Current) / Math.Max(1, step.Total), 0, 1));
                    break;
            }
            Avalonia.Automation.AutomationProperties.SetName(part.Bar, part.Summary.Text);
            part.Shown = kind;
        }
    }

    /// <summary>The running bar of "Looking for new posts": a 30 % piece going left to right, 1200 ms, round and round.</summary>
    private static void StartRunning(RowParts part, double width)
    {
        var cts = part.Running = new CancellationTokenSource();
        part.Bar.Transitions = null;
        part.Bar.Width = width * 0.3;
        part.Bar.Margin = default;
        part.Bar.CornerRadius = new CornerRadius(2);
        part.Bar.RenderTransform = new TranslateTransform(); // moved by a render transform: it never leaves the row's layout
        var animation = new Avalonia.Animation.Animation
        {
            Duration = Motion.Ms(1200),
            Children =
            {
                // Inside the row from edge to edge (it never draws outside the row, nor the screen).
                new Avalonia.Animation.KeyFrame { Cue = new Avalonia.Animation.Cue(0), Setters = { new Avalonia.Styling.Setter(TranslateTransform.XProperty, 0.0) } },
                new Avalonia.Animation.KeyFrame { Cue = new Avalonia.Animation.Cue(1), Setters = { new Avalonia.Styling.Setter(TranslateTransform.XProperty, width * 0.7) } },
            },
        };
        // rc.11 (the owner's log): Avalonia 12 does not run a looping animation by RunAsync ("Looping animations must not
        // use the Run method" — the bar stood still and the error went to the log); one pass at a time, round and round.
        RunningTask = LoopAsync(animation, part.Bar, cts.Token);
    }

    /// <summary>The last running bar's loop (tests: it ends without an error once stopped).</summary>
    internal static Task? RunningTask { get; private set; }

    private static async Task LoopAsync(Avalonia.Animation.Animation animation, Control bar, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var pass = System.Diagnostics.Stopwatch.StartNew();
                await animation.RunAsync(bar, token);
                // A pass that ends at once (the bar off the screen, a clock that does not tick) does not spin the UI thread.
                if (pass.Elapsed < animation.Duration / 2) await Task.Delay(animation.Duration, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Warn($"Running bar stopped ({ex.GetType().Name})."); }
    }

    private static void StopRunning(RowParts part)
    {
        part.Running?.Cancel();
        part.Running = null;
        part.Bar.RenderTransform = null;
    }

    /// <summary>Renders: each channel's sync step as given.</summary>
    internal IReadOnlyDictionary<string, ChannelSync>? ProgressForTests { get; set; }

    private Button IconButton(string name, string icon, string brush, string automation, Action click)
    {
        var b = new Button { Name = name, Classes = { "ghost" }, Width = 44, Height = 44, Padding = default, VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = Icon(icon, 20, brush) };
        Avalonia.Automation.AutomationProperties.SetName(b, automation);
        b.Click += (_, e) => { e.Handled = true; click(); };
        return b;
    }

    /// <summary>The last row: "Add channel" (inactive at 10 channels, with the reason under the list).</summary>
    private Control AddRow()
    {
        var max = _app.Engine.Settings.AllChannels.Count >= TwpSettings.MaxChannels;
        var circle = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Child = Icon("Icon.plus", 20, max ? "Muted" : "Accent", center: true) };
        circle[!Border.BackgroundProperty] = this.GetResourceObservable(max ? "Surface2" : "AccentSoft").ToBinding();
        var text = new TextBlock { Text = T.Get("ch.add"), FontSize = 14, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        text[!TextBlock.ForegroundProperty] = this.GetResourceObservable(max ? "Muted" : "Accent").ToBinding();
        var row = new Button { Name = "AddChannel", MinHeight = 60, Padding = new Thickness(14, 10), CornerRadius = default, BorderThickness = default, Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, IsEnabled = !max,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { circle, text } } };
        row.Click += (_, _) => AddRequested?.Invoke();
        return row;
    }

    /// <summary>26k: the mix is empty because of the channels' own settings ("Selected" with no tick, "By word" with none).</summary>
    /// <summary>27j: every channel is turned off.</summary>
    private bool AllOff()
    {
        var s = _app.Engine.Settings;
        return s.AllChannels.Count > 0 && s.AllChannels.All(c => s.RuleOf(c).Off);
    }

    private bool ZeroBySettings()
    {
        var s = _app.Engine.Settings;
        return s.AllChannels.Any(c => s.RuleOf(c) is var r
            && (r.Off || r.Mode == SourceMode.Posts && _app.Engine.PickedCountIn(c) == 0 || r.Mode == SourceMode.Keywords && KeywordMatcher.Parse(r.Keywords).Count == 0));
    }

    private string Summary(ChannelRule rule, int count)
    {
        string Orient(ImageOrientation o) => T.Get(o switch { ImageOrientation.Landscape => "ch.orient.land", ImageOrientation.Portrait => "ch.orient.port", _ => "ch.orient.all" });
        return rule.Mode switch
        {
            // rc.10 (Д8е): a channel that gives nothing by its own settings says why.
            SourceMode.Posts when _app.Engine.PickedCountIn(rule.Channel) == 0 => T.Get("ch.sum.pickedNone"),
            SourceMode.Posts => T.Get("ch.sum.picked", ("n", count)),
            SourceMode.Keywords when KeywordMatcher.Parse(rule.Keywords).Count == 0 => T.Get("ch.sum.wordNone"),
            SourceMode.Keywords => T.Get("ch.sum.word", ("word", rule.Keywords), ("orient", Orient(rule.KeywordOrientation))),
            _ => T.Get("ch.sum.new", ("n", rule.LatestCount), ("orient", Orient(rule.LatestOrientation))),
        };
    }

    /// <summary>A channel's photo, decoded once and kept for the page's life (the rows are rebuilt often during a sync).</summary>
    private async Task LoadAvatarAsync(string channel, Border avatar, string file)
    {
        try
        {
            var bitmap = await Task.Run(() => { using var fs = File.OpenRead(file); return Bitmap.DecodeToWidth(fs, 80); });
            if (_closed) { bitmap.Dispose(); return; }
            if (_avatars.TryGetValue(channel, out var known))
            {
                if (known.File == file)
                {
                    // Another load of the same photo got here first: keep that one (rows may show it already).
                    bitmap.Dispose();
                    avatar.Child = new Image { Source = known.Bitmap, Stretch = Stretch.UniformToFill };
                    return;
                }
                _retiredAvatars.Add(known.Bitmap); // a new photo: the old one is freed with the page, not under a row showing it
            }
            _avatars[channel] = (file, bitmap);
            avatar.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Avatar not shown ({ex.GetType().Name})."); }
    }

    private CancellationTokenSource? _sweep;
    private Task? _sweepTask;
    private string? _sweepKey;
    private int _foregroundTurns;

    /// <summary>
    /// The app back on screen: the player catches up — the next and previous made ready again, the sweep goes on.
    /// </summary>
    private void OnForeground(bool on) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (_closed || VisualRoot is null) return; // a page no longer shown (made again for a new language) stays quiet
        if (!on) return; // nothing is dropped on a short pause (review): a change in the background trims instead
        _foregroundTurns++;
        _app.Engine.ForgetPrepared(); // back: what was made ready is checked (and made) again
        Update();
    });

    /// <summary>Tests: originals the player decoded itself (no small copy could be made).</summary>
    internal static int OriginalOpensForTests;

    private static void CountOriginal(string source, string original)
    {
        if (string.Equals(source, original, StringComparison.Ordinal)) Interlocked.Increment(ref OriginalOpensForTests);
    }

    /// <summary>The page is gone (sign-out, a new language): its pictures are freed, not left to the finalizer.</summary>
    internal void OnClosed()
    {
        _closed = true;
        _sweep?.Cancel();
        AppForeground.Changed -= OnForeground;
        _avatarsCts.Cancel();
        _swipeAnim?.Stop();
        _bgLayer.Background = null;
        foreach (var part in _rowParts.Values) StopRunning(part); // the endless "Looking for new posts" bars
        _markImage.Source = null;
        _mark?.Dispose();
        _mark = null;
        _prev.Release(); _current.Release(); _next.Release();
        _heroBitmap?.Dispose();
        _heroBitmap = null;
        foreach (var (_, b) in _avatars.Values) b.Dispose();
        _avatars.Clear();
        foreach (var b in _retiredAvatars) b.Dispose();
        _retiredAvatars.Clear();
    }

    // ---- pictures ----

    private void SetBackground(string? path)
    {
        if (path == _bgKey) return;
        _bgWasEmpty = _bgKey is null;
        _bgKey = path;
        _bgLayer.Background = null;
        _heroBitmap?.Dispose();
        _heroBitmap = null;
        _bgFade.Background = Fade(path is not null);
        if (path is null) return;
        var gen = ++_bgGen;
        // rc.13: from the small copy (the original only to make it, once).
        _ = Task.Run(async () => { var src = await SmallCopies.SourceAsync(path); CountOriginal(src, path); using var fs = File.OpenRead(src); return Bitmap.DecodeToWidth(fs, 32); }).ContinueWith(t =>
        {
            if (t.Exception is { } ex) { AppLog.Warn($"Background not shown ({ex.InnerException?.GetType().Name})."); return; }
            if (gen != _bgGen || _closed) { t.Result.Dispose(); return; }
            _heroBitmap?.Dispose();
            _heroBitmap = t.Result;
            // A 32 px picture stretched (bilinear) is the blur (П1: no BlurEffect).
            var brush = new ImageBrush(t.Result) { Stretch = Stretch.UniformToFill };
            if (!Motion.Off && _bgWasEmpty)
            {
                brush.Opacity = 0;
                brush.Transitions = [new Avalonia.Animation.DoubleTransition { Property = Brush.OpacityProperty, Duration = Motion.Ms(600) }];
                Avalonia.Threading.Dispatcher.UIThread.Post(() => brush.Opacity = 1, Avalonia.Threading.DispatcherPriority.Render);
            }
            _bgLayer.Background = brush;
            RenderOptions.SetBitmapInterpolationMode(_bgLayer, BitmapInterpolationMode.LowQuality);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>The page's background over the blurred picture: 80 % at the top, 82 % at 72 % of the height, 100 % at the bottom.</summary>
    private IBrush Fade(bool picture)
    {
        var bg = Res("Bg") is ISolidColorBrush b ? b.Color : Colors.Black;
        if (!picture) return new SolidColorBrush(bg);
        Color A(double a) => Color.FromArgb((byte)(a * 255), bg.R, bg.G, bg.B);
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(A(0.80), 0), new GradientStop(A(0.82), 0.72), new GradientStop(A(1), 1) },
        };
    }

    private bool SomeoneElsesWallpaper()
    {
        try { return _app.Host.Wallpaper.CurrentPath() is { } p && !string.Equals(Path.GetFileName(p), _app.Engine.Current?.CacheFileName, StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    private Geometry? Geo(string key) => this.TryFindResource(key, out var g) && g is Geometry geometry ? geometry : null;

    private IBrush Res(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Transparent;

    private LineIcon Icon(string key, double size, string? brush, bool center = false)
    {
        var icon = new LineIcon { Size = size, VerticalAlignment = VerticalAlignment.Center };
        if (center) icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon[!LineIcon.DataProperty] = this.GetResourceObservable(key).ToBinding();
        if (brush is not null) icon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
        else icon.Foreground = null;
        return icon;
    }

    /// <summary>One thumbnail of the stage: the picture (UniformToFill, rounded, a shadow) or a placeholder.</summary>
    private sealed class Thumb : Border
    {
        private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
        // rc.12 (Д9е): "Fit" — the bands are the same picture, blurred and darkened 40 %.
        private readonly Image _backdrop = new() { Name = "FitBackdrop", Stretch = Stretch.UniformToFill, IsVisible = false, Effect = new BlurEffect { Radius = 14 } };
        private readonly Border _dim = new() { Background = new SolidColorBrush(Color.FromArgb(102, 0, 0, 0)), IsVisible = false, IsHitTestVisible = false };
        private readonly TextBlock _placeholder = new() { TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly LineIcon _icon = new() { Size = 24, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        private readonly StackPanel _empty;
        // The side placeholder's frame is dashed (П1): a rectangle over the panel, Border has no dashes.
        private readonly Avalonia.Controls.Shapes.Rectangle _dash = new() { StrokeThickness = 1, StrokeDashArray = [4, 3], IsHitTestVisible = false };
        private readonly bool _side;
        private string? _path;
        private int _gen;
        private readonly TextBlock _firstCount = new() { Name = "FirstCount", FontSize = 13, LineHeight = 18, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly Border _firstFill = new() { Height = 4, Width = 0, CornerRadius = new CornerRadius(2) };
        private readonly StackPanel _first;

        /// <summary>П11.4: the first sync's "m of n" and its bar on the current placeholder (null: hidden).</summary>
        public void FirstProgress(int done, int total, double current)
        {
            _first.IsVisible = total > 0;
            if (total <= 0) return;
            _firstCount.Text = T.Get("player.firstCount", ("m", done), ("n", total));
            Motion.WidthTo(_firstFill, 120 * Math.Clamp((done + current) / total, 0, 1));
        }
        private BoxShadows _shadow;

        public Thumb(bool side)
        {
            _side = side;
            ClipToBounds = false;
            _firstFill.HorizontalAlignment = HorizontalAlignment.Left;
            var track = new Border { Width = 120, Height = 4, CornerRadius = new CornerRadius(2), Child = _firstFill, ClipToBounds = true };
            track[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
            _firstFill[!Border.BackgroundProperty] = this.GetResourceObservable("Accent").ToBinding();
            _first = new StackPanel { Spacing = 8, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false,
                Children = { _firstCount, track } };
            _firstCount[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
            _empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(side ? 4 : 12), Children = { _icon, _placeholder, _first } };
            var clip = new Border { ClipToBounds = true, Child = new Panel { Children = { _empty, _backdrop, _dim, _image, Overlay, _dash } } };
            Inner = clip;
            Child = clip;
            _placeholder.FontSize = side ? 11 : 13;
            _placeholder.LineHeight = side ? 14 : 18;
            _placeholder.TextWrapping = side ? TextWrapping.NoWrap : TextWrapping.Wrap;
            if (side)
            {
                _placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
                _placeholder.Classes.Add("may-trim");
                // A side narrower than 56: no text, the dashed frame only ("Back" is under it anyway).
                PropertyChanged += (_, e) => { if (e.Property == WidthProperty) _placeholder.IsVisible = !(Width < 56); };
            }
            _placeholder[!TextBlock.ForegroundProperty] = this.GetResourceObservable(side ? "Muted" : "Text").ToBinding();
            Inner[!Border.BackgroundProperty] = this.GetResourceObservable("Surface2").ToBinding();
            Inner[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
            _dash[!Avalonia.Controls.Shapes.Shape.StrokeProperty] = this.GetResourceObservable("BorderStrong").ToBinding();
        }

        public Border Inner { get; }
        public Panel Overlay { get; } = new();
        public ChannelImage? Image { get; private set; }

        public void Size(double w, double h, double radius)
        {
            Width = w; Height = h;
            Inner.CornerRadius = new CornerRadius(radius);
            CornerRadius = new CornerRadius(radius);
            _dash.RadiusX = _dash.RadiusY = radius;
            ApplyPlacement();
            _shadow = _side ? BoxShadows.Parse("0 2 10 0 #2E000000") : BoxShadows.Parse("0 10 30 0 #47000000");
            BoxShadow = _path is null ? default : _shadow;
        }

        /// <param name="icon">The placeholder's icon over its text (the current one only), with "spin" for the loader.</param>
        public bool HasPicture => _image.Source is not null;

        public void Show(string? path, ChannelImage? image, string? placeholder, string? icon = null)
        {
            Image = path is null ? null : image;
            var empty = path is null;
            _empty.IsVisible = empty;
            _placeholder.Text = placeholder ?? "";

            _icon.IsVisible = empty && !_side && icon is not null;
            if (icon is not null)
            {
                _icon[!LineIcon.DataProperty] = this.GetResourceObservable(icon).ToBinding();
                _icon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(icon == "Icon.loader" ? "Accent" : "Text").ToBinding();
                _icon.Classes.Set("spin", icon == "Icon.loader");
            }
            // The current one: a solid Border frame; a side one: a dashed BorderStrong frame; a picture: no frame, a shadow.
            Inner.BorderThickness = empty && !_side ? new Thickness(1) : default;
            _dash.IsVisible = empty && _side;
            BoxShadow = empty ? default : _shadow;
            if (path == _path) return;
            var reveal = _path is null && path is not null; // a picture where the placeholder was: it shows up softly (П11.4)
            _path = path;
            var gen = ++_gen;
            var old = _image.Source as IDisposable;
            _image.Source = null;
            _backdrop.Source = null;
            old?.Dispose();
            if (path is null) return;
            // Decoded for the largest size the card takes (2× for a sharp picture): not from Width, which is NaN until the
            // first layout — a page made again (new language) asked for NaN and showed nothing (rc.9).
            var width = _side ? 2 * 72 : 2 * 216;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // rc.10 (Д8б, 26d): a decode taking over 150 ms shows "Preparing…" (the side can't be gone to meanwhile).
            _decoding = true;
            if (_side) Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (gen == _gen && _decoding) SetPreparing(true); }, PrepareDelay);
            // rc.13: from the small copy (made now if missing: the one decode of the original for every picture of it).
            _ = Task.Run(async () => { var src = await SmallCopies.SourceAsync(path); CountOriginal(src, path); using var fs = File.OpenRead(src); return Bitmap.DecodeToWidth(fs, width); }).ContinueWith(t =>
            {
                if (gen == _gen) { _decoding = false; SetPreparing(false); } // a failed decode too: never stuck "Preparing…"
                if (t.Exception is { } ex) { AppLog.Warn($"Thumbnail not shown ({ex.InnerException?.GetType().Name})."); return; }
                if (gen != _gen) { t.Result.Dispose(); return; }   // a newer picture was asked for meanwhile (A → B → A too)
                (_image.Source as IDisposable)?.Dispose();
                _image.Source = t.Result;
                _backdrop.Source = t.Result;
                if (watch.ElapsedMilliseconds > 150) AppLog.Info($"Player thumbnail decoded in {watch.ElapsedMilliseconds} ms.");
                if (reveal) Motion.Reveal(_image, _side ? 220 : 320, _side ? 1 : 0.96);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        internal static TimeSpan PrepareDelay { get; set; } = TimeSpan.FromMilliseconds(150);

        /// <summary>A side picture still being decoded after 150 ms: "Preparing…" (a skeleton with a spinner).</summary>
        public bool Preparing { get; private set; }

        private bool _decoding;

        public event Action? PreparingChanged;

        private LineIcon? _prepIcon;

        private void SetPreparing(bool on)
        {
            if (Preparing == on) return;
            Preparing = on;
            if (_prepIcon is null)
            {
                _prepIcon = new LineIcon { Size = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                _prepIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.loader").ToBinding();
                _prepIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
                Overlay.Children.Add(_prepIcon);
            }
            _prepIcon.IsVisible = on;
            _prepIcon.Classes.Set("spin", on && !Motion.Off);
            if (on) Inner[!Border.BackgroundProperty] = this.GetResourceObservable("Surface2").ToBinding();
            PreparingChanged?.Invoke();
        }

        /// <summary>The page is gone: the picture is freed; a load still running is dropped.</summary>
        public void Release()
        {
            _gen++;
            _path = null;
            var old = _image.Source as IDisposable;
            _image.Source = null;
            _backdrop.Source = null;
            old?.Dispose();
        }

        /// <summary>rc.12 (Д9е): how the current one is placed, as the wallpaper will be (the side ones always fill).</summary>
        public WallpaperFit Placement { get; set; } = WallpaperFit.Fill;

        /// <summary>The screen's height to its width (the frame the picture is laid out in).</summary>
        public static double ScreenAspect { get; set; } = 20.0 / 9;

        /// <summary>
        /// The screen's frame (width = the card's, height by <see cref="ScreenAspect"/>) laid as the system will: Fill — the
        /// middle; Fit — all of it over its blurred copy; Stretch — pulled to the frame. The card shows the frame's middle.
        /// </summary>
        public void ApplyPlacement()
        {
            var fit = _side ? WallpaperFit.Fill : Placement;
            var framed = fit is WallpaperFit.Fit or WallpaperFit.Stretch && !double.IsNaN(Width) && Width > 0;
            _image.Stretch = !framed ? Stretch.UniformToFill : fit == WallpaperFit.Fit ? Stretch.Uniform : Stretch.Fill;
            _image.Width = framed ? Width : double.NaN;
            _image.Height = framed ? Width * ScreenAspect : double.NaN;
            _image.VerticalAlignment = VerticalAlignment.Center;
            _image.HorizontalAlignment = HorizontalAlignment.Center;
            _backdrop.IsVisible = _dim.IsVisible = framed && fit == WallpaperFit.Fit;
        }

        /// <summary>Tests: the backdrop of "Fit" is shown.</summary>
        internal bool BackdropForTests => _backdrop.IsVisible;
    }
}

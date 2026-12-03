using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Twp.App.Controls;

namespace Twp.App.Views;

/// <summary>A page of the phone shell (HANDOFF 9, "Page anatomy").</summary>
public sealed class PhonePage
{
    public required Control Content { get; init; }
    /// <summary>The title of the page bar (read again on <see cref="PhoneShell.RefreshBar"/>).</summary>
    public required Func<string> Title { get; init; }
    /// <summary>The root of the stack shows the app's mark and name instead of "back" (14a).</summary>
    public bool Brand { get; init; }
    /// <summary>No page bar (15a: the sign-in page has its own header); the room under the status bar stays.</summary>
    public bool NoBar { get; init; }
    /// <summary>The bar hidden on some states of the page (the sign-in: on the number only, 15a).</summary>
    public Func<bool>? BarHidden { get; init; }
    /// <summary>"Back" in the bar also on the root page (the sign-in: from the code or the password to the number).</summary>
    public Func<bool>? BackOnRoot { get; init; }
    /// <summary>The system "Back" or the bar's back button: true when the page handled it (it stays).</summary>
    public Func<bool>? Back { get; init; }
    /// <summary>The room the system takes at the bottom (navigation bar, or the keyboard when it is open).</summary>
    public Action<double>? BottomInset { get; init; }
    public Action? Shown { get; init; }
    public Action? Closed { get; init; }
    /// <summary>Buttons at the right of the page bar (the gallery's filter and "⋮", 17a).</summary>
    public Control? Actions { get; init; }
    /// <summary>
    /// Stage 4 (П1, П2): no page bar at all and the page reaches the top edge, under the status bar; its own top room comes
    /// through <see cref="TopInset"/> (the home page's player, the whole-screen view).
    /// </summary>
    public bool EdgeToEdge { get; init; }
    /// <summary>The room the status bar takes at the top (edge-to-edge pages).</summary>
    public Action<double>? TopInset { get; init; }
    /// <summary>Stage 4 (П4): a control before the title (the channel's avatar).</summary>
    public Control? Leading { get; init; }

    /// <summary>A tap on the page's title (rc.10: five of them show the hidden "Diagnostics" of the settings).</summary>
    public Action? TitleTapped { get; init; }
    /// <summary>The page is dark right now (the gallery's view, 17h): a dark bar behind the system's, light icons.</summary>
    public Func<bool>? Dark { get; init; }
    /// <summary>0.3.0: no bottom bar over this page (the settings, "About", the sign-in).</summary>
    public bool NoNav { get; init; }
    /// <summary>0.3.0: a tap on the tab that is already active, with this root page on top (back to its top).</summary>
    public Action? Reselected { get; init; }
}

/// <summary>0.3.0 (Д11б, Н): the bottom bar's tabs, in their order.</summary>
public enum NavTab
{
    Channels,
    Wallpapers,
    Mixes,
}

/// <summary>
/// The phone's single view (stage 3, I1): a stack of pages under a page bar, a layer for modal cards, the system bars
/// drawn over the page (edge to edge, insets applied here) and the system "Back" (HANDOFF 18a–18c).
/// </summary>
public sealed class PhoneShell : UserControl
{
    private readonly List<PhonePage> _stack = [];
    private readonly Border _bar;
    private readonly Button _back;
    private readonly TextBlock _title;
    private readonly Panel _brand;
    private readonly ContentControl _host;
    private readonly Panel _modal;
    private readonly Grid _barGrid;
    private readonly ContentControl _actions = new() { Name = "PageActions", VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl _leading = new() { VerticalAlignment = VerticalAlignment.Center };
    private StackPanel _titleRow = null!;
    private Thickness _safe;

    /// <summary>The room the system bars take (the tour's full-screen first load keeps clear of them).</summary>
    internal Thickness Safe => _safe;
    private double _keyboard;

    public PhoneShell()
    {
        Name = "PhoneShell";
        // 0.3.5 (owner): a dev build logs every tap — what was tapped (its name, never its text) and on which page.
        if (Twp.Core.AppLog.Verbose) AddHandler(PointerReleasedEvent, (_, e) => LogTap(e), RoutingStrategies.Tunnel, handledEventsToo: true);
        this[!BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        _back = new Button { Name = "PageBack", Classes = { "ghost" }, Width = 44, Height = 44, Padding = default,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        var backIcon = new LineIcon { Size = 24 };
        backIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.back").ToBinding();
        _back.Content = backIcon;
        Avalonia.Automation.AutomationProperties.SetName(_back, T.Get("about.back"));
        _back.Click += (_, _) => GoBack();
        _title = new TextBlock { Name = "PageTitle", FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center,
            Classes = { "may-trim" } };
        var mark = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), ClipToBounds = true,
            Child = new Image { Source = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Twp.App/Assets/app-64.png"))) } };
        _brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Children = { mark, new TextBlock { Text = T.Raw("app.name"), FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center } } };
        var barGrid = _barGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = 56 };
        Grid.SetColumn(_actions, 2);
        barGrid.Children.Add(_actions);
        _titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center, Children = { _leading, _title } };
        Grid.SetColumn(_titleRow, 1);
        _title.Margin = new Thickness(4, 0, 16, 0);
        barGrid.Children.Add(_back);
        barGrid.Children.Add(_brand);
        barGrid.Children.Add(_titleRow);
        _bar = new Border { Name = "PageBar", Padding = new Thickness(4, 0, 4, 0), Child = barGrid };
        _bar[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        _host = new ContentControl { Name = "PageHost", HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        _modal = new Panel { Name = "ModalLayer", IsVisible = false };
        _title.Background = Avalonia.Media.Brushes.Transparent; // the whole text takes a tap
        _title.Tapped += (_, _) => Top?.TitleTapped?.Invoke();
        // A short notice at the bottom (rc.10: "Diagnostics shown below", "Log saved"): over the page, never in the way.
        _toastText = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 20 };
        _toastText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        // The width of the page with 16 at the sides, radius 12, 12/16 in, the tour card's shadow (26q, 26r).
        _toastAction = new Button { Name = "ToastAction", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, Padding = new Thickness(12, 0),
            FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        _toastAction.Click += (_, _) => { var a = _toastDo; HideToast(); a?.Invoke(); };
        _toastBar = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        _toastTrack = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 0), ClipToBounds = true, Child = _toastBar, IsVisible = false,
            Background = new SolidColorBrush(Color.FromArgb(60, 0x80, 0x80, 0x80)) };
        var toastGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        Grid.SetColumn(_toastAction, 1);
        Grid.SetRow(_toastTrack, 1);
        Grid.SetColumnSpan(_toastTrack, 2);
        _toastText.VerticalAlignment = VerticalAlignment.Center;
        toastGrid.Children.AddRange([_toastText, _toastAction, _toastTrack]);
        // The width of the page with 16 at the sides, radius 12, 12/16 in, the tour card's shadow (26q, 26r).
        _toast = new Border { Name = "Toast", Classes = { "on-top" }, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false,
            IsHitTestVisible = false, Child = toastGrid, BoxShadow = BoxShadows.Parse("0 8 24 0 #33000000") };
        _toast[!Border.BackgroundProperty] = this.GetResourceObservable("Text").ToBinding();
        _nav = BuildNav();
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        Grid.SetRow(_host, 1);
        Grid.SetRow(_nav, 2);
        Grid.SetRowSpan(_modal, 3);
        Grid.SetRowSpan(_toast, 3);
        Grid.SetRowSpan(_tourLayer, 3);
        root.Children.Add(_bar);
        root.Children.Add(_host);
        root.Children.Add(_nav);
        root.Children.Add(_modal);
        root.Children.Add(_toast);
        root.Children.Add(_tourLayer); // 0.3.1: the tour over everything, sheets and menus included
        Content = root;
        AttachedToVisualTree += (_, _) => OnAttached();
    }

    // 0.3.1 (32b–32h): the tour's own layer — only what it draws takes taps (its dimming has a hole over the target).
    private readonly Canvas _tourLayer = new() { Name = "TourLayer", IsVisible = false };

    /// <summary>0.3.1: shows the tour's drawing (null hides it).</summary>
    public void SetTour(IEnumerable<Control>? parts)
    {
        _tourLayer.Children.Clear();
        if (parts is null) { _tourLayer.IsVisible = false; return; }
        foreach (var p in parts) _tourLayer.Children.Add(p);
        _tourLayer.IsVisible = true;
    }

    /// <summary>The tour's layer (tests).</summary>
    internal Canvas TourLayer => _tourLayer;

    private double _tourTop;

    /// <summary>
    /// 0.3.2 (HANDOFF 18.2): the room the tour's card takes at the top — the page (its bar too) and a bottom sheet start
    /// under it, so the card never covers a sheet's or a form's part. 0: none.
    /// </summary>
    public double TourTop
    {
        get => _tourTop;
        set { if (Math.Abs(_tourTop - value) < 0.5) return; _tourTop = Math.Max(0, value); ApplyInsets(); }
    }

    /// <summary>The keyboard is open now (the tour's card folds into one line).</summary>
    internal bool KeyboardOpen => _keyboard > 0;

    /// <summary>0.3.1: no bottom bar at all (the first load, the tour's start).</summary>
    public bool NavSuppressed
    {
        get => _navSuppressed;
        set { _navSuppressed = value; RefreshBar(); }
    }
    private bool _navSuppressed;

    /// <summary>0.3.1: no "back" button in the bar (the tour's pages).</summary>
    public bool BackHidden
    {
        get => _backHidden;
        set { if (_backHidden == value) return; _backHidden = value; RefreshBar(); }
    }
    private bool _backHidden;

    /// <summary>0.3.1: "Back" while the tour leads: true = swallowed (a sheet or a menu still closes).</summary>
    public Func<bool>? BackGuard { get; set; }

    private readonly Border _toast;
    private readonly TextBlock _toastText;
    private readonly Button _toastAction;
    private readonly Border _toastBar;
    private readonly Border _toastTrack;
    private Action? _toastDo;
    private int _toastGen;

    /// <summary>
    /// 0.3.0: a notice with an action ("Undo", 4 s) or with a bar that stays until <see cref="SetToastProgress"/> ends it
    /// (<paramref name="progress"/> 0–1, null: no bar). The action's colour is the other theme's Accent.
    /// </summary>
    public void ShowToast(string text, string? action, Action? onAction, double? progress = null)
    {
        ShowToast(text);
        _toastGen++; // its own time below (4 s with an action; with a bar until the work ends)
        _toastDo = onAction;
        _toastAction.IsVisible = action is not null;
        _toastAction.Content = action;
        _toastAction.Foreground = new SolidColorBrush(Color.Parse(ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "#A8431A" : "#F2915F"));
        _toast.IsHitTestVisible = action is not null;
        _toastTrack.IsVisible = progress is not null;
        _toastBar.Background = _toastAction.Foreground;
        if (progress is { } p) SetToastProgress(text, p);
        var gen = _toastGen;
        if (action is not null) DispatcherTimer.RunOnce(() => { if (gen == _toastGen) HideToast(); }, TimeSpan.FromSeconds(4));
    }

    /// <summary>The bar of a notice shown with progress (it stays while the work goes on); 1 or more ends it after 2.5 s.</summary>
    public void SetToastProgress(string text, double progress)
    {
        _toastText.Text = text;
        _toastTrack.IsVisible = true;
        _toastGen++;
        var gen = _toastGen;
        _toast.IsVisible = true;
        void Size() => _toastBar.Width = Math.Max(0, _toastTrack.Bounds.Width) * Math.Clamp(progress, 0, 1);
        Size();
        if (_toastTrack.Bounds.Width <= 0) Dispatcher.UIThread.Post(Size, DispatcherPriority.Loaded);
        if (progress >= 1) DispatcherTimer.RunOnce(() => { if (gen == _toastGen) HideToast(); }, TimeSpan.FromSeconds(2.5));
    }

    private void HideToast()
    {
        _toastGen++;
        _toast.IsVisible = false;
        _toastDo = null;
    }

    /// <summary>The notice's action now (tests).</summary>
    internal Button ToastActionForTests => _toastAction;

    /// <summary>A short notice over the bottom of the page for 3 s (no action, not focusable, read out by TalkBack).</summary>
    public void ShowToast(string text)
    {
        _toastText.Text = text;
        _toastAction.IsVisible = _toastTrack.IsVisible = false;
        _toast.IsHitTestVisible = false;
        _toastDo = null;
        _toast.Margin = new Thickness(16, 0, 16, _nav.IsVisible ? 12 + NavHeight + _safe.Bottom : 16 + BottomInset);
        _toast.IsVisible = true;
        Avalonia.Automation.AutomationProperties.SetLiveSetting(_toastText, Avalonia.Automation.AutomationLiveSetting.Polite);
        var gen = ++_toastGen;
        DispatcherTimer.RunOnce(() => { if (gen == _toastGen) _toast.IsVisible = false; }, TimeSpan.FromSeconds(_nav.IsVisible ? 2.5 : 3));
    }

    /// <summary>The notice now shown (tests).</summary>
    internal string? ToastForTests => _toast.IsVisible ? _toastText.Text : null;

    /// <summary>The page on top (null before the first one).</summary>
    public PhonePage? Top => _stack.Count > 0 ? _stack[^1] : null;

    internal int Depth => _stack.Count;

    /// <summary>Opens a page over the current one.</summary>
    public void Push(PhonePage page)
    {
        _stack.Add(page);
        Show(page);
    }

    /// <summary>Replaces the whole stack (the root after sign-in, or the sign-in after a sign-out).</summary>
    public void ResetTo(PhonePage page)
    {
        CloseAll();
        _tabRoot = null;
        Push(page);
    }

    private void CloseAll()
    {
        CloseModal();
        foreach (var p in _stack.AsEnumerable().Reverse()) p.Closed?.Invoke();
        _stack.Clear();
        foreach (var stack in _tabStacks.Values)
            foreach (var p in stack.AsEnumerable().Reverse()) p.Closed?.Invoke();
        _tabStacks.Clear();
    }

    // ---- 0.3.0: the bottom bar (Д11б, Н) --------------------------------------------------------------------------

    public const double NavHeight = 64;
    private readonly Border _nav;
    private readonly Dictionary<NavTab, List<PhonePage>> _tabStacks = [];
    private Func<NavTab, PhonePage>? _tabRoot;
    private readonly Button[] _tabButtons = new Button[3];
    private readonly Border[] _pills = new Border[3];
    private readonly LineIcon[] _tabIcons = new LineIcon[3];
    private readonly TextBlock[] _tabLabels = new TextBlock[3];
    private readonly Border _badge = new() { Name = "NavBadge", Width = 12, Height = 12, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(2),
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0), IsVisible = false, IsHitTestVisible = false };
    private bool _badgeOn;

    /// <summary>The tab shown now (with the bottom bar on).</summary>
    public NavTab Tab { get; private set; } = NavTab.Wallpapers;

    /// <summary>The pages are the three tabs (after sign-in on a phone with 0.3.0).</summary>
    public bool TabsOn => _tabRoot is not null;

    /// <summary>The bottom bar is shown now (tests).</summary>
    internal bool NavShown => _nav.IsVisible;

    public event Action<NavTab>? TabChanged;

    /// <summary>The three tabs, each with its own stack; <paramref name="root"/> makes a tab's root page when it is first opened.</summary>
    public void ResetToTabs(Func<NavTab, PhonePage> root, NavTab start = NavTab.Wallpapers)
    {
        CloseAll();
        _tabRoot = root;
        Tab = start;
        Push(root(start));
        TabChanged?.Invoke(start);
    }

    /// <summary>
    /// Another tab: its root page (as it was left — scrolled, with its state). The active one again: back to its root
    /// and its top. 0.3.2 (owner's note 0.3.1-dev п. 27): the pages opened in a tab close when it is left — coming
    /// back shows the list of channels / mixes, not the channel or the mix it was on.
    /// </summary>
    public void SwitchTab(NavTab tab)
    {
        if (_tabRoot is null) return;
        if (tab == Tab)
        {
            PopToRoot();
            Top?.Reselected?.Invoke();
            return;
        }
        CloseModal();
        ModalBack = null;
        while (_stack.Count > 1)
        {
            var top = _stack[^1];
            _stack.RemoveAt(_stack.Count - 1);
            top.Closed?.Invoke();
        }
        _tabStacks[Tab] = [.. _stack];
        _stack.Clear();
        if (_tabStacks.Remove(tab, out var saved) && saved.Count > 0) _stack.AddRange(saved);
        else _stack.Add(_tabRoot(tab));
        Tab = tab;
        Show(_stack[^1]);
        TabChanged?.Invoke(tab);
    }

    /// <summary>The dot on "Channels": a channel is broken (not found / protected).</summary>
    public void SetChannelsBadge(bool on)
    {
        _badgeOn = on;
        _badge.IsVisible = on;
        Avalonia.Automation.AutomationProperties.SetName(_tabButtons[0], T.Get(on ? "nav.chansIssue" : "nav.chans"));
    }

    internal bool ChannelsBadgeForTests => _badgeOn;

    /// <summary>A tab's button (the tour points at it).</summary>
    public Control NavButton(NavTab tab) => _tabButtons[(int)tab];

    /// <summary>A new UI language: the tabs' labels again.</summary>
    public void ApplyLanguage()
    {
        string[] keys = ["nav.chans", "nav.wall", "nav.mixes"];
        for (var i = 0; i < 3; i++)
        {
            _tabLabels[i].Text = T.Get(keys[i]);
            Avalonia.Automation.AutomationProperties.SetName(_tabButtons[i], T.Get(keys[i]));
        }
        SetChannelsBadge(_badgeOn);
    }

    private Border BuildNav()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), Height = NavHeight };
        string[] icons = ["Icon.at", "Icon.wallpaper", "Icon.layers"];
        string[] keys = ["nav.chans", "nav.wall", "nav.mixes"];
        string[] names = ["NavChannels", "NavWallpapers", "NavMixes"];
        for (var i = 0; i < 3; i++)
        {
            var tab = (NavTab)i;
            var icon = _tabIcons[i] = new LineIcon { Size = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            icon[!LineIcon.DataProperty] = this.GetResourceObservable(icons[i]).ToBinding();
            var pillPanel = new Panel { Children = { icon } };
            var pill = _pills[i] = new Border { Width = 56, Height = 30, CornerRadius = new CornerRadius(15), Child = pillPanel, HorizontalAlignment = HorizontalAlignment.Center };
            if (i == 0)
            {
                _badge[!Border.BackgroundProperty] = this.GetResourceObservable("Danger").ToBinding();
                _badge[!Border.BorderBrushProperty] = this.GetResourceObservable("Surface").ToBinding();
                pillPanel.Children.Add(_badge);
            }
            var label = _tabLabels[i] = new TextBlock { Text = T.Get(keys[i]), FontSize = 12, LineHeight = 16, FontWeight = FontWeight.Medium,
                HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-trim" } };
            var button = _tabButtons[i] = new Button { Name = names[i], Classes = { "ghost", "free-content" }, Height = NavHeight, Width = double.NaN, Padding = default, CornerRadius = default,
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { pill, label } } };
            Avalonia.Automation.AutomationProperties.SetName(button, T.Get(keys[i]));
            button.Click += (_, _) => SwitchTab(tab);
            Grid.SetColumn(button, i);
            grid.Children.Add(button);
        }
        var nav = new Border { Name = "BottomNav", BorderThickness = new Thickness(0, 1, 0, 0), Child = grid, IsVisible = false };
        nav[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        nav[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        return nav;
    }

    /// <summary>The bar over the tabs' pages (not over the settings, "About", a whole-screen view, the keyboard).</summary>
    private void UpdateNav()
    {
        var p = Top;
        _nav.IsVisible = _tabRoot is not null && p is not null && !p.NoNav && !p.NoBar && p.BarHidden?.Invoke() != true && _keyboard <= 0 && !_navSuppressed;
        if (!_nav.IsVisible) return;
        for (var i = 0; i < 3; i++)
        {
            var on = (int)Tab == i;
            if (on) _pills[i][!Border.BackgroundProperty] = this.GetResourceObservable("AccentSoft").ToBinding();
            else _pills[i].Background = Brushes.Transparent;
            _tabIcons[i][!LineIcon.ForegroundProperty] = this.GetResourceObservable(on ? "Accent" : "Muted").ToBinding();
            _tabLabels[i][!TextBlock.ForegroundProperty] = this.GetResourceObservable(on ? "Text" : "Muted").ToBinding();
            _tabLabels[i].FontWeight = on ? FontWeight.SemiBold : FontWeight.Medium;
            _tabButtons[i].Classes.Set("current", on);
        }
    }

    /// <summary>Closes the top page (if it is not the root).</summary>
    public void Pop()
    {
        if (_stack.Count <= 1) return;
        var top = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        top.Closed?.Invoke();
        Show(_stack[^1]);
    }

    /// <summary>Closes every page above the root.</summary>
    public void PopToRoot()
    {
        while (_stack.Count > 1) Pop();
    }

    /// <summary>Closes the given page wherever it is in the stack (e.g. after "Save").</summary>
    public void Close(PhonePage page)
    {
        if (Top == page) { Pop(); return; }
        if (_stack.IndexOf(page) is var i and > 0) { _stack.RemoveAt(i); page.Closed?.Invoke(); }
    }

    /// <summary>A modal card over the pages (confirmations, 4f-like); the scrim takes the whole screen.</summary>
    public void ShowModal(Control card, Action? scrimTapped = null)
    {
        _modal.Children.Clear();
        var scrim = new Border { Name = "ModalScrim", Classes = { "modal" }, Child = card };
        // A bottom sheet closes on a tap on the dimmed page (17c); a card asks its question (no tap-away).
        if (scrimTapped is not null) scrim.PointerPressed += (_, e) => { if (e.Source == scrim) { e.Handled = true; scrimTapped(); } };
        scrim[!Border.BackgroundProperty] = this.GetResourceObservable("Scrim").ToBinding();
        _modal.Children.Add(scrim);
        _modal.IsVisible = true;
        ApplyInsets();
    }

    /// <summary>Stage 4 (П8): a layer over everything that draws its own dimming (the tour's cut-out).</summary>
    public void ShowOverlay(Control overlay)
    {
        _modal.Children.Clear();
        _modal.Children.Add(overlay);
        _modal.IsVisible = true;
    }

    public void CloseModal()
    {
        _modal.Children.Clear();
        _modal.IsVisible = false;
    }

    /// <summary>A modal card is open (its own "Back" decides, see <see cref="ModalBack"/>).</summary>
    public bool ModalOpen => _modal.IsVisible;

    /// <summary>"Back" while a modal card is open: true = the card handled it (null closes it).</summary>
    public Func<bool>? ModalBack { get; set; }

    /// <summary>The bar's title again (a page changed it, e.g. "Set up" opened).</summary>
    public void RefreshBar()
    {
        if (Top is not { } p) return;
        _title.Text = p.Title();
        var root = _stack.Count == 1 && p.BackOnRoot?.Invoke() != true;
        _back.IsVisible = !root && !_backHidden;
        _brand.IsVisible = p.Brand;
        _title.IsVisible = !p.Brand;
        _title.Margin = new Thickness(root ? 12 : 4, 0, 16, 0);
        _leading.Content = p.Leading;
        _leading.IsVisible = p.Leading is not null;
        _titleRow.Margin = new Thickness(p.Leading is not null ? 4 : 0, 0, 0, 0);
        _barGrid.IsVisible = !p.NoBar && p.BarHidden?.Invoke() != true;
        // Edge to edge: no bar (not even its strip under the status bar), the page from the top edge.
        _bar.IsVisible = !p.EdgeToEdge;
        Grid.SetRow(_host, p.EdgeToEdge ? 0 : 1);
        Grid.SetRowSpan(_host, p.EdgeToEdge ? 2 : 1);
        if (p.EdgeToEdge) p.TopInset?.Invoke(_safe.Top);
        _actions.Content = p.Actions;
        _actions.IsVisible = p.Actions is not null;
        SetDark(p.Dark?.Invoke() == true);
        var navWas = _nav.IsVisible;
        UpdateNav();
        if (navWas != _nav.IsVisible) ApplyInsets(); // the page takes the bottom room itself again (or the bar does)
    }

    private static readonly Avalonia.Media.Color DarkColor = Avalonia.Media.Color.Parse("#0F0E0D");
    private bool _dark;

    /// <summary>A bottom sheet's own padding, before the navigation bar's room is added (per sheet, not in its Tag).</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Border, System.Runtime.CompilerServices.StrongBox<Thickness>> _sheetPadding = [];

    /// <summary>17h: the bar's strip under the status bar dark too, the system's icons light; back to the theme after.</summary>
    private void SetDark(bool dark)
    {
        if (dark == _dark) return;
        _dark = dark;
        if (dark) _bar.Background = new SolidColorBrush(DarkColor);
        else _bar[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        if (TopLevel.GetTopLevel(this)?.InsetsManager is { } insets) insets.SystemBarColor = dark ? DarkColor : null;
    }

    /// <summary>The bar is dark now (tests).</summary>
    internal bool BarDark => _dark;

    /// <summary>
    /// The system "Back" (or the bar's button): the modal card, then the page decide; else the page closes. On the root
    /// nothing is handled and the system closes the app (the background work stays registered, I1.6). True = handled.
    /// </summary>
    public bool GoBack()
    {
        if (ModalOpen)
        {
            if (ModalBack is { } b && b()) return true;
            ModalBack = null;
            CloseModal();
            return true;
        }
        if (Top is not { } top) return false;
        if (BackGuard?.Invoke() == true) return true;
        if (top.Back is { } back && back()) return true;
        if (_stack.Count <= 1)
        {
            // 0.3.0: the root of "Channels" or "Mixes" goes to "Wallpapers"; the root of "Wallpapers" leaves the app.
            if (_tabRoot is not null && Tab != NavTab.Wallpapers) { SwitchTab(NavTab.Wallpapers); return true; }
            return false;
        }
        Pop();
        return true;
    }

    private void Show(PhonePage page)
    {
        _host.Content = page.Content;
        page.Shown?.Invoke(); // first: a page fills itself on its first showing, the insets go over that
        RefreshBar();
        ApplyInsets();
    }

    // ---- System bars, keyboard, "Back" (HANDOFF 18a–18c) -------------------------------------------------------

    private void OnAttached()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        // 0.3.6 (review): the window the shell left (a closing activity's) may still tell its insets, size and keyboard for a
        // moment — only the window the shell is in now counts.
        bool Here() => ReferenceEquals(TopLevel.GetTopLevel(this), top);
        _keyboard = 0; // another window: its keyboard is told by it
        // The page paints under the system bars itself; the insets go to the bar (top) and the footers (bottom).
        TopLevel.SetAutoSafeAreaPadding(this, false);
        TopLevel.SetAutoSafeAreaPadding(top, false);
        if (top.InsetsManager is { } insets)
        {
            insets.DisplayEdgeToEdgePreference = true;
            insets.SafeAreaChanged += (_, e) => { if (!Here()) return; _safe = e.SafeAreaPadding; ApplyInsets(); };
            _safe = insets.SafeAreaPadding;
            // rc.11 (the band at the top, from the owner's log): the system gives its insets in pixels and Avalonia divides
            // them by the scaling of that moment. Right after the wallpaper changes, the window comes back for a moment as
            // 1×1 at scaling 1: the top inset came as 128 instead of 45.5 and stayed so when the scaling became 2.81 (no new
            // insets event). The insets are read again whenever the scaling or the window's size changes.
            _readSafe = () => insets.SafeAreaPadding;
        }
        top.ScalingChanged += (_, _) => { if (Here()) RereadInsets(); };
        top.PropertyChanged += (_, e) => { if (e.Property == TopLevel.ClientSizeProperty && Here()) RereadInsets(); };
        if (top.InputPane is { } pane)
        {
            pane.StateChanged += (_, e) =>
            {
                if (!Here()) return;
                _keyboard = e.NewState == InputPaneState.Open ? e.EndRect.Height : 0;
                ApplyInsets();
                // The focused field stays above the keyboard (18c).
                if (_keyboard > 0 && top.FocusManager?.GetFocusedElement() is Control focused)
                    Dispatcher.UIThread.Post(() => focused.BringIntoView(new Rect(0, -16, focused.Bounds.Width, focused.Bounds.Height + 32)), DispatcherPriority.Background);
            };
        }
        top.BackRequested += OnBackRequested;
        ApplyInsets();
    }

    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (GoBack()) e.Handled = true;
    }

    private void LogTap(PointerReleasedEventArgs e)
    {
        try
        {
            string? name = null, type = null;
            for (var v = e.Source as Visual; v is not null; v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v))
            {
                type ??= v.GetType().Name;
                // Review: a template's part (PART_…) says nothing — the control it belongs to does.
                if (v is Control { Name: { Length: > 0 } n } c && c is not PhoneShell && c.TemplatedParent is null && !n.StartsWith("PART_", StringComparison.Ordinal)) { name = n; type = c.GetType().Name; break; }
            }
            var where = _modal.IsVisible ? "sheet" : Top?.Content?.GetType().Name ?? "-";
            Twp.Core.AppLog.Debug($"Tap: {name ?? "?"} ({type ?? "?"}) on {where}.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    private string? _loggedInsets;

    /// <summary>
    /// rc.10 (п.1, a band at the top on a phone): the system's insets in the log whenever they change — numbers only
    /// (dp, the scaling, the window's size, the page on top), to compare with what the owner sees.
    /// </summary>
    private void LogInsets()
    {
        var top = TopLevel.GetTopLevel(this);
        var line = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Insets: top {_safe.Top:0.#} bottom {_safe.Bottom:0.#} left {_safe.Left:0.#} right {_safe.Right:0.#} keyboard {_keyboard:0.#}; scale {top?.RenderScaling:0.##}; window {top?.ClientSize.Width:0}x{top?.ClientSize.Height:0}; page {Top?.Content?.GetType().Name ?? "-"}");
        if (line == _loggedInsets) return;
        _loggedInsets = line;
        Twp.Core.AppLog.Info(line);
    }

    private Func<Thickness>? _readSafe;

    /// <summary>The scaling or the window's size changed: the insets as they are now (in dp at the scaling of now).</summary>
    internal void RereadInsets()
    {
        if (_readSafe?.Invoke() is not { } safe || safe == _safe) return;
        _safe = safe;
        ApplyInsets();
    }

    /// <summary>Tests: where the insets are read from (the system's insets manager on a phone).</summary>
    internal void SetInsetsSourceForTests(Func<Thickness> read) => _readSafe = read;

    /// <summary>The room taken at the bottom: the keyboard (it covers the navigation bar too) or the navigation bar.</summary>
    internal double BottomInset => Math.Max(_keyboard, _safe.Bottom);

    /// <summary>For tests and the emulator check: set the insets as the system would.</summary>
    internal void SetInsetsForTests(Thickness safe, double keyboard = 0)
    {
        _safe = safe;
        _keyboard = keyboard;
        ApplyInsets();
    }

    private void ApplyInsets()
    {
        LogInsets();
        _bar.Padding = new Thickness(4 + _safe.Left, _safe.Top + _tourTop, 4 + _safe.Right, 0);
        _host.Margin = new Thickness(_safe.Left, _bar.IsVisible ? 0 : _tourTop, _safe.Right, 0);
        UpdateNav();
        _nav.Padding = new Thickness(_safe.Left, 0, _safe.Right, _safe.Bottom);
        Top?.BottomInset?.Invoke(_nav.IsVisible ? 0 : BottomInset);
        if (Top is { EdgeToEdge: true } edge) edge.TopInset?.Invoke(_safe.Top);
        if (_modal.Children.FirstOrDefault() is Border scrim)
        {
            // A bottom sheet (17c) reaches the bottom edge; its own content stays above the navigation bar.
            if (scrim.Child is Border { } sheet && sheet.Classes.Contains("sheet"))
            {
                scrim.Padding = new Thickness(_safe.Left, _safe.Top + _tourTop, _safe.Right, 0);
                if (!_sheetPadding.TryGetValue(sheet, out var box)) _sheetPadding.Add(sheet, box = new System.Runtime.CompilerServices.StrongBox<Thickness>(sheet.Padding));
                var basePadding = box.Value;
                sheet.Padding = new Thickness(basePadding.Left, basePadding.Top, basePadding.Right, basePadding.Bottom + BottomInset);
            }
            else scrim.Padding = new Thickness(_safe.Left, _safe.Top, _safe.Right, BottomInset);
        }
    }
}

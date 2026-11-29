using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// The phone page of "What to show" (HANDOFF 9, 16a–16j): no status card (it is on the home page), no Windows-only rows
/// (position, start with Windows, open folder), "Where to set" after the interval, Save across the footer, "Set up" as a
/// page of its own and "Back" that asks before unsaved changes are lost.
/// </summary>
public partial class SettingsView
{
    private readonly List<RadioButton> _targetButtons = [];

    /// <summary>The page's title changed ("What to show", or the mode while "Set up" is open).</summary>
    public event Action? PageTitleChanged;

    /// <summary>The title of the page bar: the mode while its "Set up" page is open (16f, 16g).</summary>
    public string PageTitle => CfgOverlay.IsVisible ? ModeText() : T.Get("set.title");

    private void InitPhone(InputElement keyRoot)
    {
        StatusCard.IsVisible = false;
        SwitchesCard.IsVisible = false;   // position (9r) and "Start with Windows"
        OpenFolder.IsVisible = false;
        TargetSection.IsVisible = true;
        IntervalNote.IsVisible = true;
        IntervalNote.Text = T.Get("set.int.phoneNote");
        IntervalHelp.Text = T.Get("set.int.helpPhone");
        AutoUpdateText.Text = T.Get("upd.autoPhone");
        AutoUpdateHelp.Text = T.Get("upd.autoHelpPhone");
        Avalonia.Automation.AutomationProperties.SetName(AutoUpdate, T.Get("upd.autoPhone"));

        // "Where to set": three segments like the interval, the text of the chosen one under them.
        TargetLabel.Text = T.Get("set.target");
        Avalonia.Automation.AutomationProperties.SetName(Targets, T.Get("set.target"));
        foreach (var (screen, key) in new[] { (WallpaperScreen.Home, "home"), (WallpaperScreen.Lock, "lock"), (WallpaperScreen.Both, "both") })
        {
            var b = new RadioButton { Classes = { "seg" }, GroupName = "target", Content = T.Get($"set.target.{key}"), Tag = screen };
            if (_targetButtons.Count == 0) b.Classes.Add("first");
            b.IsChecked = _initial.Target == screen;
            b.IsCheckedChanged += (_, _) => UpdateTargetHelp();
            _targetButtons.Add(b);
            Targets.Children.Add(b);
        }
        UpdateTargetHelp();

        // I7, "Download new pictures": Wi-Fi only / any network, the text of the chosen one under them.
        NetworkSection.IsVisible = true;
        NetworkLabel.Text = T.Get("set.net");
        Avalonia.Automation.AutomationProperties.SetName(Networks, T.Get("set.net"));
        foreach (var (network, key) in new[] { (SyncNetwork.WifiOnly, "wifi"), (SyncNetwork.Any, "any") })
        {
            var b = new RadioButton { Classes = { "seg" }, GroupName = "network", Content = T.Get($"set.net.{key}"), Tag = network };
            if (_networkButtons.Count == 0) b.Classes.Add("first");
            b.IsChecked = _initial.SyncNetwork == network;
            b.IsCheckedChanged += (_, _) => UpdateNetworkHelp();
            _networkButtons.Add(b);
            Networks.Children.Add(b);
        }
        UpdateNetworkHelp();

        // Page anatomy: content margins 8/16/24, the footer with one full-width button over the navigation bar.
        if (Scroll.Content is StackPanel content) content.Margin = new Thickness(16, 8, 16, 24);
        CancelButton.IsVisible = false;
        FooterGrid.ColumnDefinitions = new ColumnDefinitions("*");
        FooterGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
        Grid.SetColumn(SaveButton, 0);
        Grid.SetRow(SaveButton, 1);
        SaveButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        SaveButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        FooterErr.Margin = new Thickness(0, 0, 0, 8);
        FooterErr.TextWrapping = Avalonia.Media.TextWrapping.Wrap;

        // "Set up" is a page (16f, 16g): the whole area, no card; its title goes to the page bar; "Done" across the footer.
        CfgOverlay[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        CfgCard[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        CfgCard.CornerRadius = new CornerRadius(0);
        CfgCard.BorderThickness = new Thickness(0);
        CfgCard.Margin = default;
        CfgCard.MaxWidth = double.PositiveInfinity;
        CfgCard.VerticalAlignment = VerticalAlignment.Stretch;
        CfgCard.Padding = default;
        CfgTitle.IsVisible = false;
        if (CfgCard.Child is Grid cfgGrid && cfgGrid.Children.OfType<ScrollViewer>().FirstOrDefault() is { } cfgScroll)
            cfgScroll.Padding = new Thickness(16, 8, 16, 24);
        CfgCancel.IsVisible = false;
        CfgButtons.Orientation = Orientation.Vertical;
        CfgButtons.HorizontalAlignment = HorizontalAlignment.Stretch;
        CfgButtons.Margin = default;
        CfgDone.HorizontalAlignment = HorizontalAlignment.Stretch;
        CfgDone.HorizontalContentAlignment = HorizontalAlignment.Center;
        CfgButtonsFrame();
        CfgOverlay.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) PageTitleChanged?.Invoke(); };

        // 16h: "Back" with changes.
        DiscardTitle.Text = T.Get("set.discardTitle");
        DiscardBody.Text = T.Get("set.discardBody");
        DiscardKeep.Content = T.Get("set.discardKeep");
        DiscardOk.Content = T.Get("set.discardOk");
        DiscardKeep.Click += (_, _) => CloseDiscard();
        DiscardOk.Click += (_, _) => { CloseDiscard(focus: false); RequestClose(); };
        DiscardOverlay.PointerPressed += (_, e) => { if (e.Source == DiscardOverlay) { e.Handled = true; CloseDiscard(); } };
        keyRoot.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!DiscardOpen) return;
            if (e.Key == Key.Escape) { e.Handled = true; CloseDiscard(); }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>"Done" of the "Set up" page sits in a footer like the page's own (Surface, a line on top, 12/16).</summary>
    private void CfgButtonsFrame()
    {
        if (CfgButtons.Parent is not Grid grid) return;
        grid.Children.Remove(CfgButtons);
        var footer = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 12),
            Child = CfgButtons,
        };
        footer[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        footer[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);
        CfgFooter = footer;
    }

    /// <summary>The footer of the "Set up" page (phone): its bottom padding takes the navigation bar.</summary>
    internal Border? CfgFooter { get; private set; }

    /// <summary>
    /// Room the system takes at the bottom (navigation bar or keyboard, HANDOFF 18a–18c): the footers keep their 12 above it,
    /// their background goes under it.
    /// </summary>
    public void SetBottomInset(double inset)
    {
        Footer.Padding = new Thickness(16, 12, 16, 12 + inset);
        if (CfgFooter is { } f) f.Padding = new Thickness(16, 12, 16, 12 + inset);
    }

    /// <summary>The page opened from a row of the home page: that block at the top, 16 below the page bar (14a).</summary>
    public void ScrollTo(SettingsBlock block)
    {
        Control? target = block switch
        {
            SettingsBlock.Channels => ChannelLabel.Parent as Control,
            SettingsBlock.Source => SourceLabel.Parent as Control,
            SettingsBlock.Interval => IntervalLabel.Parent as Control,
            SettingsBlock.Target => TargetSection,
            _ => null,
        };
        if (target is null) return;
        Dispatcher.UIThread.Post(() =>
        {
            var top = target.TranslatePoint(default, Scroll.Content as Visual ?? Scroll);
            if (top is { } p) Scroll.Offset = new Vector(0, Math.Max(0, p.Y - 16));
        }, DispatcherPriority.Loaded);
    }

    private WallpaperScreen SelectedTarget() =>
        _targetButtons.FirstOrDefault(b => b.IsChecked == true)?.Tag is WallpaperScreen s ? s : _initial.Target;

    private readonly List<RadioButton> _networkButtons = [];

    private SyncNetwork SelectedNetwork() =>
        _networkButtons.FirstOrDefault(b => b.IsChecked == true)?.Tag is SyncNetwork n ? n : _initial.SyncNetwork;

    private void UpdateNetworkHelp() => NetworkHelp.Text = T.Get(SelectedNetwork() == SyncNetwork.Any ? "set.net.anyHelp" : "set.net.wifiHelp");

    private void UpdateTargetHelp() => TargetHelp.Text = T.Get(SelectedTarget() switch
    {
        WallpaperScreen.Home => "set.target.homeHelp",
        WallpaperScreen.Lock => "set.target.lockHelp",
        _ => "set.target.bothHelp",
    });

    /// <summary>
    /// The page's shell shows a card over everything, the page bar and the system bars too (16h like 16i): set by the
    /// phone pages; without it the card is shown in the view's own overlay.
    /// </summary>
    public event Action<Control>? ModalRequested;

    /// <summary>The card shown through <see cref="ModalRequested"/> is to be closed.</summary>
    public event Action? ModalClosed;

    private bool _discardInShell;

    /// <summary>The 16h card is open (in the shell's layer or the view's own overlay).</summary>
    internal bool DiscardOpen => _discardInShell || DiscardOverlay.IsVisible;

    private void ShowDiscard()
    {
        if (ModalRequested is { } show)
        {
            if (DiscardCard.Parent is Border overlay) overlay.Child = null; // moves to the shell's layer
            _discardInShell = true;
            show(DiscardCard);
        }
        else DiscardOverlay.IsVisible = true;
        Dispatcher.UIThread.Post(() => DiscardKeep.Focus(), DispatcherPriority.Input);
    }

    /// <summary>The shell closed the card itself (its "Back" = Keep editing).</summary>
    internal void DiscardDismissed() => _discardInShell = false;

    private void CloseDiscard(bool focus = true)
    {
        if (_discardInShell) { _discardInShell = false; ModalClosed?.Invoke(); }
        DiscardOverlay.IsVisible = false;
        if (focus) SaveButton.Focus();
    }

    /// <summary>
    /// Changes not saved yet (16h): any setting the page shows differs from the saved one, a name in the "add" field, or
    /// a custom interval that is not a valid number any more.
    /// </summary>
    internal bool HasChanges()
    {
        var d = Draft();
        var s = _initial;
        if (!string.IsNullOrWhiteSpace(ChannelBox.Text)) return true;
        if (CustomSelected && SelectedInterval() is null) return true;
        var keys = _app.Host.OwnKeysEnabled ? new CustomApiKeys(ApiId.Text?.Trim() ?? "", ApiHash.Text?.Trim() ?? "") : _initialKeys;
        return !d.AllChannels.SequenceEqual(s.AllChannels, StringComparer.OrdinalIgnoreCase)
               || d.Mode != s.Mode || d.LatestCount != s.LatestCount || d.Keywords != s.Keywords
               || d.LatestOrientation != s.LatestOrientation || d.KeywordOrientation != s.KeywordOrientation
               || d.AutoUpdate != s.AutoUpdate || d.IntervalMinutes != s.IntervalMinutes || d.CacheLimitGb != s.CacheLimitGb
               || d.Language != s.Language || d.Target != s.Target || keys != _initialKeys;
    }

    /// <summary>
    /// The system "Back" (HANDOFF 18, table): closes what is open on top first; true when the page stays. Without changes
    /// the page goes back at once; with changes it asks (16h). While "Checking…" it stops the check.
    /// </summary>
    public bool HandleBack()
    {
        if (DiscardOpen) { CloseDiscard(); return true; }                // = "Keep editing"
        if (CfgOverlay.IsVisible) { CloseConfig(); return true; }        // = "Cancel", the draft unchanged
        if (_saving) { _saveCts?.Cancel(); return true; }
        if (!HasChanges()) return false;
        ShowDiscard();
        return true;
    }
}

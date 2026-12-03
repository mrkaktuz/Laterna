using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Twp.App.Controls;
using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// The phone page of "What to show" (HANDOFF 9, 16a–16j): no status card (it is on the home page), no Windows-only rows
/// (position, start with Windows, open folder), "Where to set" after the interval, Save across the footer, "Set up" as a
/// page of its own and "Back" that asks before unsaved changes are lost.
/// </summary>
/// <summary>A block of the phone's settings page to scroll to.</summary>
public enum SettingsBlock { Top, Channels, Source, Interval, Target, Language }

/// <summary>Stage 4: which phone page a <see cref="SettingsView"/> is.</summary>
public enum PhoneSettingsPage
{
    /// <summary>23a: the wallpaper, downloads and app settings (gear on the home page).</summary>
    General,
    /// <summary>Until the channel page (I4): the channel list and "What to take" for all.</summary>
    Sources,
}

public partial class SettingsView
{
    private readonly List<RadioButton> _targetButtons = [];
    private readonly List<RadioButton> _fitButtons = [];

    /// <summary>The page's title changed ("What to show", or the mode while "Set up" is open).</summary>
    public event Action? PageTitleChanged;

    /// <summary>The title of the page bar: the mode while its "Set up" page is open (16f, 16g).</summary>
    public string PageTitle => CfgOverlay.IsVisible ? ModeText() : T.Get(_phonePage == PhoneSettingsPage.General ? "gs.title" : "set.channels");

    private void InitPhone(InputElement keyRoot)
    {
        StatusCard.IsVisible = false;
        foreach (var box in new[] { CacheGb, CustomValue }) { box.Width = 140; box.Classes.Add("phone"); } // Д8ж
        SwitchesCard.IsVisible = false;   // position (9r) and "Start with Windows"
        OpenFolder.IsVisible = false;
        TargetSection.IsVisible = true;
        IntervalNote.IsVisible = true;
        IntervalNote.Text = T.Get("set.int.phoneNote");
        IntervalHelp.Text = T.Get("set.int.helpPhone");
        // 0.3.0: the app checks; the banner on "Wallpapers" downloads and installs an update when the person taps "Update".
        var screens = _app.Host.UsesScreens;
        AutoUpdateText.Text = T.Get("upd.autoPhone"); // it checks; installing is the person's tap
        AutoUpdateHelp.Text = T.Get(screens ? "selfupd.autoHelp" : "upd.autoHelpPhone");
        Avalonia.Automation.AutomationProperties.SetName(AutoUpdate, AutoUpdateText.Text);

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

        // rc.12 (Д9е): "How to fit" — Fill / Fit / Stretch, the text of the chosen one under them; Windows' other ways = Fill.
        FitPSection.IsVisible = true;
        FitPLabel.Text = T.Get("set.fitP");
        Avalonia.Automation.AutomationProperties.SetName(FitPs, T.Get("set.fitP"));
        var fitNow = _initial.Fit is WallpaperFit.Fit or WallpaperFit.Stretch ? _initial.Fit : WallpaperFit.Fill;
        foreach (var (fit, key) in new[] { (WallpaperFit.Fill, "fill"), (WallpaperFit.Fit, "fit"), (WallpaperFit.Stretch, "stretch") })
        {
            var b = new RadioButton { Classes = { "seg" }, GroupName = "fitp", Content = T.Get($"set.fitP.{key}"), Tag = fit, Name = $"FitP_{key}" };
            if (_fitButtons.Count == 0) b.Classes.Add("first");
            b.IsChecked = fitNow == fit;
            b.IsCheckedChanged += (_, _) => UpdateFitPHelp();
            _fitButtons.Add(b);
            FitPs.Children.Add(b);
        }
        UpdateFitPHelp();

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

        // Stage 4 (П6, П12): "Check channels" and "Theme" as segments; the page is arranged into its groups below.
        SyncLabel.Text = T.Get("set.sync");
        Avalonia.Automation.AutomationProperties.SetName(SyncHours, T.Get("set.sync"));
        foreach (var hours in TwpSettings.SyncHourPresets)
        {
            var b = new RadioButton { Classes = { "seg" }, GroupName = "sync", Content = T.Get($"set.int.{hours * 60}"), Tag = hours };
            if (_syncButtons.Count == 0) b.Classes.Add("first");
            b.IsChecked = _initial.SyncInterval == TimeSpan.FromHours(hours);
            _syncButtons.Add(b);
            SyncHours.Children.Add(b);
        }
        foreach (var b in _networkButtons) b.IsCheckedChanged += (_, _) => UpdateSyncHelp();
        UpdateSyncHelp();
        ThemeLabel.Text = T.Get("set.theme");
        Avalonia.Automation.AutomationProperties.SetName(Themes, T.Get("set.theme"));
        foreach (var (theme, key) in new[] { (UiTheme.System, "system"), (UiTheme.Light, "light"), (UiTheme.Dark, "dark") })
        {
            var b = new RadioButton { Classes = { "seg" }, GroupName = "theme", Content = T.Get($"set.theme.{key}"), Tag = theme };
            if (_themeButtons.Count == 0) b.Classes.Add("first");
            b.IsChecked = _initial.Theme == theme;
            _themeButtons.Add(b);
            Themes.Children.Add(b);
        }
        ArrangePhonePage();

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

    private readonly List<RadioButton> _syncButtons = [];
    private readonly List<RadioButton> _themeButtons = [];
    private readonly EvenGrid SyncHours = new() { Name = "SyncHours", Columns = 4 };
    private readonly EvenGrid Themes = new() { Name = "Themes", Columns = 3 };
    private readonly TextBlock SyncLabel = new() { Classes = { "label" } };
    private readonly TextBlock SyncHelp = new() { Classes = { "help" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock ThemeLabel = new() { Classes = { "label" } };

    private int SelectedSyncHours() =>
        _syncButtons.FirstOrDefault(b => b.IsChecked == true)?.Tag is int h ? h : (int)_initial.SyncInterval.TotalHours;

    private UiTheme SelectedTheme() => _themeButtons.FirstOrDefault(b => b.IsChecked == true)?.Tag is UiTheme t ? t : _initial.Theme;

    private void UpdateSyncHelp() => SyncHelp.Text = T.Get(SelectedNetwork() == SyncNetwork.Any ? "set.sync.helpAny" : "set.sync.helpWifi");

    /// <summary>
    /// Stage 4 (П6): the general page in three groups — wallpapers (interval, where to set), downloads (check channels,
    /// network, cache), the app (theme, language, updates, own keys, About, sign out); the channels and "What to take"
    /// are not here. The sources page (until I4) has only those two.
    /// </summary>
    private void ArrangePhonePage()
    {
        if (Scroll.Content is not StackPanel content) return;
        static Control Detach(Control c) { if (c.Parent is Panel p) p.Children.Remove(c); return c; }
        var channels = (Control)ChannelLabel.Parent!;
        var source = (Control)SourceLabel.Parent!;
        var interval = (Control)IntervalLabel.Parent!;
        var cache = (Control)CacheLabel.Parent!;
        var lang = (Control)LangLabel.Parent!;
        var autoUpdate = (Control)AutoUpdate.Parent!.Parent!;
        content.Children.Clear();
        if (_phonePage == PhoneSettingsPage.Sources)
        {
            content.Children.Add(channels);
            content.Children.Add(source);
            return;
        }
        foreach (var c in new[] { cache, lang, autoUpdate, KeysSection, AboutLink, LogoutSeparator, LogoutButton }) Detach(c);
        var sync = new StackPanel { Name = "SyncSection", Children = { SyncLabel, new Border { Classes = { "segs" }, Child = SyncHours }, SyncHelp } };
        var theme = new StackPanel { Name = "ThemeSection", Children = { ThemeLabel, new Border { Classes = { "segs" }, Child = Themes } } };
        // П6: "About" and "Sign out" as a card list (rows 52: icon 20, Medium text; About with a chevron, Sign out Danger).
        var aboutList = AboutCard();
        Scroll.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden; // no bar at rest
        // 0.3.0 (31u): no "Wallpapers" group — how often and where are a screen's "Change", the way of placing is a mix's.
        var screens = _app.Host.UsesScreens;
        if (!screens) content.Children.Add(Group("gs.wall", first: true, interval, TargetSection, FitPSection)); // rc.12 (Д9е): after "Where to set"
        if (screens) content.Children.Add(Group("gs.dl", first: true, sync, NetworkSection, cache, StorageLabel(), StorageCard()));
        else content.Children.Add(Group("gs.dl", first: false, sync, NetworkSection, cache));
        if (screens && _app.Host.AskNotifications is not null) content.Children.Add(Group("gs.nt", first: false, NotificationsCard()));
        if (screens && _app.Host.AskBatteryUnrestricted is not null) content.Children.Add(Group("gs.bg", first: false, BackgroundCard()));
        if (screens) content.Children.Add(Group("gs.app", first: false, theme, lang, autoUpdate, KeysSection, HintsCard(), aboutList));
        else content.Children.Add(Group("gs.app", first: false, theme, lang, autoUpdate, KeysSection, aboutList));
        content.Children.Add(_diagnostics = DiagnosticsGroup());
    }

    // ---- rc.10: the hidden "Diagnostics" (26q): five taps on the title show it, leaving the page hides it ----

    private StackPanel? _diagnostics;

    /// <summary>"Save log" was tapped (the page asks where, through the system's dialog).</summary>
    public event Action? SaveLogRequested;

    private StackPanel DiagnosticsGroup()
    {
        var text = new TextBlock { Text = T.Get("set.logSave"), FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
        LineIcon Ic(string key, double size, string brush, Thickness margin)
        {
            var i = new LineIcon { Size = size, VerticalAlignment = VerticalAlignment.Center, Margin = margin };
            i[!LineIcon.DataProperty] = this.GetResourceObservable(key).ToBinding();
            i[!LineIcon.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
            return i;
        }
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var down = Ic("Icon.download", 16, "Muted", default);
        Grid.SetColumn(text, 1);
        Grid.SetColumn(down, 2);
        grid.Children.AddRange([Ic("Icon.file", 20, "Text", new Thickness(0, 0, 12, 0)), text, down]);
        var save = new Button { Name = "SaveLog", Content = grid, MinHeight = 52, Padding = new Thickness(16, 0), Background = Avalonia.Media.Brushes.Transparent,
            BorderThickness = default, CornerRadius = default, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(save, T.Get("set.logSave"));
        save.Click += (_, _) => SaveLogRequested?.Invoke();
        // 0.3.1 (32s3): «Почати з нуля» — the last row, Danger.
        var dline = new Border { Height = 1 };
        dline[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        var cardRows = new StackPanel { Children = { save } };
        if (_app.Host.UsesScreens) cardRows.Children.AddRange([dline, Row("StartOver", "Icon.rotCcw", T.Get("gs.reset"), "Danger", T.Get("gs.resetHelp"), () => StartOverRequested?.Invoke())]);
        var card = new Border { Name = "DiagnosticsCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true, Child = cardRows };
        card[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        var help = new TextBlock { Text = T.Get("set.logHelp"), FontSize = 13, LineHeight = 18, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, -12, 0, 0) };
        help[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var blocks = new List<Control>();
        if (_app.Host.UsesScreens && _app.Host.Updater is { } updater) blocks.Add(UpdateChannelBlock(updater));
        blocks.AddRange([card, help]);
        var group = Group("gs.diag", first: false, [.. blocks]);
        group.IsVisible = false;
        return group;
    }

    private static DateTime _lastChannelCheck = DateTime.MinValue;

    /// <summary>A short notice of the page (the shell shows it).</summary>
    public event Action<string>? ToastRequested;

    /// <summary>
    /// 0.3.0 (31u3): the channel this install updates on — stable / beta / dev. A tap only chooses (nothing is downloaded
    /// or installed); the build's own channel means "as built" (null); a check follows at once.
    /// </summary>
    private StackPanel UpdateChannelBlock(Twp.Core.Update.Updater updater)
    {
        var label = new TextBlock { Text = T.Get("set.updCh"), Classes = { "label" } };
        var segs = new Twp.App.Controls.EvenGrid { Rows = 1, Name = "UpdateChannels" };
        Avalonia.Automation.AutomationProperties.SetName(segs, T.Get("set.updCh"));
        var group = "updch-" + Guid.NewGuid().ToString("N");
        var current = updater.Channel;
        foreach (var (channel, key) in new[] { (Twp.Core.Update.ReleaseChannel.Stable, "stable"), (Twp.Core.Update.ReleaseChannel.Beta, "beta"), (Twp.Core.Update.ReleaseChannel.Dev, "dev") })
        {
            var b = new RadioButton { Classes = { "seg" }, GroupName = group, Name = $"UpdCh_{key}", Content = T.Get($"set.updCh.{key}"), IsChecked = current == channel };
            if (segs.Children.Count == 0) b.Classes.Add("first");
            Avalonia.Automation.AutomationProperties.SetHelpText(b, T.Get("set.updChHelp"));
            b.IsCheckedChanged += (_, _) =>
            {
                if (b.IsChecked != true || updater.Channel == channel) return;
                updater.ChooseChannel(channel == updater.OwnChannel ? null : channel);
                ToastRequested?.Invoke(T.Get("set.updChDone", ("channel", T.Get($"set.updCh.{key}"))));
                // As a tap on the version: at most one check in 30 s (GitHub's limit for an address).
                if (DateTime.UtcNow - _lastChannelCheck < TimeSpan.FromSeconds(30)) return;
                _lastChannelCheck = DateTime.UtcNow;
                _ = Task.Run(async () =>
                {
                    try { await updater.CheckNowAsync(); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Warn($"Update check after the channel change failed ({ex.GetType().Name})."); }
                });
            };
            segs.Children.Add(b);
        }
        var help = new TextBlock { Text = T.Get("set.updChHelp"), FontSize = 13, LineHeight = 18, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        help[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        return new StackPanel { Name = "UpdateChannelSection", Children = { label, new Border { Classes = { "segs" }, Child = segs }, help } };
    }

    /// <summary>Shows the hidden group and scrolls to it (the page is made again when it is opened next time).</summary>
    internal void ShowDiagnostics()
    {
        if (_diagnostics is null || _diagnostics.IsVisible) return;
        _diagnostics.IsVisible = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _diagnostics.BringIntoView(), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Leaving the page hides the group again.</summary>
    internal void HideDiagnostics() { if (_diagnostics is not null) _diagnostics.IsVisible = false; }

    internal bool DiagnosticsShown => _diagnostics?.IsVisible == true;


    // ---- 0.3.1 (В10, 32s1, 32t2): «Сповіщення» — two switches; off in Android → off here with a way to its settings ----

    private static readonly SemaphoreSlim NotifyGate = new(1, 1);

    private StackPanel NotificationsCard()
    {
        var host = _app.Host;
        var refused = host.NotificationsRefused?.Invoke() == true;
        var allowed = host.NotificationsAllowed?.Invoke() == true;
        // Review: the saved values (not asked yet — as saved; the first one turned on asks); refused in Android — off.
        ToggleSwitch Switch(string name, bool on) => new() { Name = name, IsChecked = on && !refused, OnContent = "", OffContent = "", IsEnabled = !refused, VerticalAlignment = VerticalAlignment.Center };
        var s = _app.Engine.Settings;
        var news = Switch("NotifyNew", s.NotifyNew);
        var upd = Switch("NotifyUpdates", s.NotifyUpdates);
        Grid Row(ToggleSwitch sw, string title, string help)
        {
            var t = new TextBlock { Text = title, FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Medium, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            var h = new TextBlock { Text = refused ? T.Get("nt.sysOff") : help, FontSize = 12, LineHeight = 16, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            h[!TextBlock.ForegroundProperty] = this.GetResourceObservable(refused ? "Warn" : "Muted").ToBinding();
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { t, h } };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, MinHeight = 56, Margin = new Thickness(16, 6), Opacity = refused ? 0.4 : 1 };
            Grid.SetColumn(sw, 1);
            g.Children.AddRange([texts, sw]);
            Avalonia.Automation.AutomationProperties.SetName(sw, title);
            return g;
        }
        void Changed(ToggleSwitch sw)
        {
            var on = sw.IsChecked == true;
            // Turning one on without the permission asks for it (only here and on the offer card).
            if (on && host.NotificationsAllowed?.Invoke() != true) host.AskNotifications?.Invoke();
            // Review: only this switch's value, on the settings as they are when it is applied (one after another).
            var isNew = sw == news;
            _ = Task.Run(async () =>
            {
                await NotifyGate.WaitAsync();
                try { var now = _app.Engine.Settings; _app.Engine.ApplySettings(isNew ? now with { NotifyNew = on } : now with { NotifyUpdates = on }); }
                finally { NotifyGate.Release(); }
            });
        }
        news.IsCheckedChanged += (_, _) => Changed(news);
        upd.IsCheckedChanged += (_, _) => Changed(upd);
        var line = new Border { Height = 1 };
        line[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        var card = new Border { Name = "NotificationsCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new StackPanel { Children = { Row(news, T.Get("nt.new"), T.Get("nt.newHelp")), line, Row(upd, T.Get("nt.upd"), T.Get("nt.updHelp")) } } };
        card[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        var panel = new StackPanel { Children = { card } };
        if (refused)
        {
            var open = new Button { Name = "NotifyOpenSystem", MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Left, Classes = { "outline" }, Margin = new Thickness(0, 8, 0, 0),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = T.Get("nt.sysOpen"), VerticalAlignment = VerticalAlignment.Center }, MixUi.Icon("Icon.ext", 16, "Text") } } };
            open.Click += (_, _) => host.OpenNotificationSettings?.Invoke();
            panel.Children.Add(open);
        }
        return panel;
    }

    // ---- 0.3.6 (owner, 03.12): «Робота у фоні» — Android's battery limits off (no notification), and «Працювати постійно» ----

    private StackPanel BackgroundCard()
    {
        var host = _app.Host;
        var free = host.BatteryUnrestricted?.Invoke() == true;
        TextBlock Title(string text) => new() { Text = text, FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Medium, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        TextBlock Help(string text)
        {
            var h = new TextBlock { Text = text, FontSize = 12, LineHeight = 16, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Classes = { "may-wrap" } };
            h[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            return h;
        }
        // 1. The battery: once allowed, Android does not hold back the jobs — nothing in the shade.
        var batteryTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Title(T.Get("bg.battery")), Help(T.Get(free ? "bg.batteryOn" : "bg.batteryHelp")) } };
        Control battery;
        if (free)
            battery = new Border { Name = "BatteryRow", MinHeight = 56, Padding = new Thickness(16, 6), Child = batteryTexts };
        else
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
            var ext = MixUi.Icon("Icon.ext", 16, "Muted");
            Grid.SetColumn(ext, 1);
            grid.Children.AddRange([batteryTexts, ext]);
            var b = new Button { Name = "BatteryRow", Content = grid, MinHeight = 56, Padding = new Thickness(16, 6), Background = Avalonia.Media.Brushes.Transparent,
                BorderThickness = default, CornerRadius = default, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(b, T.Get("bg.battery"));
            b.Click += (_, _) => host.AskBatteryUnrestricted?.Invoke();
            battery = b;
        }
        // 2. «Працювати постійно»: off by default; the help says when to turn it on.
        var sw = new ToggleSwitch { Name = "KeepAlive", IsChecked = _app.Engine.Settings.KeepAlive, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(sw, T.Get("bg.keep"));
        sw.IsCheckedChanged += (_, _) =>
        {
            var on = sw.IsChecked == true;
            // Its notification needs the permission (without it Android runs the service with no notification shown).
            if (on && host.NotificationsAllowed?.Invoke() == false && host.NotificationsRefused?.Invoke() != true) host.AskNotifications?.Invoke();
            _ = Task.Run(async () =>
            {
                await NotifyGate.WaitAsync();
                try { _app.Engine.ApplySettings(_app.Engine.Settings with { KeepAlive = on }); }
                finally { NotifyGate.Release(); }
            });
        };
        var keepTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Title(T.Get("bg.keep")), Help(T.Get("bg.keepHelp")) } };
        var keep = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, MinHeight = 56, Margin = new Thickness(16, 6) };
        Grid.SetColumn(sw, 1);
        keep.Children.AddRange([keepTexts, sw]);
        var line = new Border { Height = 1 };
        line[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        var card = new Border { Name = "BackgroundCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new StackPanel { Children = { battery, line, keep } } };
        card[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        return new StackPanel { Children = { card } };
    }

    // ---- 0.3.1 (E9, 32s): «Місце на телефоні» — the pictures (with a bar against the limit), the index, «Очистити кеш» ----

    /// <summary>«Очистити кеш» (the page asks first with what would be freed, 32s5).</summary>
    public event Action? ClearCacheRequested;

    private TextBlock StorageLabel() => new() { Text = T.Get("gs.store"), FontSize = 13, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 16, 0, 6) };

    private StackPanel StorageCard()
    {
        static string Size(long b)
        {
            var uk = T.Culture.TwoLetterISOLanguageName == "uk";
            return b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.0", T.Culture) + "\u00a0" + (uk ? "ГБ" : "GB")
                : (b / 1048576.0).ToString("0.0", T.Culture) + "\u00a0" + (uk ? "МБ" : "MB");
        }
        var used = _app.Engine.PicturesBytes();
        var limit = _app.Engine.Settings.CacheLimitGb;
        var (idxBytes, idxPics) = _app.Engine.IndexSize;
        Grid Line(string name, string title, string value)
        {
            var t = new TextBlock { Text = title, FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
            var v = new TextBlock { Name = name, Text = value, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = Avalonia.Media.TextWrapping.Wrap, TextAlignment = Avalonia.Media.TextAlignment.Right };
            v[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, MinHeight = 44, Margin = new Thickness(16, 0) };
            Grid.SetColumn(v, 1);
            g.Children.AddRange([t, v]);
            return g;
        }
        var pics = Line("StorePics", T.Get("gs.storePics"), T.Get("set.cacheUsed", ("used", (used / (double)(1L << 30)).ToString("0.0", T.Culture)), ("limit", limit)));
        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(16, 0, 16, 10), ClipToBounds = true };
        track[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        var share = limit <= 0 ? 0 : Math.Clamp(used / (limit * (double)(1L << 30)), 0, 1);
        var bar = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        bar[!Border.BackgroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        track.Child = bar;
        track.SizeChanged += (_, e) => bar.Width = e.NewSize.Width * share;
        var line = new Border { Height = 1 };
        line[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        var idx = Line("StoreIdx", T.Get("gs.storeIdx"), T.Get("gs.storeIdxV", ("size", Size(idxBytes)), ("n", idxPics)));
        var card = new Border { Name = "StorageCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new StackPanel { Children = { pics, track, line, idx } } };
        card[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        var help = new TextBlock { Text = T.Get("gs.storeHelp"), FontSize = 12, LineHeight = 16, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) };
        help[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var clear = new Button { Name = "ClearCache", MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Left, Classes = { "outline" },
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { MixUi.Icon("Icon.trash", 16, "Text"), new TextBlock { Text = T.Get("gs.clear"), VerticalAlignment = VerticalAlignment.Center } } } };
        clear.Click += (_, _) => ClearCacheRequested?.Invoke();
        return new StackPanel { Children = { card, help, clear } };
    }

    /// <summary>0.3.1: «Пройти тур знову» (the page asks first, 32s2).</summary>
    public event Action? TourRequested;

    /// <summary>0.3.1: «Почати з нуля» in the hidden "Diagnostics" (the page asks first, 32s4).</summary>
    public event Action? StartOverRequested;

    /// <summary>A row of a settings card: an icon 20, the text (and a second line), the whole row taps.</summary>
    private Button Row(string name, string iconKey, string text, string brush, string? sub, Action click)
    {
        var icon = new LineIcon { Size = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        icon[!LineIcon.DataProperty] = this.GetResourceObservable(iconKey).ToBinding();
        icon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
        var title = new TextBlock { Text = text, FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Medium, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        title[!TextBlock.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (sub is not null)
        {
            var st = new TextBlock { Text = sub, FontSize = 12, LineHeight = 16, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            st[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            texts.Children.Add(st);
        }
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(texts, 1);
        grid.Children.AddRange([icon, texts]);
        var b = new Button { Name = name, Content = grid, MinHeight = 52, Padding = new Thickness(16, 8), Background = Avalonia.Media.Brushes.Transparent,
            BorderThickness = default, CornerRadius = default, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    private Border HintsCard()
    {
        // 0.3.1 (32s1): «Пройти тур знову»; off with 19+ mixes (the tour makes two). 0.3.5 (owner): «Показати підказки знову»
        // is gone — the tips stay always.
        var count = _app.Host.Mixes?.All.Count ?? 0;
        var full = count >= Twp.Core.Mixes.Mix.MaxCustom - 1;
        var tour = Row("TourAgain", "Icon.route", T.Get("gs.tour"), "Text", full ? T.Get("gs.tourFull", ("n", count)) : null, () => TourRequested?.Invoke());
        tour.IsEnabled = !full;
        if (full) tour.Opacity = 0.5;
        var card = new Border { Name = "HintsCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new StackPanel { Children = { tour } } };
        card[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        return card;
    }

    private Border AboutCard()
    {
        Button Row(Button b, TextBlock text, string icon, string brush, bool chevron)
        {
            if (text.Parent is Panel p) p.Children.Remove(text);
            text.FontWeight = Avalonia.Media.FontWeight.Medium;
            text.VerticalAlignment = VerticalAlignment.Center;
            text[!TextBlock.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
            var i = new LineIcon { Size = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            i[!LineIcon.DataProperty] = this.GetResourceObservable(icon).ToBinding();
            i[!LineIcon.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Grid.SetColumn(text, 1);
            grid.Children.Add(i);
            grid.Children.Add(text);
            if (chevron)
            {
                var c = new LineIcon { Size = 20, VerticalAlignment = VerticalAlignment.Center };
                c[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.right").ToBinding();
                c[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
                Grid.SetColumn(c, 2);
                grid.Children.Add(c);
            }
            b.Classes.Clear();
            b.Content = grid;
            b.MinHeight = 52;
            b.Margin = default;
            b.Padding = new Thickness(16, 0);
            b.CornerRadius = default;
            b.BorderThickness = default;
            b.Background = Avalonia.Media.Brushes.Transparent;
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.VerticalContentAlignment = VerticalAlignment.Center;
            return b;
        }
        var list = new StackPanel { Children = { Row(AboutLink, AboutText, "Icon.info", "Text", chevron: true) } };
        // Signed in or not is set elsewhere (LogoutButton / LogoutSeparator visibility): both rows are always in the card.
        LogoutSeparator.Margin = default;
        list.Children.Add(LogoutSeparator);
        list.Children.Add(Row(LogoutButton, LogoutText, "Icon.logout", "Danger", chevron: false));
        var card = new Border { Name = "AboutCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true, Child = list };
        card[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        return card;
    }

    /// <summary>A group of the general page: its title (13/18 SemiBold Accent), from the second one a line above it.</summary>
    private StackPanel Group(string titleKey, bool first, params Control[] blocks)
    {
        var title = new TextBlock { Text = T.Get(titleKey), FontSize = 13, LineHeight = 18, FontWeight = Avalonia.Media.FontWeight.SemiBold };
        title[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        var group = new StackPanel { Spacing = 20, Name = $"Group_{titleKey}" };
        if (!first)
        {
            var line = new Border { Height = 1, Margin = new Thickness(0, 0, 0, 0) };
            line[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
            group.Children.Add(line);
        }
        group.Children.Add(title);
        foreach (var b in blocks) group.Children.Add(b);
        return group;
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
        if (AutoApply) Scroll.Margin = new Thickness(0, 0, 0, inset); // no footer: the page stops above the navigation bar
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
            SettingsBlock.Language => LangLabel.Parent as Control,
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

    /// <summary>The phone's way of placing the picture (Fill when nothing is chosen).</summary>
    private WallpaperFit SelectedFitP() =>
        _fitButtons.FirstOrDefault(b => b.IsChecked == true)?.Tag is WallpaperFit f ? f : _initial.Fit;

    private void UpdateFitPHelp() => FitPHelp.Text = T.Get(SelectedFitP() switch
    {
        WallpaperFit.Fit => "set.fitP.fitHelp",
        WallpaperFit.Stretch => "set.fitP.stretchHelp",
        _ => "set.fitP.fillHelp",
    });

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
               || d.Language != s.Language || d.Target != s.Target || d.SyncNetwork != s.SyncNetwork
               || d.SyncHours != (int)s.SyncInterval.TotalHours || d.Theme != s.Theme || keys != _initialKeys;
    }

    /// <summary>
    /// The system "Back" (HANDOFF 18, table): closes what is open on top first; true when the page stays. Without changes
    /// the page goes back at once; with changes it asks (16h). While "Checking…" it stops the check.
    /// </summary>
    public bool HandleBack()
    {
        if (DiscardOpen) { CloseDiscard(); return true; }                // = "Keep editing"
        if (CfgOverlay.IsVisible) { CloseConfig(); return true; }        // = "Cancel", the draft unchanged
        if (AutoApply) { ApplyPendingOnBack(); return false; }           // rc.10: nothing to lose, no question
        if (_saving) { _saveCts?.Cancel(); return true; }
        if (!HasChanges()) return false;
        ShowDiscard();
        return true;
    }
}

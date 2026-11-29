using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// The phone's home page (HANDOFF 9, 14a–14l): the status card with "Next", "Hide" and "Update" (the tray menu of
/// Windows), and "What to show" in four rows that open the settings page at their block.
/// </summary>
public partial class PhoneHomeView : UserControl
{
    private readonly AppController _app;
    private string? _thumbKey;
    private bool _nextClicked;
    private readonly List<(Button Row, TextBlock Sub)> _rows = [];

    public PhoneHomeView() { InitializeComponent(); _app = null!; } // designer

    public PhoneHomeView(AppController app)
    {
        _app = app;
        InitializeComponent();
        // 14j: "Open" shows the release page in the browser (the app downloads nothing); × hides until the next version.
        UpdateOpen.Click += (_, _) =>
        {
            if (UpdateOpen.Tag is not string v) return;
            try { _app.Host.OpenUrl(Twp.Core.Update.Updater.ReleasePage(v)); }
            catch (Exception ex) { AppLog.Warn($"Could not open the browser ({ex.GetType().Name})."); }
        };
        UpdateDismiss.Click += (_, _) =>
        {
            if (UpdateOpen.Tag is string v) _app.Host.Updater?.Dismiss(v);
            if (BannerForTests is not null) BannerForTests = null;
            RefreshBanner();
        };
    }

    /// <summary>A row of "What to show" was tapped: the settings page, scrolled to this block.</summary>
    public event Action<SettingsBlock>? OpenSettings;

    /// <summary>"Sign in" of the 14i card.</summary>
    public event Action? SignIn;

    /// <summary>I7: "Set" on the home page while the first wallpaper waits for the person's choice.</summary>
    public event Action? SetFirstRequested;

    /// <summary>Texts and handlers; once the view is in the shell (the app's resources are found then).</summary>
    internal void Init()
    {
        NextText.Text = T.Get("set.next");
        HideText.Text = T.Get("home.hide");
        RefreshText.Text = T.Get("home.refresh");
        Avalonia.Automation.AutomationProperties.SetName(NextButton, T.Get("set.next"));
        Avalonia.Automation.AutomationProperties.SetName(HideButton, T.Get("home.hideName"));
        Avalonia.Automation.AutomationProperties.SetName(RefreshButton, T.Get("home.refreshName"));
        LoginTitle.Text = T.Get("tray.st.login");
        LoginBody.Text = T.Get("home.loginBody");
        SignInButton.Content = T.Get("home.signin");
        ShowLabel.Text = T.Get("set.title");
        NextButton.Click += async (_, _) => await RunAsync(() => _app.Engine.NextAsync(), next: true);
        HideButton.Click += async (_, _) => await RunAsync(_app.Engine.HideCurrentAsync, next: true);
        RefreshButton.Click += async (_, _) => await RunAsync(_app.Engine.SyncNowAsync, next: false);
        SignInButton.Click += (_, _) => SignIn?.Invoke();
        SetNowButton.Click += (_, _) => SetFirstRequested?.Invoke();
        foreach (var block in new[] { SettingsBlock.Channels, SettingsBlock.Source, SettingsBlock.Interval, SettingsBlock.Target })
            AddRow(block);
        ActualThemeVariantChanged += (_, _) => Update(); // the card's frame and status colours follow the theme (I1.6)
        Update();
    }

    private async Task RunAsync(Func<Task> action, bool next)
    {
        if (next) { _nextClicked = true; Update(); } // at once: a double tap must not queue two changes
        try { await action(); }
        catch (Exception ex) { AppLog.Warn($"Home action failed ({ex.GetType().Name})."); }
        finally { if (next) _nextClicked = false; Update(); }
    }

    private void AddRow(SettingsBlock block)
    {
        var title = new TextBlock { Text = T.Get(block switch
        {
            SettingsBlock.Channels => "set.channels",
            SettingsBlock.Source => "set.source",
            SettingsBlock.Interval => "set.interval",
            _ => "set.target",
        }), FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap };
        var sub = new TextBlock { FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "muted", "may-trim" } };
        var chevron = new LineIcon { Size = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        chevron[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        if (this.TryFindResource("Icon.right", out var g) && g is Geometry geometry) chevron.Data = geometry;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, sub } };
        Grid.SetColumn(chevron, 1);
        grid.Children.Add(texts);
        grid.Children.Add(chevron);
        var row = new Button { Classes = { "short" }, Content = grid, Name = $"Row{block}" };
        Avalonia.Automation.AutomationProperties.SetName(row, title.Text);
        row.Click += (_, _) => OpenSettings?.Invoke(block);
        if (_rows.Count > 0)
        {
            var line = new Border { Height = 1 };
            line[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
            Rows.Children.Add(line);
        }
        Rows.Children.Add(row);
        _rows.Add((row, sub));
    }

    /// <summary>14j: the version a newer release has, when its banner is wanted (tests set it).</summary>
    internal string? BannerForTests { get; set; }

    private void RefreshBanner()
    {
        var updater = _app.Host.Updater;
        var version = BannerForTests ?? (updater is { BannerWanted: true } ? updater.Status.Version : null);
        UpdateBanner.IsVisible = version is not null;
        if (version is null) return;
        UpdateBannerText.Text = T.Get("upd.banner", ("version", version));
        UpdateOpenText.Text = T.Get("upd.open");
        Avalonia.Automation.AutomationProperties.SetName(UpdateOpen, T.Get("upd.openName", ("version", version)));
        Avalonia.Automation.AutomationProperties.SetName(UpdateDismiss, T.Get("upd.dismiss"));
        UpdateOpen.Tag = version;
    }

    /// <summary>The engine's status changed, or the settings were saved (UI thread).</summary>
    internal void Update()
    {
        RefreshBanner();
        var st = StatusForTests ?? _app.Engine.Status;
        var s = _app.Engine.Settings;
        UpdateRows(s);

        // 14i: the session ended in Telegram — the card says so and offers the sign-in; the rows stay.
        var login = st.State == EngineState.Login;
        LoginPanel.IsVisible = login;
        StatusTop.IsVisible = Actions.IsVisible = !login;
        StatusCard.BorderBrush = Res(login ? "Danger" : WarnCard(st, s) ? "Warn" : "Border");
        if (login) return;

        // Priority as in the tray: login > offline > flood > sync > channels > empty > ok (14a–14h).
        var sync = SyncForTests ?? _app.Sync.Shown;
        var (iconKey, brush) = st.State switch
        {
            EngineState.Offline => ("Icon.wifiOff", "Warn"),
            EngineState.Flood => ("Icon.pending", "Warn"),
            _ when sync => (null, "Accent"),
            _ when st.ChannelProblems.Count > 0 && st.ChannelCount > 1 => ("Icon.warn", "Warn"),
            _ when WarnCard(st, s) => ("Icon.warn", "Warn"),
            _ => ((string?)null, "Text"),
        };
        StatusMark.IsVisible = sync && st.State is not (EngineState.Offline or EngineState.Flood) || iconKey is not null;
        StatusSpinner.IsVisible = sync && iconKey is null;
        StatusIcon.IsVisible = iconKey is not null;
        if (iconKey is not null && this.TryFindResource(iconKey, out var g) && g is Geometry geometry) StatusIcon.Data = geometry;
        StatusIcon.Foreground = Res(brush);
        StatusText.Text = st.State switch
        {
            EngineState.Offline or EngineState.Flood => TrayController.StatusText(st, s),
            _ when sync => T.Get("set.statusSync"),
            _ when iconKey is not null => TrayController.StatusText(st, s),
            _ => st.LastSync is { } t ? T.Get("set.statusTime", ("time", T.Time(t))) : TrayController.StatusText(st, s),
        };
        StatusCount.Text = T.Plural("set.statusCount", st.ImageCount);
        StatusCount.IsVisible = st.ImageCount > 0;   // 14h: no count before the first wallpaper

        // 14g: the wallpaper on screen is not Laterna's (set by another app): a note, no thumbnail, no "Hide".
        var ours = OursForTests ?? _app.Engine.CurrentIsOnScreen();
        // Not before Laterna has set anything (14h, the first sync): that is the phone's own wallpaper, nothing to explain.
        var external = !ours && st.CurrentKey is not null && (OursForTests is not null || SomeoneElsesWallpaper());
        // 14k: the automatic sync waits for Wi-Fi (metered network, last sync > 6 h ago); "Update" still works. A note
        // like 14g, with any status but sign-in; when both apply, 14g wins.
        // Not during a sync either ("Update" pressed on mobile data: the spinner, no "waiting" under it; design review І3-1).
        var waitWifi = !external && !sync && st.State is not (EngineState.Offline or EngineState.Flood)
            && (WaitWifiForTests ?? _app.Engine.WaitingForUnmetered);
        // I7: nothing set yet, the person pressed "Not now" — the note and "Set" (the question again); it wins over 14k.
        var notSet = st.State != EngineState.Login && (NotSetForTests ?? (_app.Engine.AwaitingFirstChoice && st.CurrentKey is null));
        if (notSet) waitWifi = false;
        NoteRow.IsVisible = external || waitWifi || notSet;
        NoteText.Text = T.Get(notSet ? "home.notSet" : external ? "home.external" : "home.waitWifi");
        if (this.TryFindResource(external || notSet || !waitWifi ? "Icon.info" : "Icon.wifi", out var info) && info is Geometry ig) NoteIcon.Data = ig;
        SetNowButton.IsVisible = notSet;
        SetNowText.Text = T.Get("home.setNow");
        SetNowButton.IsEnabled = st.ImageCount > 0 && (NotSetForTests is not null || _app.Engine.FirstCandidate is not null);

        var changing = _nextClicked || _app.Engine.IsChanging;
        NextButton.IsEnabled = st.CanAdvance && !changing && !notSet;
        NextButton.Classes.Set("primary", !notSet);   // 14m: the card's "Set wallpaper" is the one Accent button
        NextIcon.IsVisible = !changing;
        NextSpinner.IsVisible = changing;
        HideButton.IsEnabled = ours && st.CurrentKey is not null && !changing && !notSet;
        RefreshButton.IsEnabled = st.State is EngineState.Ok or EngineState.Empty && !sync;

        var path = ours ? ThumbForTests ?? _app.Engine.CurrentFilePath() : null;
        if (path is null)
        {
            _thumbKey = null;
            var old = Thumb.Source as IDisposable;
            Thumb.Source = null;
            old?.Dispose();
            ThumbMark.IsVisible = true;
        }
        else if (path != _thumbKey)
        {
            _thumbKey = path;
            _ = LoadThumbAsync(path);
        }
    }

    /// <summary>Renders of the states (UI tests): the status and "is the wallpaper ours" as given.</summary>
    internal EngineStatus? StatusForTests { get; set; }
    internal bool? SyncForTests { get; set; }
    internal string? ThumbForTests { get; set; }
    internal bool? OursForTests { get; set; }
    internal bool? WaitWifiForTests { get; set; }
    internal bool? NotSetForTests { get; set; }

    /// <summary>A wallpaper is on screen that Laterna did not set (the platform says so; "cannot tell" is not that).</summary>
    private bool SomeoneElsesWallpaper()
    {
        try { return _app.Host.Wallpaper.CurrentPath() is { } p && !string.Equals(Path.GetFileName(p), _app.Engine.Current?.CacheFileName, StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    /// <summary>14f: nothing for the chosen words / in the channel, or the channel is missing — the card's frame is Warn.</summary>
    private static bool WarnCard(EngineStatus st, TwpSettings s) =>
        st.State != EngineState.Login && (st.ProtectedChannel || st.ChannelNotFound || st.NothingFound || st.State == EngineState.Empty)
        && !(st.ChannelProblems.Count > 0 && st.ChannelCount > 1);

    private void UpdateRows(TwpSettings s)
    {
        if (_rows.Count < 4) return;
        var channels = s.AllChannels;
        _rows[0].Sub.Text = channels.Count == 1 ? "@" + channels[0] : T.Get("home.chMore", ("channel", channels[0]), ("n", channels.Count - 1));
        _rows[1].Sub.Text = SettingsView.SummaryOf(s.Mode, s.LatestCount, s.Keywords, s.LatestOrientation, s.KeywordOrientation,
            _app.Engine.PickedCount, channels.Count > 1).Text;
        _rows[2].Sub.Text = T.Every(s.IntervalMinutes);
        _rows[3].Sub.Text = T.Get(s.Target switch
        {
            WallpaperScreen.Home => "home.target.home",
            WallpaperScreen.Lock => "home.target.lock",
            _ => "home.target.both",
        });
    }

    private async Task LoadThumbAsync(string path)
    {
        Bitmap? bmp = null;
        try { bmp = await Task.Run(() => { using var fs = File.OpenRead(path); return Bitmap.DecodeToWidth(fs, 144); }); }
        catch (Exception ex) { AppLog.Warn($"Thumbnail not shown ({ex.GetType().Name})."); }
        if (bmp is null) { ThumbMark.IsVisible = Thumb.Source is null; return; }
        if (_thumbKey != path) { bmp.Dispose(); return; }
        var old = Thumb.Source as IDisposable;
        Thumb.Source = bmp;
        ThumbMark.IsVisible = false;
        old?.Dispose();
    }

    /// <summary>The page is gone: the thumbnail is not left to the finalizer.</summary>
    internal void OnClosed()
    {
        var old = Thumb.Source as IDisposable;
        Thumb.Source = null;
        old?.Dispose();
    }

    private IBrush Res(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Transparent;
}

/// <summary>The blocks of "What to show" the home page's rows open (BringIntoView with 16 above).</summary>
public enum SettingsBlock { Top, Channels, Source, Interval, Target }

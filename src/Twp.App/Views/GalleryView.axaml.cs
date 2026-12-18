using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// The gallery: a tab per saved channel, thumbnails from Telegram in a virtualized grid
/// loaded page by page while scrolling, ticks saved at once, and a zoomed view with the original (from the cache or
/// downloaded once into it).
/// </summary>
public partial class GalleryView : UserControl
{
    public const double MinTileWidth = 160;
    public const double Gap = 8;
    /// <summary>A page is asked when the end of the list is this many rows away.</summary>
    private const int LoadAheadRows = 2;
    /// <summary>Thumbnails are decoded this big (long side); the zoomed original at most this big.</summary>
    private const int ThumbSide = 400;
    private const int OriginalSide = 2560;

    private readonly AppController _app;
    private readonly bool _phone;
    private readonly string? _onlyChannel;

    /// <summary>
    /// variant B: "what I take" marks instead of ticks — a taken tile has an Accent frame and a check in its
    /// corner, the others are dimmed; no ticking. Null: the usual ticks ("Selected").
    /// </summary>
    internal Func<ChannelImage, bool>? TakenMarks { get; set; }

    /// <summary>
    /// rc.12: plain tiles — no tick, no mark, no dimming (a channel turned off, "By word" with no words).
    /// Set together with <see cref="TakenMarks"/> (nothing is ticked by a tap: it opens the view).
    /// </summary>
    internal bool Plain { get; set; }

    /// <summary>The tiles on screen show the current marks or ticks again.</summary>
    internal void RefreshMarks()
    {
        foreach (var t in _live.ToList()) t.Refresh();
        foreach (var a in _liveAlbums.ToList()) a.Refresh();
    }
    private readonly List<TabState> _tabs = [];
    private TabState? _tab;
    private readonly ObservableCollection<object> _rows = [];
    private readonly HashSet<TileView> _live = [];
    private readonly CancellationTokenSource _closing = new();
    private ScrollViewer? _scroll;
    private int _cols = 4;
    private double _tileWidth = MinTileWidth;
    private DateTimeOffset? _waitUntil;
    private bool _offline;

    /// <summary>The filters: shared by every tab and every gallery window until the app quits; never in settings.json.</summary>
    internal static GalleryFilter SharedFilter = GalleryFilter.None;
    private GalleryFilter _filter = SharedFilter;
    /// <summary>Pages loaded on their own because nothing loaded passes the filters (≤ <see cref="FilterPages"/> per change).</summary>
    private int _filterPages;
    private const int FilterPages = 3;
    private readonly List<RadioButton> _orientButtons = [];
    private Action? _confirmed;
    private bool _narrow;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(15) };

    // Zoomed view
    private List<ChannelImage> _viewList = [];
    private int _viewIndex = -1;
    private CancellationTokenSource? _viewCts;
    private Bitmap? _viewBitmap;
    private readonly SemaphoreSlim _decodeGate = new(1, 1);

    /// <summary>Decoded thumbnails held right now (tests: only the visible rows and a few around them).</summary>
    internal int LiveBitmaps => _live.Count(t => t.HasBitmap);

    internal int Columns => _cols;
    internal IReadOnlyList<string> TabNames => [.. _tabs.Select(t => t.Channel)];
    internal string? ActiveTab => _tab?.Channel;
    internal int LoadedCount => _tab?.Images.Count ?? 0;
    internal bool ViewerOpen => Viewer.IsVisible;

    public GalleryView() : this(null!) { } // designer

    /// <summary>"Done" / Escape: the host closes (the window, or the phone's page goes back).</summary>
    internal event Action? CloseRequested;

    /// <param name="onlyChannel">The gallery of one channel on its page — no tabs.</param>
    public GalleryView(AppController app, bool phone = false, string? onlyChannel = null)
    {
        _app = app;
        _phone = phone;
        _onlyChannel = onlyChannel;
        ThumbMemory.LimitBytes = app.Host.WindowLayout ? ThumbMemory.DesktopBytes : ThumbMemory.PhoneBytes; // 0.4.2
        InitializeComponent();
        OnlyPicked.Content = T.Get("gal.onlyPicked");
        ModeHintText.Text = T.Get("gal.modeHint");
        LimitText.Text = T.Get("gal.limit");
        ErrText.Text = T.Get("gal.err");
        RetryText.Text = T.Get("login.retry");
        DoneButton.Content = T.Get("gal.done");
        ViewBackText.Text = T.Get("about.back");
        AutomationProperties.SetName(ViewPrev, T.Get("gal.prev"));
        AutomationProperties.SetName(ViewNext, T.Get("gal.next"));
        ToolTip.SetTip(ViewPrev, T.Get("gal.prev"));
        ToolTip.SetTip(ViewNext, T.Get("gal.next"));
        InitFilters();
        InitSelection();
        InitTabArrows();

        Rows.ItemsSource = _rows;
        Rows.ItemTemplate = new FuncDataTemplate<object>((item, _) => item switch
        {
            TileRow r => Inset(BuildRow(r)),
            FooterRow f => Inset(BuildFooter(f)),
            IndexEndRow => Inset(BuildIndexEnd()),
            HeaderRow => Hold(_header!, default),
            CenterRow => Inset(Hold(CenterState, new Thickness(0, 8, 0, 16))),
            _ => new Panel(),
        }, supportsRecycling: false);
        Rows.TemplateApplied += (_, e) =>
        {
            _scroll = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
            if (_scroll is not null) _scroll.ScrollChanged += (_, _) => { MaybeLoadMore(); Frames.Scrolled(this, _tab?.Channel); };
        };
        Rows.SelectionChanged += (_, _) => { if (Rows.SelectedIndex >= 0) Rows.SelectedIndex = -1; }; // rows are not chosen
        Rows.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5) Relayout(); };

        foreach (var channel in onlyChannel is null ? app.Engine.Settings.AllChannels : [onlyChannel]) AddTab(channel);
        if (onlyChannel is not null) TabBar.IsVisible = Footer.IsVisible = ModeHint.IsVisible = false; // its page has the rest
        DoneButton.Click += (_, _) => CloseRequested?.Invoke();
        RetryButton.Click += (_, _) => { ErrBanner.IsVisible = false; if (_tab is { } t) { t.Error = false; _ = LoadMoreAsync(t); } };
        OnlyPicked.IsCheckedChanged += (_, _) => { _filterPages = 0; Rebuild(); if (_phone) UpdatePhoneFilters(); };
        ViewBack.Click += (_, _) => CloseViewer();
        ViewPrev.Click += (_, _) => Step(-1);
        ViewNext.Click += (_, _) => Step(+1);
        ViewPick.Click += (_, _) => { if (CurrentViewed is { } i) Toggle(i); };
        ViewStage.PointerPressed += (_, e) =>
        {
            // A click on the dark field around the picture closes the view (the picture and the arrows do not); not on a
            // phone, where a swipe starts there ("Back" closes it).
            if (e.Source == ViewStage && !_phone) CloseViewer();
        };
        _clock.Tick += (_, _) => UpdateWait();
        app.Engine.StatusChanged += OnStatus;
        TelegramWait.Asked += OnTelegramWait; // 0.4.1: the waits the library sits out show here too
        _app.Engine.PhotosChanged += OnPhotosChanged; // 0.4.2: a channel's photos on or off — its page reads again
        // 0.4.3: back on screen (the phone's app back from the background, its activity made again) — the grid
        // area is built anew, as when the page opens in this state (a state switched in place could be laid out stale).
        // Only a centred state (a grid keeps its rows and its scroll).
        AttachedToVisualTree += (_, _) => { if (_tab is not null && !_closed && _wasDetached && CenterState.IsVisible) Dispatcher.UIThread.Post(() => { if (!_closed) Rebuild(); }, DispatcherPriority.Background); };
        DetachedFromVisualTree += (_, _) => _wasDetached = true;
        SizeChanged += (_, _) => UpdateNarrow();
        if (phone) InitPhone();
    }

    /// <summary>One brush for every skeleton tile, pulsing 1 → 0.55 → 1 in 1400 ms (all tiles in step).</summary>
    internal readonly SolidColorBrush Skeleton = new();
    private bool _pulsing;

    private void StartPulse()
    {
        Skeleton.Color = Res("Surface2") is ISolidColorBrush b ? b.Color : Colors.Gray;
        ActualThemeVariantChanged += (_, _) => Skeleton.Color = Res("Surface2") is ISolidColorBrush c ? c.Color : Colors.Gray;
        EnsurePulse();
    }

    /// <summary>
    /// The pulse runs only while a tile waits for its picture (no render loop for a loaded grid); a tile that starts
    /// waiting calls this again.
    /// </summary>
    internal void EnsurePulse()
    {
        if (_pulsing || Motion.Off || _closed || !_opened || !AnyWaiting()) return;
        _pulsing = true;
        _ = PulseAsync(_closing.Token);
    }

    private bool AnyWaiting() =>
        _live.Any(t => t.Waiting) || _liveAlbums.Any(a => a.Waiting) || _rows.OfType<TileRow>().Any(r => r.Tiles.Any(t => t is null));

    private async Task PulseAsync(CancellationToken token)
    {
        var pulse = new Avalonia.Animation.Animation
        {
            Duration = Motion.Ms(1400),
            Easing = new Avalonia.Animation.Easings.SineEaseInOut(),
            Children =
            {
                new Avalonia.Animation.KeyFrame { Cue = new Avalonia.Animation.Cue(0), Setters = { new Avalonia.Styling.Setter(Brush.OpacityProperty, 1.0) } },
                new Avalonia.Animation.KeyFrame { Cue = new Avalonia.Animation.Cue(0.5), Setters = { new Avalonia.Styling.Setter(Brush.OpacityProperty, 0.55) } },
                new Avalonia.Animation.KeyFrame { Cue = new Avalonia.Animation.Cue(1), Setters = { new Avalonia.Styling.Setter(Brush.OpacityProperty, 1.0) } },
            },
        };
        try
        {
            while (!token.IsCancellationRequested && AnyWaiting()) await pulse.RunAsync(Skeleton, token);
        }
        catch (OperationCanceledException) { }
        finally
        {
            _pulsing = false;
            Skeleton.Opacity = 1;
        }
    }

    // At most 12 tiles appear at once; the rest of the same moment follow in waves of 40 ms.
    private long _waveStart;
    private int _waveCount;

    internal TimeSpan NextRevealDelay()
    {
        var now = Environment.TickCount64;
        if (now - _waveStart > 40) { _waveStart = now; _waveCount = 0; }
        return TimeSpan.FromMilliseconds(_waveCount++ / 12 * 40);
    }

    private bool _opened;

    internal void OnOpened()
    {
        _opened = true;
        StartPulse();
        UpdateCommon();
        UpdateNarrow();
        if (_tabs.Count > 0) Activate(_tabs[0]);
        _ = LoadAvatarsAsync();
    }

    private bool _closed;

    /// <summary>The host is gone: stop loading, free the bitmaps.</summary>
    internal void OnClosed()
    {
        if (_closed) return;
        _closed = true;
        _app.Engine.StatusChanged -= OnStatus;
        TelegramWait.Asked -= OnTelegramWait;
        _app.Engine.PhotosChanged -= OnPhotosChanged;
        _clock.Stop();
        _closing.Cancel();
        CloseViewer();
        foreach (var t in _tabs) SetAvatar(t, null);
        foreach (var t in _live.ToList()) t.Release();
        _rows.Clear();
        _closing.Dispose();
    }

    // ---- tabs ------------------------------------------------------------------------------------------------------

    private sealed class TabState
    {
        public required string Channel;
        public required Button Button;
        public required Border Count;
        public required TextBlock CountText;
        public required TextBlock Name;
        public required TextBlock Initial;
        public required Avalonia.Controls.Image Avatar;
        public required LineIcon ProblemIcon;
        public List<ChannelImage> Images = [];
        public int NextBefore;
        public bool End, Loading, Started, Error;
        public int Retries; // 0.4.1: Telegram's own failures (500) are tried again by themselves, twice
        public int PhotosLeftOut; // 0.4.2: compressed photos of the read posts not shown (the channel's photos are off)
        public bool IndexFirst; // 0.4.3: the next first page from the index only (after the photos' switch)
        public string? Problem; // "protected" / "notFound": a message instead of the grid
        public double Offset;
    }

    // avatar 24 · the channel's title from Telegram (≤ 180 px) · problem mark · ticks count.
    private void AddTab(string channel)
    {
        var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 14, MaxWidth = 180, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
            Classes = { LayoutChecks_MayTrim } };
        // Brushes by binding: on the phone the tabs are made before the view is in the tree, and a theme
        // change while the gallery is open recolours them.
        var initial = new TextBlock { FontSize = 12, LineHeight = 24, FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        initial[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
        var avatar = new Avalonia.Controls.Image { Width = 24, Height = 24, Stretch = Stretch.UniformToFill, IsVisible = false };
        var circle = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Center, Child = new Panel { Children = { initial, avatar } } };
        circle[!Border.BackgroundProperty] = this.GetResourceObservable("AccentSoft").ToBinding();
        var problem = new LineIcon { Size = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), IsVisible = false };
        var countText = new TextBlock { FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold };
        countText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
        var count = new Border { Classes = { "count" }, Child = countText, IsVisible = false };
        var underline = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false };
        underline[!Border.BackgroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        var content = new Grid();
        content.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            Children = { circle, new Border { Width = 8 }, name, problem, count },
        });
        var button = new Button { Classes = { "tab" }, Content = content };
        var host = new Grid { Children = { button, underline } };
        var tab = new TabState { Channel = channel, Button = button, Count = count, CountText = countText, Name = name, Initial = initial, Avatar = avatar, ProblemIcon = problem };
        button.Tag = underline;
        button.Click += (_, _) => Activate(tab);
        Tabs.Children.Add(host);
        _tabs.Add(tab);
        UpdateTabTitle(tab);
    }

    private const string LayoutChecks_MayTrim = "may-trim";

    /// <summary>The title from Telegram (cleaned), else "@name"; the full title and "@name" in the tooltip.</summary>
    private void UpdateTabTitle(TabState tab)
    {
        // The sync knows a channel that is gone or protected before its tab is opened.
        if (tab.Problem is null && _app.Engine.Status.ChannelProblems.TryGetValue(tab.Channel, out var p))
            tab.Problem = p switch { ChannelProblem.Protected => "protected", ChannelProblem.NotFound => "notFound", _ => null };
        var title = _app.Engine.TitleOf(tab.Channel);
        tab.Name.Text = title ?? "@" + tab.Channel;
        var first = System.Globalization.StringInfo.GetNextTextElement(title ?? tab.Channel);
        tab.Initial.Text = first.ToUpper(T.Culture);
        ToolTip.SetTip(tab.Button, title is null ? "@" + tab.Channel : $"{title}\n@{tab.Channel}");
        var n = _app.Engine.Picked.Count(i => i.Channel.Equals(tab.Channel, StringComparison.OrdinalIgnoreCase));
        AutomationProperties.SetName(tab.Button, title is null ? "@" + tab.Channel : T.Get("gal.tabName", ("title", title), ("channel", tab.Channel), ("n", n)));
        // a broken channel shows its mark; a protected one never asks for files (its avatar stays the letter).
        tab.ProblemIcon.IsVisible = tab.Problem is not null;
        if (tab.Problem is not null)
        {
            tab.ProblemIcon.Data = Geo(tab.Problem == "protected" ? "Icon.lock" : "Icon.alert");
            tab.ProblemIcon.Foreground = Res(tab.Problem == "protected" ? "Muted" : "Danger");
            tab.Avatar.IsVisible = false;
        }
    }

    /// <summary>
    /// Avatars: the one on disk at once, then the current version (known from the sync or a page of the tab: no request
    /// to find it out), downloaded once per version, one tab after another. A protected or broken channel keeps its
    /// letter; a pause or a network error stops asking.
    /// </summary>
    private async Task LoadAvatarsAsync()
    {
        // Every channel of the list, not this view's tabs: a channel's page has one tab, and the photos of the others must
        // stay (rc.9: opening a channel's page removed every other channel's photo).
        try { _app.Engine.PruneAvatars(_app.Engine.Settings.AllChannels); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Old avatars not removed ({ex.GetType().Name})."); }
        foreach (var tab in _tabs) if (_app.Engine.StoredAvatar(tab.Channel) is { } stored) await ShowAvatarAsync(tab, stored);
        foreach (var tab in _tabs.ToList())
        {
            if (_closing.IsCancellationRequested || tab.Problem is not null) continue;
            try
            {
                var path = await _app.Engine.GetAvatarAsync(tab.Channel, _closing.Token);
                UpdateTabTitle(tab);
                if (path is null) { SetAvatar(tab, null); continue; }
                await ShowAvatarAsync(tab, path);
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (FloodWaitException ex) { ShowWait(ex.Seconds); return; }   // the shared pause: no more asking now
            catch (GalleryUnavailableException) { return; }
            catch (Exception ex) when (ex is IOException or TimeoutException)  // the network went away: not tab after tab
            {
                AppLog.Warn($"Channel avatars not loaded ({ex.GetType().Name}).");
                return;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Channel avatar not loaded ({ex.GetType().Name})."); }
        }
    }

    /// <summary>After the first page of a tab: its title and photo version are fresh now.</summary>
    private async Task RefreshAvatarAsync(TabState tab)
    {
        try
        {
            if (tab.Problem is null && await _app.Engine.GetAvatarAsync(tab.Channel, _closing.Token) is { } path) await ShowAvatarAsync(tab, path);
        }
        catch (FloodWaitException ex) { ShowWait(ex.Seconds); }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or GalleryUnavailableException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Channel avatar not loaded ({ex.GetType().Name})."); }
    }

    private async Task ShowAvatarAsync(TabState tab, string path)
    {
        Bitmap? bmp = null;
        try { bmp = await NextPreview.SizedMaker(path, 48); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Channel avatar not shown ({ex.GetType().Name})."); return; }
        if (bmp is null) { AppLog.Warn("Channel avatar not shown (not an image)."); SetAvatar(tab, null); return; }
        if (_closing.IsCancellationRequested || tab.Problem is not null) { bmp.Dispose(); return; }
        SetAvatar(tab, bmp);
    }

    private static void SetAvatar(TabState tab, Bitmap? bmp)
    {
        var old = tab.Avatar.Source as IDisposable;
        tab.Avatar.Source = bmp;
        tab.Avatar.IsVisible = bmp is not null;
        tab.Initial.IsVisible = bmp is null;
        old?.Dispose();
    }

    // ---- 0.4.2: the timing line — how soon the tiles on screen show their pictures ----------------------------------

    private long _timingFrom;
    private long _firstTileMs = -1;

    /// <summary>The rows made ahead (off screen) ask Telegram for their thumbnails this much later than the visible ones.</summary>
    internal const int OffScreenDelayMs = 250;

    /// <summary>The tile is (partly) inside the grid's visible area.</summary>
    internal bool OnScreen(Control tile) =>
        tile.TranslatePoint(default, Rows) is { } p && p.Y < Rows.Bounds.Height && p.Y + tile.Bounds.Height > 0;

    /// <summary>
    /// 0.4.2: what to decode for a tile (or an album's card) without a request when possible — its thumbnail in
    /// thumbs\, else the downloaded picture's small copy (made one at a time if missing); else the thumbnail from
    /// Telegram, a little later for the rows made ahead off screen.
    /// </summary>
    /// <remarks>
    /// 0.4.4: <paramref name="behind"/> — an album's back card: its document is asked for after the tiles in front (as
    /// are the rows made ahead off screen), so a screen of albums never holds the tiles' fronts or the whole screen.
    /// </remarks>
    /// <summary>0.4.4: the scrolling's frame times, one line in the log per scroll (<see cref="ScrollFrames"/>).</summary>
    internal ScrollFrames Frames { get; } = new();

    internal async Task<string?> TilePathAsync(ChannelImage image, Control tile, CancellationToken ct, bool behind = false)
    {
        var engine = _app.Engine;
        var (thumb, original) = await Task.Run(() => (engine.CachedThumb(image), engine.CachedOriginal(image)), ct);
        if (thumb is not null) return thumb;
        // Its small copy — made now if missing, one original at a time (the phone's way decodes it at a reduced size), so
        // a page of tiles never unpacks several large originals at once.
        if (original is not null && await SmallCopies.SourceAsync(original) is var copy && copy != original) return copy;
        // No small copy could be made: Telegram's thumbnail rather than the whole original for a tile.
        if (!OnScreen(tile)) { await Task.Delay(OffScreenDelayMs, ct); behind = behind || !OnScreen(tile); }
        using var kind = RequestPace.As(behind ? RequestKind.DocumentBehind : RequestKind.Document); // the screen's, whatever context posted the load
        return await engine.GetThumbAsync(image, ct);
    }

    /// <summary>A page (a tab) opens: the clock of the timing line starts.</summary>
    private void StartTiming()
    {
        _timingFrom = Environment.TickCount64;
        _firstTileMs = -1;
    }

    /// <summary>
    /// A tile shows its picture: the first one and then all on screen (none waiting) give one INFO line a page —
    /// "Tiles: the first in N ms, all K on screen in M ms" (to measure on the phone and the laptop without a stopwatch).
    /// </summary>
    internal void NoteTileShown()
    {
        if (_timingFrom == 0) return;
        var ms = Environment.TickCount64 - _timingFrom;
        if (_firstTileMs < 0) _firstTileMs = ms;
        var onScreen = _live.Where(t => t.Image is not null && OnScreen(t)).ToList();
        if (onScreen.Count == 0 || onScreen.Any(t => !t.HasBitmap && !t.Failed)) return;
        _timingFrom = 0;
        AppLog.Info($"Tiles: the first in {_firstTileMs} ms, all {onScreen.Count} on screen in {ms} ms.");
    }

    private void Activate(TabState tab)
    {
        StartTiming();
        if (_tab is { } old) old.Offset = _scroll?.Offset.Y ?? 0;
        _tab = tab;
        _filterPages = 0;
        LimitBanner.IsVisible = false;
        foreach (var t in _tabs)
        {
            var active = t == tab;
            t.Button.Classes.Set("active", active);
            ((Border)t.Button.Tag!).IsVisible = active;
        }
        EnsureTabVisible(tab);
        // Arrows may appear and take room: once more after they are placed.
        Dispatcher.UIThread.Post(() => { UpdateTabArrows(); EnsureTabVisible(tab); }, DispatcherPriority.Background);
        Rebuild();
        if (_scroll is not null) Dispatcher.UIThread.Post(() => _scroll.Offset = new Vector(0, tab.Offset), DispatcherPriority.Background);
        if (!tab.Started) _ = LoadMoreAsync(tab);
    }

    // ---- pages -----------------------------------------------------------------------------------------------------

    private async Task LoadMoreAsync(TabState tab)
    {
        using var kind = RequestPace.As(RequestKind.Page); // 0.4.2: the screen's, whatever context posted it
        if (_closing.IsCancellationRequested) return; // the window is closed (its token is disposed)
        var before = tab.Images.Count;
        // No request while offline or paused (Resume asks again), nor after an error (until "Retry").
        if (tab.Loading || tab.End || tab.Problem is not null || tab.Error || _offline) return;
        if (_waitUntil is { } w && w > DateTimeOffset.UtcNow) return;
        if (TelegramWait.Until is { } account) { ShowWait((int)Math.Ceiling((account - DateTimeOffset.UtcNow).TotalSeconds)); return; }
        tab.Loading = true;
        tab.Started = true;
        if (tab == _tab)
        {
            if (before > 0 && OnlyPicked.IsChecked != true && GridShown && _album is null) // 0.4.3: never under an open album
            {
                if (_rows.Count > 0 && _rows[^1] is FooterRow) _rows.RemoveAt(_rows.Count - 1);
                _rows.Add(new FooterRow(FooterKind.More, 0, tab.Channel));
            }
            else Rebuild();
        }
        try
        {
            var indexFirst = tab.IndexFirst;
            tab.IndexFirst = false;
            var page = await _app.Engine.LoadGalleryPageAsync(tab.Channel, tab.NextBefore, _closing.Token, indexOnly: indexFirst);
            var known = tab.Images.Select(i => (i.MessageId, i.DocumentId)).ToHashSet();
            tab.Images.AddRange(page.Images.Where(i => known.Add((i.MessageId, i.DocumentId))));
            tab.NextBefore = page.NextBefore;
            tab.End = page.End;
            tab.PhotosLeftOut += page.PhotosLeftOut;
            _offline = false;
        }
        catch (OperationCanceledException) { return; }
        catch (ContentProtectedException) { tab.Problem = "protected"; }
        catch (ChannelNotFoundException) { tab.Problem = "notFound"; }
        catch (FloodWaitException ex) { ShowWait(ex.Seconds); }
        catch (GalleryUnavailableException) { _offline = true; }
        catch (TelegramRequestException ex) when (ex.Code >= 500 && tab.Retries < 2)
        {
            // Telegram's own failure (RPC_CALL_FAIL and the like): again in a few seconds, not a "Try again" for the person.
            tab.Retries++;
            AppLog.Info($"Gallery page: Telegram failed ({ex.Code}); trying again ({tab.Retries}/2).");
            tab.Loading = false;
            _ = Task.Delay(TimeSpan.FromSeconds(3 * tab.Retries), _closing.Token).ContinueWith(_ =>
                Dispatcher.UIThread.Post(() => { if (!_closed) _ = LoadMoreAsync(tab); }), TaskContinuationOptions.OnlyOnRanToCompletion);
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Gallery page not loaded ({ex.GetType().Name}).");
            tab.Error = true;
        }
        finally { tab.Loading = false; }
        tab.Retries = 0;
        UpdateTabTitle(tab);
        UpdateBanners();
        UpdateSelection(); // new images: "Select all" may have something to do again
        if (before == 0 && tab.Problem is null) _ = RefreshAvatarAsync(tab);
        if (tab == _tab)
        {
            // A further page only adds rows: tiles already shown keep their pictures (no thumbnail asked twice).
            if (!Append(tab, before)) Rebuild();
            // The page did not fill the window: ask for the next one.
            Dispatcher.UIThread.Post(MaybeLoadMore, DispatcherPriority.Background);
        }
    }

    /// <summary>
    /// Adds the images loaded after the first <paramref name="had"/> as rows (the last, unfinished row is replaced) and
    /// updates the line under the grid. False when the grid has to be built again (first page, filter, states).
    /// </summary>
    private bool Append(TabState tab, int had)
    {
        if (had == 0 || IndexEnd is not null || _gridHidden || OnlyPicked.IsChecked == true || _filter.IsActive || ExtraFilter is not null || tab.Problem is not null || !GridShown || Albums || _album is not null) return false;
        if (_rows.Count > 0 && _rows[^1] is FooterRow) _rows.RemoveAt(_rows.Count - 1);
        var full = had / _cols + Head;              // complete rows already shown (after the header)
        while (_rows.Count > full) _rows.RemoveAt(_rows.Count - 1);
        var images = tab.Images;
        for (var i = full * _cols; i < images.Count; i += _cols)
            _rows.Add(new TileRow([.. images.Skip(i).Take(_cols)], i / _cols));
        if (tab.End) _rows.Add(new FooterRow(FooterKind.End, images.Count, tab.Channel));
        return true;
    }

    private void MaybeLoadMore()
    {
        if (_tab is not { } tab || _scroll is null || OnlyPicked.IsChecked == true || _gridHidden || _album is not null) return; // 0.4.3: an album is the whole post
        if (tab.Started && tab.Images.Count == 0) return; // 0.4.2: a first page (≤ 3 requests) of nothing says so; no more pages
        var rowHeight = TileHeight + TileGap;
        if (_scroll.Offset.Y + _scroll.Viewport.Height >= _scroll.Extent.Height - LoadAheadRows * rowHeight) _ = LoadMoreAsync(tab);
    }

    // ---- rows ------------------------------------------------------------------------------------------------------

    /// <summary>A row of the grid: pictures (null = a grey tile of the first page) or, albums.</summary>
    private sealed record TileRow(IReadOnlyList<object?> Tiles, int Index);
    private enum FooterKind { More, End }
    private sealed record FooterRow(FooterKind Kind, int Count, string Channel, int Of = 0);
    private sealed record HeaderRow;
    /// <summary>0.3.1: the line between the channel's index and the older pages from the network.</summary>
    private sealed record IndexEndRow;
    private sealed record CenterRow;
    private static readonly HeaderRow TheHeader = new();
    private static readonly CenterRow TheCenter = new();
    private Control? _header;

    /// <summary>
    /// A control over the grid that scrolls with it (a channel's page: what to take from it). It is the list's
    /// first row; the centred states (empty, not found…) then come under it in the list.
    /// </summary>
    public Control? Header
    {
        get => _header;
        set
        {
            _header = value;
            if (value is not null && CenterState.Parent is Panel p) p.Children.Remove(CenterState);
            // The header spans the list's width: the list's side and top padding go to the other rows instead.
            if (value is not null && _inset == default)
            {
                _inset = new Thickness(Rows.Padding.Left, 0, Rows.Padding.Right, 0);
                Rows.Padding = new Thickness(0, 0, 0, Rows.Padding.Bottom);
            }
            Rebuild();
        }
    }

    private int Head => _header is null ? 0 : 1;

    /// <summary>
    /// Empties the grid. The header row stays where it is (its container is not made again): the words' field in it keeps
    /// the focus while the marks rebuild the grid, so the phone's keyboard stays open (rc.9: it closed on every letter).
    /// </summary>
    private void ClearRows()
    {
        if (_header is null) { _rows.Clear(); return; }
        if (_rows.Count == 0 || _rows[0] is not HeaderRow) { _rows.Clear(); _rows.Add(TheHeader); return; }
        while (_rows.Count > 1) _rows.RemoveAt(_rows.Count - 1);
    }

    /// <summary>Scrolls back to the header (a channel's page: an error of its settings after Save).</summary>
    internal void ScrollToHeader()
    {
        if (_header is null) return;
        if (_scroll is not null) _scroll.Offset = default;
        Rows.ScrollIntoView(0);
    }

    /// <summary>The first row of pictures on the screen (the channel page's tour), or null.</summary>
    internal Control? FirstRow => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Rows).OfType<ListBoxItem>()
        .FirstOrDefault(i => i.Content is TileRow && i.IsEffectivelyVisible);

    /// <summary>The grid's scroller (tests).</summary>
    internal ScrollViewer? Scroller => _scroll;

    /// <summary>The sides of the rows under a header (the list's own padding without one).</summary>
    private Thickness _inset;

    private Control Inset(Control c)
    {
        if (_inset != default) c.Margin += _inset;
        return c;
    }

    /// <summary>The grid shows pictures (not a centred state).</summary>
    private bool GridShown => Rows.IsVisible && !CenterState.IsVisible && !_gridHidden;

    private bool _gridHidden;

    /// <summary>only the header (its banner says why there is nothing to show); no pages are asked meanwhile.</summary>
    internal bool GridHidden
    {
        get => _gridHidden;
        set { if (_gridHidden == value) return; _gridHidden = value; Rebuild(); }
    }

    /// <summary>A row's control in a fresh holder: a row scrolled away and back is built again, the control is the same.</summary>
    private static Border Hold(Control c, Thickness margin)
    {
        if (c.Parent is Border old) old.Child = null;
        return new Border { Margin = margin, Child = c };
    }

    private void ShowCenterState()
    {
        CenterState.IsVisible = true;
        if (_header is null) Rows.IsVisible = false;
        else _rows.Add(TheCenter);
    }

    private double TileHeight => _phone ? _tileWidth : Math.Round(_tileWidth * 10 / 16); // the phone: square

    /// <summary>Between tiles: 8 on Windows, 4 on the phone.</summary>
    private double TileGap => _phone ? PhoneGap : Gap;

    /// <summary>What the active tab shows now: all loaded images, or the ticked ones only; then the filters.</summary>
    private List<ChannelImage> Shown()
    {
        if (_tab is not { } tab) return [];
        // 0.4.2: banners and strips are never shown, also under "All" (the filter's own check ran only when a filter
        // was on); what was picked already stays.
        bool Wallpaper(ChannelImage i) => i.Target != ImageTarget.NotWallpaper || IsPicked(i);
        if (_album is { } album) return [.. album.Where(i => Wallpaper(i) && (!_filter.IsActive || _filter.Passes(i)) && ExtraFilter?.Invoke(i) != false)];
        List<ChannelImage> all = OnlyPicked.IsChecked != true ? [.. tab.Images.Where(Wallpaper)]
            : [.. _app.Engine.Picked.Where(i => i.Channel.Equals(tab.Channel, StringComparison.OrdinalIgnoreCase))
                .DistinctBy(i => i.Key).OrderByDescending(i => i.MessageId)];
        if (ExtraFilter is { } extra) all = [.. all.Where(extra)];
        return _filter.IsActive ? [.. all.Where(_filter.Passes)] : all;
    }

    private void Relayout()
    {
        // 8: room for the scroll bar (the phone's overlays the content).
        var width = Rows.Bounds.Width - Rows.Padding.Left - Rows.Padding.Right - _inset.Left - _inset.Right - (_phone ? 0 : 8);
        if (width <= 0) return;
        // Windows 0.4.0: the phone's pages in a window — as many columns of at least 160 as fit, 3 to 12.
        var cols = _phone && !Desk ? PhoneColumns
            : _phone ? Math.Clamp((int)Math.Floor((width + 4) / 144), PhoneColumns, 12) // clamp(⌊(P − 28)/144⌋, 3, 12)
            : Math.Max(1, (int)Math.Floor((width + TileGap) / (MinTileWidth + TileGap)));
        var tile = Math.Floor((width - (cols - 1) * TileGap) / cols);
        if (cols == _cols && Math.Abs(tile - _tileWidth) < 0.5 && _rows.Count > 0) return;
        _cols = cols;
        _tileWidth = tile;
        Rebuild();
    }

    /// <summary>Rows of the active tab (in the window's column count), its state and the line under the grid.</summary>
    internal void Rebuild()
    {
        foreach (var t in _live.ToList()) t.Release();
        _live.Clear();
        ClearRows();
        _firstReadingShown = false;
        CenterState.IsVisible = false;
        CenterButtons.IsVisible = CenterEnd.IsVisible = false;
        Rows.IsVisible = true;
        UpdateSelection();
        if (_tab is not { } tab || (_gridHidden && _header is not null)) return;
        if (tab.Problem is { } problem)
        {
            ShowCenterState();
            CenterIcon.Data = Geo(problem == "protected" ? "Icon.lock" : "Icon.alert");
            CenterText.Text = problem == "protected"
                ? T.Get("gal.protected", ("channel", tab.Channel))
                : T.Get("gal.notFound", ("channel", tab.Channel));
            return;
        }
        var shown = Shown();
        // "Selected only" and nothing ticked in this tab.
        if (shown.Count == 0 && OnlyPicked.IsChecked == true
            && !_app.Engine.Picked.Any(i => i.Channel.Equals(tab.Channel, StringComparison.OrdinalIgnoreCase)))
        {
            ShowCenter("Icon.images", T.Get("gal.pickedEmpty"), reset: _filter.IsActive || true, more: false);
            return;
        }
        // images are loaded but none passes the filters: first up to 3 pages more on its own, then ask.
        if (shown.Count == 0 && (_filter.IsActive || ExtraFilter is not null || OnlyPicked.IsChecked == true) && tab.Images.Count > 0)
        {
            var canLoad = OnlyPicked.IsChecked != true && !tab.End && tab.Problem is null && !tab.Error && !_offline;
            if (canLoad && (tab.Loading || _filterPages < FilterPages))
            {
                _rows.Add(new FooterRow(FooterKind.More, 0, tab.Channel)); // "Loading more…"
                if (!tab.Loading) { _filterPages++; _ = LoadMoreAsync(tab); }
                return;
            }
            // 0.4.2: the channel read to its end and nothing matches — how many there are, and «Скинути фільтри».
            if (tab.End && OnlyPicked.IsChecked != true) ShowCenter("Icon.images", T.Plural("gal.endNone", Unfiltered(tab), ("channel", tab.Channel)), reset: true, more: false);
            else ShowCenter("Icon.images", T.Get("gal.filterEmpty"), reset: true, more: canLoad);
            return;
        }
        // 0.4.2: its first page read (≤ 3 requests) and no picture at all — why, instead of grey tiles for ever: only
        // compressed photos (with the offer to take them), or no pictures. Telegram's wait comes first.
        if (shown.Count == 0 && tab.Images.Count == 0 && tab.Started && !tab.Loading && OnlyPicked.IsChecked != true && _album is null
            && _waitUntil is not { } nowWaiting)
        {
            if (Reading(tab))
            {
                ShowFirstReading(tab); // 0.4.3: read (again) — its pictures come, not «no pictures»
                return;
            }
            if (tab.PhotosLeftOut > 0 && !_app.Engine.TakesPhotos(tab.Channel))
            {
                ShowCenter(HasIcon("Icon.shrink") ? "Icon.shrink" : "Icon.images", T.Get("chp.onlyPhotosT", ("channel", tab.Channel)), reset: false, more: false);
                CenterEnd.Text = T.Get("chp.onlyPhotosB");
                CenterEnd.IsVisible = true;
                _photosOn.IsVisible = CenterButtons.IsVisible = true;
            }
            else
            {
                ShowCenter(HasIcon("Icon.imageOff") ? "Icon.imageOff" : "Icon.images", T.Get("chp.noPicsT", ("channel", tab.Channel)), reset: false, more: false);
                CenterEnd.Text = T.Get("chp.noPicsB");
                CenterEnd.IsVisible = true;
            }
            return;
        }
        if (shown.Count == 0 && !tab.Loading && (tab.End || OnlyPicked.IsChecked == true))
        {
            // 0.4.1: a channel of banners and small pictures only says why it shows nothing.
            if (tab.Images.Count > 0 && tab.Images.All(i => i.Target == ImageTarget.NotWallpaper))
                ShowCenter(HasIcon("Icon.imageOff") ? "Icon.imageOff" : "Icon.images", T.Get("chp.noWalls", ("channel", tab.Channel)), reset: false, more: false);
            else ShowCenter("Icon.images", T.Get("gal.empty", ("channel", tab.Channel)), reset: false, more: false);
            return;
        }
        // 0.4.1: Telegram asks to wait and nothing is shown yet — the hourglass in the middle, not grey tiles or an error.
        _floodCentered = false;
        if (shown.Count == 0 && tab.Images.Count == 0 && _waitUntil is { } fw && fw > DateTimeOffset.UtcNow)
        {
            ShowCenter("Icon.hourglass", T.Get("fl.floodT"), reset: false, more: false);
            _floodCentered = true;
            CenterEnd.Text = WaitLine(fw, some: false);
            CenterEnd.IsVisible = true;
            WaitBanner.IsVisible = false;
            return;
        }
        // 0.4.3: a channel's page before its first page — «Reading @channel…», not grey tiles.
        if (shown.Count == 0 && tab.Images.Count == 0 && tab.Loading && OnlyPicked.IsChecked != true && _album is null && _app.Engine.StillReading(tab.Channel))
        {
            ShowFirstReading(tab);
            return;
        }
        // The first page: 12 grey tiles. albums as one tile (not in an open album).
        List<object?> tiles = shown.Count == 0 && tab.Loading ? [.. Enumerable.Repeat<object?>(null, 12)]
            : Albums && _album is null ? Grouped(shown, tab.End) : [.. shown];
        // 0.3.1: the index's pictures, a line, then the older ones from the network (each part in its own rows).
        var split = IndexEnd is { } edge && _album is null ? tiles.FindIndex(t => FirstId(t) is { } id && id < edge) : -1;
        var parts = split > 0 ? new[] { tiles[..split], tiles[split..] } : [tiles];
        var rowIndex = 0;
        foreach (var part in parts)
        {
            if (part != parts[0]) _rows.Add(new IndexEndRow());
            for (var i = 0; i < part.Count; i += _cols)
                _rows.Add(new TileRow([.. part.Skip(i).Take(_cols)], rowIndex++));
        }
        if (OnlyPicked.IsChecked != true && shown.Count > 0 && _album is null) // no channel line under an album
        {
            // 0.4.2: under a filter, «M з N» — what is shown of what the channel gives.
            var filtered = _filter.IsActive || ExtraFilter is not null;
            if (tab.End) _rows.Add(new FooterRow(FooterKind.End, filtered ? shown.Count : tab.Images.Count, tab.Channel, filtered ? Unfiltered(tab) : 0));
            else if (tab.Loading) _rows.Add(new FooterRow(FooterKind.More, 0, tab.Channel));
        }
    }

    /// <summary>0.4.2: the pictures of the tab without the filters (no banners; photos only when taken — the engine's list).</summary>
    private int Unfiltered(TabState tab) => tab.Images.Count(i => i.Target != ImageTarget.NotWallpaper || IsPicked(i));

    /// <summary>0.4.2: «Брати стиснені фото» of the empty state — the person's choice.</summary>
    private readonly Button _photosOn = new() { Name = "PhotosOn", Classes = { "primary" }, MinHeight = 44, IsVisible = false };

    private bool _wasDetached;

    /// <summary>A channel's photos on or off: its tab reads again from its newest post.</summary>

    private void OnPhotosChanged(string channel) => Dispatcher.UIThread.Post(() =>
    {
        if (_closed) return;
        foreach (var tab in _tabs.Where(t => t.Channel.Equals(channel, StringComparison.OrdinalIgnoreCase)))
        {
            tab.Images.Clear();
            tab.NextBefore = 0;
            tab.End = tab.Started = tab.Error = false;
            tab.PhotosLeftOut = 0;
            tab.IndexFirst = true; // 0.4.3: from the index at once (no request: the offer or the photos in ≤ 1 s)
            if (tab == _tab) { Rebuild(); _ = LoadMoreAsync(tab); }
        }
    });

    /// <summary>0.4.3: the channel read for the first time (or again): what happens and how long.</summary>
    private bool _firstReadingShown;

    private void ShowFirstReading(TabState tab)
    {
        _firstReadingShown = true;
        ShowCenter("Icon.loader", T.Get("chp.firstReadT", ("channel", tab.Channel)), reset: false, more: false);
        CenterEnd.Text = TelegramWait.Until is { } w && w > DateTimeOffset.UtcNow
            ? T.Get("chp.floodMore", ("s", (int)Math.Ceiling((w - DateTimeOffset.UtcNow).TotalSeconds)))
            // 0.4.4: waiting for the look at its photos (a minute or two) — not «a few seconds».
            : T.Get(tab.PhotosLeftOut > 0 && _app.Engine.AwaitsPhotosLook(tab.Channel) ? "chp.firstReadPhotosB" : "chp.firstReadB");
        CenterEnd.IsVisible = true;
    }

    private void ShowCenter(string icon, string text, bool reset, bool more)
    {
        ShowCenterState();
        CenterIcon.Classes.Set("spin", icon == "Icon.loader");
        CenterIcon.Data = Geo(icon);
        CenterText.Text = text;
        FilterReset.IsVisible = reset;
        FilterMore.IsVisible = more;
        _photosOn.IsVisible = false;
        CenterButtons.IsVisible = reset || more;
        UpdateSelection(); // nothing to act on (10w/10y)
    }

    private Control BuildRow(TileRow row)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = TileGap, Margin = new Thickness(0, 0, 0, TileGap), Height = TileHeight };
        foreach (var item in row.Tiles)
            panel.Children.Add(item is AlbumItem album ? new AlbumView(this, album, _tileWidth, TileHeight) : new TileView(this, item as ChannelImage, _tileWidth, TileHeight));
        return panel;
    }

    /// <summary>The post of a tile (an album: its first picture's).</summary>
    private static int? FirstId(object? tile) => tile switch
    {
        ChannelImage i => i.MessageId,
        AlbumItem a => a.Images.Count > 0 ? a.Images.Max(i => i.MessageId) : null,
        _ => null,
    };

    /// <summary>
    /// 0.3.1: the oldest post of the channel's index while older pages come from the network (a line in the grid
    /// at that place); null: no line.
    /// </summary>
    internal int? IndexEnd
    {
        get => _indexEnd;
        set
        {
            if (_indexEnd == value) return;
            var (old, now) = (_indexEnd ?? 0, value ?? 0);
            _indexEnd = value;
            // The deep index grows under an open page: the grid changes only when a loaded picture changes sides.
            int lo = Math.Min(old, now), hi = Math.Max(old, now);
            if (_tab is { } tab && tab.Images.Any(i => i.MessageId >= lo && i.MessageId < hi)) Rebuild();
        }
    }
    private int? _indexEnd;

    /// <summary>lines of BorderStrong on both sides of «Далі — старіші дописи з Telegram», 40 high.</summary>
    private Control BuildIndexEnd()
    {
        var grid = new Grid { Name = "IndexEnd", ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), ColumnSpacing = 8, Height = 40 };
        Line(0);
        var text = new TextBlock { Text = T.Get("idx.end"), FontSize = 12, LineHeight = 16, Foreground = Res("Muted"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Line(2);
        Avalonia.Automation.AutomationProperties.SetName(grid, text.Text);
        return grid;

        void Line(int column)
        {
            var l = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center, Background = Res("BorderStrong") };
            Grid.SetColumn(l, column);
            grid.Children.Add(l);
        }
    }

    private Control BuildFooter(FooterRow f)
    {
        var text = new TextBlock
        {
            Text = f.Kind == FooterKind.More ? T.Get("gal.more")
                : f.Of > 0 ? T.Plural("gal.endOf", f.Of, ("m", f.Count), ("channel", f.Channel))
                : T.Plural("gal.end", f.Count, ("channel", f.Channel)),
            TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, Classes = { LayoutChecks_MayTrim },
            Foreground = Res("Muted"), FontSize = 13, LineHeight = 18, VerticalAlignment = VerticalAlignment.Center,
        };
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 16) };
        if (f.Kind == FooterKind.More)
            line.Children.Add(new LineIcon { Data = Geo("Icon.loader"), Size = 16, Classes = { "spin" }, Foreground = Res("Accent"), VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(text);
        return line;
    }

    // ---- tiles -----------------------------------------------------------------------------------------------------

    /// <summary>One thumbnail with its tick. Its picture is loaded when it is shown and released when it leaves.</summary>
    internal sealed class TileView : Panel
    {
        private readonly GalleryView _owner;
        public readonly ChannelImage? Image;
        private readonly Button _tile;
        private readonly Avalonia.Controls.Image _picture = new() { Stretch = Stretch.UniformToFill };
        /// <summary>0.4.2: the blurred inline preview under the thumbnail until it comes (no grey square).</summary>
        private readonly Avalonia.Controls.Image _preview = new() { Stretch = Stretch.UniformToFill, IsHitTestVisible = false };
        private readonly Border _frame = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(3), IsHitTestVisible = false };
        private readonly Border _hiddenLabel, _portraitLabel;
        private readonly Button _check;
        private readonly Ellipse _circle = new() { Width = 28, Height = 28, StrokeThickness = 2 };
        private readonly LineIcon _checkIcon = new() { Size = 16 };
        private CancellationTokenSource? _cts;
        private Bitmap? _bitmap;

        /// <summary>Its picture is not shown yet (the skeleton pulses).</summary>
        internal bool Waiting => _bitmap is null && !_failed && _preview.Source is null;

        /// <summary>Tests: the blurred preview is shown (the thumbnail has not come yet).</summary>
        internal bool PreviewShown => _preview.Source is not null && _bitmap is null;

        /// <summary>The blurred preview, when the picture has one: no skeleton then.</summary>
        private void ShowPreview()
        {
            if (Image is not { } image || _bitmap is not null) return;
            _preview.Opacity = 1;
            _preview.Source = PreviewBlur.For(_owner._app.Engine, image);
            if (_preview.Source is not null) _inner.Background = null;
        }

        /// <summary>No picture will come (no thumbnail, or it could not be decoded): the tile stops "loading".</summary>
        private bool _failed;
        private Bitmap? _gray; // the hidden look: desaturated ~80 % and darker, made once from the thumbnail
        private bool _hidden;
        private bool _held;
        private readonly Grid _inner;
        private long _attachedAt;
        // The original downloading for the mix — a pill top left: a ring and "42 %", a check when done.
        private Border? _dl;
        private Avalonia.Controls.Shapes.Path? _arc;
        private TextBlock? _dlText;
        private bool _wasDownloading;

        public bool HasBitmap => _bitmap is not null;

        /// <summary>No picture will come for it (counted as done by the timing line).</summary>
        internal bool Failed => _failed;

        private void ShowPicture()
        {
            if (_bitmap is null) { _picture.Source = null; return; }
            if (_hidden) _gray ??= Grayed(_bitmap);
            _picture.Source = _hidden && _gray is not null ? _gray : _bitmap;
        }
        public Button Tile => _tile;

        /// <summary>A long press on the phone: select (the release after it opens nothing).</summary>
        internal void Hold()
        {
            if (Image is null || _owner.TakenMarks is not null) return; // variant B: nothing to tick
            _held = true;
            if (_owner.Local is { Active: false }) { _owner.StartSelecting(Image); return; } // 0.3.0: a long press starts choosing
            _owner.Toggle(Image);
        }
        public Button Check => _check;
        private KeyModifiers _mods;

        public TileView(GalleryView owner, ChannelImage? image, double width, double height)
        {
            _owner = owner;
            Image = image;
            Width = width;
            Height = height;
            var inner = _inner = new Grid { ClipToBounds = true, Background = owner.Skeleton };
            _picture.Opacity = 1;
            inner.Children.Add(_preview);
            inner.Children.Add(_picture);
            _hiddenLabel = Label(T.Get("gal.hidden"));
            _portraitLabel = Label(T.Get("gal.portrait"));
            inner.Children.Add(_hiddenLabel);
            inner.Children.Add(_portraitLabel);
            inner.Children.Add(_frame);
            _tile = new Button { Classes = { "tile", "free-content" }, Content = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = inner }, Width = width, Height = height };
            var mark = new Grid { Width = 28, Height = 28, Children = { _circle, _checkIcon } };
            _checkIcon.HorizontalAlignment = HorizontalAlignment.Center;
            _checkIcon.VerticalAlignment = VerticalAlignment.Center;
            // "on-top": drawn over the thumbnail on purpose (the layout checks know it).
            _check = new Button { Classes = { "check", "on-top" }, Content = mark };
            Children.Add(_tile);
            Children.Add(_check);
            if (image is null)
            {
                _hiddenLabel.IsVisible = _portraitLabel.IsVisible = false; // a grey tile of the first page
                _check.IsVisible = false;
                _tile.IsEnabled = false;
                _tile.Focusable = false;
                return;
            }
            AutomationProperties.SetName(_tile, NextPreview.Caption(image));
            _tile.Click += (_, _) =>
            {
                if (_held) { _held = false; return; }
                var mods = _mods;
                _mods = KeyModifiers.None;
                // Windows 0.4.0: a click opens the view, Ctrl+click ticks, Shift+click a range.
                if (owner.Local is { } desk && owner.Desk)
                {
                    if (mods.HasFlag(KeyModifiers.Shift) && owner._rangeFrom is { } from) { owner.SelectRange(from, image); return; }
                    owner._rangeFrom = image;
                    if (mods.HasFlag(KeyModifiers.Control)) { if (!desk.Active) owner.StartSelecting(image); else owner.Toggle(image); return; }
                    if (desk.Active) { owner.Toggle(image); return; }
                    owner.TileOpened?.Invoke(image);
                    return;
                }
                // 0.3.0: while choosing a tap ticks; otherwise the picture's menu (a channel's page).
                if (owner.Local is { } local) { if (local.Active) owner.Toggle(image); else owner.TileTapped?.Invoke(image, _tile); return; }
                owner.OpenViewer(image);
            };
            if (owner.Desk)
            {
                // The modifiers of the click; the right button (or the menu key) — the picture's menu at the tile.
                _tile.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
                {
                    _mods = e.KeyModifiers;
                    if (owner.Local is not null && e.GetCurrentPoint(_tile).Properties.IsRightButtonPressed)
                    {
                        e.Handled = true;
                        owner.TileTapped?.Invoke(image, _tile);
                    }
                }, RoutingStrategies.Tunnel);
                _tile.PointerCaptureLost += (_, _) => _mods = KeyModifiers.None; // released outside: the next key press is plain
                _tile.KeyDown += (_, e) =>
                {
                    if (owner.Local is null) return;
                    if (e.Key == Key.Apps || e.Key == Key.F10 && e.KeyModifiers.HasFlag(KeyModifiers.Shift)) { e.Handled = true; owner.TileTapped?.Invoke(image, _tile); }
                };
            }
            if (owner._phone)
            {
                // a long press selects, as usual on Android (the release after it does not open the view).
                _tile.SetValue(InputElement.IsHoldingEnabledProperty, true);
                // A new touch starts clean: a long press whose release never became a Click (the finger moved, the
                // scroller took the pointer) must not swallow the next tap.
                _tile.AddHandler(InputElement.PointerPressedEvent, (_, _) => _held = false, RoutingStrategies.Tunnel);
                _tile.AddHandler(InputElement.HoldingEvent, (object? _, HoldingRoutedEventArgs e) =>
                {
                    if (e.HoldingState != HoldingState.Started) return;
                    e.Handled = true;
                    Hold();
                });
            }
            _check.Click += (_, _) => owner.Toggle(image);
            _tile.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Space && owner.TakenMarks is null) { e.Handled = true; owner.Toggle(image); }
            };
            // The rotation's rule: only Phone. 0.3.0: no such rule (the mixes have their own) — the "in a mix" pill is there.
            _portraitLabel.IsVisible = image.Target == ImageTarget.Phone && owner.Local is null;
            if (image.IsPhoto)
            {
                // 0.4.2: a compressed photo says so — bottom left, as the album's pill (never on a file).
                var compressed = _compressed = new Border
                {
                    Name = "CompressedMark", Height = 22, CornerRadius = new CornerRadius(11), Padding = new Thickness(7, 0), Margin = new Thickness(6),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = owner.Desk,
                    MaxWidth = Math.Max(0, width - 12), Background = new SolidColorBrush(Color.FromArgb(184, 0x14, 0x12, 0x10)),
                    Child = new TextBlock { Text = T.Get("gal.compressed"), FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
                        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { LayoutChecks_MayTrim } },
                };
                _tileWidth = width;
                if (owner.Desk) ToolTip.SetTip(compressed, T.Get("gal.compressedTip"));
                AutomationProperties.SetName(_tile, NextPreview.Caption(image) + ", " + T.Get("gal.compressedTip"));
                inner.Children.Add(compressed);
            }
            ShowPreview();
            Refresh();
        }

        private static Border Label(string text) => new()
        {
            Background = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 1),
            Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Child = new TextBlock { Text = text, FontSize = 11, LineHeight = 14, FontWeight = FontWeight.Normal, Foreground = Brushes.White },
        };

        private Border? _inMix;
        private Border? _compressed;
        private double _tileWidth;

        /// <summary>The compressed mark takes the tile's width, short of the "in a mix" pill when it shows (bottom right).</summary>
        private void FitCompressed()
        {
            if (_compressed is not null) _compressed.MaxWidth = Math.Max(0, _tileWidth - (InMixShown ? 42 : 12));
        }

        /// <summary>0.3.0: "in a mix" — a 24 pill bottom right (decoration; where exactly is in the "To mix" sheet).</summary>
        private void UpdateInMix(ChannelImage image)
        {
            var on = _owner.InMix?.Invoke(image) == true;
            if (!on) { if (_inMix is not null) _inMix.IsVisible = false; FitCompressed(); return; }
            if (_inMix is null)
            {
                var icon = new LineIcon { Size = 14, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                icon[!LineIcon.DataProperty] = icon.GetResourceObservable("Icon.layers").ToBinding();
                _inMix = new Border { Name = "InMixPill", Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(6),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
                    Background = new SolidColorBrush(Color.FromArgb(184, 0x14, 0x12, 0x10)), Child = icon };
                AutomationProperties.SetAccessibilityView(_inMix, Avalonia.Automation.AccessibilityView.Raw);
                _inner.Children.Add(_inMix);
            }
            _inMix.IsVisible = true;
            FitCompressed();
        }

        internal bool InMixShown => _inMix?.IsVisible == true;

        /// <summary>The download pill of this picture, if its original is the one downloading now.</summary>
        private void UpdateDownload(ChannelImage image)
        {
            var now = _owner._app.Engine.DownloadingNow;
            var mine = now is not null && now.Key == image.Key;
            if (!mine && !_wasDownloading) { if (_dl is not null) _dl.IsVisible = false; return; }
            if (_dl is null) BuildPill();
            if (mine)
            {
                _wasDownloading = true;
                _dl!.IsVisible = true;
                _dl.Opacity = 1;
                var known = now!.Size > 0;
                var part = known ? Math.Clamp((double)now.Bytes / now.Size, 0, 0.99) : 0.25;
                _arc!.Data = Arc(part);
                _arc.Classes.Set("spin", !known && !Motion.Off);
                _dlText!.IsVisible = known;
                _dlText.Text = T.Get("gal.dlPct", ("p", (int)Math.Floor(part * 100)));
                AutomationProperties.SetName(_dl, known ? T.Get("gal.dlName", ("p", (int)Math.Floor(part * 100))) : T.Get("gal.dlNameNoPct"));
                return;
            }
            // Done: a check for 600 ms, then the pill fades in 200 ms.
            _wasDownloading = false;
            _arc!.Classes.Set("spin", false);
            _arc.Data = _owner.Geo("Icon.check");
            _dlText!.IsVisible = false;
            var pill = _dl!;
            _ = Task.Delay(Motion.Ms(600) + TimeSpan.FromMilliseconds(Motion.Off ? 600 : 0)).ContinueWith(_ =>
            {
                if (!Motion.Off) pill.Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = Motion.Ms(200) }];
                pill.Opacity = 0;
                _ = Task.Delay(Motion.Ms(200)).ContinueWith(_ => { pill.IsVisible = false; pill.Transitions = null; }, TaskScheduler.FromCurrentSynchronizationContext());
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void BuildPill()
        {
            var track = new Ellipse { Width = 16, Height = 16, StrokeThickness = 2, Stroke = new SolidColorBrush(Color.FromArgb(89, 255, 255, 255)) };
            _arc = new Avalonia.Controls.Shapes.Path { Width = 16, Height = 16, Stroke = Brushes.White, StrokeThickness = 2, StrokeLineCap = PenLineCap.Round,
                RenderTransformOrigin = RelativePoint.Center };
            _dlText = new TextBlock { FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
                FontFeatures = FontFeatureCollection.Parse("tnum") };
            _dl = new Border
            {
                // rc.10: bottom right — the top right corner is the tick's / "taken" mark's in every mode now.
                Name = "DownloadPill", Height = 24, CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 0, 8, 0), Margin = new Thickness(6),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
                Background = new SolidColorBrush(Color.FromArgb(184, 0x14, 0x12, 0x10)),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { new Panel { Width = 16, Height = 16, Children = { track, _arc } }, _dlText } },
            };
            _inner.Children.Add(_dl);
        }

        /// <summary>An arc of a 16 px ring (r 6) from the top, clockwise.</summary>
        private static Geometry Arc(double part)
        {
            var angle = part * 2 * Math.PI;
            var end = new Point(8 + 6 * Math.Sin(angle), 8 - 6 * Math.Cos(angle));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(8, 2), false);
                c.ArcTo(end, new Size(6, 6), 0, part > 0.5, SweepDirection.Clockwise);
                c.EndFigure(false);
            }
            return g;
        }

        /// <summary>Tick and "hidden" from the engine (after any change of the selection).</summary>
        public void Refresh()
        {
            if (Image is not { } image) return;
            UpdateDownload(image);
            UpdateInMix(image);
            if (_owner.Local is { Active: false })
            {
                // 0.3.0: no ticks until choosing starts.
                _check.IsVisible = false;
                _frame.IsVisible = false;
                _tile.Opacity = 1;
                _hiddenLabel.IsVisible = false;
                _hidden = false;
                ShowPicture();
                return;
            }
            if (_owner.Plain && _owner.TakenMarks is not null)
            {
                _check.IsVisible = false;
                _frame.IsVisible = false;
                _tile.Opacity = 1;
                _hiddenLabel.IsVisible = false;
                _hidden = false;
                ShowPicture();
                return;
            }
            if (_owner.TakenMarks is { } taken)
            {
                // Variant B (rc.10): "taken" looks like a tick of "Selected" — the 28 circle top right, Accent, and
                // the tile's Accent frame; not taken = dimmed, no empty circle (there is nothing to tick in this mode).
                var yes = taken(image);
                _check.IsVisible = yes;
                _check.IsHitTestVisible = false;
                _check.RenderTransform = null;
                _check.VerticalAlignment = VerticalAlignment.Top;
                _circle.Fill = _owner.Res("Accent");
                _circle.Stroke = _owner.Res("Accent");
                _checkIcon.Data = _owner.Geo("Icon.check");
                _checkIcon.Foreground = _owner.Res("OnAccent");
                _frame.BorderBrush = _owner.Res("Accent");
                _frame.IsVisible = yes;
                _tile.Opacity = yes ? 1 : 0.32;
                _hiddenLabel.IsVisible = false;
                _hidden = false;
                ShowPicture();
                AutomationProperties.SetName(_check, T.Get("alb.takenName"));
                return;
            }
            _check.IsVisible = true;
            _check.IsHitTestVisible = true;
            _check.RenderTransform = null;
            _check.VerticalAlignment = VerticalAlignment.Top;
            _tile.Opacity = 1;
            var picked = _owner.IsPicked(image);
            var hidden = !picked && _owner._app.Engine.IsHidden(image);
            _hiddenLabel.IsVisible = hidden;
            _portraitLabel.Margin = new Thickness(6, 6, 6, hidden ? 28 : 6);
            _hidden = hidden;
            ShowPicture();
            var tip = hidden ? T.Get("gal.hiddenTip") : T.Get("gal.pickTip");
            ToolTip.SetTip(_check, tip);
            AutomationProperties.SetName(_check, T.Get("gal.pickTip"));
            _check.Tag = picked; // read by tests
            if (picked)
            {
                _circle.Fill = _owner.Res("Accent");
                _circle.Stroke = _owner.Res("Accent");
                _checkIcon.Data = _owner.Geo("Icon.check");
                _checkIcon.Foreground = _owner.Res("OnAccent");
                _frame.BorderBrush = _owner.Res("Accent");
                _frame.IsVisible = true;
            }
            else
            {
                _circle.Fill = new SolidColorBrush(Color.FromArgb(77, 0, 0, 0));
                _circle.Stroke = Brushes.White;
                _checkIcon.Data = null;
                _frame.IsVisible = false;
            }
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (Image is null) return;
            _attachedAt = Environment.TickCount64;
            _owner._live.Add(this);
            Refresh();
            Load();
            _owner.EnsurePulse();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            Release();
            _owner._live.Remove(this);
        }

        /// <summary>Loads the thumbnail (again, e.g. after a pause) unless it is shown already.</summary>
        public void Load()
        {
            if (Image is not { } image || _bitmap is not null || _cts is not null) return;
            if (_owner._waitUntil is { } w && w > DateTimeOffset.UtcNow) return; // Resume loads it after the pause
            if (_owner._closing.IsCancellationRequested) return;
            if (_failed) { _failed = false; _inner.Background = _owner.Skeleton; } // tried again: it pulses again
            // 0.4.2: decoded before and kept in memory — at once, no request, no fade.
            if (ThumbMemory.Take(image.Key) is { } kept)
            {
                _bitmap = kept;
                ShowPicture();
                _preview.Source = null;
                _inner.Background = null;
                _owner.NoteTileShown();
                return;
            }
            ShowPreview();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(_owner._closing.Token);
            _ = LoadAsync(image, _cts);
        }

        /// <summary>No picture for this tile: a still Surface2 instead of the pulsing skeleton.</summary>
        private void Fail()
        {
            _failed = true;
            _inner[!Panel.BackgroundProperty] = _owner.GetResourceObservable("Surface2").ToBinding(); // follows the theme
        }

        private async Task LoadAsync(ChannelImage image, CancellationTokenSource cts)
        {
            try
            {
                var path = await PathAsync(image, cts.Token);
                if (cts.IsCancellationRequested) return;
                if (path is null) { Fail(); return; }
                var bmp = await NextPreview.SizedMaker(path, ThumbSide);
                if (cts.IsCancellationRequested || _cts != cts) { bmp?.Dispose(); return; }
                if (bmp is null) { Fail(); return; }
                _bitmap = bmp;
                // 0.4.2: over its blurred preview the thumbnail fades in (opacity 0 → 1, 180 ms, CubicEaseOut) — not
                // when it came within 100 ms or the system has animations off; then the preview goes.
                if (Environment.TickCount64 - _attachedAt >= 100 && !Motion.Off)
                {
                    _picture.Transitions = null;
                    _picture.RenderTransform = null;
                    _picture.Opacity = 0;
                    ShowPicture();
                    _picture.Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = Motion.Ms(180), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => _picture.Opacity = 1, Avalonia.Threading.DispatcherPriority.Render);
                    await Task.Delay(Motion.Ms(200));
                    if (_bitmap == bmp) _preview.Source = null;
                }
                else { ShowPicture(); _preview.Source = null; }
                _inner.Background = null;
                _owner.NoteTileShown();
            }
            catch (OperationCanceledException) { }
            catch (FloodWaitException ex) { _owner.ShowWait(ex.Seconds); }
            catch (GalleryUnavailableException) { _owner._offline = true; _owner.UpdateBanners(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Thumbnail not loaded ({ex.GetType().Name})."); if (_cts == cts) Fail(); }
            finally
            {
                if (_cts == cts && _bitmap is null) { _cts = null; } // a failed load may be tried again (Load)
                cts.Dispose();
            }
        }

        private Task<string?> PathAsync(ChannelImage image, CancellationToken ct) => _owner.TilePathAsync(image, this, ct);

        /// <summary>Stops a running load and frees the picture (the tile left the screen; 0.4.2: kept in memory).</summary>
        public void Release()
        {
            var cts = _cts;
            _cts = null;
            try { cts?.Cancel(); } catch (ObjectDisposedException) { }
            _picture.Source = null;
            if (_bitmap is not null && Image is not null) ThumbMemory.Give(Image.Key, _bitmap);
            else _bitmap?.Dispose();
            _bitmap = null;
            _inner.Background = _owner.Skeleton;
            _preview.Source = null; // shown again (from the kept ones) when the tile comes back
            _gray?.Dispose();
            _gray = null;
        }

        /// <summary>"Hidden": grayscale(0.8) brightness(0.8) as in the prototype, on a copy of the small thumbnail.</summary>
        private static Bitmap? Grayed(Bitmap source)
        {
            try
            {
                var size = source.PixelSize;
                var gray = new WriteableBitmap(size, source.Dpi, Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
                using (var fb = gray.Lock())
                {
                    source.CopyPixels(fb); // into BGRA (converted if needed)
                    var row = new byte[size.Width * 4];
                    for (var y = 0; y < size.Height; y++)
                    {
                        var at = fb.Address + y * fb.RowBytes;
                        System.Runtime.InteropServices.Marshal.Copy(at, row, 0, row.Length);
                        for (var i = 0; i < row.Length; i += 4)
                        {
                            var luma = 0.25 * row[i] + 0.5 * row[i + 1] + 0.25 * row[i + 2];
                            for (var c = 0; c < 3; c++)
                                row[i + c] = (byte)Math.Clamp((0.2 * row[i + c] + 0.8 * luma) * 0.8, 0, 255);
                        }
                        System.Runtime.InteropServices.Marshal.Copy(row, 0, at, row.Length);
                    }
                }
                return gray;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                AppLog.Warn($"Hidden look not made ({ex.GetType().Name}).");
                return null;
            }
        }
    }

    // ---- 0.3.0: a selection of the page's own (a channel's page: pictures to add to mixes) ---------------------------

    /// <summary>
    /// 0.3.0 (31t–31t12, Android): instead of the engine's ticks — no ticks until the person starts choosing (a long press
    /// or ⋮ → "Select several"); a tap opens the picture's menu (<see cref="TileTapped"/>). The chosen ones live here only.
    /// </summary>
    internal sealed class LocalSelection
    {
        private readonly Dictionary<string, ChannelImage> _chosen = new(StringComparer.Ordinal);
        public bool Active { get; set; }
        public bool Contains(ChannelImage i) => _chosen.ContainsKey(i.Key);
        public IReadOnlyList<ChannelImage> Chosen => [.. _chosen.Values.OrderByDescending(i => i.MessageId)];
        public int Count => _chosen.Count;
        public void Set(ChannelImage i, bool on) { if (on) _chosen[i.Key] = i; else _chosen.Remove(i.Key); }
        public void Clear() => _chosen.Clear();
    }

    internal LocalSelection? Local
    {
        get => _local;
        set
        {
            _local = value;
            // Under the page's own filter strip (a channel's page): less room above the grid.
            if (value is not null && _phone) Rows.Padding = new Thickness(Rows.Padding.Left, 6, Rows.Padding.Right, Rows.Padding.Bottom);
        }
    }

    private LocalSelection? _local;

    /// <summary>0.3.0: a tap on a picture while not choosing (its menu, anchored to the tile). Windows: the right button.</summary>
    internal event Action<ChannelImage, Control>? TileTapped;

    /// <summary>Windows 0.4.0: a click on a picture while not choosing — its view.</summary>
    internal event Action<ChannelImage>? TileOpened;

    /// <summary>Windows 0.4.0: the mouse's ways (the app's window).</summary>
    internal bool Desk => _app.Host.WindowLayout;

    /// <summary>The last clicked picture — a Shift+click selects from it.</summary>
    private ChannelImage? _rangeFrom;

    /// <summary>Shift+click — every picture shown between the last clicked one and this one is chosen.</summary>
    internal void SelectRange(ChannelImage from, ChannelImage to)
    {
        if (Local is not { } local) return;
        var shown = Shown();
        int a = shown.ToList().FindIndex(i => i.Key == from.Key), b = shown.ToList().FindIndex(i => i.Key == to.Key);
        if (a < 0 || b < 0) return;
        if (!local.Active) StartSelecting(null);
        for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++) local.Set(shown[i], true);
        RefreshMarks();
        UpdateSelection();
        AfterLocalChange();
    }

    /// <summary>0.3.0: choosing started (a long press) or ended (the last tick went).</summary>
    internal event Action<bool>? SelectionModeChanged;

    /// <summary>0.3.0: the small "in a mix" pill bottom right of a tile.</summary>
    internal Func<ChannelImage, bool>? InMix { get; set; }

    /// <summary>0.3.0: a filter of its own over the others (the colour).</summary>
    internal Func<ChannelImage, bool>? ExtraFilter { get; set; }

    /// <summary>0.3.0: when choosing ends by itself (the last tick taken off) — not when it was started from "Add from channels".</summary>
    internal bool KeepSelecting { get; set; }

    /// <summary>0.3.0: the orientation from the page's own strip (a channel's page).</summary>
    internal void SetOrientation(ImageOrientation orientation) => SetFilter(_filter with { Orientation = orientation });

    /// <summary>
    /// 0.4.1: a page's first orientation (this device's) — for this page only; the filter the other galleries share is
    /// left as it is (only a person's choice changes it).
    /// </summary>
    internal void StartWithOrientation(ImageOrientation orientation)
    {
        if (_filter.Orientation == orientation) return;
        _filter = _filter with { Orientation = orientation };
        _filterPages = 0;
        Rebuild();
        if (_phone) UpdatePhoneFilters();
    }

    /// <summary>0.3.0: the pictures shown now (with the filters), for the view that goes through them.</summary>
    internal IReadOnlyList<ChannelImage> ShownImages => Shown();

    internal void SelectAllForPhone() => SelectAll();
    internal void ClearAllForPhone() => ClearAll();
    internal void InvertForPhone() => Invert();

    internal bool IsPicked(ChannelImage i) => Local is { } l ? l.Contains(i) : _app.Engine.IsPicked(i);

    private (PickResult Result, int Added, int Removed) SetPickedMany(IReadOnlyList<ChannelImage> add, IReadOnlyCollection<ChannelImage> remove)
    {
        if (Local is not { } l) return _app.Engine.SetPickedMany(add, remove);
        foreach (var i in remove) l.Set(i, false);
        foreach (var i in add) l.Set(i, true);
        return (PickResult.Ok, add.Count, remove.Count);
    }

    /// <summary>Choosing starts: the held picture is the first chosen one.</summary>
    internal void StartSelecting(ChannelImage? first)
    {
        if (Local is not { } l) return;
        l.Active = true;
        if (first is not null) l.Set(first, true);
        RefreshMarks();
        SelectionModeChanged?.Invoke(true);
        PicksChanged?.Invoke();
    }

    internal void StopSelecting()
    {
        if (Local is not { Active: true } l) return;
        l.Active = false;
        l.Clear();
        KeepSelecting = false;
        RefreshMarks();
        SelectionModeChanged?.Invoke(false);
        PicksChanged?.Invoke();
    }

    private void AfterLocalChange()
    {
        if (Local is { Active: true, Count: 0 } && !KeepSelecting) { StopSelecting(); return; }
        PicksChanged?.Invoke();
    }

    // ---- ticks -----------------------------------------------------------------------------------------------------

    internal void Toggle(ChannelImage image)
    {
        if (Local is { } local)
        {
            local.Set(image, !local.Contains(image));
            foreach (var t in _live) if (t.Image?.Key == image.Key) t.Refresh();
            foreach (var a in _liveAlbums) a.Refresh();
            UpdateSelection();
            AfterLocalChange();
            return;
        }
        var pick = !_app.Engine.IsPicked(image);
        var result = _app.Engine.SetPicked(image, pick);
        LimitText.Text = T.Get("gal.limit");
        LimitBanner.IsVisible = result == PickResult.Limit;
        if (result == PickResult.Failed) { ErrBanner.IsVisible = true; RetryButton.IsVisible = false; }
        if (result == PickResult.Ok && !pick) LimitBanner.IsVisible = false;
        UpdateCommon();
        foreach (var t in _live) if (t.Image?.Key == image.Key) t.Refresh();
        foreach (var a in _liveAlbums) a.Refresh();
        if (ViewerOpen) UpdateViewPick();
        if (OnlyPicked.IsChecked == true && !pick) Rebuild();
        PicksChanged?.Invoke();
    }

    /// <summary>rc.12: ticks changed (one, many, an album's): the open album's "Select the whole album" follows.</summary>
    internal event Action? PicksChanged;

    /// <summary>Counters on the tabs, the footer, the mode banner.</summary>
    private void UpdateCommon()
    {
        var picked = _app.Engine.Picked;
        foreach (var t in _tabs)
        {
            var n = picked.Count(i => i.Channel.Equals(t.Channel, StringComparison.OrdinalIgnoreCase));
            t.Count.IsVisible = n > 0;
            t.CountText.Text = n.ToString(T.Culture);
        }
        PickedText.Text = T.Get("gal.picked", ("n", picked.Count));
        if (_phone) UpdatePhoneFilters();
        ModeHint.IsVisible = _onlyChannel is null && _app.Engine.Settings.Mode != SourceMode.Posts;
        foreach (var t in _tabs) { UpdateTabTitle(t); if (t.Problem is not null) t.Count.IsVisible = false; }
        UpdateSelection();
    }

    // ---- filters ---------------------------------------------------------------------

    private static readonly (ImageOrientation Value, string Key, string Icon)[] OrientItems =
        [(ImageOrientation.All, "gal.f.all", ""), (ImageOrientation.Landscape, "gal.f.land", "Icon.rectH"), (ImageOrientation.Portrait, "gal.f.port", "Icon.rectV")];

    private static readonly (MinSize Value, string Key, string Px)[] SizeItems =
        [(MinSize.Any, "gal.size.any", ""), (MinSize.FullHd, "gal.size.fhd", "1920×1080"), (MinSize.Qhd, "gal.size.qhd", "2560×1440"), (MinSize.Uhd4K, "gal.size.4k", "3840×2160")];

    private void InitFilters()
    {
        AutomationProperties.SetName(OrientGroup, T.Get("gal.f.orient"));
        foreach (var (value, key, _) in OrientItems)
        {
            var b = new RadioButton { Classes = { "seg", "pad" }, GroupName = "galOrient", Tag = value, MinWidth = 44, IsChecked = _filter.Orientation == value };
            if (_orientButtons.Count == 0) b.Classes.Add("first");
            AutomationProperties.SetName(b, T.Get(key));
            b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true) SetFilter(_filter with { Orientation = value }); };
            _orientButtons.Add(b);
            Orients.Children.Add(b);
        }
        SetOrientLabels(narrow: false);
        SizeBox.ItemsSource = SizeItems.Select(i =>
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            g.Children.Add(new TextBlock { Text = T.Get(i.Key), VerticalAlignment = VerticalAlignment.Center });
            var px = new TextBlock { Text = i.Px, FontSize = 12, LineHeight = 16, Foreground = Res("Muted"), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0), FontFeatures = FontFeatureCollection.Parse("tnum") };
            Grid.SetColumn(px, 1);
            g.Children.Add(px);
            return new ComboBoxItem { Content = g, Tag = i.Value, HorizontalContentAlignment = HorizontalAlignment.Stretch }; // the resolution on the right
        }).ToList();
        SizeBox.SelectedIndex = Array.FindIndex(SizeItems, i => i.Value == _filter.Size);
        // The closed box shows the name only (the resolution is in the open list).
        SizeBox.SelectionBoxItemTemplate = new FuncDataTemplate<object>((_, _) =>
            new TextBlock { Text = T.Get(SizeItems[Math.Max(0, SizeBox.SelectedIndex)].Key), VerticalAlignment = VerticalAlignment.Center }, supportsRecycling: false);
        AutomationProperties.SetName(SizeBox, T.Get("gal.size"));
        ToolTip.SetTip(SizeBox, T.Get("gal.sizeTip"));
        SizeBox.SelectionChanged += (_, _) => { if (SizeBox.SelectedIndex >= 0) SetFilter(_filter with { Size = SizeItems[SizeBox.SelectedIndex].Value }); };
        FilterReset.Content = T.Get("gal.filterReset");
        FilterMore.Content = T.Get("gal.filterMore");
        FilterReset.Click += (_, _) =>
        {
            OnlyPicked.IsChecked = false;
            foreach (var b in _orientButtons) b.IsChecked = (ImageOrientation)b.Tag! == ImageOrientation.All;
            SizeBox.SelectedIndex = 0;
            SetFilter(GalleryFilter.None);
        };
        FilterMore.Click += (_, _) => { _filterPages = 0; Rebuild(); };
        // 0.4.3: the icon and the text centred together (the icon's brush follows the theme — it could be
        // laid out empty, the text then off the button's centre).
        _photosOn.HorizontalContentAlignment = HorizontalAlignment.Center;
        _photosOn.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Children =
        {
            MixUi.Icon(HasIcon("Icon.shrink") ? "Icon.shrink" : "Icon.images", 16, "OnAccent"),
            new TextBlock { Text = T.Get("chp.onlyPhotosOn"), VerticalAlignment = VerticalAlignment.Center },
        } };
        _photosOn.Click += (_, _) => { if (_tab is { } t) _app.Engine.ChoosePhotos(t.Channel, true); };
        CenterButtons.Children.Add(_photosOn);
    }

    /// <summary>Below 720 px "Landscape" / "Portrait" are icons (the text in the tooltip and the accessible name).</summary>
    private void SetOrientLabels(bool narrow)
    {
        for (var i = 0; i < _orientButtons.Count; i++)
        {
            var (_, key, icon) = OrientItems[i];
            var b = _orientButtons[i];
            b.Content = narrow && icon.Length > 0 ? new LineIcon { Data = Geo(icon), Size = 16, VerticalAlignment = VerticalAlignment.Center } : T.Get(key);
            ToolTip.SetTip(b, narrow && icon.Length > 0 ? T.Get(key) : null);
        }
    }

    private void SetFilter(GalleryFilter filter)
    {
        if (filter == _filter) return;
        _filter = SharedFilter = filter;
        _filterPages = 0;
        Rebuild();
        if (_phone) UpdatePhoneFilters();
    }

    // ---- mass actions -------------------------------------------------------------

    private void InitSelection()
    {
        foreach (var (b, m, key, act) in new (Button, MenuItem, string, Action)[]
                 { (SelAll, SelAllItem, "gal.selAll", SelectAll), (SelNone, SelNoneItem, "gal.selNone", ClearAll), (SelInvert, SelInvertItem, "gal.selInvert", Invert) })
        {
            b.Content = T.Get(key);
            m.Header = T.Get(key);
            ToolTip.SetTip(b, T.Get("gal.selTip"));
            ToolTip.SetShowOnDisabled(b, true);
            b.Click += (_, _) => act();
            m.Click += (_, _) => act();
        }
        SelMenuText.Text = T.Get("gal.selMenu");
        ToolTip.SetTip(SelMenu, T.Get("gal.selTip"));
        ConfirmCancel.Content = T.Get("set.cancel");
        ConfirmCancel.Click += (_, _) => HideConfirm();
        ConfirmOk.Click += (_, _) => { var a = _confirmed; HideConfirm(); a?.Invoke(); };
        ConfirmOverlay.PointerPressed += (_, e) => { if (e.Source == ConfirmOverlay) { e.Handled = true; HideConfirm(); } };
    }

    /// <summary>What a mass action works on: the loaded images of this tab that pass the filters; never hidden ones.</summary>
    private List<ChannelImage> ActionTargets() =>
        _tab is not { Problem: null } || !GridShown ? [] : [.. Shown().Where(i => !_app.Engine.IsHidden(i)).DistinctBy(i => i.Key)];

    private void UpdateSelection()
    {
        var targets = ActionTargets();
        var picked = targets.Count(IsPicked);
        var onlyPicked = OnlyPicked.IsChecked == true;
        var full = Local is null && _app.Engine.PickedCount >= PickedImages.Max;
        SelAll.IsEnabled = SelAllItem.IsEnabled = targets.Count > picked && !full && !onlyPicked;
        ToolTip.SetTip(SelAll, full ? T.Get("gal.limit") : T.Get("gal.selTip"));
        SelNone.IsEnabled = SelNoneItem.IsEnabled = Local is { } l ? l.Count > 0 : _onlyChannel is { } ch ? _app.Engine.PickedCountIn(ch) > 0 : picked > 0;
        SelInvert.IsEnabled = SelInvertItem.IsEnabled = targets.Count > 0 && !onlyPicked;
        SelMenu.IsEnabled = SelAll.IsEnabled || SelNone.IsEnabled || SelInvert.IsEnabled;
    }

    private void SelectAll()
    {
        var add = ActionTargets().Where(i => !IsPicked(i)).ToList(); // newest first, as shown
        Apply(add, []);
    }

    private void ClearAll()
    {
        // rc.10: a channel's page clears every tick of the channel — not loaded or filtered out ones too — so that 0
        // can be reached (it is a state of its own there); the gallery of all channels keeps "the loaded ones".
        var remove = Local is { } local ? [.. local.Chosen]
            : _onlyChannel is { } channel
            ? [.. _app.Engine.Picked.Where(i => i.Channel.Equals(channel, StringComparison.OrdinalIgnoreCase)).DistinctBy(i => i.Key)]
            : ActionTargets().Where(IsPicked).ToList();
        if (Local is not null) { Apply([], remove); return; } // only what was chosen here: nothing to ask
        var title = _onlyChannel is { } c ? T.Get("chp.clearTitle", ("channel", c)) : T.Get("gal.confirmNone");
        if (remove.Count >= 10)
            AskConfirm(title, T.Get("gal.confirmNoneBody", ("n", remove.Count)), T.Get("gal.confirmNoneOk"), () => Apply([], remove));
        else Apply([], remove);
    }

    private void Invert()
    {
        var targets = ActionTargets();
        var remove = targets.Where(IsPicked).ToList();
        var add = targets.Where(i => !IsPicked(i)).ToList();
        if (remove.Count >= 10)
            AskConfirm(T.Get("gal.confirmInvert"), T.Get("gal.confirmInvertBody", ("n", remove.Count), ("m", add.Count)), T.Get("gal.selInvert"), () => Apply(add, remove));
        else Apply(add, remove);
    }

    /// <summary>One write of selection.json and one rotation update for the whole action.</summary>
    private void Apply(IReadOnlyList<ChannelImage> add, IReadOnlyCollection<ChannelImage> remove)
    {
        if (add.Count == 0 && remove.Count == 0) return;
        var (result, added, _) = SetPickedMany(add, remove);
        LimitText.Text = T.Get("gal.limitPartial", ("n", added));
        LimitBanner.IsVisible = result == PickResult.Limit;
        if (result == PickResult.Failed) { ErrBanner.IsVisible = true; RetryButton.IsVisible = false; }
        UpdateCommon();
        RefreshMarks(); // rc.12: the album tiles too, not only the single pictures
        if (ViewerOpen) UpdateViewPick();
        if (OnlyPicked.IsChecked == true) Rebuild();
        if (Local is not null) { AfterLocalChange(); return; }
        PicksChanged?.Invoke();
    }

    private void AskConfirm(string title, string body, string ok, Action action)
    {
        ConfirmTitle.Text = title;
        ConfirmBody.Text = body;
        ConfirmOk.Content = ok;
        AutomationProperties.SetName(ConfirmCard, title);
        _confirmed = action;
        ConfirmOverlay.IsVisible = true;
        Dispatcher.UIThread.Post(() => ConfirmCancel.Focus(), DispatcherPriority.Input); // "Cancel" by default
    }

    private void HideConfirm()
    {
        ConfirmOverlay.IsVisible = false;
        _confirmed = null;
    }

    internal bool ConfirmOpen => ConfirmOverlay.IsVisible;

    /// <summary>Below 720 px: one "Selection" menu and icon-only orientation segments.</summary>
    private void UpdateNarrow()
    {
        if (_phone) { SelButtons.IsVisible = SelMenu.IsVisible = false; UpdateTabArrows(); return; } // the "⋮" menu
        var narrow = Bounds.Width > 0 && Bounds.Width < 720;
        if (narrow == _narrow && _orientButtons.Count > 0 && Bounds.Width > 0) { UpdateTabArrows(); return; }
        _narrow = narrow;
        SelButtons.IsVisible = !narrow;
        SelMenu.IsVisible = narrow;
        SetOrientLabels(narrow);
        UpdateTabArrows();
    }

    // ---- tab arrows ---------------------------------------------------------------------------------

    private void InitTabArrows()
    {
        foreach (var (b, key, dir) in new[] { (TabsPrev, "gal.tabsPrev", -1), (TabsNext, "gal.tabsNext", +1) })
        {
            AutomationProperties.SetName(b, T.Get(key));
            ToolTip.SetTip(b, T.Get(key));
            b.Click += (_, _) => ScrollTabs(dir * TabScroll.Viewport.Width * 0.7);
        }
        TabScroll.ScrollChanged += (_, _) => UpdateTabArrows();
        TabScroll.SizeChanged += (_, _) => { UpdateTabArrows(); if (_tab is { } t) Dispatcher.UIThread.Post(() => EnsureTabVisible(t), DispatcherPriority.Background); };
        // The mouse wheel over the strip scrolls it sideways.
        TabScroll.PointerWheelChanged += (_, e) => { ScrollTabs(-(e.Delta.Y + e.Delta.X) * 60); e.Handled = true; };
        // ←/→ on a tab switch the tab; the chosen one scrolls into view.
        Tabs.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right) || _tab is null) return;
            var i = _tabs.IndexOf(_tab) + (e.Key == Key.Right ? 1 : -1);
            if (i < 0 || i >= _tabs.Count) return;
            e.Handled = true;
            Activate(_tabs[i]);
            _tabs[i].Button.Focus(NavigationMethod.Directional);
        };
    }

    /// <summary>
    /// The chosen tab fully in view with 16 px of clear strip around it (never under an arrow's fade); the first one at
    /// the strip's start, the last one at its end.
    /// </summary>
    private void EnsureTabVisible(TabState tab)
    {
        var max = Math.Max(0, TabScroll.Extent.Width - TabScroll.Viewport.Width);
        var i = _tabs.IndexOf(tab);
        if (i == 0) { TabScroll.Offset = new Vector(0, 0); return; }
        if (i == _tabs.Count - 1) { TabScroll.Offset = new Vector(max, 0); return; }
        var host = (Visual)tab.Button.Parent!;
        var left = host.Bounds.X + Tabs.Margin.Left - 16;            // in the strip's content
        var right = host.Bounds.Right + Tabs.Margin.Left + 16;
        var x = TabScroll.Offset.X;
        if (left < x) x = left;
        else if (right > x + TabScroll.Viewport.Width) x = right - TabScroll.Viewport.Width;
        TabScroll.Offset = new Vector(Math.Clamp(x, 0, max), 0);
    }

    private void ScrollTabs(double dx)
    {
        var max = Math.Max(0, TabScroll.Extent.Width - TabScroll.Viewport.Width);
        TabScroll.Offset = new Vector(Math.Clamp(TabScroll.Offset.X + dx, 0, max), 0);
    }

    /// <summary>
    /// An arrow only on the side where tabs are hidden (1 px tolerance). It has its own column next to the strip, so it
    /// never lies over a tab (only its 16 px fade does).
    /// </summary>
    private void UpdateTabArrows()
    {
        if (_phone) { TabsPrev.IsVisible = TabsPrevFade.IsVisible = TabsNext.IsVisible = TabsNextFade.IsVisible = false; return; } // swiped
        var hiddenLeft = TabScroll.Offset.X > 1;
        var hiddenRight = TabScroll.Offset.X + TabScroll.Viewport.Width < TabScroll.Extent.Width - 1;
        TabsPrev.IsVisible = TabsPrevFade.IsVisible = hiddenLeft;
        TabsNext.IsVisible = TabsNextFade.IsVisible = hiddenRight;
    }

    // ---- banners and pauses ----------------------------------------------------------------------------------------

    private void OnTelegramWait(int seconds) => Dispatcher.UIThread.Post(() => { if (!_closed) ShowWait(seconds); });

    internal void ShowWait(int seconds)
    {
        var until = DateTimeOffset.UtcNow.AddSeconds(seconds);
        if (_waitUntil is not { } w || w < until) _waitUntil = until;
        _clock.Interval = TimeSpan.FromSeconds(1); // 0.4.1: the seconds are counted down
        _clock.Start();
        UpdateBanners();
    }

    private void UpdateWait()
    {
        if (_waitUntil is { } w && w <= DateTimeOffset.UtcNow)
        {
            _waitUntil = null;
            _clock.Stop();
            Resume();
        }
        UpdateBanners();
    }

    /// <summary>After a pause or when the network is back: load what was left.</summary>
    private void Resume()
    {
        _offline = false;
        UpdateBanners();
        foreach (var t in _live.ToList()) t.Load();
        foreach (var a in _liveAlbums.ToList()) a.Load(); // an album stopped by a FLOOD wait or offline
        EnsurePulse();
        // 0.4.1: a first page that the wait stopped is asked again (an empty grid has nothing to scroll to).
        if (_tab is { } tab && (!tab.Started || tab is { Images.Count: 0, End: false, Loading: false })) _ = LoadMoreAsync(tab);
        else MaybeLoadMore();
    }

    private bool _floodCentered;
    private DateTimeOffset? _floodRebuiltFor;

    /// <summary>«… за 24 с» (a time when it is longer than 90 s); «ще» when part is shown already.</summary>
    private static string WaitLine(DateTimeOffset until, bool some)
    {
        var left = Math.Max(1, (int)Math.Ceiling((until - DateTimeOffset.UtcNow).TotalSeconds));
        return left > 90
            ? T.Get(some ? "chp.floodMoreTime" : "chp.floodTime", ("time", until.ToLocalTime().ToString("t", T.Culture)))
            : T.Get(some ? "chp.floodMore" : "chp.floodS", ("s", left));
    }

    private void UpdateBanners()
    {
        ErrBanner.IsVisible = _tab?.Error == true;
        RetryButton.IsVisible = true;
        if (_waitUntil is { } w && w > DateTimeOffset.UtcNow)
        {
            // 0.4.1: seconds counted down (a time when it is long), never an error with "Try again".
            WaitIcon.Data = Geo("Icon.hourglass");
            var some = _tab is { Images.Count: > 0 };
            ErrBanner.IsVisible = false;
            if (!some && _floodCentered && CenterState.IsVisible) { CenterEnd.Text = WaitLine(w, some: false); WaitBanner.IsVisible = false; } // in the middle
            else if (!some && _tab is not null && !_floodCentered && !_closed && _floodRebuiltFor != w)
            {
                _floodRebuiltFor = w; // once a wait: the grid is empty — the middle's state (or the banner, when the page shows something else)
                Rebuild();
                if (!_floodCentered) { WaitText.Text = WaitLine(w, some); WaitBanner.IsVisible = true; }
            }
            else
            {
                WaitText.Text = WaitLine(w, some);
                WaitBanner.IsVisible = true;
            }
        }
        else if (_offline)
        {
            WaitIcon.Data = Geo("Icon.wifiOff");
            WaitText.Text = T.Get("gal.offline");
            WaitBanner.IsVisible = true;
        }
        else WaitBanner.IsVisible = false;
    }

    // 0.3.3: the engine raises a change for every file (and every chunk of it) — the
    // tiles blinked; the gallery follows it at most once a second (the last change is never lost).
    private int _statusPosted;
    private long _statusLast = long.MinValue / 2;

    private void OnStatus(EngineStatus status)
    {
        if (Interlocked.Exchange(ref _statusPosted, 1) == 1) return;
        var wait = Math.Max(0, 1000 - (Environment.TickCount64 - Interlocked.Read(ref _statusLast)));
        _ = Task.Delay(TimeSpan.FromMilliseconds(wait)).ContinueWith(_ =>
        {
            Volatile.Write(ref _statusPosted, 0);
            Interlocked.Exchange(ref _statusLast, Environment.TickCount64);
            ApplyStatus(_app.Engine.Status);
        }, TaskScheduler.Default);
    }

    /// <summary>
    /// The page waits for the channel's first reading: still read, and its photos not decided
    /// yet — no offer to take them before Laterna looked (it may take them itself a minute later); the offer comes when
    /// the look said "not taken".
    /// </summary>
    private bool Reading(TabState tab)
    {
        var photosOnly = tab.PhotosLeftOut > 0 && !_app.Engine.TakesPhotos(tab.Channel);
        if (photosOnly) return _app.Engine.AwaitsPhotosLook(tab.Channel);
        return _app.Engine.StillReading(tab.Channel);
    }

    private void ApplyStatus(EngineStatus status) => Dispatcher.UIThread.Post(() =>
    {
        if (!IsVisible) return;
        var wasOffline = _offline;
        if (status.State is EngineState.Offline or EngineState.Login) _offline = true;
        else if (wasOffline) Resume();
        // 0.4.3: the first reading ended (its newest posts are in): the page asks again for what is there now.
        if (_firstReadingShown && _tab is { } reading && !Reading(reading) && !reading.Loading)
        {
            reading.Images.Clear();
            reading.NextBefore = 0;
            reading.End = reading.Started = reading.Error = false;
            reading.PhotosLeftOut = 0;
            reading.IndexFirst = true;
            Rebuild();
            _ = LoadMoreAsync(reading);
        }
        // Settings saved (mode) or "Don't show this" from the tray: ticks as the engine has them now.
        foreach (var t in _live) t.Refresh();
        if (ViewerOpen) UpdateViewPick();
        UpdateCommon();
        UpdateBanners();
    });

    // ---- zoomed view -------------------------------------------------------------------------------------

    private ChannelImage? CurrentViewed => _viewIndex >= 0 && _viewIndex < _viewList.Count ? _viewList[_viewIndex] : null;

    internal void OpenViewer(ChannelImage image)
    {
        _viewList = Shown();
        _viewIndex = _viewList.FindIndex(i => i.Key == image.Key);
        if (_viewIndex < 0) { _viewList = [image]; _viewIndex = 0; }
        Viewer.IsVisible = true;
        SetUnderViewer(false);
        ShowViewed();
        ViewBack.Focus();
        if (_phone) BarChanged?.Invoke();
    }

    /// <summary>The grid and its bars under the view are hidden (not detached: the thumbnails and the scroll stay).</summary>
    private void SetUnderViewer(bool visible)
    {
        // Back to what was shown before the view (a hidden card or banner row stays hidden).
        if (visible) { foreach (var c in _underViewer) c.IsVisible = true; _underViewer.Clear(); return; }
        foreach (var c in ((Grid)Viewer.Parent!).Children)
            if (c != Viewer && c.IsVisible) { _underViewer.Add(c); c.IsVisible = false; }
    }

    private readonly List<Control> _underViewer = [];

    private void Step(int by)
    {
        var next = _viewIndex + by;
        if (next < 0 || next >= _viewList.Count) return;
        _viewIndex = next;
        ShowViewed();
    }

    private void ShowViewed()
    {
        _viewCts?.Cancel();
        _viewCts?.Dispose();
        _viewCts = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        if (CurrentViewed is not { } image) return;
        ViewPrev.IsVisible = _viewIndex > 0;
        ViewNext.IsVisible = _viewIndex < _viewList.Count - 1;
        ViewPost.Text = T.Get("gal.viewPost", ("post", image.MessageId), ("date", image.Date.ToLocalTime().ToString("d", T.Culture)));
        ViewCaption.Text = ChannelTitle.Clean(image.Caption, 300) ?? "";
        ViewCaption.IsVisible = ViewCaption.Text.Length > 0;
        ViewErr.IsVisible = false;
        ViewLoading.IsVisible = false;
        UpdateViewPick();
        if (_phone) ShowViewedPhone(image);
        SetViewBitmap(null);
        _ = LoadViewedAsync(image, _viewCts.Token);
    }

    private void UpdateViewPick()
    {
        if (CurrentViewed is not { } image) return;
        ViewPick.IsVisible = TakenMarks is null; // variant B ("Newest" / "By word"): the view has no "Select"
        var picked = IsPicked(image);
        ViewPick.Classes.Set("on", picked);
        ViewPickIcon.IsVisible = picked;
        ViewPickText.Text = T.Get(picked ? "gal.selected" : "gal.select");
    }

    private async Task LoadViewedAsync(ChannelImage image, CancellationToken ct)
    {
        using var kind = RequestPace.As(RequestKind.Viewer); // 0.4.4: the opened picture, before the tiles
        try
        {
            // The thumbnail first (blurred, stretched) while the original is read or downloaded.
            if (_app.Engine.CachedOriginal(image) is null)
            {
                // 0.4.4: the blurred preview at once while the thumbnail comes (shared: SetViewBitmap never disposes it).
                if (_app.Engine.CachedThumb(image) is null && PreviewBlur.For(_app.Engine, image) is { } blur)
                {
                    ViewImage.Source = blur;
                    ViewImage.Effect = null;
                    ViewImage.Stretch = Stretch.Uniform;
                }
                var thumb = await _app.Engine.GetThumbAsync(image, ct);
                if (thumb is not null && !ct.IsCancellationRequested)
                {
                    var small = await NextPreview.SizedMaker(thumb, ThumbSide);
                    if (ct.IsCancellationRequested) { small?.Dispose(); return; }
                    SetViewBitmap(small, blurred: true);
                }
                ViewLoading.IsVisible = true;
                ShowProgress(image, 0);
            }
            var progress = new Progress<long>(done => { if (!ct.IsCancellationRequested) ShowProgress(image, done); });
            var path = await _app.Engine.GetOriginalAsync(image, progress, ct);
            if (ct.IsCancellationRequested) return;
            ViewLoading.IsVisible = false;
            if (path is null) { ShowViewError(); return; }
            // One original decoded at a time (a big PNG takes ~160 MB while decoding); skipped if the view moved on.
            await _decodeGate.WaitAsync(ct);
            Bitmap? bmp;
            try { bmp = ct.IsCancellationRequested ? null : await NextPreview.SizedMaker(path, OriginalSide); }
            finally { _decodeGate.Release(); }
            if (ct.IsCancellationRequested) { bmp?.Dispose(); return; }
            if (bmp is null) { ShowViewError(); return; }
            SetViewBitmap(bmp);
        }
        catch (OperationCanceledException) { }
        catch (FloodWaitException ex) { ShowWait(ex.Seconds); ShowViewError(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (ex is not GalleryUnavailableException) AppLog.Warn($"Original not loaded ({ex.GetType().Name}).");
            ShowViewError();
        }
    }

    private void ShowProgress(ChannelImage image, long done)
    {
        var total = Math.Max(image.Size, 1);
        ViewProgress.Value = Math.Clamp((double)done / total, 0, 1);
        ViewLoadingText.Text = T.Get("gal.viewLoading", ("done", Mb(done)), ("total", Mb(total)));
    }

    private static string Mb(long bytes) => (bytes / 1024.0 / 1024.0).ToString("0.0", T.Culture);

    private void ShowViewError()
    {
        ViewLoading.IsVisible = false;
        ViewImage.Effect = null; // the thumbnail stays, sharp
        ViewErrText.Text = T.Get("gal.viewOrigErr");
        ViewErr.IsVisible = true;
    }

    private void SetViewBitmap(Bitmap? bmp, bool blurred = false)
    {
        var old = _viewBitmap;
        _viewBitmap = bmp;
        ViewImage.Source = bmp;
        ViewImage.Effect = blurred ? new BlurEffect { Radius = 12 } : null;
        ViewImage.Stretch = Stretch.Uniform;
        old?.Dispose();
    }

    internal void CloseViewer()
    {
        _viewCts?.Cancel(); // stops a download of the original (its part file is removed)
        _viewCts?.Dispose();
        _viewCts = null;
        if (!Viewer.IsVisible) return;
        Viewer.IsVisible = false;
        SetUnderViewer(true);
        SetViewBitmap(null);
        if (CurrentViewed is { } image) FocusTile(image);
        if (_phone) BarChanged?.Invoke();
    }

    // ---- keyboard --------------------------------------------------------------------------------------------------

    internal void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (ConfirmOverlay.IsVisible)
        {
            if (e.Key == Key.Escape) { e.Handled = true; HideConfirm(); }
            return;
        }
        if (Viewer.IsVisible)
        {
            switch (e.Key)
            {
                case Key.Escape: CloseViewer(); e.Handled = true; break;
                case Key.Left: Step(-1); e.Handled = true; break;
                case Key.Right: Step(+1); e.Handled = true; break;
            }
            return;
        }
        if (e.Key == Key.Escape) { e.Handled = true; CloseRequested?.Invoke(); return; }
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
        if (_live.FirstOrDefault(t => t.Tile.IsFocused || t.Check.IsFocused) is not { Image: { } current }) return;
        var shown = Shown();
        var index = shown.FindIndex(i => i.Key == current.Key);
        var target = e.Key switch { Key.Left => index - 1, Key.Right => index + 1, Key.Up => index - _cols, _ => index + _cols };
        if (index < 0 || target < 0 || target >= shown.Count) return;
        e.Handled = true;
        FocusTile(shown[target]);
    }

    private void FocusTile(ChannelImage image)
    {
        var index = Shown().FindIndex(i => i.Key == image.Key);
        if (index < 0) return;
        var row = _rows.OfType<TileRow>().FirstOrDefault(r => r.Index == index / _cols);
        if (row is not null) Rows.ScrollIntoView(row);
        Dispatcher.UIThread.Post(() => _live.FirstOrDefault(t => t.Image?.Key == image.Key)?.Tile.Focus(NavigationMethod.Directional),
            DispatcherPriority.Background);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------

    internal IBrush Res(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;

    internal Geometry? Geo(string key) => this.TryFindResource(key, out var g) ? g as Geometry : null;

    private bool HasIcon(string key) => Geo(key) is not null;

    /// <summary>Tests: the realized tiles.</summary>
    internal IReadOnlyList<TileView> LiveTiles => [.. _live];

    /// <summary>Tests: scrolls the grid to its end.</summary>
    internal void ScrollToEnd() => _scroll?.ScrollToEnd();

    /// <summary>Tests: what a tab shows (title, avatar picture or letter, problem mark).</summary>
    internal (string Title, bool Avatar, string Letter, bool Problem) TabLook(string channel)
    {
        var t = _tabs.First(x => x.Channel == channel);
        return (t.Name.Text ?? "", t.Avatar.IsVisible && t.Avatar.Source is not null, t.Initial.Text ?? "", t.ProblemIcon.IsVisible);
    }

    /// <summary>Tests: the tab strip's arrows and offset.</summary>
    internal (bool Prev, bool Next, double Offset) TabArrows => (TabsPrev.IsVisible, TabsNext.IsVisible, TabScroll.Offset.X);

    internal void ScrollTabsBy(double dx) => ScrollTabs(dx);

    /// <summary>Tests: the active tab's state in one line.</summary>
    /// <summary>0.4.4, tests: the offer to take a channel's compressed photos shows now; the first-reading state shows now.</summary>
    internal (bool Offer, bool FirstReading) PhotosStateForTests => (_photosOn.IsVisible && CenterState.IsVisible, _firstReadingShown);

    internal string StateForTests => _tab is { } t ? $"loading {t.Loading} started {t.Started} images {t.Images.Count} offline {_offline} hidden {_gridHidden} header {_header is not null} center {CenterState.IsVisible} wait {_waitUntil} rows {_rows.Count}" : "no tab";

    /// <summary>Tests: the active tab's page failed (0.4.3: its pages come from the index, so a request seldom fails there).</summary>
    internal void FailPageForTests()
    {
        if (_tab is not { } t) return;
        t.Error = true;
        t.Loading = false;
        UpdateBanners();
        Rebuild();
    }

    internal void SetFilterForTests(GalleryFilter filter)
    {
        foreach (var b in _orientButtons) b.IsChecked = (ImageOrientation)b.Tag! == filter.Orientation;
        SizeBox.SelectedIndex = Array.FindIndex(SizeItems, i => i.Value == filter.Size);
        SetFilter(filter);
    }

    internal int ShownCount => Shown().Count;

    /// <summary>Tests: switch to the tab of a channel.</summary>
    internal void ShowTab(string channel) { if (_tabs.FirstOrDefault(t => t.Channel == channel) is { } t) Activate(t); }
}

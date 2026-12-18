using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Engine;

namespace Twp.App.Views;

/// <summary>
/// albums in the phone's gallery — the posts of one message (the same <see cref="ChannelImage.GroupId"/>)
/// as one tile: a stack of its first three pictures, a count, one tick for all of it (or "2/5" when part of it is ticked);
/// a tap opens the album with its own ticks; "Albums / Each" switches the grid.
/// </summary>
public partial class GalleryView
{
    /// <summary>Albums as one tile ("Albums"), or every picture on its own ("Each"; the plain grid).</summary>
    internal bool Albums
    {
        get => _albums;
        set { if (_albums == value) return; _albums = value; _album = null; Rebuild(); AlbumChanged?.Invoke(); }
    }
    private bool _albums;

    /// <summary>The album opened by a tap (its pictures with their own ticks), or null.</summary>
    private IReadOnlyList<ChannelImage>? _album;

    /// <summary>An album was opened or closed (the page's title follows).</summary>
    internal event Action? AlbumChanged;

    internal bool AlbumOpen => _album is not null;

    /// <summary>The open album's pictures (its page's "Select all" chip).</summary>
    internal IReadOnlyList<ChannelImage>? OpenAlbumImages => _album;

    private double _offsetBeforeAlbum;

    internal void OpenAlbum(IReadOnlyList<ChannelImage> images)
    {
        _offsetBeforeAlbum = _scroll?.Offset.Y ?? 0; // 0.4.1: back where the person was in the channel
        _album = images;
        Rebuild();
        AlbumChanged?.Invoke();
    }

    /// <summary>"Back" from an open album: to the grid.</summary>
    internal bool CloseAlbum()
    {
        if (_album is null) return false;
        _album = null;
        Rebuild();
        AlbumChanged?.Invoke();
        var y = _offsetBeforeAlbum;
        Dispatcher.UIThread.Post(() => { if (_scroll is { } sc) sc.Offset = new Vector(sc.Offset.X, y); }, DispatcherPriority.Background);
        return true;
    }

    private sealed record AlbumItem(long Group, IReadOnlyList<ChannelImage> Images);

    /// <summary>
    /// The shown pictures with every album collapsed into one item at the place of its first picture. A last album that
    /// may go on on the next page waits for it (the page boundary must not cut an album).
    /// </summary>
    private List<object?> Grouped(List<ChannelImage> shown, bool end)
    {
        var groups = shown.Where(i => i.GroupId is not null).GroupBy(i => i.GroupId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(i => i.MessageId).ToList());
        var result = new List<object?>();
        var seen = new HashSet<long>();
        foreach (var image in shown)
        {
            if (image.GroupId is not { } id || groups[id].Count < 2) { result.Add(image); continue; }
            if (seen.Add(id)) result.Add(new AlbumItem(id, groups[id]));
        }
        if (!end && shown.Count > 0 && shown[^1].GroupId is { } last && result.Count > 1
            && result[^1] is AlbumItem a && a.Group == last) result.RemoveAt(result.Count - 1);
        return result;
    }

    /// <summary>The album's tick: all of it, or none of it again (from part of it: all). Hidden pictures are left out.</summary>
    internal void ToggleAlbum(IReadOnlyList<ChannelImage> images)
    {
        if (Local is { Active: false } inactive) inactive.Clear(); // nothing is ticked outside choosing
        // Hidden pictures are never ticked: "all" is all of the others (a second tap then takes the ticks off).
        var all = images.Where(i => Local is not null || !_app.Engine.IsHidden(i)).All(IsPicked);
        var (result, _, _) = all ? SetPickedMany([], images) : SetPickedMany([.. images.Where(i => (Local is not null || !_app.Engine.IsHidden(i)) && !IsPicked(i))], []);
        LimitText.Text = T.Get("gal.limit");
        LimitBanner.IsVisible = result == PickResult.Limit;
        UpdateCommon();
        RefreshMarks();
        if (Local is not null) { AfterLocalChange(); return; }
        PicksChanged?.Invoke();
    }

    /// <summary>The album tile: a stack of up to three of its pictures on Surface2, the count, one tick for all of it.</summary>
    private sealed class AlbumView : Panel
    {
        private readonly GalleryView _owner;
        private readonly AlbumItem _album;
        private readonly Border _frame = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(3), IsHitTestVisible = false, IsVisible = false };
        private readonly Button _tile;
        private readonly Button _check = new() { Classes = { "check", "on-top" } };
        private readonly Ellipse _circle = new() { Width = 28, Height = 28, StrokeThickness = 2 };
        private readonly LineIcon _checkIcon = new() { Size = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _pill = new() { Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Padding = new Thickness(5, 0, 8, 0),
            Background = new SolidColorBrush(Color.FromArgb(184, 0x14, 0x12, 0x10)), IsVisible = false };
        private readonly TextBlock _pillText = new() { FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        private readonly List<Image> _cards = [];
        private readonly TextBlock _dlText = new() { FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _dl = new() { Height = 24, CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 0), Margin = new Thickness(6), IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
            Background = new SolidColorBrush(Color.FromArgb(184, 0x14, 0x12, 0x10)) };
        private readonly List<Bitmap> _bitmaps = [];
        private CancellationTokenSource? _cts;
        private bool _held;

        public AlbumView(GalleryView owner, AlbumItem album, double width, double height)
        {
            _owner = owner;
            _album = album;
            Width = width;
            Height = height;
            Name = $"Album_{album.Group}";
            var stack = new Panel();
            var shown = album.Images.Take(3).ToList();
            // Back left −10°, back right +8°, the front one straight (two pictures: −10° and straight).
            var poses = shown.Count == 2 ? new[] { (-10.0, -0.16), (0.0, 0.0) } : new[] { (-10.0, -0.16), (8.0, 0.16), (0.0, 0.0) };
            for (var i = 0; i < shown.Count; i++)
            {
                var img = new Image { Stretch = Stretch.UniformToFill };
                _cards.Add(img);
                var card = new Border
                {
                    Width = width * 0.58, Height = height * 0.68, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(2), ClipToBounds = true,
                    BoxShadow = BoxShadows.Parse("0 2 6 0 #4D000000"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    RenderTransform = new TransformGroup { Children = { new RotateTransform(poses[i].Item1), new TranslateTransform(width * poses[i].Item2, poses[i].Item1 == 0 ? height * 0.04 : 0) } },
                    Child = img,
                };
                card[!Border.BorderBrushProperty] = owner.GetResourceObservable("Surface").ToBinding();
                card[!Border.BackgroundProperty] = owner.GetResourceObservable("Surface2").ToBinding();
                stack.Children.Add(card);
            }
            var badge = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 2), Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(184, 0x14, 0x12, 0x10)), IsHitTestVisible = false,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children =
                {
                    new LineIcon { Size = 14, Data = owner.Geo("Icon.images"), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = album.Images.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), FontSize = 12, LineHeight = 16,
                        FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center },
                } },
            };
            _dl.Child = _dlText;
            var inner = new Grid { ClipToBounds = true, Children = { stack, badge, _frame, _dl } };
            inner[!Panel.BackgroundProperty] = owner.GetResourceObservable("Surface2").ToBinding();
            _tile = new Button { Classes = { "tile", "free-content" }, Content = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = inner }, Width = width, Height = height };
            _pill.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, Children = { new LineIcon { Size = 14, Data = owner.Geo("Icon.check"), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center }, _pillText } };
            _check.Content = new Panel { Children = { new Grid { Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Right, Children = { _circle, _checkIcon } }, _pill } };
            Children.Add(_tile);
            Children.Add(_check);
            AutomationProperties.SetName(_tile, T.Get("alb.title", ("n", album.Images.Count)));
            var mods = KeyModifiers.None;
            _tile.Click += (_, _) =>
            {
                if (_held) { _held = false; return; }
                // Windows 0.4.0: Ctrl+click ticks the album, as it ticks a picture; a click opens it.
                var ctrl = mods.HasFlag(KeyModifiers.Control);
                mods = KeyModifiers.None;
                if (ctrl && owner.Desk && owner.Local is { } desk && owner.TakenMarks is null)
                {
                    if (!desk.Active) owner.StartSelecting(null);
                    owner.ToggleAlbum(album.Images);
                    return;
                }
                owner.OpenAlbum(album.Images);
            };
            if (owner.Desk)
            {
                _tile.AddHandler(InputElement.PointerPressedEvent, (_, e) => mods = e.KeyModifiers, RoutingStrategies.Tunnel);
                _tile.PointerCaptureLost += (_, _) => mods = KeyModifiers.None; // released outside: the next key press opens
            }
            _tile.SetValue(InputElement.IsHoldingEnabledProperty, true);
            _tile.AddHandler(InputElement.PointerPressedEvent, (_, _) => _held = false, RoutingStrategies.Tunnel);
            _tile.AddHandler(InputElement.HoldingEvent, (object? _, HoldingRoutedEventArgs e) =>
            {
                if (e.HoldingState != HoldingState.Started || owner.TakenMarks is not null) return;
                e.Handled = true;
                _held = true;
                // 0.3.2: a long press starts choosing (the bar, «Вибрано: N»), as a single
                // picture's does — the album's pictures were ticked without it, unseen, and came up at the next long press.
                if (owner.Local is { Active: false }) owner.StartSelecting(null);
                owner.ToggleAlbum(album.Images);
            });
            _check.Click += (_, _) => { if (owner.TakenMarks is null) owner.ToggleAlbum(album.Images); };
            Refresh();
        }

        /// <summary>The tick (or, in variant B, the "taken" mark) of all / part / none of the album.</summary>
        public void Refresh()
        {
            var images = _album.Images;
            if (_owner.Local is { Active: false })
            {
                // 0.3.0: no ticks until choosing starts (the album opens on a tap as before).
                _check.IsVisible = _frame.IsVisible = _pill.IsVisible = false;
                return;
            }
            _check.IsVisible = true;
            var marks = _owner.TakenMarks;
            var n = marks is { } taken ? images.Count(taken) : images.Count(_owner.IsPicked);
            var all = n == images.Count;
            var part = n > 0 && !all;
            _frame.IsVisible = all;
            _frame.BorderBrush = _owner.Res("Accent");
            _pill.IsVisible = part;
            // The pill's right edge is the circle's (8 from the tile's edge); it grows to the left.
            _check.Width = part ? double.NaN : 44;
            _check.Padding = part ? new Thickness(8, 0) : default;
            _check.HorizontalContentAlignment = part ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            // Variant B (rc.10): where a tick of "Selected" is — top right, full size.
            _check.VerticalAlignment = VerticalAlignment.Top;
            _check.RenderTransform = null;
            _pill.BorderBrush = Brushes.White; // the same pill in every mode
            _pillText.Text = T.Get("alb.partialShort", ("m", n), ("n", images.Count));
            _circle.IsVisible = !part;
            _circle.Fill = all ? _owner.Res("Accent") : new SolidColorBrush(Color.FromArgb(77, 0, 0, 0));
            _circle.Stroke = all ? _owner.Res("Accent") : Brushes.White;
            _checkIcon.Data = all ? _owner.Geo("Icon.check") : null;
            _checkIcon.Foreground = _owner.Res("OnAccent");
            _check.IsVisible = marks is null || n > 0;
            _check.IsHitTestVisible = marks is null;
            _tile.Opacity = marks is not null && n == 0 ? 0.32 : 1;
            if (_owner.Plain && marks is not null) { _check.IsVisible = false; _frame.IsVisible = false; _pill.IsVisible = false; _tile.Opacity = 1; } // rc.12: plain
            // One of its pictures downloading for the mix — its percent top left.
            var dl = _owner._app.Engine.DownloadingNow;
            var mine = dl is not null && images.Any(i => i.Key == dl.Key);
            _dl.IsVisible = mine;
            if (mine)
            {
                var done = images.Count(i => _owner._app.Engine.PathOf(i) is not null);
                var share = dl!.Size > 0 ? (done + (double)dl.Bytes / dl.Size) / images.Count : (double)done / images.Count;
                _dlText.Text = T.Get("gal.dlPct", ("p", (int)Math.Floor(Math.Clamp(share, 0, 0.99) * 100)));
            }
            _check.Tag = n; // read by tests
            AutomationProperties.SetName(_check, T.Get(part ? "alb.partial" : marks is null ? "gal.pickTip" : "alb.takenName", ("m", n), ("n", images.Count)));
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _owner._liveAlbums.Add(this);
            _settled = false;
            Refresh();
            ShowPreviews();
            var cts = _cts = CancellationTokenSource.CreateLinkedTokenSource(_owner._closing.Token);
            _ = LoadAndDisposeAsync(cts);
            _owner.EnsurePulse();
        }

        /// <summary>The album's pictures.</summary>
        internal IReadOnlyList<ChannelImage> Images => _album.Images;

        /// <summary>0.4.2: a card without its thumbnail shows its picture's blurred preview (no grey card).</summary>
        private void ShowPreviews()
        {
            var images = _album.Images.Take(_cards.Count).ToList();
            for (var i = 0; i < images.Count; i++)
                if (_cards[i].Source is null) _cards[i].Source = PreviewBlur.For(_owner._app.Engine, images[i]); // kept by PreviewBlur
        }

        /// <summary>Tests: cards showing a blurred preview (their thumbnails not come yet).</summary>
        internal int PreviewsShown => _cards.Count(c => c.Source is not null && !Own(c.Source));

        private bool Own(Avalonia.Media.IImage? source) => source is Bitmap b && _bitmaps.Contains(b);

        /// <summary>Tests: the cards of the stack.</summary>
        internal int Cards => Math.Min(_cards.Count, _album.Images.Count);

        /// <summary>Its stack is not complete yet (the skeleton pulses).</summary>
        internal bool Waiting => !_settled && _cards.Any(c => c.Source is null);

        /// <summary>Some card still lacks its thumbnail (a preview may stand in).</summary>
        private bool Unfinished => !_settled && _cards.Any(c => !Own(c.Source));

        /// <summary>Its load ran to the end: a card still empty has no picture to come (no pulse for it).</summary>
        private bool _settled;

        /// <summary>Resume: load again what a FLOOD wait or going offline left grey.</summary>
        internal void Load()
        {
            if (!Unfinished || _owner._closed) return;
            try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
            foreach (var c in _cards) c.Source = null;
            foreach (var b in _bitmaps) b.Dispose();
            _bitmaps.Clear();
            _settled = false;
            ShowPreviews();
            var cts = _cts = CancellationTokenSource.CreateLinkedTokenSource(_owner._closing.Token);
            _ = LoadAndDisposeAsync(cts);
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            _owner._liveAlbums.Remove(this);
            try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
            _cts = null;
            foreach (var c in _cards) c.Source = null;
            foreach (var b in _bitmaps) b.Dispose();
            _bitmaps.Clear();
        }

        private async Task LoadAsync(CancellationTokenSource cts)
        {
            // 0.4.4: the front card with the tiles; the back ones (blurred meanwhile) only after it, behind the tiles in
            // front (0.4.3: all cards at once — a screen of 9 albums took the minute's turns from the whole screen).
            var images = _album.Images.Take(_cards.Count).ToList();
            if (images.Count == 0) return;
            var front = images.Count - 1; // the straight one, drawn last (on top)
            await LoadCardAsync(images[front], front, cts, behind: false);
            if (cts.IsCancellationRequested) return;
            await Task.WhenAll(images.Take(front).Select((image, i) => LoadCardAsync(image, i, cts, behind: true)));
            if (_cts == cts && !cts.IsCancellationRequested) _settled = true;
        }

        private async Task LoadCardAsync(ChannelImage image, int i, CancellationTokenSource cts, bool behind)
        {
            try
            {
                var path = await _owner.TilePathAsync(image, this, cts.Token, behind); // 0.4.2: no request when downloaded
                if (path is null || cts.IsCancellationRequested) return;
                var bmp = await NextPreview.SizedMaker(path, 200);
                if (bmp is null) return;
                if (cts.IsCancellationRequested || _cts != cts) { bmp.Dispose(); return; }
                _bitmaps.Add(bmp);
                _cards[i].Source = bmp;
            }
            catch (OperationCanceledException) { }
            catch (FloodWaitException ex) { _owner.ShowWait(ex.Seconds); }
            catch (GalleryUnavailableException) { _owner._offline = true; _owner.UpdateBanners(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Album thumbnail not loaded ({ex.GetType().Name})."); }
        }

        private async Task LoadAndDisposeAsync(CancellationTokenSource cts)
        {
            try { await LoadAsync(cts); }
            finally { cts.Dispose(); }
        }
    }

    private readonly HashSet<AlbumView> _liveAlbums = [];

    /// <summary>Tests: the pictures of the album cards on screen (and in the rows made ahead).</summary>
    internal IReadOnlyList<ChannelImage> LiveAlbumImages => [.. _liveAlbums.SelectMany(a => a.Images)];

    /// <summary>Tests: each album card on screen — its cards, and how many show a blurred preview now.</summary>
    internal IReadOnlyList<(int Cards, int Previews)> LiveAlbumPreviews => [.. _liveAlbums.Select(a => (a.Cards, a.PreviewsShown))];
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Mixes;
using Screens = Twp.Core.Mixes.Screens;

namespace Twp.App.Views;

/// <summary>
/// 0.3.0: a channel's page — @username and "N pictures in M mixes", "Delete", the hint about
/// choosing, the colour filter and the channel's gallery without ticks: a tap opens the picture's menu, a long press
/// starts choosing several (a bar of its own at the top, "Add to mix… (n)" at the bottom).
/// </summary>
public sealed class ChannelMixPageView : UserControl
{
    private readonly AppController _app;
    private readonly Screens _screens;
    private readonly MixStore _mixes;
    private readonly string _channel;
    private readonly Grid _info = new() { Name = "ChannelInfo", ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 0, 8, 0), MinHeight = 56 };
    private readonly TextBlock _counter = new() { Name = "ChannelInMixes", FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _delete = new() { Name = "ChannelDelete", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, Padding = new Thickness(12, 0) };
    private StackPanel _albumBar = null!;

    /// <summary>0.4.1: the page's own header carries the open album («←» + its name) — a narrow window, the phone.</summary>
    internal Func<bool>? AlbumInHeader { get; set; }
    private readonly Grid _photosAuto = new() { Name = "PhotosAuto", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(16, 0, 16, 8) };
    internal bool PhotosAutoShown => _photosAuto.IsVisible;

    /// <summary>
    /// 0.4.4: the note shown later (the channel's first reading decided) is measured again with its
    /// row — on the phone it came cut to one line. Not reproduced headless; the whole column is measured again.
    /// </summary>
    private void ShowPhotosAuto(bool on)
    {
        if (_photosAuto.IsVisible == on) return;
        _photosAuto.IsVisible = on;
        foreach (var c in _photosAuto.Children) c.InvalidateMeasure();
        for (Avalonia.Visual? v = _photosAuto; v is Layoutable l && v != this; v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v)) l.InvalidateMeasure();
        InvalidateMeasure();
    }
    private readonly Grid _hint = new() { Name = "SelectHint", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(16, 0, 16, 8) };
    private readonly Grid _selBar = new() { Name = "SelectionBar", ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = 56 };
    private readonly TextBlock _selCount = new() { Name = "SelectionCount", FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _footer;
    private readonly Button _addTo = new() { Name = "SelectionAdd", Classes = { "primary" }, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _deleteLast = new() { Name = "DeleteLast", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, -4, 16, 8) };
    private readonly Border _selBarHost;

    /// <summary>0.4.3: the engine knows which channel is on screen (its reading again goes first).</summary>
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _app.Engine.ChannelOnScreen(_channel);
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _app.Engine.ChannelLeftScreen(_channel); // only if no other page took the place meanwhile
    }

    public ChannelMixPageView(AppController app, Screens screens, MixStore mixes, string channel, bool hint)
    {
        _app = app;
        _screens = screens;
        _mixes = mixes;
        _channel = channel;
        Name = "ChannelMixPage";
        Gallery = new GalleryView(app, phone: true, onlyChannel: channel)
        {
            Local = new GalleryView.LocalSelection(),
            HasStrip = true,
            InMix = i => InMixKeys.Contains(i.Key),
        };
        Gallery.Albums = true; // as on rc.13's channel page: a post's pictures as one album tile
        // ⋮ of the page: "Select several" (the same as a long press).
        // 0.4.1: @username opens the channel in Telegram (t.me) — the browser or Telegram Desktop / the app.
        var atText = new TextBlock { Text = "@" + channel, FontSize = 13, LineHeight = 18, FontWeight = FontWeight.Medium, TextDecorations = Avalonia.Media.TextDecorations.Underline,
            TextTrimming = TextTrimming.CharacterEllipsis };
        var at = new Button { Name = "ChannelLink", Classes = { "link" }, Content = atText, HorizontalAlignment = HorizontalAlignment.Left, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            // The phone: a zone of 44 without a taller row — downwards, over the counter's line (not a control); never above the
            // page's top (0.4.2: it stuck out of the page there).
            Padding = app.Host.WindowLayout ? default : new Thickness(0, 0, 0, 26), Margin = app.Host.WindowLayout ? default : new Thickness(0, 0, 0, -26) };
        Avalonia.Automation.AutomationProperties.SetName(at, T.Get("ch.linkName", ("channel", channel)));
        if (app.Host.WindowLayout) ToolTip.SetTip(at, T.Get("ch.linkTip", ("channel", channel)));
        at.Click += (_, _) => app.Host.OpenUrl(new Uri($"https://t.me/{Uri.EscapeDataString(channel)}"));
        var counterRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4 };
        Grid.SetColumn(_counter, 1);
        counterRow.Children.AddRange([MixUi.Icon("Icon.layers", 16, "Accent"), _counter]);
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { at, counterRow, _index } };
        var delText = new TextBlock { Text = T.Get("chp.delete"), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Medium };
        delText[!TextBlock.ForegroundProperty] = delText.GetResourceObservable("Danger").ToBinding();
        _delete.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { MixUi.Icon("Icon.trash", 16, "Danger"), delText } };
        // 0.3.0: "Delete" is in the page's ⋮ menu (with "Select several"), not on this row.
        _info.Children.Add(left);
        _deleteLast.Text = T.Get("chp.deleteLast");
        _deleteLast[!TextBlock.ForegroundProperty] = _deleteLast.GetResourceObservable("Muted").ToBinding();
        var hintText = MixUi.Muted(T.Get(app.Host.WindowLayout ? "win.selHint" : "chp.selHint")); // right-click, Ctrl+click
        Grid.SetColumn(hintText, 1);
        _hint.Children.AddRange([MixUi.Icon("Icon.info", 16, "Muted"), hintText]);
        // 0.4.2: Laterna took this channel's compressed photos itself — said above the tip until the person decides.
        var autoText = MixUi.Muted(T.Get("chp.photosAuto"));
        Grid.SetColumn(autoText, 1);
        _photosAuto.Children.AddRange([MixUi.Icon("Icon.shrink", 16, "Muted"), autoText]);
        _photosAuto.IsVisible = app.Engine.PhotosOf(channel) is { Auto: true, Chosen: null };
        void PhotosChanged(string c)
        {
            if (c.Equals(channel, StringComparison.OrdinalIgnoreCase))
                Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowPhotosAuto(app.Engine.PhotosOf(channel) is { Auto: true, Chosen: null }));
        }
        app.Engine.PhotosChanged += PhotosChanged;
        DetachedFromVisualTree += (_, _) => app.Engine.PhotosChanged -= PhotosChanged;
        AttachedToVisualTree += (_, _) => { app.Engine.PhotosChanged -= PhotosChanged; app.Engine.PhotosChanged += PhotosChanged; };
        _hint.IsVisible = _hintWanted = hint;
        // 0.3.1: «Колір ▾ | Орієнтація ▾ | Альбоми / Кожна».
        // 0.4.1: the pictures of this device first — landscape on Windows and a tablet, portrait on a phone (not kept).
        Strip = new FilterStrip(albums: true, Twp.Core.Settings.TwpSettings.PlatformOrientation);
        Gallery.StartWithOrientation(Strip.Orientation);
        Strip.Changed += () =>
        {
            // The colour only while chosen (the gallery then never appends a page past the filter).
            Gallery.ExtraFilter = Strip.ColorFilter(_app.Engine);
            Gallery.Albums = Strip.Albums;
            Gallery.SetOrientation(Strip.Orientation);
            Gallery.Rebuild();
        };

        // The bar while choosing: ×, "Chosen: n", ⋮ (all / none / invert).
        var exit = new Button { Name = "SelectionExit", Classes = { "ghost" }, Width = 44, Height = 44, Content = MixUi.Icon("Icon.x", 24, "Text") };
        ((LineIcon)exit.Content).HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(exit, T.Get("sel.exit"));
        exit.Click += (_, _) => Gallery.StopSelecting();
        var more = new Button { Name = "SelectionMenu", Classes = { "ghost" }, Width = 44, Height = 44, Content = MixUi.Icon("Icon.dots", 24, "Text") };
        ((LineIcon)more.Content).HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(more, T.Get("gal.selMenuName"));
        more.Click += (_, _) => SelectionMenuRequested?.Invoke(more);
        _selCount.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(_selCount, 1);
        Grid.SetColumn(more, 2);
        _selBar.Children.AddRange([exit, _selCount, more]);
        // an ordinary page bar on Bg with a line under it (no island of AccentSoft); the number is Accent.
        _selBarHost = new Border { Name = "SelectionBar", Child = _selBar, Padding = new Thickness(4, 0), BorderThickness = new Thickness(0, 0, 0, 1) };
        _selBarHost[!Border.BackgroundProperty] = _selBarHost.GetResourceObservable("Bg").ToBinding();
        _selBarHost[!Border.BorderBrushProperty] = _selBarHost.GetResourceObservable("Border").ToBinding();
        _selBarHost.IsVisible = false;

        _addTo.Click += (_, _) => AddRequested?.Invoke(Gallery.Local!.Chosen);
        _footer = new Border { Name = "SelectionFooter", BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 12), Child = _addTo, IsVisible = false };
        _footer[!Border.BackgroundProperty] = _footer.GetResourceObservable("Bg").ToBinding();
        _footer[!Border.BorderBrushProperty] = _footer.GetResourceObservable("Border").ToBinding();

        // 0.4.1: an open album says so and has its way back to the channel's posts (Esc, Alt+←, the mouse's back too).
        var albumBack = new Button { Name = "AlbumBack", Classes = { "ghost" }, Width = 44, Height = 44, Margin = new Thickness(-10, 0, 0, 0), Content = MixUi.Icon("Icon.back", 20, "Text") };
        ((Control)albumBack.Content).HorizontalAlignment = HorizontalAlignment.Center;
        var backName = T.Get("win.kbTip", ("label", T.Get("alb.back")), ("keys", "Esc"));
        Avalonia.Automation.AutomationProperties.SetName(albumBack, T.Get("alb.back"));
        ToolTip.SetTip(albumBack, backName);
        ToolTip.SetPlacement(albumBack, PlacementMode.Right);
        albumBack.Click += (_, _) => Gallery.CloseAlbum();
        var albumTitle = new TextBlock { FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) };
        var albumPost = MixUi.Muted("");
        albumPost.Margin = new Thickness(46, -6, 0, 12);
        var albumRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), MinHeight = 48 };
        Grid.SetColumn(albumTitle, 1);
        albumRow.Children.AddRange([albumBack, albumTitle]);
        _albumBar = new StackPanel { Name = "AlbumBar", Margin = new Thickness(16, 0, 16, 0), IsVisible = false, Children = { albumRow, albumPost } };
        Gallery.AlbumChanged += () =>
        {
            var open = Gallery.OpenAlbumImages;
            _albumBar.IsVisible = open is not null;
            // A narrow window, the phone: «←» and the album's name are the page's header; here only the post's line.
            var inHeader = AlbumInHeader?.Invoke() ?? false;
            albumRow.IsVisible = !inHeader;
            albumPost.Margin = inHeader ? new Thickness(0, 8, 0, 12) : new Thickness(46, -6, 0, 12);
            if (open is { Count: > 0 } images)
            {
                albumTitle.Text = T.Get("alb.title", ("n", images.Count));
                var first = images[0];
                albumPost.Text = T.Get("gal.viewPost", ("post", first.MessageId), ("date", first.Date.ToLocalTime().ToString("d", T.Culture)));
            }
            Strip.IsVisible = open is null;                                   // one post: no filters
            _hint.IsVisible = open is null && _hintWanted && !Selecting;
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,*,Auto") };
        var infoBox = new StackPanel { Children = { _info } };
        Grid.SetRow(infoBox, 1);
        Grid.SetRow(_hint, 2);
        Grid.SetRow(Strip, 3);
        Grid.SetRow(_albumBar, 4);
        Grid.SetRow(Gallery, 5);
        Grid.SetRow(_footer, 6);
        var tips = new StackPanel { Children = { _photosAuto, _hint } };
        Grid.SetRow(tips, 2);
        root.Children.AddRange([_selBarHost, infoBox, tips, Strip, _albumBar, Gallery, _footer]);
        Content = root;
        Gallery.SelectionModeChanged += on =>
        {
            _selBarHost.IsVisible = _footer.IsVisible = on;
            _info.IsVisible = !on;
            _hint.IsVisible = !on && _hintWanted && !Gallery.AlbumOpen; // 0.3.5: back once the choosing ends (the tips stay)
            SelectionChanged?.Invoke(on);
            UpdateSelection();
        };
        Gallery.PicksChanged += UpdateSelection;
        _mixes.Changed += OnChanged;
        _screens.Changed += OnChanged;
        Update();
    }

    public GalleryView Gallery { get; }
    public string Channel => _channel;
    internal IReadOnlyCollection<ColorTag> Colors => Strip.Colors;

    /// <summary>0.3.1: the page's filter strip.</summary>
    internal FilterStrip Strip { get; }
    public bool Selecting => Gallery.Local?.Active == true;
    internal bool HintShown => _hint.IsVisible;
    private readonly bool _hintWanted;

    public event Action<string>? DeleteRequested;

    /// <summary>The only channel cannot go: the menu's item is off with its reason.</summary>
    public bool CanDelete { get; private set; } = true;

    public void RequestDelete() { if (CanDelete) DeleteRequested?.Invoke(_channel); }
    public event Action<Control>? SelectionMenuRequested;
    public event Action<IReadOnlyList<ChannelImage>>? AddRequested;
    /// <summary>Choosing started / ended (the page's bar and the bottom bar hide while choosing).</summary>
    public event Action<bool>? SelectionChanged;

    private HashSet<string> InMixKeys { get; set; } = new(StringComparer.Ordinal);

    private void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { Update(); Gallery.RefreshMarks(); });

    public void OnClosed()
    {
        _mixes.Changed -= OnChanged;
        _screens.Changed -= OnChanged;
    }

    public void SetBottomInset(double inset)
    {
        _footer.Padding = new Thickness(16, 12, 16, 12 + inset);
        Gallery.SetBottomInset(_footer.IsVisible ? 0 : inset);
    }

    public void SetColors(IEnumerable<ColorTag> colors) => Strip.SetColors(colors);

    private readonly ContentControl _index = new();
    private string? _indexKey;

    /// <summary>0.3.1: «Індексую… знайдено N» under the counter while the channel's deep index is read.</summary>
    public void UpdateIndex()
    {
        var key = MixUi.IndexKey(_app.Engine, _channel);
        if (key == _indexKey) return;
        _indexKey = key;
        // 0.4.3: the page's own «Читаю @канал…» says it while the channel is read the first time — no second line here.
        _index.Content = _app.Engine.StillReading(_channel) && !_app.Engine.Scanned(_channel) ? null : MixUi.IndexLine(_app.Engine, _channel);
        Gallery.IndexEnd = _app.Engine.IndexedOldest(_channel);
    }

    public void Update()
    {
        UpdateIndex();
        ShowPhotosAuto(_app.Engine.PhotosOf(_channel) is { Auto: true, Chosen: null });
        InMixKeys = [.. _mixes.All.SelectMany(_screens.PicturesOf).Where(i => i.Channel.Equals(_channel, StringComparison.OrdinalIgnoreCase)).Select(i => i.Key)];
        var (n, m) = ChannelsView.InMixes(_screens, _mixes, _channel);
        _counter.Text = ChannelsView.InMixesText(n, m);
        _counter[!TextBlock.ForegroundProperty] = _counter.GetResourceObservable(n > 0 ? "Text" : "Muted").ToBinding();
        // The only channel cannot go.
        var only = _app.Engine.Settings.AllChannels.Count <= 1;
        CanDelete = !only;
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var n = Gallery.Local?.Count ?? 0;
        // The number Accent, the words Text.
        var countText = T.Get("sel.count", ("n", n));
        var num = n.ToString(T.Culture);
        var at = countText.IndexOf(num, StringComparison.Ordinal);
        _selCount.Inlines = [];
        if (at < 0) _selCount.Text = countText;
        else
        {
            _selCount.Inlines.Add(new Avalonia.Controls.Documents.Run(countText[..at]));
            var r = new Avalonia.Controls.Documents.Run(num);
            r[!Avalonia.Controls.Documents.TextElement.ForegroundProperty] = this.GetResourceObservable("Accent").ToBinding();
            _selCount.Inlines.Add(r);
            _selCount.Inlines.Add(new Avalonia.Controls.Documents.Run(countText[(at + num.Length)..]));
        }
        _addTo.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { MixUi.Icon("Icon.listPlus", 16, "OnAccent"), new TextBlock { Text = T.Get("sel.addTo", ("n", n)), VerticalAlignment = VerticalAlignment.Center } } };
        _addTo.IsEnabled = n > 0;
    }
}

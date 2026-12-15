using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Twp.Core;

namespace Twp.App.Views;

/// <summary>
/// 0.3.1: «Вибрати» — a static mix made of pictures ticked in the channels' galleries: a strip of
/// the channels (chips with an avatar, @name and how many are ticked there; the active one in view), a hint until the
/// first tick, the filter strip (one state for all channels), the grid with ticks, and the footer «Вибрано: N · каналів: M»
/// / «Нічого не вибрано…» with «Готово» (on with none too: an empty static mix). Ticks stay while switching channels.
/// </summary>
internal sealed class PickView : UserControl
{
    private readonly AppController _app;
    private readonly GalleryView.LocalSelection _picked = new() { Active = true };
    private readonly Dictionary<string, GalleryView> _galleries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Bitmap?> _avatars = new(StringComparer.Ordinal);
    private readonly StackPanel _chips = new() { Name = "PickChannels", Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 0) };
    private readonly ScrollViewer _chipsScroll;
    private readonly Grid _hint = new() { Name = "PickHint", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(16, 8, 16, 4) };
    private readonly ContentControl _grid = new();
    private readonly TextBlock _sum = new() { Name = "PickSum", FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _done = new() { Name = "PickDone", Classes = { "primary" }, MinHeight = 44 };
    private readonly Border _footer;
    private readonly IReadOnlyList<string> _channels;

    public PickView(AppController app, IReadOnlyList<ChannelImage>? start = null)
    {
        _app = app;
        Name = "PickView";
        // 0.3.2: a channel still getting its first pictures cannot be picked from yet — its chip is greyed, last.
        _channels = [.. app.Engine.Settings.AllChannels.OrderBy(c => app.Engine.IsReady(c) ? 0 : 1)];
        foreach (var i in start ?? []) _picked.Set(i, true);
        Strip = new FilterStrip(albums: true, Twp.Core.Settings.TwpSettings.PlatformOrientation); // 0.4.1: this device's pictures first
        Strip.Changed += ApplyFilters;
        _chipsScroll = new ScrollViewer { Content = _chips, Height = 56, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Padding = new Thickness(0, 8) };
        Avalonia.Automation.AutomationProperties.SetName(_chipsScroll, T.Get("pick.chansName"));
        var hintText = MixUi.Muted(T.Get("pick.hint"));
        Grid.SetColumn(hintText, 1);
        _hint.Children.AddRange([MixUi.Icon("Icon.info", 16, "Muted"), hintText]);
        _hint.IsVisible = true; // 0.3.5: the tips stay
        _done.Content = T.Get("pick.done");
        _done.Click += (_, _) => DoneRequested?.Invoke(_picked.Chosen);
        var foot = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        Grid.SetColumn(_done, 1);
        foot.Children.AddRange([_sum, _done]);
        _footer = new Border { Name = "PickFooter", BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 10), Child = foot, MinHeight = 56 };
        _footer[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        _footer[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto") };
        Grid.SetRow(_hint, 1);
        Grid.SetRow(Strip, 2);
        Grid.SetRow(_grid, 3);
        Grid.SetRow(_footer, 4);
        root.Children.AddRange([_chipsScroll, _hint, Strip, _grid, _footer]);
        Content = root;
        if (_channels.Count > 0) Show(_channels[0]);
        Update();
    }

    public FilterStrip Strip { get; }

    /// <summary>The channel whose gallery is shown.</summary>
    public string? Active { get; private set; }

    public GalleryView? Gallery => Active is { } a && _galleries.TryGetValue(a, out var g) ? g : null;

    /// <summary>The pictures ticked (all channels).</summary>
    public IReadOnlyList<ChannelImage> Picked => _picked.Chosen;

    /// <summary>Tests: ticks as if tapped.</summary>
    internal void PickForTests(IEnumerable<ChannelImage> pictures)
    {
        foreach (var i in pictures) _picked.Set(i, true);
        Update();
        PicksChanged?.Invoke();
    }

    /// <summary>Something is ticked (leaving asks first).</summary>
    public bool Dirty => _picked.Count > 0;

    /// <summary>«Готово»: the ticked pictures (maybe none).</summary>
    public event Action<IReadOnlyList<ChannelImage>>? DoneRequested;

    /// <summary>The ticks changed (the tour checks them).</summary>
    public event Action? PicksChanged;

    /// <summary>Shows a channel's gallery (made once; its ticks are the page's).</summary>
    public void Show(string channel)
    {
        if (!_galleries.TryGetValue(channel, out var g))
        {
            g = new GalleryView(_app, phone: true, onlyChannel: channel) { Local = _picked, KeepSelecting = true, HasStrip = true };
            g.PicksChanged += () => { Update(); PicksChanged?.Invoke(); };
            g.StartWithOrientation(Strip.Orientation);
            var gallery = g;
            gallery.AlbumChanged += () => { if (Gallery == gallery) Strip.ShowViewToggle(!gallery.AlbumOpen); };
            _galleries[channel] = g;
            var opened = false;
            g.AttachedToVisualTree += (_, _) =>
            {
                if (opened) return; // once (its avatars, its first page), not at every channel switch
                opened = true;
                g.OnOpened();
                g.KeepSelecting = true;
                g.StartSelecting(null);
            };
        }
        Active = channel;
        ApplyFilters();
        Strip.ShowViewToggle(!g.AlbumOpen);
        _grid.Content = g;
        Update();
        // The active chip in view.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_chips.Children.OfType<Control>().FirstOrDefault(c => c.Name == $"PickChannel_{channel}") is { } chip) chip.BringIntoView();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>The page closed — each gallery lets go of the engine (no page loads for nobody).</summary>
    public void OnClosed()
    {
        foreach (var g in _galleries.Values) g.OnClosed();
        _galleries.Clear();
    }

    public void SetBottomInset(double inset) => _footer.Padding = new Thickness(16, 10, 16, 10 + inset);

    private void ApplyFilters()
    {
        if (Gallery is not { } g) return;
        g.ExtraFilter = Strip.ColorFilter(_app.Engine);
        g.Albums = Strip.Albums;
        g.SetOrientation(Strip.Orientation);
        g.Rebuild();
    }

    private void Update()
    {
        var n = _picked.Count;
        var byChannel = _picked.Chosen.GroupBy(i => i.Channel, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.Count(), StringComparer.OrdinalIgnoreCase);
        _sum.Inlines = [];
        if (n == 0)
        {
            _sum.Text = T.Get("pick.zero");
            _sum[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        }
        else
        {
            _sum.Text = T.Get("pick.sum", ("n", n), ("m", byChannel.Count));
            _sum[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
        }
        _chips.Children.Clear();
        foreach (var c in _channels) _chips.Children.Add(Chip(c, byChannel.GetValueOrDefault(c)));
    }

    private Button Chip(string channel, int count)
    {
        var active = string.Equals(channel, Active, StringComparison.OrdinalIgnoreCase);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Avatar(channel, 28));
        row.Children.Add(new TextBlock { Text = "@" + channel, FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
        if (count > 0)
        {
            var badge = new Border { MinWidth = 20, Height = 20, CornerRadius = new CornerRadius(10), Padding = new Thickness(5, 0),
                Child = new TextBlock { Text = count.ToString(T.Culture), FontSize = 12, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            badge[!Border.BackgroundProperty] = this.GetResourceObservable("Accent").ToBinding();
            ((TextBlock)badge.Child)[!TextBlock.ForegroundProperty] = this.GetResourceObservable("OnAccent").ToBinding();
            row.Children.Add(badge);
        }
        var b = new Button { Name = $"PickChannel_{channel}", Height = 40, MinHeight = 0, CornerRadius = new CornerRadius(20), Padding = new Thickness(6, 0, 12, 0),
            BorderThickness = new Thickness(active ? 2 : 1), VerticalContentAlignment = VerticalAlignment.Center, Content = row, Classes = { "free-content" } };
        b[!Button.BackgroundProperty] = this.GetResourceObservable(active ? "AccentSoft" : "Surface").ToBinding();
        b[!Button.BorderBrushProperty] = this.GetResourceObservable(active ? "Accent" : "Border").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(b, T.Get("pick.chipName", ("channel", channel), ("n", count)));
        b.Click += (_, _) => { if (!string.Equals(channel, Active, StringComparison.OrdinalIgnoreCase)) Show(channel); };
        if (!_app.Engine.IsReady(channel))
        {
            b.IsEnabled = false;
            b.Opacity = 0.5;
            ToolTip.SetTip(b, T.Get("ch.notReady", ("channel", channel)));
            Avalonia.Automation.AutomationProperties.SetHelpText(b, T.Get("ch.notReady", ("channel", channel)));
        }
        return b;
    }

    private Border Avatar(string channel, double size)
    {
        var avatar = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
        avatar[!Border.BackgroundProperty] = this.GetResourceObservable("AccentSoft").ToBinding();
        var title = _app.Engine.TitleOf(channel);
        avatar.Child = new TextBlock { Text = System.Globalization.StringInfo.GetNextTextElement(string.IsNullOrWhiteSpace(title) ? channel : title).ToUpperInvariant(), FontSize = size * 0.4,
            FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (_app.Engine.StoredAvatar(channel) is { } file)
        {
            if (!_avatars.TryGetValue(file, out var bitmap))
            {
                try { using var fs = File.OpenRead(file); bitmap = Bitmap.DecodeToWidth(fs, (int)(size * 2)); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Avatar not shown ({ex.GetType().Name})."); bitmap = null; }
                _avatars[file] = bitmap;
            }
            if (bitmap is not null) avatar.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        }
        return avatar;
    }
}

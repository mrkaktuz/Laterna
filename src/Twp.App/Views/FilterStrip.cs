using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;

namespace Twp.App.Views;

/// <summary>
/// 0.3.1 (32n–32n4, Е5): the filter strip of a channel's page, "Pick" and a mix's page — «Колір ▾» and «Орієнтація ▾»
/// (scrolled sideways), and on the right (channel and "Pick" only) «Альбоми / Кожна» as two icon segments 44×36.
/// Nothing is kept between openings. The page applies the values to its grid (<see cref="Changed"/>).
/// </summary>
internal sealed class FilterStrip : Grid
{
    private readonly HashSet<ColorTag> _colors = [];
    private readonly Button _color = Chip("ColorFilter");
    private readonly Button _orient = Chip("OrientFilter");
    private readonly Button? _albumsOn, _albumsOff;
    private bool _albums = true;
    private readonly Border? _viewFrame;

    public FilterStrip(bool albums, ImageOrientation orientation = ImageOrientation.All)
    {
        Name = "FilterStrip";
        Orientation = orientation;
        ColumnDefinitions = new ColumnDefinitions("*,Auto");
        Height = 44;
        Margin = new Thickness(16, 0, 16, 4);
        var chips = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { _color, _orient } };
        var scroll = new ScrollViewer { Content = chips, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Children.Add(scroll);
        _color.Click += (_, _) => ColorsRequested?.Invoke();
        _orient.Click += (_, _) => OrientationMenuRequested?.Invoke(_orient);
        if (albums)
        {
            // Review: plain segment buttons (a RadioButton drew its own circle and grew past 44).
            _albumsOn = Segment("ViewAlbums", "alb.albums", true);
            _albumsOff = Segment("ViewEach", "alb.each", false);
            // 0.3.2 (owner's note 0.3.1-dev п. 24, HANDOFF 18.7): 36 high with its 1 px frame, the radius half of it; the
            // segments 44×34 round only their outer corners (17), so the chosen one's fill stays inside the frame.
            var line = new Border { Name = "ViewToggleLine", Width = 1, Height = 34 };
            line[!Border.BackgroundProperty] = line.GetResourceObservable("Border").ToBinding();
            var seg = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto") };
            Grid.SetColumn(line, 1);
            Grid.SetColumn(_albumsOff, 2);
            _albumsOn.CornerRadius = new CornerRadius(17, 0, 0, 17);
            _albumsOff.CornerRadius = new CornerRadius(0, 17, 17, 0);
            seg.Children.AddRange([_albumsOn, line, _albumsOff]);
            var frame = new Border { Name = "ViewToggle", Height = 36, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Child = seg,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            frame[!Border.BorderBrushProperty] = frame.GetResourceObservable("BorderStrong").ToBinding();
            _viewFrame = frame;
            Grid.SetColumn(frame, 1);
            Children.Add(frame);
            _albumsOn.Click += (_, _) => SetAlbums(true);
            _albumsOff.Click += (_, _) => SetAlbums(false);
            PaintSegments();
        }
        Paint();
    }

    public IReadOnlyCollection<ColorTag> Colors => _colors;
    public ImageOrientation Orientation { get; private set; }
    /// <summary>Albums as one tile (the default where there is the toggle).</summary>
    public bool Albums => _albumsOn is not null && _albums;

    /// <summary>0.3.3 (owner's note 0.3.2-dev п. 18): inside an open album the «Альбоми / Кожна» toggle has nothing to do.</summary>
    public void ShowViewToggle(bool on) { if (_viewFrame is not null) _viewFrame.IsVisible = on; }

    /// <summary>«Альбоми» (true) or «Кожна окремо».</summary>
    public void SetAlbums(bool on)
    {
        if (_albumsOn is null || _albums == on) return;
        _albums = on;
        PaintSegments();
        Changed?.Invoke();
    }

    /// <summary>The colour sheet is asked for (the page's host shows it and calls <see cref="SetColors"/>).</summary>
    public event Action? ColorsRequested;
    /// <summary>The orientation menu is asked for, under this chip.</summary>
    public event Action<Control>? OrientationMenuRequested;
    /// <summary>Colours, orientation or the view changed.</summary>
    public event Action? Changed;

    public void SetColors(IEnumerable<ColorTag> colors)
    {
        _colors.Clear();
        _colors.UnionWith(colors);
        Paint();
        Changed?.Invoke();
    }

    public void SetOrientation(ImageOrientation orientation)
    {
        if (Orientation == orientation) return;
        Orientation = orientation;
        Paint();
        Changed?.Invoke();
    }

    /// <summary>A grid filter of the colours (null: none chosen).</summary>
    public Func<ChannelImage, bool>? ColorFilter(Twp.Core.Engine.WallpaperEngine engine)
    {
        if (_colors.Count == 0) return null;
        var set = _colors.ToHashSet();
        return i => engine.ColorOf(i)?.Tag is { } t && set.Contains(t);
    }

    private static Button Chip(string name) => new()
    {
        Name = name, Height = 36, MinHeight = 0, MinWidth = 44, CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 0, 8, 0), BorderThickness = new Thickness(1),
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    private Button Segment(string name, string key, bool on)
    {
        var b = new Button { Name = name, Width = 44, Height = 34, MinHeight = 0, MinWidth = 0, Padding = default, CornerRadius = default, BorderThickness = default,
            Classes = { "free-content" }, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(b, T.Get(key));
        ToolTip.SetTip(b, T.Get(key));
        return b;
    }

    private void PaintSegments()
    {
        foreach (var (b, icon, on) in new[] { (_albumsOn!, "Icon.album", _albums), (_albumsOff!, "Icon.grid4", !_albums) })
        {
            b[!Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty] = b.GetResourceObservable(on ? "AccentSoft" : "Surface").ToBinding();
            b.Content = MixUi.Icon(icon, 16, on ? "Accent" : "Muted");
            b.Classes.Set("on", on);
            Avalonia.Automation.AutomationProperties.SetItemStatus(b, on ? "selected" : ""); // the screen reader hears which one is on
        }
        if (_viewFrame is not null) Avalonia.Automation.AutomationProperties.SetName(_viewFrame, T.Get("flt.viewName", ("value", T.Get(Albums ? "alb.albums" : "alb.each"))));
    }

    private void Paint()
    {
        // «Колір ▾»: up to 3 swatches over each other (+N) when on; no icon before a value (32n).
        var on = _colors.Count > 0;
        _color[!Button.BackgroundProperty] = _color.GetResourceObservable(on ? "AccentSoft" : "Surface").ToBinding();
        _color[!Button.BorderBrushProperty] = _color.GetResourceObservable(on ? "Accent" : "Border").ToBinding();
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
        if (on)
        {
            var chosen = ColorSwatch.Order.Where(_colors.Contains).ToList();
            var stack = new Canvas { Width = 14 + 10 * (Math.Min(3, chosen.Count) - 1), Height = 14, VerticalAlignment = VerticalAlignment.Center };
            for (var i = 0; i < Math.Min(3, chosen.Count); i++) { var sw = new ColorSwatch(chosen[i], 14); Canvas.SetLeft(sw, i * 10); stack.Children.Add(sw); }
            row.Children.Add(stack);
        }
        row.Children.Add(new TextBlock { Text = T.Get("col.title") + (_colors.Count > 3 ? $" +{_colors.Count - 3}" : ""), FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(MixUi.Icon("Icon.chevDown", 16, "Text"));
        _color.Content = row;
        Avalonia.Automation.AutomationProperties.SetName(_color, on
            ? T.Get("col.name", ("list", string.Join(", ", ColorSwatch.Order.Where(_colors.Contains).Select(ColorSwatch.NameOf))))
            : T.Get("col.nameAny"));

        // «Орієнтація ▾»: the value's icon and name when one is chosen.
        var oOn = Orientation != ImageOrientation.All;
        _orient[!Button.BackgroundProperty] = _orient.GetResourceObservable(oOn ? "AccentSoft" : "Surface").ToBinding();
        _orient[!Button.BorderBrushProperty] = _orient.GetResourceObservable(oOn ? "Accent" : "Border").ToBinding();
        var orow = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
        if (oOn) orow.Children.Add(MixUi.Icon(Orientation == ImageOrientation.Portrait ? "Icon.rectV" : "Icon.rectH", 16, "Text"));
        var label = Orientation switch { ImageOrientation.Portrait => T.Get("gal.f.port"), ImageOrientation.Landscape => T.Get("gal.f.land"), _ => T.Get("gal.f.orient") };
        orow.Children.Add(new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
        orow.Children.Add(MixUi.Icon("Icon.chevDown", 16, "Text"));
        _orient.Content = orow;
        Avalonia.Automation.AutomationProperties.SetName(_orient, T.Get("flt.orientName", ("value", oOn ? label : T.Get("gal.f.all"))));
    }
}

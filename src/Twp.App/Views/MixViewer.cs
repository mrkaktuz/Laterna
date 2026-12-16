using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Mixes;

namespace Twp.App.Views;

/// <summary>
/// 0.3.0 (П): the view of a mix — the player's look (the previous, the current and the next picture, a
/// swipe or a tap on a side moves, holding the current one opens it on the whole screen), and it never sets a wallpaper
/// by itself: only "Set…" does. Under it "To mix", "Save" and "More".
/// </summary>
public sealed class MixViewer : UserControl
{
    private readonly AppController _app;
    private IReadOnlyList<ChannelImage> _pictures;
    private int _index;
    private readonly Mix? _mix;
    private readonly Grid _stage = new() { Name = "ViewerStage", HorizontalAlignment = HorizontalAlignment.Center };
    private MiniPicture _prev = new(64, 114, 10);
    private MiniPicture _current = new(184, 327, 16);
    private MiniPicture _next = new(64, 114, 10);
    private readonly TextBlock _counter = new() { Name = "ViewerCount", FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _from = new() { Name = "ViewerFrom", FontSize = 12, LineHeight = 16, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0),
        TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "muted", "may-trim" } };
    private readonly Grid _hint = new() { Name = "ViewerHint", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(24, 10, 24, 0), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _set = new() { Name = "ViewerSet", Classes = { "primary" }, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _preparing = new() { FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _veil = new() { Name = "ViewerSetting", Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), IsVisible = false };
    private readonly StackPanel _body = new() { Margin = new Thickness(0, 0, 0, 16) };
    private readonly Border _bgLayer = new() { Name = "ViewerBackground", VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, ClipToBounds = true };
    private readonly Image _bgImage = new() { Stretch = Stretch.UniformToFill, Effect = new BlurEffect { Radius = 24 } };
    private readonly Border _bgFade = new();
    private string? _bgKey;
    private int _bgGen;
    private Point? _press;
    private DateTime _pressAt;
    private Avalonia.Threading.DispatcherTimer? _hold;

    /// <param name="mix">The mix it goes through; null — a channel's pictures (one view for both).</param>
    public MixViewer(AppController app, Mix? mix, IReadOnlyList<ChannelImage> pictures, int index)
    {
        _app = app;
        _mix = mix;
        _pictures = pictures;
        _index = Math.Clamp(index, 0, Math.Max(0, pictures.Count - 1));
        Name = "MixViewer";
        var count = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Height = 32, Children = { MixUi.Icon("Icon.images", 16, "Text"), _counter } };
        _hint.Children.Add(MixUi.Icon("Icon.info", 16, "Muted"));
        var hintText = MixUi.Muted(T.Get("view.hint"));
        hintText.MaxLines = 2;
        Grid.SetColumn(hintText, 1);
        _hint.Children.Add(hintText);
        _set.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { MixUi.Icon("Icon.wallpaper", 16, "OnAccent"), new TextBlock { Text = T.Get("view.set"), VerticalAlignment = VerticalAlignment.Center } } };
        _set.Click += (_, _) => { if (Current is { } c) SetRequested?.Invoke(c); };
        var tiles = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*"), Margin = new Thickness(0, 8, 0, 0) };
        var toMix = Tile("ViewerToMix", "Icon.listPlus", T.Get("view.toMix"), null, () => { if (Current is { } c) ToMixRequested?.Invoke(c); });
        var save = Tile("ViewerSave", "Icon.imageDown", T.Get("view.save"), T.Get("view.saveName"), () => { if (Current is { } c) SaveRequested?.Invoke(c); });
        var more = Tile("ViewerMore", "Icon.dots", T.Get("view.more"), null, () => { if (Current is { } c) MoreRequested?.Invoke(c); });
        Grid.SetColumn(save, 2);
        Grid.SetColumn(more, 4);
        tiles.Children.AddRange([toMix, save, more]);
        var actions = new StackPanel { Margin = new Thickness(16, 8, 16, 0), Children = { _set, tiles } };
        _desk = app.Host.WindowLayout;
        if (_desk)
        {
            // Windows 0.4.1: the frame takes all there is; the actions went to a bar of 72 at the bottom.
            tiles.Children.Clear();
            actions.Children.Clear(); // «Поставити…» goes to the bar
            _stage.VerticalAlignment = VerticalAlignment.Center;
            _from.HorizontalAlignment = HorizontalAlignment.Left;
            _from.Margin = default;
            _from.FontSize = 14;
            _from.LineHeight = 20;
            _from.FontWeight = FontWeight.Medium;
            _from.Classes.Remove("muted");
            _from.TextWrapping = TextWrapping.NoWrap; // one line, trimmed; the chip after it never is
            hintText.MaxLines = 1;
            hintText.TextWrapping = TextWrapping.NoWrap;
            hintText.TextTrimming = TextTrimming.CharacterEllipsis;
            hintText.Classes.Add("may-trim"); // one line, the whole text in the tooltip
            ToolTip.SetTip(hintText, T.Get("view.hint"));
            _hint.HorizontalAlignment = HorizontalAlignment.Stretch;
            _hint.Margin = new Thickness(0, 2, 0, 0);
            var fromRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { _from, _compressed } };
            Grid.SetColumn(_compressed, 1);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { fromRow, _hint } };
            _toMixBar = BarButton("ViewerToMix", "Icon.listPlus", T.Get("view.toMix"), null, () => { if (Current is { } c) ToMixRequested?.Invoke(c); });
            _saveBar = BarButton("ViewerSave", "Icon.save", T.Get("view.save"), T.Get("win.saveName"), () => { if (Current is { } c) SaveRequested?.Invoke(c); });
            var moreBar = BarButton("ViewerMore", "Icon.dots", null, T.Get("view.more"), () => { if (Current is { } c) MoreRequested?.Invoke(c); });
            _set.MinHeight = 40;
            _set.Height = 40;
            _set.MinWidth = 160;
            _set.CornerRadius = new CornerRadius(8);
            _set.HorizontalAlignment = HorizontalAlignment.Right;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { _toMixBar, _saveBar, moreBar, _set } };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
            Grid.SetColumn(buttons, 1);
            row.Children.AddRange([info, buttons]);
            _bar = new Border { Name = "ViewerBar", Height = 72, Padding = new Thickness(16, 0), BorderThickness = new Thickness(0, 1, 0, 0), Child = row };
            _bar[!Border.BackgroundProperty] = _bar.GetResourceObservable("Bg").ToBinding();
            _bar[!Border.BorderBrushProperty] = _bar.GetResourceObservable("Border").ToBinding();
            // The counter — a pill at the top in the middle, 12 from the edge.
            count.Height = 28;
            _pill = new Border { Name = "ViewerCountPill", CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 0), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 0, 0), Child = count };
            _pill[!Border.BackgroundProperty] = _pill.GetResourceObservable("Surface").ToBinding();
            _arrowPrev = Arrow("ViewerArrowPrev", "Icon.left", -1);
            _arrowNext = Arrow("ViewerArrowNext", "Icon.right", 1);
        }
        else
        {
            _compressed.HorizontalAlignment = HorizontalAlignment.Center;
            _compressed.Margin = new Thickness(0, 4, 0, 0);
            _body.Children.AddRange([count, _stage, _from, _compressed, _hint, actions]);
        }
        // The current picture, blurred, behind the player, fading into the page.
        _bgFade[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        var fade = new Border { IsHitTestVisible = false };
        void Fade()
        {
            var c = this.TryFindResource("Bg", ActualThemeVariant, out var b) && b is ISolidColorBrush sb ? sb.Color : Colors.Transparent;
            fade.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(90, c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb(150, c.R, c.G, c.B), 0.6), new GradientStop(c, 1) },
            };
        }
        AttachedToVisualTree += (_, _) => Fade();
        // 0.3.3: back from the whole screen the pictures were empty — a picture lets go of
        // its bitmap when its page leaves the screen; it shows it again when the page comes back.
        var attachedOnce = false;
        AttachedToVisualTree += (_, _) => { if (attachedOnce) { _bgKey = null; Update(); } attachedOnce = true; };
        ActualThemeVariantChanged += (_, _) => Fade();
        _bgLayer.Child = new Panel { Children = { _bgImage, fade } };
        if (_desk)
        {
            var scene = new Grid { Name = "ViewerScene", Background = Brushes.Transparent, Children = { _stage, _pill! } };
            _stage.HorizontalAlignment = HorizontalAlignment.Center;
            // The arrows show while the pointer is over the scene.
            scene.PointerEntered += (_, _) => { _over = true; Arrows(); };
            scene.PointerExited += (_, _) => { _over = false; Arrows(); };
            var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
            Grid.SetRow(_bar!, 1);
            root.Children.AddRange([scene, _bar!]);
            _bgLayer.VerticalAlignment = VerticalAlignment.Stretch;
            _bgLayer.Margin = new Thickness(0, 0, 0, 72);
            Content = new Panel { Children = { _bgLayer, root } };
        }
        else Content = new Panel { Children = { _bgLayer, new ScrollViewer { Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } } };
        Gestures();
        SizeChanged += (_, _) => Layout();
        _stage.SizeChanged += (_, _) => { if (!_desk) _bgLayer.Height = Math.Max(0, _stage.Bounds.Bottom + 48); };
        DetachedFromVisualTree += (_, _) => { _bgGen++; (_bgImage.Source as IDisposable)?.Dispose(); _bgImage.Source = null; _bgKey = null; };
        Update();
    }

    public ChannelImage? Current => _index >= 0 && _index < _pictures.Count ? _pictures[_index] : null;
    internal int Index => _index;
    internal Mix? Mix => _mix;
    internal IReadOnlyList<ChannelImage> Pictures => _pictures;

    public event Action<ChannelImage>? SetRequested;
    public event Action<ChannelImage>? ToMixRequested;
    public event Action<ChannelImage>? SaveRequested;
    public event Action<ChannelImage>? MoreRequested;
    public event Action<ChannelImage>? WholeScreenRequested;

    /// <summary>The hint stays until the first "Set" from a view.</summary>
    public bool HintShown { get => _hint.IsVisible; set => _hint.IsVisible = value; }

    internal bool SettingShown => _veil.IsVisible;

    public void SetBottomInset(double inset) => _body.Margin = new Thickness(0, 0, 0, 16 + inset);

    /// <summary>"Setting…" over the current picture while its original downloads or the phone sets it.</summary>
    public void Setting(bool on)
    {
        _preparing.Text = T.Get("player.setting");
        _veil.IsVisible = on;
        _set.IsEnabled = !on && Current is not null;
    }

    /// <summary>The mix's pictures changed (removed from it): the view goes on at the same place.</summary>
    public void Replace(IReadOnlyList<ChannelImage> pictures)
    {
        _pictures = pictures;
        _index = Math.Clamp(_index, 0, Math.Max(0, pictures.Count - 1));
        if (_desk) Layout();
        Update();
    }

    /// <summary>Windows 0.4.0: Ctrl+S — «Зберегти як…» the picture shown.</summary>
    internal void SaveCurrent() { if (Current is { } c) SaveRequested?.Invoke(c); }

    /// <summary>Windows 0.4.0: Enter / F11 — the picture on the whole window.</summary>
    internal void WholeCurrent() { if (Current is { } c) WholeScreenRequested?.Invoke(c); }

    public void Go(int delta)
    {
        var to = _index + delta;
        if (to < 0 || to >= _pictures.Count) return;
        _index = to;
        if (_desk) Layout();
        Update();
    }

    private Button Tile(string name, string icon, string label, string? automation, Action click)
    {
        var i = MixUi.Icon(icon, 24, "Text");
        i.HorizontalAlignment = HorizontalAlignment.Center;
        var b = new Button { Name = name, Classes = { "free-content" }, MinHeight = 56, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(4, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel { Spacing = 2, Children = { i, new TextBlock { Text = label, FontSize = 12, LineHeight = 16, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-trim" } } } } };
        b[!Button.BackgroundProperty] = b.GetResourceObservable("Surface").ToBinding();
        b[!Button.BorderBrushProperty] = b.GetResourceObservable("Border").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(b, automation ?? label);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>0.4.2: «Стиснене фото» — a chip after the source line (it never trims; the line does).</summary>
    private readonly Border _compressed = MakeCompressedChip();

    private static Border MakeCompressedChip()
    {
        var icon = MixUi.Icon("Icon.shrink", 16, "Accent");
        var chip = new Border
        {
            Name = "ViewerCompressed", Height = 22, CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 0, 8, 0), IsVisible = false,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { icon, new TextBlock { Text = T.Get("view.compressed"), FontSize = 12, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center } } },
        };
        chip[!Border.BackgroundProperty] = chip.GetResourceObservable("AccentSoft").ToBinding();
        ToolTip.SetTip(chip, T.Get("gal.compressedTip"));
        Avalonia.Automation.AutomationProperties.SetName(chip, T.Get("gal.compressedTip"));
        return chip;
    }

    private readonly bool _desk;
    private bool _sidesShown = true;
    private Border? _bar;
    private Border? _pill;
    private Button? _toMixBar, _saveBar, _arrowPrev, _arrowNext;
    private bool _over;

    /// <summary>Windows: a bar button of 40 with a frame — an icon and a label (only the icon under 760 or with no label).</summary>
    private static Button BarButton(string name, string icon, string? label, string? tip, Action click)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { MixUi.Icon(icon, 16, "Text") } };
        if (label is not null) content.Children.Add(new TextBlock { Name = name + "Label", Text = label, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Name = name, Height = 40, MinWidth = 40, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(label is null ? 0 : 14, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = content, Classes = { "free-content" } };
        b[!Button.BackgroundProperty] = b.GetResourceObservable("Surface").ToBinding();
        b[!Button.BorderBrushProperty] = b.GetResourceObservable("BorderStrong").ToBinding();
        if (tip is not null) ToolTip.SetTip(b, tip);
        Avalonia.Automation.AutomationProperties.SetName(b, tip ?? label ?? name);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Windows: a round arrow of 44 inside the frame, 12 from its edge.</summary>
    private Button Arrow(string name, string icon, int delta)
    {
        var i = new LineIcon { Size = 20, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        i[!LineIcon.DataProperty] = i.GetResourceObservable(icon).ToBinding(); // white on the dark circle, in both themes
        var b = new Button { Name = name, Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Padding = default, Margin = new Thickness(12, 0),
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x12, 0x10), 0.6), BorderThickness = default, Classes = { "free-content" },
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = delta < 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, Content = i, IsVisible = false };
        Avalonia.Automation.AutomationProperties.SetName(b, T.Get(delta < 0 ? "view.prevName" : "view.nextName"));
        b.Click += (_, e) => { e.Handled = true; Go(delta); };
        return b;
    }

    private void Arrows()
    {
        if (_arrowPrev is null || _arrowNext is null) return;
        _arrowPrev.IsVisible = _over && _index > 0;
        _arrowNext.IsVisible = _over && _index + 1 < _pictures.Count;
    }

    internal bool ArrowsShownForTests => _arrowPrev?.IsVisible == true || _arrowNext?.IsVisible == true;

    internal void PointerOverForTests(bool over) { _over = over; Arrows(); }

    internal Size FrameForTests => new(_current.Width, _current.Height);

    internal bool SidesShownForTests => _sidesShown && _prev.IsVisible;

    private void Layout()
    {
        var h = TopLevel.GetTopLevel(this)?.ClientSize.Height ?? Bounds.Height;
        if (_desk)
        {
            // Hs = H − 56 − 72 − 16 (the page's header is above this view), Ws = C − 32 − (C ≥ 840 ? 2·(56 + 12) : 0);
            // the frame fits Ws × Hs at the picture's own proportions, the strips of 56 beside it from 840.
            double c = Bounds.Width, page = Bounds.Height;
            if (c <= 0 || page <= 0) return;
            var sides = c >= 840;
            var hs = Math.Max(68, page - 72 - 16);
            var ws = Math.Max(120, c - 32 - (sides ? 2 * (56 + 12) : 0));
            var ratio = Current is { Width: > 0 and var pw, Height: > 0 and var ph } ? (double)pw / ph : 16.0 / 9;
            double w = ws, fh = ws / ratio;
            if (fh > hs) { fh = hs; w = hs * ratio; }
            w = Math.Floor(w);
            fh = Math.Floor(fh);
            var narrow = c < 760;
            foreach (var b in new[] { _toMixBar, _saveBar })
                if (b?.Content is StackPanel { Children: [_, TextBlock label] }) { label.IsVisible = !narrow; b.Padding = new Thickness(narrow ? 0 : 14, 0); }
            if (Math.Abs(_current.Width - w) < 0.5 && Math.Abs(_current.Height - fh) < 0.5 && sides == _sidesShown) return;
            _sidesShown = sides;
            _current = Resize(_current, w, fh, 8);
            var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            _current.FromOriginal = true;
            _current.DecodeWidth = (int)Math.Min(3840, Math.Ceiling(w * scale));
            _prev = Resize(_prev, 56, fh, 8);
            _next = Resize(_next, 56, fh, 8);
            _prev.SetCorners(new CornerRadius(8, 0, 0, 8));
            _next.SetCorners(new CornerRadius(0, 8, 8, 0));
            BuildStage();
            Update();
            return;
        }
        var wide = Bounds.Width >= 400;
        var max = wide ? 216 : 184;
        var cw = Math.Clamp(Math.Floor((h - (_hint.IsVisible ? 414 : 374)) * 9 / 16), 112, max);
        var side = Math.Round(cw * (wide ? 72.0 / 216 : 64.0 / 184));
        if (Math.Abs(_current.Width - cw) < 0.5) return;
        _current = Resize(_current, cw, Math.Round(cw * 16 / 9), 16);
        _prev = Resize(_prev, side, Math.Round(side * 16 / 9), 10);
        _next = Resize(_next, side, Math.Round(side * 16 / 9), 10);
        BuildStage();
        Update();
    }

    private static MiniPicture Resize(MiniPicture old, double w, double h, double r)
    {
        var m = new MiniPicture(w, h, r) { Name = old.Name };
        old.Show(null);
        return m;
    }

    private void BuildStage()
    {
        _stage.Children.Clear();
        _stage.ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto");
        _stage.ColumnSpacing = 12;
        _prev.Name = "ViewerPrev";
        _current.Name = "ViewerCurrent";
        _next.Name = "ViewerNext";
        _prev.VerticalAlignment = _next.VerticalAlignment = VerticalAlignment.Center;
        _current.BoxShadow = BoxShadows.Parse("0 10 30 0 #47000000");
        (_veil.Parent as Panel)?.Children.Remove(_veil);
        _veil.Child ??= _preparing;
        _current.Overlay.Children.Add(_veil);
        Grid.SetColumn(_current, 1);
        Grid.SetColumn(_next, 2);
        _stage.Children.AddRange([_prev, _current, _next]);
        _prev.IsVisible = _next.IsVisible = _sidesShown; // The frames beside only when they fit
        if (_desk)
        {
            _current.BoxShadow = BoxShadows.Parse("0 10 30 0 #4D000000");
            _prev.Opacity = _next.Opacity = 0.5;
            foreach (var a in new[] { _arrowPrev!, _arrowNext! })
            {
                (a.Parent as Panel)?.Children.Remove(a);
                Grid.SetColumn(a, 1);
                _stage.Children.Add(a);
            }
        }
        _prev.Cursor = _next.Cursor = new Cursor(StandardCursorType.Hand);
    }

    private void Update()
    {
        if (_stage.Children.Count == 0) BuildStage();
        var engine = _app.Engine;
        _counter.Text = T.Get("view.of", ("m", _pictures.Count == 0 ? 0 : _index + 1), ("n", _pictures.Count));
        Avalonia.Automation.AutomationProperties.SetName(_counter, T.Get("view.ofName", ("m", _index + 1), ("n", _pictures.Count)));
        _current.ShowImage(Current, engine);
        _prev.ShowImage(_index > 0 ? _pictures[_index - 1] : null, engine);
        _next.ShowImage(_index + 1 < _pictures.Count ? _pictures[_index + 1] : null, engine);
        var shown = _desk ? 0.5 : 1; // Windows: the strips beside at 50 %
        _prev.Opacity = _index > 0 ? shown : 0;
        _next.Opacity = _index + 1 < _pictures.Count ? shown : 0;
        _from.Text = Current is { } c ? T.Get("player.viewFrom", ("channel", c.Channel), ("post", c.MessageId)) : "";
        _compressed.IsVisible = Current is { IsPhoto: true }; // 0.4.2: a compressed photo says so (never a file)
        if (_desk) { ToolTip.SetTip(_from, _from.Text); Arrows(); }
        SetBackground(Current is { } cur ? engine.PathOf(cur) : null);
        if (!_desk) _bgLayer.Height = Math.Max(0, _stage.Bounds.Bottom + 48);
        _set.IsEnabled = Current is not null && !_veil.IsVisible;
    }

    /// <summary>The blurred copy behind the player (a 32 px decode stretched, from the small copy).</summary>
    private void SetBackground(string? path)
    {
        if (path == _bgKey) return;
        _bgKey = path;
        var gen = ++_bgGen;
        (_bgImage.Source as IDisposable)?.Dispose();
        _bgImage.Source = null;
        if (path is null) return;
        _ = Task.Run(async () =>
        {
            var src = await SmallCopies.SourceAsync(path).ConfigureAwait(false);
            using var fs = File.OpenRead(src);
            return Avalonia.Media.Imaging.Bitmap.DecodeToWidth(fs, 32);
        }).ContinueWith(t =>
        {
            if (t.Exception is { } ex) { AppLog.Warn($"Viewer background not shown ({ex.InnerException?.GetType().Name})."); return; }
            if (gen != _bgGen) { t.Result.Dispose(); return; }
            _bgImage.Source = t.Result;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private enum Part { None, Prev, Current, Next }

    /// <summary>
    /// 0.3.2: which picture a point of the stage is on, by its position — a finger on
    /// Android is never "over" a control (IsPointerOver stays false for touch), so taps and holds were lost.
    /// </summary>
    private Part PartAt(Point p)
    {
        if (_current.Bounds.Contains(p)) return Part.Current;
        if (_prev.Opacity > 0 && _prev.Bounds.Contains(p)) return Part.Prev;
        if (_next.Opacity > 0 && _next.Bounds.Contains(p)) return Part.Next;
        // Between and around the sides: the half the point is in (the sides are small targets).
        if (p.X < _current.Bounds.Left) return _prev.Opacity > 0 ? Part.Prev : Part.None;
        if (p.X > _current.Bounds.Right) return _next.Opacity > 0 ? Part.Next : Part.None;
        return Part.None;
    }

    private void Gestures()
    {
        _stage.Background = Brushes.Transparent;
        _stage.PointerPressed += (_, e) =>
        {
            _press = e.GetPosition(this);
            _pressAt = DateTime.UtcNow;
            _hold?.Stop();
            if (PartAt(e.GetPosition(_stage)) != Part.Current) return;
            _hold = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _hold.Tick += (_, _) => { _hold?.Stop(); _press = null; if (Current is { } c) WholeScreenRequested?.Invoke(c); };
            _hold.Start();
        };
        _stage.PointerReleased += (_, e) =>
        {
            _hold?.Stop();
            if (_press is not { } from) return;
            _press = null;
            var dx = e.GetPosition(this).X - from.X;
            if (Math.Abs(dx) >= 48) { Go(dx < 0 ? 1 : -1); return; }   // a swipe
            switch (PartAt(e.GetPosition(_stage)))
            {
                case Part.Prev: Go(-1); break;
                case Part.Next: Go(1); break;
                case Part.Current when Current is { } c: WholeScreenRequested?.Invoke(c); break; // a tap: the whole screen
            }
        };
        _stage.PointerMoved += (_, e) =>
        {
            if (_press is { } from && Math.Abs(e.GetPosition(this).X - from.X) > 12) _hold?.Stop();
        };
        _stage.PointerCaptureLost += (_, _) => { _hold?.Stop(); _press = null; };
    }
}

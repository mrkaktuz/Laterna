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
            // Windows 0.4.0: the player on the left (16:9 frames), the actions in a column on the right.
            _stage.VerticalAlignment = VerticalAlignment.Center;
            _from.HorizontalAlignment = HorizontalAlignment.Left;
            _from.Margin = default;
            _hint.HorizontalAlignment = HorizontalAlignment.Left;
            _hint.Margin = new Thickness(0, 10, 0, 0);
            actions.Margin = new Thickness(0, 12, 0, 0);
            _left.Children.AddRange([count, _stage]);
            _right.Children.AddRange([_from, _hint, actions]);
        }
        else _body.Children.AddRange([count, _stage, _from, _hint, actions]);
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
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(24, 16, 24, 16) };
            _left.ClipToBounds = true;
            // The actions on the page's own background with a line on the left (not over the blurred picture).
            var column = new Border { BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(0, 0, 0, 0), Margin = new Thickness(24, -16, -24, -16), Child = _right };
            column[!Border.BackgroundProperty] = column.GetResourceObservable("Bg").ToBinding();
            column[!Border.BorderBrushProperty] = column.GetResourceObservable("Border").ToBinding();
            _right.Margin = new Thickness(24, 0, 24, 0);
            Grid.SetColumn(column, 1);
            grid.Children.AddRange([_left, column]);
            Content = new Panel { Children = { _bgLayer, grid } };
            _bgLayer.VerticalAlignment = VerticalAlignment.Stretch;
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

    /// <summary>cw = clamp(⌊(H − 414)·9/16⌋, 112, 184 | 216); the sides 64/184 of it (72/216 at 412 and wider).</summary>
    private readonly bool _desk;
    private bool _sidesShown = true;
    private readonly StackPanel _left = new() { VerticalAlignment = VerticalAlignment.Center, Spacing = 8 };
    private readonly StackPanel _right = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };

    private void Layout()
    {
        var h = TopLevel.GetTopLevel(this)?.ClientSize.Height ?? Bounds.Height;
        if (_desk)
        {
            // The current frame min((H − 184)·16/9, (C − A)·0.68), the ones beside 35 %; A = 360 (300 under 840).
            var c = Bounds.Width;
            if (c <= 0) return;
            var a = c < 840 ? 300 : 360;
            _right.Width = a;
            // The three frames (35 % beside, 12 apart) fit the left part whole — no frame under the actions.
            // The left part: the window's content minus the grid's margins (48) and the actions' column (its width, 48 inside, the line and 24 before it).
            var room = c - 48 - (a + 48 + 1 + 24) - 4;
            var w = Math.Floor(Math.Min((h - 184) * 16 / 9, (room - 24) / 1.7));
            var sides = w >= 200;
            if (!sides) w = Math.Floor(Math.Min((h - 184) * 16 / 9, room - 24)); // a narrow window: the current frame alone (the stage keeps its gaps)
            w = Math.Max(120, w);
            var sw = Math.Round(w * 0.35);
            _sidesShown = sides;
            if (Math.Abs(_current.Width - w) < 0.5) return;
            _current = Resize(_current, w, Math.Round(w * 9 / 16), 12);
            _prev = Resize(_prev, sw, Math.Round(sw * 9 / 16), 8);
            _next = Resize(_next, sw, Math.Round(sw * 9 / 16), 8);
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
        _prev.Opacity = _index > 0 ? 1 : 0;
        _next.Opacity = _index + 1 < _pictures.Count ? 1 : 0;
        _from.Text = Current is { } c ? T.Get("player.viewFrom", ("channel", c.Channel), ("post", c.MessageId)) : "";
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

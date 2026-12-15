using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Twp.Core.Settings;
using Twp.Core;
using Twp.Core.Platform;
using PixelRect = Twp.Core.Platform.PixelRect;

namespace Twp.App.Views;

/// <summary>
/// 0.4.1 (Windows): the preview of a way of placing — a frame at the main monitor's proportions with the picture laid
/// out as Windows would (Fill / Fit with the blurred copy around / Stretch / Tile / Center at its real size), the
/// desktop's decor over it (the clock instead for a lock-screen-only mix). With no picture — the diagram: a 4:5 stand-in
/// with a dashed edge. Switching the way only moves the pieces (no network, no new decode).
/// </summary>
internal sealed class FitPreview : Border
{
    private readonly Canvas _canvas;
    private readonly Image _blur;
    private readonly Canvas _pieces;
    private readonly double _w, _h;
    private readonly (int W, int H) _monitor;
    private readonly bool _scheme;
    private (int W, int H) _picture;
    private Bitmap? _bitmap;
    private WallpaperFit _fit;

    /// <param name="ratio">The main monitor's width / height.</param>
    /// <param name="monitor">The main monitor in pixels (the scale for "Tile" and "Center").</param>
    /// <param name="small">A window lower than 720: 224 wide, else 320.</param>
    /// <param name="path">The picture's file (null → the diagram).</param>
    /// <param name="size">The picture's real size if known (else read from the file's decode).</param>
    /// <param name="lockOnly">The clock instead of the desktop's icons and taskbar.</param>
    public FitPreview(double ratio, (int W, int H) monitor, bool small, string? path, (int W, int H)? size, bool lockOnly, WallpaperFit fit)
    {
        Name = "FitPreview";
        _w = small ? 224 : 320;
        _h = Math.Round(_w / Math.Clamp(ratio, 0.5, 4));
        _monitor = monitor.W > 0 && monitor.H > 0 ? monitor : (1920, (int)Math.Round(1920 / Math.Clamp(ratio, 0.5, 4)));
        _scheme = path is null;
        _picture = size is { W: > 0, H: > 0 } s ? s : _scheme ? (Math.Max(1, (int)(_monitor.H * 0.6 * 4 / 5)), Math.Max(1, (int)(_monitor.H * 0.6))) : (0, 0);
        _fit = fit;
        Width = _w + 2;
        Height = _h + 2;
        HorizontalAlignment = HorizontalAlignment.Center;
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        ClipToBounds = true;
        Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x0D, 0x0C));
        this[!BorderBrushProperty] = this.GetResourceObservable("BorderStrong").ToBinding();
        _blur = new Image { Width = _w, Height = _h, Stretch = Stretch.UniformToFill, Opacity = 0.55, Effect = new BlurEffect { Radius = 10 }, IsVisible = false };
        _pieces = new Canvas { Width = _w, Height = _h };
        _canvas = new Canvas { Width = _w, Height = _h, ClipToBounds = true, Children = { _blur, _pieces } };
        AddDecor(lockOnly);
        Child = _canvas;
        if (path is not null) _ = LoadAsync(path);
        Lay();
    }

    public WallpaperFit Fit
    {
        get => _fit;
        set { if (_fit == value) return; _fit = value; Lay(); }
    }

    /// <summary>The pieces now on the canvas (the picture's copies; tiles count each) — for tests.</summary>
    internal IReadOnlyList<Rect> PiecesForTests => [.. _pieces.Children.Select(c => new Rect(Canvas.GetLeft(c), Canvas.GetTop(c), c.Width, c.Height))];

    internal bool BlurShownForTests => _blur.IsVisible;

    internal Size FrameForTests => new(_w, _h);

    private async Task LoadAsync(string path)
    {
        try
        {
            var bitmap = await Task.Run(async () =>
            {
                var src = await SmallCopies.SourceAsync(path).ConfigureAwait(false);
                await using var fs = File.OpenRead(src);
                return Bitmap.DecodeToWidth(fs, 640);
            }).ConfigureAwait(true);
            if (VisualRoot is null && Parent is null) { bitmap.Dispose(); return; }
            _bitmap = bitmap;
            if (_picture.W == 0) _picture = (bitmap.PixelSize.Width, bitmap.PixelSize.Height); // the copy's proportions; the real size not known
            Dispatcher.UIThread.Post(Lay);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            AppLog.Warn($"Fit preview not shown ({ex.GetType().Name}).");
        }
    }

    /// <summary>The pieces for the chosen way, from the same geometry the Windows side uses.</summary>
    private void Lay()
    {
        _pieces.Children.Clear();
        _blur.Source = _bitmap;
        if (_picture.W == 0) { _blur.IsVisible = false; return; }
        var (pw, ph) = _picture;
        var (mw, mh) = _monitor;
        var s = _w / mw; // monitor pixels → preview
        IEnumerable<PixelRect> rects = _fit switch
        {
            WallpaperFit.Fit => [WallpaperLayout.FitRect(pw, ph, mw, mh)],
            WallpaperFit.Stretch => [WallpaperLayout.StretchRect(mw, mh)],
            WallpaperFit.Center => [WallpaperLayout.CenterRect(pw, ph, mw, mh)],
            WallpaperFit.Tile => WallpaperLayout.Tiles(pw, ph, mw, mh),
            _ => [Cover(pw, ph, mw, mh)],
        };
        _blur.IsVisible = _bitmap is not null && _fit is WallpaperFit.Fit or WallpaperFit.Center;
        if (_bitmap is null && !_scheme) return; // still decoding: the frame stays dark
        foreach (var r in rects.Take(400))
        {
            Control piece = _scheme ? Scheme(r.Width * s, r.Height * s) : new Image { Source = _bitmap, Stretch = Stretch.Fill, Width = r.Width * s, Height = r.Height * s };
            Canvas.SetLeft(piece, r.X * s);
            Canvas.SetTop(piece, r.Y * s);
            _pieces.Children.Add(piece);
        }
        AutomationProperties.SetName(this, T.Get("fit.exName", ("mode", T.Get($"set.fitP.{MixPageView.FitKey(_fit)}"))));
    }

    /// <summary>"Fill": the picture scaled to cover the frame, centred (the parts past it are cut).</summary>
    private static PixelRect Cover(int width, int height, int frameWidth, int frameHeight)
    {
        var k = Math.Max((double)frameWidth / width, (double)frameHeight / height);
        int w = (int)Math.Ceiling(width * k), h = (int)Math.Ceiling(height * k);
        return new PixelRect((frameWidth - w) / 2, (frameHeight - h) / 2, w, h);
    }

    /// <summary>The diagram's stand-in: Surface2 with a dashed Accent edge and the wallpaper icon in the middle.</summary>
    private static Control Scheme(double w, double h)
    {
        var edge = new Rectangle { Width = w, Height = h, StrokeThickness = 2, StrokeDashArray = [3, 2] };
        edge[!Shape.FillProperty] = edge.GetResourceObservable("Surface2").ToBinding();
        edge[!Shape.StrokeProperty] = edge.GetResourceObservable("Accent").ToBinding();
        var icon = MixUi.Icon("Icon.wallpaper", 24, "Muted");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        return new Grid { Width = w, Height = h, Children = { edge, icon } };
    }

    /// <summary>The desktop's decor: three icons at the top left and the taskbar, or the lock screen's clock.</summary>
    private void AddDecor(bool lockOnly)
    {
        var decor = new Canvas { Width = _w, Height = _h, IsHitTestVisible = false };
        var k = _w / 320;
        if (lockOnly)
        {
            var clock = new TextBlock { Text = "12:30", FontSize = 30 * k, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, Width = _w, TextAlignment = TextAlignment.Center };
            Canvas.SetTop(clock, _h * 0.18);
            decor.Children.Add(clock);
        }
        else
        {
            for (var i = 0; i < 3; i++)
            {
                var icon = new Border { Width = 12 * k, Height = 12 * k, CornerRadius = new CornerRadius(2 * k), Background = new SolidColorBrush(Colors.White, 0.7) };
                Canvas.SetLeft(icon, 8 * k);
                Canvas.SetTop(icon, (8 + i * 20) * k);
                decor.Children.Add(icon);
            }
            var bar = new Border { Width = _w, Height = 10 * k, Background = new SolidColorBrush(Color.FromRgb(0x14, 0x12, 0x10), 0.85) };
            Canvas.SetTop(bar, _h - 10 * k);
            decor.Children.Add(bar);
        }
        _canvas.Children.Add(decor);
    }
}

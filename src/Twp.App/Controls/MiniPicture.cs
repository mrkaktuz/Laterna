using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Twp.Core;

namespace Twp.App.Controls;

/// <summary>
/// 0.3.0: a small picture (a screen card's thumbnail, "Up next", C1's rows, a mix's cover) — from the picture's small
/// copy, decoded in the background to twice its width; grey until it is there. Freed when it leaves the page.
/// </summary>
public sealed class MiniPicture : Border
{
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
    private string? _path;
    private int _gen;

    public MiniPicture(double width, double height, double radius)
    {
        Width = width;
        Height = height;
        CornerRadius = new CornerRadius(radius);
        ClipToBounds = true;
        // The rounded clip inside: the frame itself may draw a shadow outside its corners (ClipToBounds off).
        var clip = new Border { CornerRadius = new CornerRadius(radius), ClipToBounds = true, Child = new Panel { Children = { _image, Overlay } } };
        clip[!BackgroundProperty] = this.GetResourceObservable("Surface2").ToBinding();
        Child = clip;
        DetachedFromVisualTree += (_, _) => Show(null);
    }

    /// <summary>The width to decode at (0: twice <see cref="Layoutable.Width"/>), for a picture whose size the layout decides.</summary>
    public int DecodeWidth { get; set; }

    private int DecodeAt => DecodeWidth > 0 ? DecodeWidth : (int)Math.Max(48, Math.Ceiling(double.IsNaN(Width) ? 240 : Width * 2));

    /// <summary>
    /// Windows 0.4.1: the viewer's big frame — wider than the small copy, the original itself is decoded (at
    /// <see cref="DecodeWidth"/>); a phone keeps the small copies.
    /// </summary>
    public bool FromOriginal { get; set; }

    /// <summary>Windows 0.4.1: rounded outer corners only (the viewer's strips beside the frame).</summary>
    public void SetCorners(CornerRadius r)
    {
        CornerRadius = r;
        if (Child is Border clip) clip.CornerRadius = r;
    }

    /// <summary>What is drawn over the picture (the screen card's showcase).</summary>
    public Panel Overlay { get; } = new() { IsHitTestVisible = false };

    /// <summary>The cached original's path (its small copy is shown), or null for the grey placeholder.</summary>
    public string? Path => _path;

    internal bool HasPicture => _image.Source is not null;

    /// <summary>
    /// A post's picture: its small copy when it is downloaded, else Telegram's thumbnail of it (fetched once, cached like
    /// the gallery's); grey while neither is there or the network says no.
    /// </summary>
    public void ShowImage(ChannelImage? image, Twp.Core.Engine.WallpaperEngine engine)
    {
        if (image is null) { Show(null); return; }
        if (engine.PathOf(image) is { } path) { Show(path); return; }
        var key = "thumb:" + image.Key;
        if (key == _path) return;
        Show(null);
        _path = key;
        var gen = _gen;
        var width = DecodeAt;
        _ = Task.Run(async () =>
        {
            using var kind = RequestPace.As(RequestKind.Document); // 0.4.2: the screen's, whatever context posted it
            var file = await engine.GetThumbAsync(image).ConfigureAwait(false);
            if (file is null) return null;
            using var fs = File.OpenRead(file);
            return Bitmap.DecodeToWidth(fs, width, BitmapInterpolationMode.MediumQuality);
        }).ContinueWith(t =>
        {
            if (t.Exception is { } ex) { _ = ex; return; } // offline, signed out, FLOOD (the engine notes it): stays grey
            if (!t.IsCompletedSuccessfully || t.Result is null) return; // no thumbnail: stays grey
            if (gen != _gen) { t.Result.Dispose(); return; }
            _image.Source = t.Result;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public void Show(string? original)
    {
        if (original == _path) return;
        _path = original;
        var gen = ++_gen;
        var old = _image.Source as IDisposable;
        _image.Source = null;
        old?.Dispose();
        if (original is null) return;
        var width = DecodeAt;
        // A huge original (by its header) is never decoded whole: the small copy then, as everywhere else.
        var big = FromOriginal && width > SmallCopies.Width && Twp.Core.ImageHeader.TryReadSize(original, out var ow, out var oh) && ow > 0 && oh > 0
            && (long)ow * oh <= NextPreview.MaxPixels;
        _ = Task.Run(async () =>
        {
            var src = big ? original : await SmallCopies.SourceAsync(original).ConfigureAwait(false);
            using var fs = File.OpenRead(src);
            return Bitmap.DecodeToWidth(fs, width, big ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.MediumQuality);
        }).ContinueWith(t =>
        {
            if (t.Exception is { } ex) { AppLog.Warn($"Small picture not shown ({ex.InnerException?.GetType().Name})."); return; }
            if (gen != _gen) { t.Result.Dispose(); return; }
            _image.Source = t.Result;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
}

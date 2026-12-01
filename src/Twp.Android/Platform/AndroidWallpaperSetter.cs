using Android.App;
using Android.Content;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Engine;

namespace Twp.Android.Platform;

/// <summary>
/// The wallpaper through WallpaperManager (stage 3): home screen, lock screen or both, one image; the system places it
/// (centre crop); large images are scaled down to about the screen's size while decoding (I3) and handed over as a JPEG of the screen's size (rc.11). Whether the wallpaper on screen is Laterna's is told by the system's wallpaper ids
/// (<see cref="WallpaperIdTracker"/>, HANDOFF 14g).
/// </summary>
internal sealed class AndroidWallpaperSetter : IWallpaperSetter
{
    private readonly WallpaperManager _wm;
    private readonly WallpaperIdTracker _ids;

    public AndroidWallpaperSetter(Context context, AppPaths paths)
    {
        _wm = WallpaperManager.GetInstance(context)!;
        _ids = new WallpaperIdTracker(paths.WallpaperIdsFile, CurrentId);
    }

    private static WallpaperManagerFlags Flags(WallpaperScreen screen) => screen switch
    {
        WallpaperScreen.Home => WallpaperManagerFlags.System,
        WallpaperScreen.Lock => WallpaperManagerFlags.Lock,
        _ => WallpaperManagerFlags.System | WallpaperManagerFlags.Lock,
    };

    private int? CurrentId(WallpaperScreen screen)
    {
        try { return _wm.GetWallpaperId(Flags(screen)) is var id and >= 0 ? id : null; }
        catch (Java.Lang.Exception) { return null; }
    }

    public bool Supports(WallpaperScreen screen) => _wm.IsWallpaperSupported && _wm.IsSetWallpaperAllowed;

    public string? CurrentPath() => _ids.CurrentPath();

    private volatile int _fit = (int)Twp.Core.Settings.WallpaperFit.Fill;

    /// <summary>
    /// rc.12 (RC11 п.4, В3): how the picture is placed — Fill (the middle, cropped), Fit (all of it over a blurred copy of
    /// itself) or Stretch (to the screen's proportions). Windows' other ways are Fill here.
    /// </summary>
    public Twp.Core.Settings.WallpaperFit Fit
    {
        get => (Twp.Core.Settings.WallpaperFit)_fit;
        set => _fit = (int)value;
    }

    public bool SupportsFit => true;

    public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default) => Task.Run(() =>
    {
        if (!File.Exists(imagePath)) throw new FileNotFoundException("Wallpaper file not found.", imagePath);
        global::Android.Graphics.Bitmap? bitmap = null;
        int id;
        try
        {
            var (sample, width, height) = Probe(imagePath);
            LastSampleSize = sample;
            var fit = Fit;
            if (fit is Twp.Core.Settings.WallpaperFit.Fit or Twp.Core.Settings.WallpaperFit.Stretch)
            {
                // Fit needs the whole picture only as big as it is shown inside the screen (review: 96 MB → 6 MB).
                var (dw, dh) = DisplaySize();
                if (fit == Twp.Core.Settings.WallpaperFit.Fit) LastSampleSize = sample = Math.Max(sample, Twp.Core.Engine.Downscale.FitSampleSize(width, height, dw, dh));
                bitmap = Decode(imagePath, sample) ?? throw new IOException("The image cannot be decoded.");
                id = SetComposed(ref bitmap, fit, screen);
            }
            else
            {
                if (sample > 1)
                    bitmap = Decode(imagePath, sample) ?? throw new IOException("The image cannot be decoded.");
                // allowBackup false: the image is not put into the system's backup of wallpapers either.
                id = bitmap is not null ? SetScaled(ref bitmap, screen) : SetFile(imagePath, screen, width, height);
            }
        }
        // Java errors too (OutOfMemoryError from the decoder or the system): an IOException, as any refused image.
        catch (Java.Lang.Throwable ex) { throw new IOException($"WallpaperManager refused the image ({ex.GetType().Name}).", ex); }
        finally { bitmap?.Recycle(); bitmap?.Dispose(); }
        // 0 = refused without an exception (a work profile or device policy forbids it): not ours, do not remember.
        if (id == 0) throw new IOException("WallpaperManager did not set the image (not allowed on this device).");
        _ids.Remember(imagePath, screen);
    }, ct);

    private int SetFile(string imagePath, WallpaperScreen screen, int width, int height)
    {
        using var stream = File.OpenRead(imagePath);
        // rc.12 (RC11 п.4а): "Fill" — the middle of the picture; without a hint the system starts a wide one at its left edge.
        return _wm.SetStream(stream, CropHint(width, height), false, Flags(screen));
    }

    /// <summary>The middle part at the display's proportions as the system's crop hint; null: all of it is shown anyway.</summary>
    private static global::Android.Graphics.Rect? CropHint(int width, int height)
    {
        var (dw, dh) = DisplaySize();
        var (x, y, w, h) = Twp.Core.Engine.Downscale.CenterCrop(width, height, dw, dh);
        return w <= 0 || h <= 0 || (w == width && h == height) ? null : new global::Android.Graphics.Rect(x, y, x + w, y + h);
    }

    /// <summary>
    /// The display in pixels, portrait (the app is portrait-only; a background change while another app is in landscape
    /// must not lay a portrait wallpaper out for a landscape screen — review rc.12).
    /// </summary>
    private static (int W, int H) DisplaySize()
    {
        var m = global::Android.App.Application.Context.Resources!.DisplayMetrics!;
        return (Math.Min(m.WidthPixels, m.HeightPixels), Math.Max(m.WidthPixels, m.HeightPixels));
    }

    /// <summary>
    /// rc.11: a decoded large image goes to the system scaled to the screen and as a JPEG. SetBitmap stores it as a PNG,
    /// which took 5 s for a 1894×4096 picture (the owner's log); a JPEG of the screen's size is a fraction of that.
    /// </summary>
    private int SetScaled(ref global::Android.Graphics.Bitmap? bitmap, WallpaperScreen screen)
    {
        var source = bitmap!;
        // A picture with transparency keeps it (a JPEG has none): as before, the system's PNG (the middle by the hint).
        if (source.HasAlpha) return _wm.SetBitmap(source, CropHint(source.Width, source.Height), false, Flags(screen));
        try
        {
            // rc.12 (RC11 п.4а): "Fill" — the middle at the display's proportions, scaled to just cover the display.
            var (dw, dh) = DisplaySize();
            var (x, y, cw, ch) = Twp.Core.Engine.Downscale.CenterCrop(source.Width, source.Height, dw, dh);
            var (w, h) = Twp.Core.Engine.Downscale.CoverSize(cw, ch, dw, dh);
            if (x != 0 || y != 0 || w != source.Width || h != source.Height)
            {
                using var matrix = new global::Android.Graphics.Matrix();
                matrix.SetScale((float)w / cw, (float)h / ch);
                var cut = global::Android.Graphics.Bitmap.CreateBitmap(source, x, y, cw, ch, matrix, true)!;
                if (!ReferenceEquals(cut, source)) { source.Recycle(); source.Dispose(); bitmap = source = cut; }
            }
            using var jpeg = new MemoryStream();
            if (source.Compress(global::Android.Graphics.Bitmap.CompressFormat.Jpeg!, 95, jpeg))
            {
                jpeg.Position = 0;
                var id = _wm.SetStream(jpeg, null, false, Flags(screen));
                if (id != 0) return id;
            }
        }
        // Not enough memory for the copy, or the system refused the JPEG: as before (the bitmap itself).
        catch (Java.Lang.Throwable ex) { AppLog.Info($"Wallpaper as a JPEG not set ({ex.GetType().Name}); as a bitmap."); }
        catch (OutOfMemoryException) { }
        return _wm.SetBitmap(source, CropHint(source.Width, source.Height), false, Flags(screen));
    }

    /// <summary>
    /// Fit: the whole picture in the middle over a blurred, darkened copy of it that fills the screen; Stretch: the whole
    /// picture pulled to the screen's size. Made at the display's size and handed over as a JPEG (nothing left to crop).
    /// </summary>
    private int SetComposed(ref global::Android.Graphics.Bitmap? bitmap, Twp.Core.Settings.WallpaperFit fit, WallpaperScreen screen)
    {
        var source = bitmap!;
        var (dw, dh) = DisplaySize();
        global::Android.Graphics.Bitmap? result = null;
        try
        {
            result = Compose(source, fit, dw, dh);
        }
        catch (Java.Lang.OutOfMemoryError)
        {
            // Not enough memory for the screen-sized picture: as "Fill" (review rc.12).
            if (result is not null && !ReferenceEquals(result, source)) { result.Recycle(); result.Dispose(); }
            AppLog.Info($"Wallpaper {fit} not made (OutOfMemoryError); set as Fill.");
            return SetScaled(ref bitmap, screen);
        }
        if (!ReferenceEquals(result, source)) { source.Recycle(); source.Dispose(); bitmap = source = result; }
        // A stretched picture with transparency keeps it (a JPEG has none): the system's PNG, as before.
        if (fit == Twp.Core.Settings.WallpaperFit.Stretch && source.HasAlpha) return _wm.SetBitmap(source, null, false, Flags(screen));
        using var jpeg = new MemoryStream();
        if (!source.Compress(global::Android.Graphics.Bitmap.CompressFormat.Jpeg!, 95, jpeg))
            return _wm.SetBitmap(source, null, false, Flags(screen));
        jpeg.Position = 0;
        return _wm.SetStream(jpeg, null, false, Flags(screen));
    }

    private static global::Android.Graphics.Bitmap Compose(global::Android.Graphics.Bitmap source, Twp.Core.Settings.WallpaperFit fit, int dw, int dh)
    {
        global::Android.Graphics.Bitmap result;
        if (fit == Twp.Core.Settings.WallpaperFit.Stretch)
            result = global::Android.Graphics.Bitmap.CreateScaledBitmap(source, dw, dh, true)!;
        else
        {
            result = global::Android.Graphics.Bitmap.CreateBitmap(dw, dh, global::Android.Graphics.Bitmap.Config.Argb8888!)!;
            try
            {
                using var canvas = new global::Android.Graphics.Canvas(result);
                using var paint = new global::Android.Graphics.Paint(global::Android.Graphics.PaintFlags.FilterBitmap | global::Android.Graphics.PaintFlags.AntiAlias);
                // The background: the middle of the picture made tiny and drawn back large (a soft blur without a library).
                var (x, y, cw, ch) = Twp.Core.Engine.Downscale.CenterCrop(source.Width, source.Height, dw, dh);
                using (var tiny = global::Android.Graphics.Bitmap.CreateBitmap(Math.Max(1, dw / 32), Math.Max(1, dh / 32), global::Android.Graphics.Bitmap.Config.Argb8888!)!)
                {
                    using (var small = new global::Android.Graphics.Canvas(tiny))
                        small.DrawBitmap(source, new global::Android.Graphics.Rect(x, y, x + cw, y + ch), new global::Android.Graphics.Rect(0, 0, tiny.Width, tiny.Height), paint);
                    canvas.DrawBitmap(tiny, null, new global::Android.Graphics.Rect(0, 0, dw, dh), paint);
                    tiny.Recycle();
                }
                canvas.DrawColor(global::Android.Graphics.Color.Argb(102, 0, 0, 0)); // 40 % (Д9е)
                var scale = Math.Min((float)dw / source.Width, (float)dh / source.Height);
                float fw = source.Width * scale, fh = source.Height * scale, left = (dw - fw) / 2, top = (dh - fh) / 2;
                canvas.DrawBitmap(source, null, new global::Android.Graphics.RectF(left, top, left + fw, top + fh), paint);
            }
            catch (Java.Lang.OutOfMemoryError) { result.Recycle(); result.Dispose(); throw; } // the caller falls back to Fill
        }
        return result;
    }

    /// <summary>The decoding scale of the last image set (1 = handed over as it is), for the test APK's self-check.</summary>
    internal int LastSampleSize { get; private set; }

    /// <summary>
    /// A large image (6000×3990, 35 MB) is scaled down while decoding to what the screen needs (protection against
    /// running out of memory, not an optimisation), by a power of two; 1 = hand it over as it is.
    /// </summary>
    private (int Sample, int Width, int Height) Probe(string path)
    {
        var bounds = new global::Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
        global::Android.Graphics.BitmapFactory.DecodeFile(path, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0) return (1, 0, 0);
        var (screenW, screenH) = ScreenSize();
        return (Twp.Core.Engine.Downscale.SampleSize(bounds.OutWidth, bounds.OutHeight, screenW, screenH), bounds.OutWidth, bounds.OutHeight);
    }

    private static global::Android.Graphics.Bitmap? Decode(string path, int sample)
    {
        // Not enough memory even so (a low-end phone, a huge image): half as big again, at most twice more.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var options = new global::Android.Graphics.BitmapFactory.Options { InSampleSize = sample };
                return global::Android.Graphics.BitmapFactory.DecodeFile(path, options);
            }
            catch (Java.Lang.OutOfMemoryError) when (attempt < 2) { sample *= 2; }
        }
    }

    private (int W, int H) ScreenSize()
    {
        var w = _wm.DesiredMinimumWidth;
        var h = _wm.DesiredMinimumHeight;
        if (w > 0 && h > 0) return (w, h);
        var m = global::Android.App.Application.Context.Resources!.DisplayMetrics!;
        return (m.WidthPixels, m.HeightPixels);
    }
}

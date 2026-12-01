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

    public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default) => Task.Run(() =>
    {
        if (!File.Exists(imagePath)) throw new FileNotFoundException("Wallpaper file not found.", imagePath);
        global::Android.Graphics.Bitmap? bitmap = null;
        int id;
        try
        {
            var sample = SampleFor(imagePath);
            LastSampleSize = sample;
            if (sample > 1)
                bitmap = Decode(imagePath, sample) ?? throw new IOException("The image cannot be decoded.");
            // allowBackup false: the image is not put into the system's backup of wallpapers either.
            id = bitmap is not null ? SetScaled(ref bitmap, screen) : SetFile(imagePath, screen);
        }
        // Java errors too (OutOfMemoryError from the decoder or the system): an IOException, as any refused image.
        catch (Java.Lang.Throwable ex) { throw new IOException($"WallpaperManager refused the image ({ex.GetType().Name}).", ex); }
        finally { bitmap?.Recycle(); bitmap?.Dispose(); }
        // 0 = refused without an exception (a work profile or device policy forbids it): not ours, do not remember.
        if (id == 0) throw new IOException("WallpaperManager did not set the image (not allowed on this device).");
        _ids.Remember(imagePath, screen);
    }, ct);

    private int SetFile(string imagePath, WallpaperScreen screen)
    {
        using var stream = File.OpenRead(imagePath);
        return _wm.SetStream(stream, null, false, Flags(screen));
    }

    /// <summary>
    /// rc.11: a decoded large image goes to the system scaled to the screen and as a JPEG. SetBitmap stores it as a PNG,
    /// which took 5 s for a 1894×4096 picture (the owner's log); a JPEG of the screen's size is a fraction of that.
    /// </summary>
    private int SetScaled(ref global::Android.Graphics.Bitmap? bitmap, WallpaperScreen screen)
    {
        var source = bitmap!;
        // A picture with transparency keeps it (a JPEG has none): as before, the system's PNG.
        if (source.HasAlpha) return _wm.SetBitmap(source, null, false, Flags(screen));
        try
        {
            var (screenW, screenH) = ScreenSize();
            var (w, h) = Twp.Core.Engine.Downscale.CoverSize(source.Width, source.Height, screenW, screenH);
            if (w != source.Width || h != source.Height)
            {
                var scaled = global::Android.Graphics.Bitmap.CreateScaledBitmap(source, w, h, true)!;
                if (!ReferenceEquals(scaled, source)) { source.Recycle(); source.Dispose(); bitmap = source = scaled; }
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
        return _wm.SetBitmap(source, null, false, Flags(screen));
    }

    /// <summary>The decoding scale of the last image set (1 = handed over as it is), for the test APK's self-check.</summary>
    internal int LastSampleSize { get; private set; }

    /// <summary>
    /// A large image (6000×3990, 35 MB) is scaled down while decoding to what the screen needs (protection against
    /// running out of memory, not an optimisation), by a power of two; 1 = hand it over as it is.
    /// </summary>
    private int SampleFor(string path)
    {
        var bounds = new global::Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
        global::Android.Graphics.BitmapFactory.DecodeFile(path, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0) return 1;
        var (screenW, screenH) = ScreenSize();
        return Twp.Core.Engine.Downscale.SampleSize(bounds.OutWidth, bounds.OutHeight, screenW, screenH);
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

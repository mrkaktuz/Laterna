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

    public bool? IsOurs(WallpaperScreen screen) => _ids.IsOurs(screen);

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

    /// <summary>T2a: the frame ready files are made for now (a tablet's changes with its position).</summary>
    public string FrameKey { get { var (w, h) = DisplaySize(); return $"{w}x{h}"; } }

    public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default) => Task.Run(async () =>
    {
        if (!File.Exists(imagePath)) throw new FileNotFoundException("Wallpaper file not found.", imagePath);
        // rc.13: a heavy picture is set from its ready file (made ahead by PrepareAsync, or now — a prepare already
        // running for it is waited for, never a second decode of the same original).
        var watch = System.Diagnostics.Stopwatch.StartNew();
        // T2a (review): the frame is taken once per set — a tablet turned meanwhile must not get a file named for one
        // position and made for the other.
        var frame = DisplaySize(fresh: true); // review: not the half-second cache — a "Next" right after a turn
        if (await ReadyAsync(imagePath, Placement(), frame).ConfigureAwait(false) is { } ready)
        {
            int readyId = -1;
            try
            {
                using var fs = File.OpenRead(ready);
                readyId = _wm.SetStream(fs, null, false, Flags(screen));
                if (readyId > 0) { _lastUsed = ready; Interlocked.Increment(ref ReadySets); }
            }
            catch (Java.Lang.Throwable ex) { throw new IOException($"WallpaperManager refused the image ({ex.GetType().Name}).", ex); }
            catch (IOException) { } // gone meanwhile (another screen or way): set as before, below
            if (readyId == 0) throw new IOException("WallpaperManager did not set the image (not allowed on this device).");
            if (readyId > 0)
            {
                // A change in the background (nobody looking): only this one stays ready (PRIVACY: at most three).
                if (!Twp.App.AppForeground.IsOn) { _around = [ready]; Prune(); }
                _ids.Remember(imagePath, screen);
                AppLog.Info($"Wallpaper set from its ready file in {watch.ElapsedMilliseconds} ms.");
                return;
            }
        }
        global::Android.Graphics.Bitmap? bitmap = null;
        int id;
        // Review: no prepare decodes alongside a set that decodes a heavy picture itself (a light JPEG decodes nothing here).
        var gated = Heavy(imagePath, Placement());
        if (gated) await DecodeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var (sample, width, height) = Probe(imagePath);
            LastSampleSize = sample;
            var fit = Fit;
            if (fit is Twp.Core.Settings.WallpaperFit.Fit or Twp.Core.Settings.WallpaperFit.Stretch)
            {
                // Fit needs the whole picture only as big as it is shown inside the screen (review: 96 MB → 6 MB).
                var (dw, dh) = frame;
                if (fit == Twp.Core.Settings.WallpaperFit.Fit) LastSampleSize = sample = Math.Max(sample, Twp.Core.Engine.Downscale.FitSampleSize(width, height, dw, dh));
                bitmap = Decode(imagePath, sample) ?? throw new IOException("The image cannot be decoded.");
                id = SetComposed(ref bitmap, fit, screen, frame);
            }
            else
            {
                if (sample > 1)
                    bitmap = Decode(imagePath, sample) ?? throw new IOException("The image cannot be decoded.");
                // allowBackup false: the image is not put into the system's backup of wallpapers either.
                id = bitmap is not null ? SetScaled(ref bitmap, screen, frame) : SetFile(imagePath, screen, width, height, frame);
            }
        }
        // Java errors too (OutOfMemoryError from the decoder or the system): an IOException, as any refused image.
        catch (Java.Lang.Throwable ex) { throw new IOException($"WallpaperManager refused the image ({ex.GetType().Name}).", ex); }
        finally { bitmap?.Recycle(); bitmap?.Dispose(); if (gated) DecodeGate.Release(); }
        // 0 = refused without an exception (a work profile or device policy forbids it): not ours, do not remember.
        if (id == 0) throw new IOException("WallpaperManager did not set the image (not allowed on this device).");
        _ids.Remember(imagePath, screen);
    }, ct);

    // ---- rc.13: wallpapers ready for the screen ---------------------------------------------------------------------

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task<string?>>> _preparing = new(StringComparer.Ordinal);
    /// <summary>Ready files made and sets from a ready file, in this process (the test APK's "next" check, T2a.6).</summary>
    internal static int ReadyMade, ReadySets;
    /// <summary>One big decode at a time in the process (memory): the player's ready files, a heavy set, a master copy (0.3.1).</summary>
    internal static readonly SemaphoreSlim DecodeGate = new(1, 1);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _failed = new(StringComparer.Ordinal);
    private volatile string[] _around = [];
    private volatile string? _lastUsed;

    /// <summary>Fill / Fit / Stretch (Windows' other ways are Fill here).</summary>
    private Twp.Core.Settings.WallpaperFit Placement() => Fit is Twp.Core.Settings.WallpaperFit.Fit or Twp.Core.Settings.WallpaperFit.Stretch ? Fit : Twp.Core.Settings.WallpaperFit.Fill;

    public Task PrepareAsync(string imagePath, CancellationToken ct = default) => ReadyAsync(imagePath, Placement(), DisplaySize());

    /// <summary>The current, the next and the previous (from the open player): their ready files stay, the others go.</summary>
    public void KeepAround(IReadOnlyCollection<string> imagePaths)
    {
        var fit = Placement();
        var frame = DisplaySize();
        _around = [.. imagePaths.Select(p => ReadyPath(p, fit, frame)).OfType<string>()];
        Prune();
    }

    /// <summary>derived\&lt;original&gt;.ready-&lt;way&gt;-&lt;w&gt;x&lt;h&gt;.jpg: another way or screen is another file.</summary>
    private static string? ReadyPath(string imagePath, Twp.Core.Settings.WallpaperFit fit, (int W, int H) frame)
    {
        var (dw, dh) = frame;
        return ImageCache.DerivedFor(imagePath, $"ready-{fit.ToString().ToLowerInvariant()}-{dw}x{dh}.jpg");
    }

    /// <summary>
    /// The picture is slow for the system to take as it is (a PNG/WebP/BMP, over 2 MB, or not "Fill"): worth a ready
    /// file. A light JPEG goes as it is, with the crop hint (about 0.2 s).
    /// </summary>
    private static bool Heavy(string imagePath, Twp.Core.Settings.WallpaperFit fit)
    {
        if (fit != Twp.Core.Settings.WallpaperFit.Fill) return true;
        var ext = Path.GetExtension(imagePath).ToLowerInvariant();
        return ext is ".png" or ".webp" or ".bmp" || new FileInfo(imagePath).Length > 2 * 1024 * 1024;
    }

    /// <summary>
    /// The ready file (made now unless it is there or being made: then that one is waited for); null — set as before (a
    /// light picture, transparency to keep, or one that failed already this session: never tried twice).
    /// </summary>
    private Task<string?> ReadyAsync(string imagePath, Twp.Core.Settings.WallpaperFit fit, (int W, int H) frame)
    {
        if (ReadyPath(imagePath, fit, frame) is not { } ready || !File.Exists(imagePath)) return Task.FromResult<string?>(null);
        if (File.Exists(ready)) return Task.FromResult<string?>(ready);
        if (_failed.ContainsKey(ready) || !Heavy(imagePath, fit)) return Task.FromResult<string?>(null);
        var lazy = _preparing.GetOrAdd(ready, r => new Lazy<Task<string?>>(() => Task.Run(() => MakeReadyAsync(imagePath, fit, r, frame)).ContinueWith(t =>
        {
            _preparing.TryRemove(r, out _);
            var made = t.IsCompletedSuccessfully ? t.Result : null;
            if (made is null) _failed.TryAdd(r, 0);
            return made;
        }, TaskScheduler.Default)));
        return lazy.Value;
    }

    private async Task<string?> MakeReadyAsync(string imagePath, Twp.Core.Settings.WallpaperFit fit, string ready, (int W, int H) frame)
    {
        await DecodeGate.WaitAsync().ConfigureAwait(false); // one big decode at a time (memory)
        var tmp = $"{ready}.{Guid.NewGuid():N}.tmp";
        global::Android.Graphics.Bitmap? bitmap = null;
        try
        {
            if (File.Exists(ready)) return ready;
            var dir = Directory.CreateDirectory(Path.GetDirectoryName(ready)!);
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint) || dir.LinkTarget is not null) return null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bitmap = Render(imagePath, fit, frame);
            if (bitmap is null) return null; // transparency to keep, or not enough memory: set as before
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                if (!bitmap.Compress(global::Android.Graphics.Bitmap.CompressFormat.Jpeg!, 95, fs)) return null;
            File.Move(tmp, ready, overwrite: true);
            Interlocked.Increment(ref ReadyMade);
            AppLog.Info($"Wallpaper prepared in {watch.ElapsedMilliseconds} ms.");
            Prune();
            return ready;
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException or UnauthorizedAccessException)
        {
            AppLog.Info($"Wallpaper not prepared ({ex.GetType().Name}); set as before.");
            return null;
        }
        finally
        {
            if (bitmap is not null && !bitmap.IsRecycled) bitmap.Recycle();
            bitmap?.Dispose();
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            DecodeGate.Release();
        }
    }

    /// <summary>
    /// The picture as it goes to the screen, at the display's size: Fill — the middle cut and scaled to cover; Fit / Stretch
    /// — composed. Null: transparency to keep (the system's PNG), or not enough memory (then set as before — no ready file
    /// made of a fallback). Decoded by the display's size (review: the launcher's DesiredMinimum asked for 4× the pixels).
    /// </summary>
    private global::Android.Graphics.Bitmap? Render(string imagePath, Twp.Core.Settings.WallpaperFit fit, (int W, int H) frame)
    {
        var bounds = new global::Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
        global::Android.Graphics.BitmapFactory.DecodeFile(imagePath, bounds);
        var (dw, dh) = frame;
        var sample = fit == Twp.Core.Settings.WallpaperFit.Fit
            ? Twp.Core.Engine.Downscale.FitSampleSize(bounds.OutWidth, bounds.OutHeight, dw, dh)
            : Twp.Core.Engine.Downscale.SampleSize(bounds.OutWidth, bounds.OutHeight, dw, dh);
        LastSampleSize = sample;
        var source = Decode(imagePath, sample) ?? throw new IOException("The image cannot be decoded.");
        try
        {
            if (fit != Twp.Core.Settings.WallpaperFit.Fill)
            {
                var composed = Compose(source, fit, dw, dh);
                if (!ReferenceEquals(composed, source)) source.Recycle();
                if (fit == Twp.Core.Settings.WallpaperFit.Stretch && HasTransparency(composed)) { composed.Recycle(); AppLog.Info("Wallpaper not prepared (transparency)."); return null; }
                return composed;
            }
            var (x, y, cw, ch) = Twp.Core.Engine.Downscale.CenterCrop(source.Width, source.Height, dw, dh);
            var (w, h) = Twp.Core.Engine.Downscale.CoverSize(cw, ch, dw, dh);
            var cut = source;
            if (x != 0 || y != 0 || w != source.Width || h != source.Height)
            {
                using var matrix = new global::Android.Graphics.Matrix();
                matrix.SetScale((float)w / cw, (float)h / ch);
                cut = global::Android.Graphics.Bitmap.CreateBitmap(source, x, y, cw, ch, matrix, true)!;
                if (!ReferenceEquals(cut, source)) source.Recycle();
            }
            // Checked on the screen-sized picture (a few megapixels), not on the original.
            if (HasTransparency(cut)) { cut.Recycle(); AppLog.Info("Wallpaper not prepared (transparency)."); return null; }
            return cut;
        }
        catch (Java.Lang.OutOfMemoryError)
        {
            if (!source.IsRecycled) source.Recycle();
            AppLog.Info($"Wallpaper {fit} not prepared (OutOfMemoryError).");
            return null;
        }
    }

    /// <summary>
    /// Review rc.13: an RGBA PNG says "has alpha" with every pixel opaque — such a picture would never get a ready file.
    /// True only when some pixel really is not opaque (read row by row: no big array).
    /// </summary>
    internal static bool HasTransparency(global::Android.Graphics.Bitmap bitmap)
    {
        if (!bitmap.HasAlpha) return false;
        var row = new int[bitmap.Width];
        for (var y = 0; y < bitmap.Height; y++)
        {
            bitmap.GetPixels(row, 0, bitmap.Width, 0, y, bitmap.Width, 1);
            foreach (var p in row) if ((uint)p >> 24 != 0xFF) return true;
        }
        bitmap.HasAlpha = false; // opaque after all: a JPEG keeps all of it
        return false;
    }

    /// <summary>
    /// Ready files kept: the ones of the images around (the current, the next, the previous — PRIVACY) and the one set
    /// last; the others go (a picture no longer around, another screen or way). One being made is never touched.
    /// </summary>
    private void Prune()
    {
        var keep = new HashSet<string>(_around, StringComparer.Ordinal);
        if (_lastUsed is { } last) keep.Add(last);
        if (keep.Count == 0) return;
        try
        {
            var dir = Path.GetDirectoryName(keep.First())!;
            var info = new DirectoryInfo(dir);
            if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null) return;
            foreach (var f in Directory.EnumerateFiles(dir, "*.ready-*.jpg"))
                if (!keep.Contains(f) && !_preparing.ContainsKey(f))
                    try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private int SetFile(string imagePath, WallpaperScreen screen, int width, int height, (int W, int H) frame)
    {
        using var stream = File.OpenRead(imagePath);
        // rc.12 (RC11 п.4а): "Fill" — the middle of the picture; without a hint the system starts a wide one at its left edge.
        return _wm.SetStream(stream, CropHint(width, height, frame), false, Flags(screen));
    }

    /// <summary>The middle part at the display's proportions as the system's crop hint; null: all of it is shown anyway.</summary>
    private static global::Android.Graphics.Rect? CropHint(int width, int height, (int W, int H) frame)
    {
        var (dw, dh) = frame;
        var (x, y, w, h) = Twp.Core.Engine.Downscale.CenterCrop(width, height, dw, dh);
        return w <= 0 || h <= 0 || (w == width && h == height) ? null : new global::Android.Graphics.Rect(x, y, x + w, y + h);
    }

    /// <summary>
    /// The frame a wallpaper is made for (<see cref="Twp.Core.Platform.ScreenClass.WallpaperFrame"/>): a phone — its
    /// display upright, as before (the app's metrics, so its ready files and masters keep their size); a tablet — the
    /// whole display as it is now (stage 5, T2).
    /// </summary>
    internal static (int W, int H) DisplaySize(bool fresh = false)
    {
        if (Tablet(out var w, out var h, fresh)) return Twp.Core.Platform.ScreenClass.WallpaperFrame(w, h, tablet: true);
        return PhoneFrame();
    }

    private static (int W, int H) PhoneFrame()
    {
        var m = global::Android.App.Application.Context.Resources!.DisplayMetrics!;
        return Twp.Core.Platform.ScreenClass.WallpaperFrame(m.WidthPixels, m.HeightPixels, tablet: false);
    }

    /// <summary>T2: what master copies cover — a phone its display, a tablet a square of the longer side (both positions).</summary>
    internal static (int W, int H) MasterSize() =>
        Tablet(out var w, out var h) ? Twp.Core.Platform.ScreenClass.MasterNeed(w, h, tablet: true) : PhoneFrame();

    private static readonly Lock DisplayGate = new();
    private static long _displayReadAt;
    private static bool _displayRead;
    private static (bool Tablet, int W, int H) _display;

    /// <summary>
    /// A tablet (the display's shorter side ≥ 600 dp), with the whole display's size now — from the display itself, not
    /// a window (the work runs in the background too, with no activity). False: a phone, or the display not known.
    /// </summary>
    internal static bool Tablet(out int width, out int height, bool fresh = false)
    {
        // Review: asked for every master in a pass (NeedsOriginal) — the display is read at most every half second.
        var now = Environment.TickCount64;
        lock (DisplayGate)
            if (!fresh && _displayRead && now - _displayReadAt < 500) { (width, height) = (_display.W, _display.H); return _display.Tablet; }
        var tablet = ReadDisplay(out width, out height);
        lock (DisplayGate) { _display = (tablet, width, height); _displayReadAt = now; _displayRead = true; }
        return tablet;
    }

    private static bool ReadDisplay(out int width, out int height)
    {
        width = height = 0;
        try
        {
            var context = global::Android.App.Application.Context;
            var dm = (global::Android.Hardware.Display.DisplayManager?)context.GetSystemService(global::Android.Content.Context.DisplayService);
            var display = dm?.GetDisplay(global::Android.Views.Display.DefaultDisplay);
            if (display is null) return false;
            using var size = new global::Android.Graphics.Point();
#pragma warning disable CA1422 // GetRealSize: the whole display, rotation included; its replacement needs a window context
            display.GetRealSize(size);
#pragma warning restore CA1422
            width = size.X; height = size.Y;
            var density = context.Resources!.DisplayMetrics!.Density;
            return Twp.Core.Platform.ScreenClass.IsTablet(Twp.Core.Platform.ScreenClass.ShorterSideDp(width, height, density));
        }
        catch (Java.Lang.Exception) { return false; }
    }

    /// <summary>
    /// rc.11: a decoded large image goes to the system scaled to the screen and as a JPEG. SetBitmap stores it as a PNG,
    /// which took 5 s for a 1894×4096 picture (the owner's log); a JPEG of the screen's size is a fraction of that.
    /// </summary>
    private int SetScaled(ref global::Android.Graphics.Bitmap? bitmap, WallpaperScreen screen, (int W, int H) frame)
    {
        var source = bitmap!;
        // A picture with transparency keeps it (a JPEG has none): as before, the system's PNG (the middle by the hint).
        if (source.HasAlpha) return _wm.SetBitmap(source, CropHint(source.Width, source.Height, frame), false, Flags(screen));
        try
        {
            // rc.12 (RC11 п.4а): "Fill" — the middle at the display's proportions, scaled to just cover the display.
            var (dw, dh) = frame;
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
        return _wm.SetBitmap(source, CropHint(source.Width, source.Height, frame), false, Flags(screen));
    }

    /// <summary>
    /// Fit: the whole picture in the middle over a blurred, darkened copy of it that fills the screen; Stretch: the whole
    /// picture pulled to the screen's size. Made at the display's size and handed over as a JPEG (nothing left to crop).
    /// </summary>
    private int SetComposed(ref global::Android.Graphics.Bitmap? bitmap, Twp.Core.Settings.WallpaperFit fit, WallpaperScreen screen, (int W, int H) frame)
    {
        var source = bitmap!;
        var (dw, dh) = frame;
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
            return SetScaled(ref bitmap, screen, frame);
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

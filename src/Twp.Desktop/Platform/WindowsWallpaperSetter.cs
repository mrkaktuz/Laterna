using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using SkiaSharp;
using Twp.Core.Abstractions;
using Twp.Core.Platform;
using Twp.Core.Settings;

namespace Twp.Desktop.Platform;

/// <summary>
/// The desktop wallpaper: SystemParametersInfo, the same image on every monitor. Windows 0.4.0: the ways of a mix
/// mean what they mean on a phone — "Fill" (Windows' own Fill: the middle, no bars), "Stretch" (Windows' Stretch), "Fit"
/// (the whole picture over a blurred copy of itself; Windows' own Fit would leave black bars, so the picture is made here
/// at the desktop frame and set as Fill). Windows' "Tile", "Center" and "Span" are "Fill" (as on a phone).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsWallpaperSetter : IWallpaperSetter
{
    private const uint SPI_SETDESKWALLPAPER = 0x0014;
    private const uint SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint param, string pvParam, uint winIni);

    /// <summary>One big decode at a time (a master copy and a "Fit" picture of 6000×3990 at once would double the memory).</summary>
    internal static readonly SemaphoreSlim DecodeGate = new(1, 1);

    /// <summary>The folder of the pictures made for "Fit" (a few kept; the rest deleted after a set).</summary>
    private readonly string? _readyDir;
    private (string Path, DateTime Written, long Size)? _lastSet;
    private (string Style, string Tile)? _lastStyle;
    /// <summary>The file Windows was last given (the original or the made one): <see cref="IsOurs"/> compares with it.</summary>
    private string? _lastGiven;

    /// <param name="readyDir">Where "Fit" pictures are made; null — "Fit" is set as Windows' Fill (tests).</param>
    public WindowsWallpaperSetter(string? readyDir = null) => _readyDir = readyDir;

    public WallpaperFit Fit { get; set; } = WallpaperFit.Fill;

    public bool SupportsFit => true;

    /// <summary>The way Windows is told: Fill / Stretch / Tile / Center as they are (0.4.1: Tile and Center too); "Fit" is made here and shown as Fill.</summary>
    internal static WallpaperFit Placement(WallpaperFit fit) => fit is WallpaperFit.Stretch or WallpaperFit.Tile ? fit : WallpaperFit.Fill; // Center: made here (the blur around)

    /// <summary>Registry values for a position (HKCU\Control Panel\Desktop: WallpaperStyle, TileWallpaper), as Windows 11 sets them.</summary>
    internal static (string Style, string Tile) StyleOf(WallpaperFit fit) => fit switch
    {
        WallpaperFit.Fit => ("6", "0"),
        WallpaperFit.Stretch => ("2", "0"),
        WallpaperFit.Tile => ("0", "1"),
        WallpaperFit.Center => ("0", "0"),
        WallpaperFit.Span => ("22", "0"),
        _ => ("10", "0"), // Fill
    };

    /// <summary>The lock screen too, unless a policy of this PC forbids changing it (then Laterna leaves it alone).</summary>
    public bool Supports(WallpaperScreen screen) => screen == WallpaperScreen.Home || _readyDir is not null && !WindowsLockScreen.PolicyBlocks();

    /// <summary>The file the lock screen was last given (Windows names it as the picture's origin).</summary>
    private string? _lastLock;

    /// <summary>
    /// The last refusal of the lock screen in a "like the desktop" change (the desktop's own change goes on; the
    /// screens record a refusal of the lock screen's own changes themselves). Cleared by the next lock screen change.
    /// </summary>
    public LockRefusal? LockFailure { get => Volatile.Read(ref _lockFailure); private set => Volatile.Write(ref _lockFailure, value); }
    private LockRefusal? _lockFailure;
    private int _lockGen;

    /// <summary>A refusal of the lock screen: when and why (an exception name and HRESULT).</summary>
    public sealed record LockRefusal(DateTimeOffset At, string Reason);

    /// <summary>The file Windows names as the lock screen picture's origin, read after each set and now and then (never on the caller's thread).</summary>
    private volatile string? _lockOrigin;
    private long _lockOriginReadAt = long.MinValue / 2;
    private int _lockOriginReading;

    /// <summary>The wallpaper Windows shows now (HKCU\Control Panel\Desktop\WallPaper).</summary>
    public string? CurrentPath()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        return key?.GetValue("WallPaper") as string is { Length: > 0 } p ? p : null;
    }

    /// <summary>The screen shows what Laterna gave it last (null — nothing given in this process yet, or not known).</summary>
    public bool? IsOurs(WallpaperScreen screen)
    {
        if (screen == WallpaperScreen.Lock)
        {
            if (_lastLock is not { } given) return null;
            if (Environment.TickCount64 - Interlocked.Read(ref _lockOriginReadAt) > 60_000) RefreshLockOrigin();
            return _lockOrigin is { } origin ? string.Equals(origin, given, StringComparison.OrdinalIgnoreCase) : null;
        }
        if (screen != WallpaperScreen.Home || _lastGiven is not { } home) return null;
        return string.Equals(CurrentPath(), home, StringComparison.OrdinalIgnoreCase);
    }

    public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default)
    {
        var source = Path.GetFullPath(imagePath);
        if (!File.Exists(source)) throw new FileNotFoundException("Wallpaper file not found.", source);
        var fit = Fit;
        return Task.Run(async () =>
        {
            if (screen is WallpaperScreen.Home or WallpaperScreen.Both)
            {
                var full = fit is WallpaperFit.Fit or WallpaperFit.Center && _readyDir is not null ? MakeReady(source, _readyDir, WindowsMonitors.Primary(), fit) ?? source : source;
                Give(full, StyleOf(Placement(fit)));
            }
            if (screen == WallpaperScreen.Lock) await SetLockAsync(source, fit, ct);
            else if (screen == WallpaperScreen.Both)
            {
                // "Like the desktop": the desktop has changed; a refused lock screen does not undo that.
                try { await SetLockAsync(source, fit, ct); }
                catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
                {
                    var refusal = new LockRefusal(DateTimeOffset.UtcNow, ex.HResult != 0 ? $"{ex.GetType().Name} 0x{ex.HResult:X8}" : ex.GetType().Name);
                    LockFailure = refusal;
                    Twp.Core.AppLog.Warn($"Lock screen not set ({refusal.Reason}); the desktop changed.");
                }
            }
        }, ct);
    }

    /// <summary>
    /// The lock screen — the picture made for the mix's way at the desktop frame (Windows fills the lock screen with
    /// it): "Fill" — the file itself, "Fit" and "Stretch" — made here. A policy of this PC → refused (not set).
    /// </summary>
    private async Task SetLockAsync(string source, WallpaperFit fit, CancellationToken ct)
    {
        if (_readyDir is null || WindowsLockScreen.PolicyBlocks()) throw new NotSupportedException("The lock screen cannot be changed on this PC.");
        // Always a JPEG made here (never the original from Telegram into the sign-in screen's decoder), at the main monitor.
        var file = MakeReady(source, _readyDir, WindowsMonitors.Primary(), fit is WallpaperFit.Fit or WallpaperFit.Stretch or WallpaperFit.Center ? fit : WallpaperFit.Fill)
            ?? throw new InvalidDataException("The lock screen picture could not be made.");
        // Right after a sleep Windows may time out on the lock screen: one more try after a short pause (a newer picture
        // meanwhile → that one goes instead).
        var gen = Interlocked.Increment(ref _lockGen);
        await Twp.Core.Platform.RetryOnce.RunAsync(() => WindowsLockScreen.SetAsync(file, ct),
            () => Volatile.Read(ref _lockGen) == gen, ct: ct).ConfigureAwait(false);
        if (Volatile.Read(ref _lockGen) != gen) return;
        _lastLock = Path.GetFullPath(file);
        _lockOrigin = _lastLock; // Windows names this file now (the spike); the background read only checks it
        LockFailure = null;
        RefreshLockOrigin();
        CleanReady(_readyDir, keep: _lastLock, also: _lastGiven);
    }

    /// <summary>Reads the lock screen picture's origin in the background (one read at a time; <see cref="IsOurs"/> uses the last one).</summary>
    private void RefreshLockOrigin()
    {
        if (Interlocked.Exchange(ref _lockOriginReading, 1) == 1) return;
        Interlocked.Exchange(ref _lockOriginReadAt, Environment.TickCount64);
        _ = Task.Run(async () =>
        {
            try { _lockOrigin = await WindowsLockScreen.OriginalFileAsync().WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Info($"Lock screen origin not read ({ex.GetType().Name})."); }
            finally { Volatile.Write(ref _lockOriginReading, 0); }
        });
    }

    private void Give(string full, (string Style, string Tile) style)
    {
        WindowsDesktopMode.ToPicture(); // 0.4.1: Laterna manages the background as "Picture"
        using (var key = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop", writable: true))
        {
            key.SetValue("WallpaperStyle", style.Style);
            key.SetValue("TileWallpaper", style.Tile);
        }
        // Windows skips re-reading the image when the path is the same as the current one (it keeps its cached
        // copy). If that file was deleted and written again (e.g. the cache was cleared), the desktop turns
        // black. Resetting the wallpaper first forces Windows to read the file.
        var stamp = (full, File.GetLastWriteTimeUtc(full), new FileInfo(full).Length);
        // The same goes for a new position of the same file: reset, so Windows lays it out again.
        if (string.Equals(CurrentPath(), full, StringComparison.OrdinalIgnoreCase) && (stamp != _lastSet || style != _lastStyle))
            SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, "", SPIF_SENDCHANGE);
        if (!SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, full, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        _lastSet = stamp;
        _lastStyle = style;
        _lastGiven = full;
        if (_readyDir is not null) CleanReady(_readyDir, keep: full, also: _lastLock);
    }

    /// <summary>
    /// "Fit": the picture at the frame, the whole of it in the middle over a blurred, darkened copy of it that covers the
    /// frame (<see cref="WallpaperLayout"/>). JPEG 95, a new file per picture and frame (Windows must read it afresh).
    /// Null when it cannot be made (the original is set as Fill then).
    /// </summary>
    internal static string? MakeReady(string source, string readyDir, (int W, int H) frame, WallpaperFit fit)
    {
        var stretch = fit == WallpaperFit.Stretch;
        var center = fit == WallpaperFit.Center;
        var fill = fit is not (WallpaperFit.Fit or WallpaperFit.Stretch or WallpaperFit.Center);
        var name = $"{(stretch ? "stretch" : center ? "center" : fill ? "fill" : "fit")}-{Path.GetFileNameWithoutExtension(source)}-{frame.W}x{frame.H}-{File.GetLastWriteTimeUtc(source).Ticks:x}.jpg";
        var ready = Path.Combine(readyDir, name);
        if (File.Exists(ready)) return ready;
        DecodeGate.Wait();
        try
        {
            Directory.CreateDirectory(readyDir);
            using var codec = SKCodec.Create(source);
            if (codec is null) return null;
            using var raw = SKBitmap.Decode(codec);
            if (raw is null) return null;
            var origin = codec.EncodedOrigin;
            var quarter = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
            using var turned = WindowsMasterCopy.Upright(raw, origin, quarter ? raw.Height : raw.Width, quarter ? raw.Width : raw.Height);
            var picture = turned ?? raw;
            using var target = new SKBitmap(new SKImageInfo(frame.W, frame.H, SKColorType.Rgba8888, SKAlphaType.Opaque));
            using (var canvas = new SKCanvas(target))
            {
                canvas.Clear(SKColors.Black);
                var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);
                using var image = SKImage.FromBitmap(picture);
                if (stretch) canvas.DrawImage(image, SKRect.Create(0, 0, picture.Width, picture.Height), SKRect.Create(0, 0, frame.W, frame.H), sampling);
                else if (fill)
                {
                    var c = WallpaperLayout.FillCrop(picture.Width, picture.Height, frame.W, frame.H);
                    canvas.DrawImage(image, SKRect.Create(c.X, c.Y, c.Width, c.Height), SKRect.Create(0, 0, frame.W, frame.H), sampling);
                }
                else
                {
                    // The copy behind: "Fill" of the picture, blurred and a little darker.
                    var crop = WallpaperLayout.FillCrop(picture.Width, picture.Height, frame.W, frame.H);
                    using (var behind = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(Blur(frame), Blur(frame)), ColorFilter = SKColorFilter.CreateBlendMode(new SKColor(0, 0, 0, 90), SKBlendMode.SrcOver) })
                        canvas.DrawImage(image, SKRect.Create(crop.X, crop.Y, crop.Width, crop.Height), SKRect.Create(0, 0, frame.W, frame.H), sampling, behind);
                    // "Fit": the whole picture; "Center" (0.4.1): at its own size, cut past the frame's edges.
                    var r = center ? WallpaperLayout.CenterRect(picture.Width, picture.Height, frame.W, frame.H)
                        : WallpaperLayout.FitRect(picture.Width, picture.Height, frame.W, frame.H);
                    canvas.DrawImage(image, SKRect.Create(r.X, r.Y, r.Width, r.Height), sampling);
                }
            }
            var part = ready + ".part";
            using (var fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                if (!target.Encode(fs, SKEncodedImageFormat.Jpeg, WindowsMasterCopy.LossyQuality)) return null;
            File.Move(part, ready, overwrite: true);
            return ready;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException or ArgumentException)
        {
            Twp.Core.AppLog.Info($"Wallpaper {fit} not made ({ex.GetType().Name}); set as Fill.");
            return null;
        }
        finally { DecodeGate.Release(); }
    }

    /// <summary>The blur of the copy behind: about 2 % of the frame's longer side (as strong on 4K as on Full HD).</summary>
    private static float Blur((int W, int H) frame) => Math.Max(frame.W, frame.H) / 50f;

    /// <summary>Made "Fit" pictures other than the one shown now (and the last few: a "Back" finds them) are deleted.</summary>
    private static void CleanReady(string readyDir, string keep, string? also)
    {
        try
        {
            var old = new DirectoryInfo(readyDir).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).Skip(3)
                .Where(f => !string.Equals(f.FullName, keep, StringComparison.OrdinalIgnoreCase) && !string.Equals(f.FullName, also, StringComparison.OrdinalIgnoreCase));
            foreach (var f in old) f.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Twp.Core.AppLog.Info($"Old Fit pictures not deleted ({ex.GetType().Name})."); }
    }
}

using System.Runtime.Versioning;
using SkiaSharp;
using Twp.Core.Engine;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.0: the master copy of an original — scaled down to cover <see cref="Need"/> in "Fill" (no pixel a
/// monitor can show is lost), upright as the original looks (the EXIF turn applied), in the same format: JPEG 95, PNG,
/// WebP (lossy 95, or lossless when the original is) — the phone's rule (AndroidMasterCopy). Not bigger than needed, a
/// file whose content is not what its name says, an animated picture → the original stays as it is (Written = false).
/// A file that cannot be decoded, or not enough memory → null (the original stays; the engine records it).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsMasterCopy
{
    internal const int LossyQuality = 95;

    /// <summary>
    /// The size masters cover: a square of the desktop frame's longer side. The engine keeps a master's need upright
    /// (a phone's rule), so a square is what covers a landscape desktop for every picture — a tall picture on a wide
    /// monitor too (a portrait need would make it too narrow). Bigger than the exact need for wide pictures, never smaller.
    /// </summary>
    public static (int W, int H) Need()
    {
        var (w, h) = WindowsMonitors.Frame();
        return Twp.Core.Platform.ScreenClass.MasterNeed(w, h, tablet: true);
    }

    public static MasterResult? Make(string path, string part, (int W, int H) need)
    {
        try { return MakeOrThrow(path, part, need); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Twp.Core.AppLog.Info($"Master copy not made ({ex.GetType().Name}); the original stays.");
            return null;
        }
    }

    private static MasterResult? MakeOrThrow(string path, string part, (int W, int H) need)
    {
        using var codec = SKCodec.Create(path);
        if (codec is null) return null;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        // The format by the content, not by the name (a PNG with transparency named .jpg must not become a JPEG).
        var webp = ext == ".webp" ? WebpKind(path) : WebpFile.None;
        SKEncodedImageFormat? format = (ext, codec.EncodedFormat) switch
        {
            (".jpg" or ".jpeg", SKEncodedImageFormat.Jpeg) => SKEncodedImageFormat.Jpeg,
            (".png", SKEncodedImageFormat.Png) when codec.FrameCount <= 1 => SKEncodedImageFormat.Png,
            (".webp", SKEncodedImageFormat.Webp) when codec.FrameCount <= 1 && webp is WebpFile.Lossy or WebpFile.Lossless => SKEncodedImageFormat.Webp,
            _ => null, // animated, unknown, or content not matching the name
        };
        var origin = codec.EncodedOrigin;
        var quarter = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int rw = codec.Info.Width, rh = codec.Info.Height;
        // The size as it looks (a quarter turn swaps the sides).
        var (w, h) = quarter ? (rh, rw) : (rw, rh);
        if (w <= 0 || h <= 0) return null;
        var scale = Math.Max((double)need.W / w, (double)need.H / h);
        if (format is null || scale >= 1) return new MasterResult(false, w, h);
        var tw = Math.Max(1, (int)Math.Ceiling(w * scale));
        var th = Math.Max(1, (int)Math.Ceiling(h * scale));
        var (trw, trh) = quarter ? (th, tw) : (tw, th); // the target in the file's own orientation

        WindowsWallpaperSetter.DecodeGate.Wait();
        try
        {
            // A JPEG decodes straight to 1/2, 1/4 or 1/8 when that is still at least the target (a 6000×4000 one is not unpacked whole).
            var scaled = codec.GetScaledDimensions((float)Math.Max((double)trw / rw, (double)trh / rh));
            if (scaled.Width < trw || scaled.Height < trh) scaled = codec.Info.Size;
            var info = new SKImageInfo(scaled.Width, scaled.Height, SKColorType.Rgba8888, codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
            using var decoded = new SKBitmap(info);
            var result = codec.GetPixels(info, decoded.GetPixels());
            if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) return null;
            using var resized = decoded.Resize(new SKImageInfo(trw, trh, info.ColorType, info.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell));
            if (resized is null) return null;
            using var turned = Upright(resized, origin, tw, th);
            var upright = turned ?? resized;
            using (var fs = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var ok = format == SKEncodedImageFormat.Webp
                    ? upright.PeekPixels().Encode(fs, new SKWebpEncoderOptions(webp == WebpFile.Lossless ? SKWebpEncoderCompression.Lossless : SKWebpEncoderCompression.Lossy,
                        webp == WebpFile.Lossless ? 100 : LossyQuality))
                    : upright.Encode(fs, format.Value, format == SKEncodedImageFormat.Jpeg ? LossyQuality : 100);
                if (!ok) return null;
            }
            return new MasterResult(true, tw, th);
        }
        catch (OutOfMemoryException) { return null; }
        finally { WindowsWallpaperSetter.DecodeGate.Release(); }
    }

    /// <summary>The picture turned as its EXIF says (a new bitmap of the looking size); null when it needs no turn (no copy).</summary>
    internal static SKBitmap? Upright(SKBitmap source, SKEncodedOrigin origin, int width, int height)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return null;
        var target = new SKBitmap(new SKImageInfo(width, height, source.ColorType, source.AlphaType));
        using var canvas = new SKCanvas(target);
        canvas.SetMatrix(OriginMatrix(origin, source.Width, source.Height));
        canvas.DrawBitmap(source, 0, 0);
        return target;
    }

    /// <summary>The matrix that draws a bitmap stored with this EXIF origin upright.</summary>
    internal static SKMatrix OriginMatrix(SKEncodedOrigin origin, int w, int h) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),     // mirrored
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1), // 180°
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),   // 180° mirrored
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),       // 90° mirrored (transpose)
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),     // 90° clockwise
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1), // 270° mirrored (transverse)
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),   // 270° clockwise
        _ => SKMatrix.Identity,
    };

    internal enum WebpFile { None, Lossy, Lossless, Animated }

    /// <summary>RIFF/WEBP: VP8 (lossy), VP8L (lossless), VP8X with the animation flag (kept as it is) — as on a phone.</summary>
    internal static WebpFile WebpKind(string path)
    {
        try
        {
            Span<byte> head = stackalloc byte[21];
            using var fs = File.OpenRead(path);
            if (fs.Read(head) < 21 || head[0] != 'R' || head[8] != 'W' || head[12] != 'V' || head[13] != 'P' || head[14] != '8') return WebpFile.None;
            return head[15] switch
            {
                (byte)' ' => WebpFile.Lossy,
                (byte)'L' => WebpFile.Lossless,
                (byte)'X' => (head[20] & 0x02) != 0 ? WebpFile.Animated : ExtendedKind(fs),
                _ => WebpFile.None,
            };
        }
        catch (IOException) { return WebpFile.None; }
    }

    private static WebpFile ExtendedKind(FileStream fs)
    {
        Span<byte> chunk = stackalloc byte[8];
        long at = 12;
        for (var i = 0; i < 16 && at + 8 <= fs.Length; i++)
        {
            fs.Position = at;
            if (fs.Read(chunk) < 8) break;
            var size = chunk[4] | chunk[5] << 8 | chunk[6] << 16 | chunk[7] << 24;
            if (chunk[0] == 'V' && chunk[1] == 'P' && chunk[2] == '8') return chunk[3] == 'L' ? WebpFile.Lossless : chunk[3] == ' ' ? WebpFile.Lossy : WebpFile.None;
            if (size < 0) break;
            at += 8 + size + (size & 1);
        }
        return WebpFile.None;
    }
}

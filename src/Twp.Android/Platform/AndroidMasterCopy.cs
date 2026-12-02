using Android.Graphics;
using Twp.Core.Engine;

namespace Twp.Android.Platform;

/// <summary>
/// 0.3.1 (RC14 В7): the master copy of an original — scaled down to cover the screen in "Fill" (no pixel the screen
/// can show is lost), upright as the original looks, in the same format: JPEG 100, PNG (transparency kept), WebP
/// (lossy 100, or lossless when the original is). Not bigger than needed, a file whose content is not what its name
/// says, an animated WebP, or not enough memory → the original stays as it is.
/// Review: decoded by ImageDecoder straight to the copy's size (a 6000×4000 JPEG is not unpacked whole), one at a
/// time with the player's own big decodes (<see cref="AndroidWallpaperSetter.DecodeGate"/>). The EXIF turn is read
/// only to know the picture's sides as it looks; ImageDecoder turns the pixels itself.
/// </summary>
internal static class AndroidMasterCopy
{
    public static MasterResult? Make(string path, string part, (int W, int H) need)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0) return null;
        // Review: the format by the content, not by the name (a PNG with transparency named .jpg must not become a JPEG).
        var mime = bounds.OutMimeType ?? "";
        var webp = ext == ".webp" ? WebpKind(path) : WebpFile.None;
        Bitmap.CompressFormat? format = (ext, mime) switch
        {
            (".jpg", "image/jpeg") => Bitmap.CompressFormat.Jpeg,
            (".png", "image/png") => Bitmap.CompressFormat.Png,
            (".webp", "image/webp") when webp == WebpFile.Lossless => Bitmap.CompressFormat.WebpLossless,
            (".webp", "image/webp") when webp == WebpFile.Lossy => Bitmap.CompressFormat.WebpLossy,
            _ => null, // animated WebP, unknown, or content not matching the name
        };
        var turn = Turn(path, ext);
        var quarter = turn.Degrees is 90 or 270;
        // The size as it looks (a quarter turn swaps the sides).
        var (w, h) = quarter ? (bounds.OutHeight, bounds.OutWidth) : (bounds.OutWidth, bounds.OutHeight);
        var scale = Math.Max((double)need.W / w, (double)need.H / h);
        if (format is null || scale >= 1) return new MasterResult(false, w, h);
        var tw = Math.Max(1, (int)Math.Ceiling(w * scale));
        var th = Math.Max(1, (int)Math.Ceiling(h * scale));

        AndroidWallpaperSetter.DecodeGate.Wait();
        Bitmap? decoded = null, made = null;
        try
        {
            var header = new Header(tw, th);
            try { decoded = ImageDecoder.DecodeBitmap(ImageDecoder.CreateSource(new Java.IO.File(path)), header); }
            catch (Java.Lang.OutOfMemoryError) { return null; } // the original stays (recorded as such before the work)
            catch (Java.IO.IOException) { return null; }
            if (decoded is null) return null;
            // ImageDecoder applies the EXIF turn itself (review: no turn of our own, else a square picture turned twice).
            made = decoded;
            using (var fs = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                if (!made.Compress(format, Quality(format), fs)) return null;
            return new MasterResult(true, made.Width, made.Height);
        }
        finally
        {
            if (made is not null && !ReferenceEquals(made, decoded)) { made.Recycle(); made.Dispose(); }
            decoded?.Recycle();
            decoded?.Dispose();
            AndroidWallpaperSetter.DecodeGate.Release();
        }
    }

    /// <summary>Asks ImageDecoder for the copy's size (as the picture looks: the decoder has applied its EXIF turn), in software memory (to be compressed).</summary>
    private sealed class Header(int tw, int th) : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
    {
        public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source)
        {
            decoder.SetTargetSize(tw, th);
            decoder.Allocator = ImageDecoderAllocator.Software;
        }
    }

    /// <summary>
    /// 0.3.2 (owner's decision on 0.3.1-dev, п. 34): JPEG and lossy WebP at 95 (100 made a master about three times the
    /// size with no difference on a phone's screen); PNG and lossless WebP have no quality (lossless as they are).
    /// </summary>
    internal const int LossyQuality = 95;

    private static int Quality(Bitmap.CompressFormat format) =>
        format == Bitmap.CompressFormat.Jpeg || format == Bitmap.CompressFormat.WebpLossy ? LossyQuality : 100;

    private enum WebpFile { None, Lossy, Lossless, Animated }

    /// <summary>RIFF/WEBP: VP8 (lossy), VP8L (lossless), VP8X with the animation flag (kept as it is).</summary>
    private static WebpFile WebpKind(string path)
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

    /// <summary>An extended WebP (VP8X) holds its picture in a VP8 or a VP8L chunk: walk the chunks after the header.</summary>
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

    /// <summary>The EXIF turn of a JPEG/WebP (the others have none): degrees clockwise and a mirror.</summary>
    private static (int Degrees, bool Flip) Turn(string path, string ext)
    {
        if (ext is not (".jpg" or ".webp")) return (0, false);
        try
        {
            var exif = new global::Android.Media.ExifInterface(path);
            return exif.GetAttributeInt(global::Android.Media.ExifInterface.TagOrientation, 1) switch
            {
                2 => (0, true),
                3 => (180, false),
                4 => (180, true),
                5 => (90, true),
                6 => (90, false),
                7 => (270, true),
                8 => (270, false),
                _ => (0, false),
            };
        }
        catch (Exception ex) when (ex is Java.IO.IOException or IOException) { return (0, false); }
    }
}

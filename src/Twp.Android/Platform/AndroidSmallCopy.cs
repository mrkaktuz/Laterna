namespace Twp.Android.Platform;

/// <summary>
/// rc.13 (review): the player's small copy made by BitmapFactory with inSampleSize — a 3768×8192 PNG is decoded at
/// 1/4–1/8 of its pixels, never unpacked to its full size (Avalonia's decoder unpacks PNGs in full). A picture with
/// transparency stays a PNG, the rest is a JPEG 90.
/// </summary>
internal static class AndroidSmallCopy
{
    public static (byte[] Data, bool Png)? Encode(string original, int width)
    {
        var bounds = new global::Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
        global::Android.Graphics.BitmapFactory.DecodeFile(original, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0) return null;
        var sample = 1;
        while (sample < 64 && bounds.OutWidth / (sample * 2) >= width) sample *= 2; // still at least as wide as the copy
        var decoded = global::Android.Graphics.BitmapFactory.DecodeFile(original, new global::Android.Graphics.BitmapFactory.Options { InSampleSize = sample });
        if (decoded is null) return null;
        global::Android.Graphics.Bitmap? scaled = null;
        try
        {
            var bitmap = decoded;
            if (decoded.Width > width)
            {
                scaled = global::Android.Graphics.Bitmap.CreateScaledBitmap(decoded, width, Math.Max(1, (int)Math.Round((double)decoded.Height * width / decoded.Width)), true)!;
                bitmap = scaled;
            }
            var png = AndroidWallpaperSetter.HasTransparency(bitmap); // an opaque RGBA PNG becomes a JPEG (review)
            using var ms = new MemoryStream();
            if (!bitmap.Compress(png ? global::Android.Graphics.Bitmap.CompressFormat.Png! : global::Android.Graphics.Bitmap.CompressFormat.Jpeg!, png ? 100 : 90, ms)) return null;
            return (ms.ToArray(), png);
        }
        finally
        {
            if (scaled is not null && !ReferenceEquals(scaled, decoded)) { scaled.Recycle(); scaled.Dispose(); }
            decoded.Recycle();
            decoded.Dispose();
        }
    }
}

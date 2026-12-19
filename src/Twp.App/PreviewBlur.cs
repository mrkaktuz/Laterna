using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Twp.Core;
using Twp.Core.Engine;

namespace Twp.App;

/// <summary>
/// 0.4.2: a tile's stand-in — Telegram's tiny inline preview of the picture, blurred once (a box blur, 3 passes of
/// radius 2 in the preview's own pixels, the edges held) and kept for the tiles that come back; drawn stretched under
/// the thumbnail until it comes. No preview — null (the tile keeps its plain background).
/// </summary>
public static class PreviewBlur
{
    private const int Keep = 800; // ≈ 40×40 BGRA each: ~5 MB at most
    private static readonly object Gate = new();
    private static readonly Dictionary<string, LinkedListNode<(string Key, Bitmap Bitmap)>> Map = [];
    private static readonly LinkedList<(string Key, Bitmap Bitmap)> Order = new();

    /// <summary>The blurred preview of <paramref name="image"/>, made once; null when there is none or it cannot be read.</summary>
    public static Bitmap? For(WallpaperEngine engine, ChannelImage image)
    {
        if (image.HasOriginal && !image.OriginalLikePhoto) return null; // 0.4.7: the post's preview is another picture (a framed preview)
        lock (Gate)
            if (Map.TryGetValue(image.Key, out var hit)) { Order.Remove(hit); Order.AddFirst(hit); return hit.Value.Bitmap; }
        if (engine.PreviewOf(image) is not { } jpeg || Make(jpeg) is not { } made) return null;
        lock (Gate)
        {
            if (Map.TryGetValue(image.Key, out var raced)) { made.Dispose(); return raced.Value.Bitmap; }
            Map[image.Key] = Order.AddFirst((image.Key, made));
            // The oldest go; a bitmap still drawn by a tile stays valid until it is collected (never disposed here).
            while (Map.Count > Keep) { Map.Remove(Order.Last!.Value.Key); Order.RemoveLast(); }
        }
        return made;
    }

    /// <summary>Tests: how many are kept.</summary>
    internal static int KeptForTests { get { lock (Gate) return Map.Count; } }

    internal static Bitmap? Make(byte[] jpeg)
    {
        try
        {
            using var decoded = new Bitmap(new MemoryStream(jpeg));
            var size = decoded.PixelSize;
            if (size.Width is <= 0 or > 256 || size.Height is <= 0 or > 256) return null;
            var w = size.Width;
            var h = size.Height;
            var px = new byte[w * h * 4];
            var made = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var fb = made.Lock())
            {
                if (fb.RowBytes != w * 4) { made.Dispose(); return null; } // packed rows only (the preview's tiny sizes are)
                decoded.CopyPixels(fb);
                System.Runtime.InteropServices.Marshal.Copy(fb.Address, px, 0, px.Length);
                var tmp = new byte[px.Length];
                for (var pass = 0; pass < 3; pass++)
                {
                    Box(px, tmp, w, h, horizontal: true);
                    Box(tmp, px, w, h, horizontal: false);
                }
                System.Runtime.InteropServices.Marshal.Copy(px, 0, fb.Address, px.Length);
            }
            return made;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Debug($"Preview not drawn ({ex.GetType().Name}).");
            return null;
        }
    }

    /// <summary>One box pass of radius 2 along a row or a column, the edges held (clamped).</summary>
    private static void Box(byte[] from, byte[] to, int w, int h, bool horizontal)
    {
        const int r = 2;
        var n = horizontal ? w : h;
        var lines = horizontal ? h : w;
        for (var line = 0; line < lines; line++)
            for (var i = 0; i < n; i++)
                for (var c = 0; c < 4; c++)
                {
                    var sum = 0;
                    for (var k = -r; k <= r; k++)
                    {
                        var j = Math.Clamp(i + k, 0, n - 1);
                        sum += from[(horizontal ? line * w + j : j * w + line) * 4 + c];
                    }
                    to[(horizontal ? line * w + i : i * w + line) * 4 + c] = (byte)(sum / (2 * r + 1));
                }
    }
}

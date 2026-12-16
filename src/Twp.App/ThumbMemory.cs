using Avalonia.Media.Imaging;

namespace Twp.App;

/// <summary>
/// 0.4.2: decoded thumbnails of tiles that left the screen, kept for when they come back (scrolling back, a resize, the
/// tab again): shown at once, without a request or a fade. One owner at a time — a tile takes its bitmap out and gives it
/// back when it leaves; the oldest go (disposed) above <see cref="LimitBytes"/>; all of them when nobody looks (the
/// window hidden to the tray, the phone's app in the background). UI thread (locked anyway).
/// </summary>
public static class ThumbMemory
{
    /// <summary>The phone's limit (≈ 60 tiles of 400 px).</summary>
    public const long PhoneBytes = 24L * 1024 * 1024;
    /// <summary>Windows' limit (≈ 160 tiles of 400 px).</summary>
    public const long DesktopBytes = 64L * 1024 * 1024;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, LinkedListNode<(string Key, Bitmap Bitmap, long Bytes)>> Map = new(StringComparer.Ordinal);
    private static readonly LinkedList<(string Key, Bitmap Bitmap, long Bytes)> Order = new();
    private static long _bytes;
    private static long _limit = PhoneBytes;

    /// <summary>At most this many bytes of pixels are kept.</summary>
    public static long LimitBytes
    {
        get { lock (Gate) return _limit; }
        set { lock (Gate) { _limit = Math.Max(0, value); Trim(); } }
    }

    /// <summary>The kept bitmap of a picture, taken out (the caller owns it now); null when none is kept.</summary>
    public static Bitmap? Take(string key)
    {
        lock (Gate)
        {
            if (!Map.Remove(key, out var node)) return null;
            Order.Remove(node);
            _bytes -= node.Value.Bytes;
            return node.Value.Bitmap;
        }
    }

    /// <summary>A tile leaves: its bitmap is kept (or disposed, when one is kept already or it is larger than the limit).</summary>
    public static void Give(string key, Bitmap bitmap)
    {
        var bytes = (long)bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4;
        lock (Gate)
        {
            if (Map.ContainsKey(key) || bytes > _limit) { bitmap.Dispose(); return; }
            Map[key] = Order.AddFirst((key, bitmap, bytes));
            _bytes += bytes;
            Trim();
        }
    }

    private static void Trim()
    {
        while (_bytes > _limit && Order.Last is { } last)
        {
            Order.RemoveLast();
            Map.Remove(last.Value.Key);
            _bytes -= last.Value.Bytes;
            last.Value.Bitmap.Dispose();
        }
    }

    /// <summary>Tests: what is kept.</summary>
    internal static (int Count, long Bytes) KeptForTests { get { lock (Gate) return (Map.Count, _bytes); } }

    static ThumbMemory() => AppForeground.Changed += on => { if (!on) Clear(); }; // the phone's app left the screen

    /// <summary>Everything goes (the window hidden to the tray, the app in the background; tests).</summary>
    public static void Clear()
    {
        lock (Gate)
        {
            foreach (var (_, b, _) in Order) b.Dispose();
            Order.Clear();
            Map.Clear();
            _bytes = 0;
        }
    }
}

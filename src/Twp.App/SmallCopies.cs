using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Twp.Core;
using Twp.Core.Engine;

namespace Twp.App;

/// <summary>
/// rc.13 (a slow phone: a 3768×8192 PNG was decoded in full up to four times for one change — the current thumbnail, the
/// side ones, the blurred background): a small copy of each original, made once, off the UI thread, one at a time, in
/// the cache's derived\ folder (it goes with its original). The player decodes only these.
/// </summary>
public static class SmallCopies
{
    /// <summary>Wide enough for the largest picture of the player (216 × 2).</summary>
    public const int Width = 480;

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly ConcurrentDictionary<string, Lazy<Task<string?>>> Running = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, byte> Failed = new(StringComparer.Ordinal);
    private static int _urgent;

    /// <summary>Tests: how many originals were decoded here (each one at most once while its copy stays).</summary>
    internal static int OriginalDecodes;

    /// <summary>Tests: decodes running at the same time, at most (1).</summary>
    internal static int MostAtOnce;
    private static int _now;

    /// <summary>
    /// The platform's way of making the copy (Android: BitmapFactory with inSampleSize — a PNG is not unpacked to its
    /// full size): the encoded bytes and whether they are a PNG (a picture with transparency keeps it). Null: the
    /// portable way (Avalonia).
    /// </summary>
    public static Func<string, int, (byte[] Data, bool Png)?>? PlatformEncode { get; set; }

    /// <summary>0.3.0: a picture's colour label, decided from its small copy (the engine keeps it).</summary>
    public static Action<string, ColorInfo>? Classified { get; set; }

    /// <summary>0.3.0: whether a picture still needs its label (a copy made before labels existed).</summary>
    public static Func<string, bool>? NeedsColor { get; set; }

    /// <summary>The label from the small copy: decoded 48 wide (a few thousand pixels), never from the original.</summary>
    internal static ColorInfo ClassifyFile(string smallCopy)
    {
        using var fs = File.OpenRead(smallCopy);
        return Classify(fs);
    }

    /// <summary>The label from a post's inline thumbnail (a tiny JPEG); null when it cannot be decoded.</summary>
    public static ColorInfo? ClassifyBytes(byte[] jpeg)
    {
        try
        {
            using var ms = new MemoryStream(jpeg, writable: false);
            return Classify(ms);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Inline thumbnail not decoded ({ex.GetType().Name})."); return null; }
    }

    private static ColorInfo Classify(Stream fs)
    {
        using var bitmap = Bitmap.DecodeToWidth(fs, 48, BitmapInterpolationMode.LowQuality);
        var w = bitmap.PixelSize.Width;
        var h = bitmap.PixelSize.Height;
        var px = new uint[w * h];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(px, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { bitmap.CopyPixels(new Avalonia.PixelRect(0, 0, w, h), handle.AddrOfPinnedObject(), px.Length * 4, w * 4); }
        finally { handle.Free(); }
        // Bgra8888 read as little-endian words is 0xAARRGGBB; an Rgba one has red and blue the other way round.
        if (bitmap.Format is { } f && f == Avalonia.Platform.PixelFormat.Rgba8888)
            for (var i = 0; i < px.Length; i++) { var p = px[i]; px[i] = (p & 0xFF00FF00) | (p & 0xFF) << 16 | (p >> 16) & 0xFF; }
        return ColorClassifier.Classify(px);
    }

    private static void Label(string original, string smallCopy)
    {
        if (Classified is not { } classified) return;
        try { classified(original, ClassifyFile(smallCopy)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Colour not decided ({ex.GetType().Name})."); }
    }

    /// <summary>The small copy of an original, if it is made already.</summary>
    public static string? Ready(string original)
    {
        foreach (var tag in new[] { "small.jpg", "small.png" })
            if (ImageCache.DerivedFor(original, tag) is { } p && File.Exists(p)) return p;
        return null;
    }

    /// <summary>
    /// The file to decode for a picture of the player: its small copy (made now if missing — the one decode of the
    /// original, shared by everyone who asks meanwhile, ahead of the background sweep); the original itself only when no
    /// copy can be made there.
    /// </summary>
    public static async Task<string> SourceAsync(string original)
    {
        if (Ready(original) is { } ready) return ready;
        Interlocked.Increment(ref _urgent);
        try { return await EnsureAsync(original).ConfigureAwait(false) ?? original; }
        finally { Interlocked.Decrement(ref _urgent); }
    }

    /// <summary>Makes the small copy unless it is there; one task per original, one decode at a time overall, one try a session.</summary>
    public static Task<string?> EnsureAsync(string original)
    {
        if (Ready(original) is { } ready) return Task.FromResult<string?>(ready);
        if (Failed.ContainsKey(original)) return Task.FromResult<string?>(null);
        return Running.GetOrAdd(original, o => new Lazy<Task<string?>>(() => Task.Run(() => MakeAsync(o)).ContinueWith(t =>
        {
            Running.TryRemove(o, out _);
            var made = t.IsCompletedSuccessfully ? t.Result : null;
            if (made is null) Failed.TryAdd(o, 0);
            return made;
        }, TaskScheduler.Default))).Value;
    }

    private static async Task<string?> MakeAsync(string original)
    {
        if (ImageCache.DerivedFor(original, "small.jpg") is null) return null; // not a cache file: decoded as it is
        await Gate.WaitAsync().ConfigureAwait(false);
        string? tmp = null;
        try
        {
            if (Ready(original) is { } ready) return ready;
            if (!File.Exists(original)) return null;
            var now = Interlocked.Increment(ref _now);
            InterlockedMax(ref MostAtOnce, now);
            byte[] data;
            bool png;
            try
            {
                Interlocked.Increment(ref OriginalDecodes);
                (data, png) = PlatformEncode?.Invoke(original, Width) ?? Portable(original);
            }
            finally { Interlocked.Decrement(ref _now); }
            var target = ImageCache.DerivedFor(original, png ? "small.png" : "small.jpg")!;
            var dir = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint) || dir.LinkTarget is not null) return null; // never write through a link
            tmp = $"{target}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(tmp, data).ConfigureAwait(false);
            File.Move(tmp, target, overwrite: true);
            tmp = null;
            // 0.3.0: the colour label with it: the small copy is the better picture, it decides over the inline thumbnail's.
            Label(original, target);
            return target;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Small copy not made ({ex.GetType().Name}).");
            return null;
        }
        finally
        {
            if (tmp is not null) try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Gate.Release();
        }
    }

    /// <summary>The portable way: Avalonia decodes at <see cref="Width"/>; a PNG original stays a PNG (its transparency).</summary>
    private static (byte[] Data, bool Png) Portable(string original)
    {
        using var bitmap = Decode(original);
        var png = string.Equals(Path.GetExtension(original), ".png", StringComparison.OrdinalIgnoreCase);
        using var ms = new MemoryStream();
        if (png) bitmap.Save(ms, new PngBitmapEncoderOptions());
        else bitmap.Save(ms, new JpegBitmapEncoderOptions { Quality = 90 }); // a JPEG decodes fast and is small
        return (ms.ToArray(), png);
    }

    /// <summary>The original decoded at <see cref="Width"/> (tests may slow it down).</summary>
    internal static Func<string, Bitmap> Decode { get; set; } = path =>
    {
        using var fs = File.OpenRead(path);
        return Bitmap.DecodeToWidth(fs, Width, BitmapInterpolationMode.MediumQuality);
    };

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen) { }
    }

    /// <summary>
    /// While the player is open and on screen: the small copies of the pictures in the mix that have none yet, one at a
    /// time, after what the player asks for itself (its current, next, previous), until cancelled or the app leaves the
    /// screen (then it ends; the player starts it again).
    /// </summary>
    public static async Task SweepAsync(IEnumerable<string> originals, CancellationToken ct)
    {
        foreach (var o in originals)
        {
            if (ct.IsCancellationRequested || !AppForeground.IsOn) return;
            if (Failed.ContainsKey(o)) continue;
            if (Ready(o) is { } made)
            {
                if (NeedsColor?.Invoke(o) == true) { await Task.Run(() => Label(o, made)).ConfigureAwait(false); }
                continue;
            }
            while (Volatile.Read(ref _urgent) > 0) // the player's own pictures first
                try { await Task.Delay(50, ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
            await EnsureAsync(o).ConfigureAwait(false);
            try { await Task.Delay(50, ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; } // the phone stays responsive
        }
    }
}

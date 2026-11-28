using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Twp.App;

/// <summary>
/// Small previews of the next wallpaper (stage 2, "Next" tooltip): decoded at most 400 px wide, off the UI thread,
/// once per image (the last one is kept).
/// </summary>
public sealed class NextPreview
{
    public const int MaxWidth = 400;

    /// <summary>Larger images get no preview: PNG/BMP are decoded in full before scaling (a 1 KB "bomb" can claim 20k×20k).</summary>
    public const long MaxPixels = 40_000_000;

    private string? _key;
    private Task<Bitmap?>? _task;

    /// <summary>Called on the decoding thread (tests check it is not the UI thread).</summary>
    internal static Action? OnDecode;

    /// <summary>Why the last preview was not made (tests).</summary>
    internal static string? LastFailure;

    /// <summary>
    /// The preview of <paramref name="key"/> (the cached file at <paramref name="path"/>), started once. This class owns
    /// the bitmaps: the one of the previous key is disposed here, so the caller must stop showing it first.
    /// </summary>
    public Task<Bitmap?> For(string key, string path)
    {
        if (_key == key && _task is not null) return _task;
        Forget();
        _key = key;
        _task = Maker(path);
        return _task;
    }

    /// <summary>
    /// How previews are made: on a worker thread in the app. Headless tests replace it with a decode on the session's
    /// thread, because there the image platform is only reachable from that thread.
    /// </summary>
    internal static Func<string, Task<Bitmap?>> Maker = MakeAsync;

    /// <summary>Drops the kept preview and disposes its bitmap (now, or when a running decode ends).</summary>
    public void Forget()
    {
        var old = _task;
        _key = null;
        _task = null;
        old?.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result?.Dispose(); }, TaskScheduler.Default);
    }

    /// <summary>Decodes the image at most <see cref="MaxWidth"/> px wide on a worker thread; null if it cannot be read.</summary>
    public static Task<Bitmap?> MakeAsync(string path) => Task.Run(() =>
    {
        OnDecode?.Invoke();
        return Decode(path);
    });

    /// <summary>
    /// Stage 2 gallery: an image decoded at most <c>maxSide</c> px on its long side, off the UI thread (thumbnails,
    /// the zoomed original). Headless tests replace it, as <see cref="Maker"/>.
    /// </summary>
    internal static Func<string, int, Task<Bitmap?>> SizedMaker = (path, maxSide) => Task.Run(() => Decode(path, maxSide));

    /// <summary>The decoding itself (synchronous): null when the image is too large, unreadable or not an image.</summary>
    internal static Bitmap? Decode(string path) => Decode(path, MaxWidth);

    internal static Bitmap? Decode(string path, int maxSide)
    {
        try
        {
            // The header first: the size decides whether to decode at all and which side to limit.
            if (!Twp.Core.ImageHeader.TryReadSize(path, out var w, out var h) || w <= 0 || h <= 0 || (long)w * h > MaxPixels)
            {
                LastFailure = $"header {w}x{h}";
                return null;
            }
            using var s = File.OpenRead(path);
            return h > w
                ? (Bitmap?)Bitmap.DecodeToHeight(s, Math.Min(h, maxSide), BitmapInterpolationMode.MediumQuality)
                : Bitmap.DecodeToWidth(s, Math.Min(w, maxSide), BitmapInterpolationMode.MediumQuality);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) // Skia reports "Unable to allocate pixels" as Exception
        {
            LastFailure = $"{ex.GetType().Name}: {ex.Message}";
            Twp.Core.AppLog.Warn($"Preview not made ({ex.GetType().Name}).");
            return null;
        }
    }

    /// <summary>"Next: first line of the caption" (≤ 60 characters) or "@channel, post N" when the post has no caption.</summary>
    public static string Caption(Twp.Core.ChannelImage image)
    {
        var first = image.Caption.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        var name = string.IsNullOrEmpty(first)
            ? T.Get("set.nextTipPost", ("channel", image.Channel), ("post", image.MessageId))
            : first.Length > 60 ? first[..59] + "…" : first;
        return T.Get("set.nextTip", ("name", name));
    }

    internal static bool IsUiThread => Dispatcher.UIThread.CheckAccess();
}

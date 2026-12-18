using Avalonia.Threading;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.App.UiTests;

/// <summary>
/// "Telegram" for gallery tests: channels with N image posts (message ids 1..N), thumbnails and originals as small
/// PNGs made on the session's thread. Everything answers at once unless held.
/// </summary>
internal sealed class GalleryTelegram : ITelegramSource, Twp.Core.Backups.ISavedMessages
{
    public sealed class Chan
    {
        public int Count;
        public bool Protected;
        /// <summary>The title in Telegram; null = the username.</summary>
        public string? Title;
        /// <summary>Profile photo id; 0 = none. <see cref="BadPhoto"/>: the file is not an image.</summary>
        public long Photo;
        public bool BadPhoto;
        /// <summary>Only portrait images (id % 5 == 0 decides otherwise).</summary>
        public bool AllLandscape;
        /// <summary>rc.12: no post has a caption.</summary>
        public bool NoCaptions;
        /// <summary>0.4.2: these posts are strips (1280×120 — separators, banners), not wallpapers.</summary>
        public HashSet<int> Strips = [];
        /// <summary>0.4.2: the inline previews are Telegram-sized (40×25), so the tiles can show them blurred.</summary>
        public bool TinyPreviews;
        /// <summary>0.4.2: these posts are compressed photos (1280×1707), not files.</summary>
        public HashSet<int> Photos = [];
        /// <summary>0.4.2: posts above this id are text only (no picture).</summary>
        public int TextAbove = int.MaxValue;
    }

    public int PhotoDownloads;

    public readonly Dictionary<string, Chan> Channels = new(StringComparer.OrdinalIgnoreCase);
    public readonly List<(string Channel, int Before)> Pages = [];
    public int Thumbs;
    /// <summary>The pictures whose thumbnails were asked for.</summary>
    public readonly List<string> ThumbKeys = [];
    /// <summary>The same, as they reach the source (before <see cref="HoldThumbs"/>).</summary>
    public readonly List<string> ThumbsAsked = [];
    public Exception? PageError;
    /// <summary>Thrown by the next page request only (then the pages come).</summary>
    public Exception? PageErrorOnce;
    public TaskCompletionSource? HoldOriginals;
    /// <summary>0.4.3: each original asked for, with the account's kind it was asked as.</summary>
    public readonly List<(string Key, Twp.Core.RequestKind Kind)> OriginalKinds = [];
    public TaskCompletionSource? HoldPages;
    /// <summary>0.4.4: the look at a channel's photos waits for this.</summary>
    public TaskCompletionSource? HoldLook;
    public string? HoldLookChannel;
    public Exception? OriginalError;
    private static byte[]? _png;
    private static byte[]? _grey;

    /// <summary>0.3.0: posts (by channel and id) whose picture is black and white — the original and its inline thumbnail.</summary>
    public readonly HashSet<(string Channel, int Id)> Mono = [];

    private bool IsMono(ChannelImage i) => Mono.Contains((i.Channel.ToLowerInvariant(), i.MessageId));

    /// <summary>0.4.2: a 40×25 PNG — the size of Telegram's inline previews.</summary>
    private static byte[] Tiny
    {
        get
        {
            if (_tiny is not null) return _tiny;
            using var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(40, 25), new Avalonia.Vector(96, 96),
                Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
            using (var fb = bmp.Lock())
            {
                var row = new int[40];
                for (var y = 0; y < 25; y++)
                {
                    for (var x = 0; x < 40; x++) row[x] = unchecked((int)(0xFF000000 | (uint)(x * 6) << 16 | 0x8040));
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, 40);
                }
            }
            using var ms = new MemoryStream();
#pragma warning disable CS0618 // fine for a test image
            bmp.Save(ms);
#pragma warning restore CS0618
            return _tiny = ms.ToArray();
        }
    }
    private static byte[]? _tiny;

    /// <summary>A 320×200 PNG; call once on the session's thread before use.</summary>
    public static void MakeImage()
    {
        if (_png is not null) return;
        using var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(320, 200), new Avalonia.Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using (var fb = bmp.Lock())
        {
            var row = new int[320];
            for (var y = 0; y < 200; y++)
            {
                for (var x = 0; x < 320; x++)
                    row[x] = unchecked((int)(0xFF000000 | (uint)(x * 255 / 320) << 16 | (uint)(y * 255 / 200) << 8 | 0x60));
                System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, 320);
            }
        }
        using var ms = new MemoryStream();
#pragma warning disable CS0618 // fine for a test image
        bmp.Save(ms);
#pragma warning restore CS0618
        _png = ms.ToArray();
        using var grey = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(320, 200), new Avalonia.Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using (var fb = grey.Lock())
        {
            var row = new int[320];
            for (var y = 0; y < 200; y++)
            {
                for (var x = 0; x < 320; x++) { var v = (uint)(x * 255 / 320); row[x] = unchecked((int)(0xFF000000 | v << 16 | v << 8 | v)); }
                System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, 320);
            }
        }
        using var gs = new MemoryStream();
#pragma warning disable CS0618 // fine for a test image
        grey.Save(gs);
#pragma warning restore CS0618
        _grey = gs.ToArray();
    }

    public static ChannelImage Img(string channel, int id) =>
        new(channel, id, id % 7 == 0 ? id - 1 : (id % 7 == 6 ? id : null), DateTimeOffset.UnixEpoch.AddDays(id), id % 3 == 0 ? $"Допис {id}: осінній ліс" : "",
            $"IMG_{id}.PNG", "image/png", 8_400_000, id + 1_000_000L * (channel.GetHashCode() & 0xFF), id % 5 == 0 ? 1080 : 1920, id % 5 == 0 ? 1920 : 1080, true);

    public HashSet<string> Groups { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default)
    {
        if (Groups.Contains(username)) return Task.FromException<ChannelRef>(new ChannelNotFoundException(username, isGroup: true)); // A public group
        if (!Channels.TryGetValue(username, out var c)) return Task.FromException<ChannelRef>(new ChannelNotFoundException(username));
        return Task.FromResult(new ChannelRef(username.ToLowerInvariant(), username.GetHashCode(), c.Title ?? username, c.Protected, c.Photo));
    }

    public async Task<bool> DownloadChannelPhotoAsync(ChannelRef channel, Stream destination, CancellationToken ct = default)
    {
        Interlocked.Increment(ref PhotoDownloads);
        var c = Channels[channel.Username];
        if (c.Protected) throw new ContentProtectedException(channel.Username);
        if (c.Photo == 0) return false;
        await destination.WriteAsync(c.BadPhoto ? "not an image"u8.ToArray() : _png!, ct);
        return true;
    }

    public async Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default)
    {
        lock (Pages) Pages.Add((channel.Username, beforeMessageId));
        if (HoldPages is { } hold) await hold.Task.WaitAsync(ct);
        // 0.4.4: the sync's reading of a channel (and so the look at its photos) waits for this; the gallery's pages do not.
        if (HoldLook is { } look && channel.Username == HoldLookChannel && Twp.Core.RequestPace.KindHere(Twp.Core.RequestKind.Page) != Twp.Core.RequestKind.Page) await look.Task.WaitAsync(ct);
        if (PageError is { } e) throw e;
        if (Interlocked.Exchange(ref PageErrorOnce, null) is { } once) throw once;
        var c = Channels[channel.Username];
        var top = beforeMessageId == 0 ? c.Count : beforeMessageId - 1;
        var ids = Enumerable.Range(1, Math.Max(0, top)).Reverse().Where(i => i > afterMessageId).Take(maxMessages).ToList();
        var images = ids.Select(i => Img(channel.Username, i)).Select(i => c.AllLandscape && i.Height > i.Width ? i with { Width = 1920, Height = 1080 } : i)
            .Select(i => c.NoCaptions ? i with { Caption = "" } : i)
            .Select(i => c.Strips.Contains(i.MessageId) ? i with { Width = 1280, Height = 120, SizeIsExact = true } : i)
            .Select(i => c.Photos.Contains(i.MessageId) ? i with { DocumentId = -i.DocumentId - 1, MimeType = "image/jpeg", FileName = "", Width = c.AllLandscape ? 1707 : 1280, Height = c.AllLandscape ? 1280 : 1707, SizeIsExact = true } : i)
            .Where(i => i.MessageId <= c.TextAbove)
            .ToList();
        var reachedStart = ids.Count == 0 || ids.Min() == 1;
        // 0.3.0: every post has its inline thumbnail (the test image itself stands for it).
        var inline = images.ToDictionary(i => i.Key, i => c.TinyPreviews ? Tiny : IsMono(i) ? _grey! : _png!);
        return new HistoryScan(images, ids.Count == 0 ? 0 : ids.Max(), ids.Count == 0 ? 0 : ids.Min(), reachedStart) { Inline = inline };
    }

    public async Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        lock (OriginalKinds) OriginalKinds.Add((image.Key, Twp.Core.RequestPace.KindHere(Twp.Core.RequestKind.Ahead)));
        progress?.Report(image.Size / 3); // a third arrived (10p shows the bar)
        if (HoldOriginals is { } h) await h.Task.WaitAsync(ct);
        if (OriginalError is { } e) throw e;
        await destination.WriteAsync(IsMono(image) ? _grey! : _png!, ct);
        progress?.Report(_png!.Length);
    }

    /// <summary>0.4.4: a shared mix's posts (the channel's pictures with those ids).</summary>
    public Task<IReadOnlyList<ChannelImage>> GetPostsAsync(ChannelRef channel, IReadOnlyList<int> messageIds, CancellationToken ct = default)
    {
        if (!Channels.TryGetValue(channel.Username, out var c)) return Task.FromResult<IReadOnlyList<ChannelImage>>([]);
        return Task.FromResult<IReadOnlyList<ChannelImage>>([.. messageIds.Where(i => i >= 1 && i <= c.Count).Select(i => Img(channel.Username, i))]);
    }

    // ---- 0.4.4: «Збережене» ----
    public readonly List<(Twp.Core.Backups.SavedFile File, byte[] Bytes)> Saved = [];
    private int _savedNext = 500;

    public Task<Twp.Core.Backups.SavedFile> SendFileAsync(byte[] content, string fileName, string caption, CancellationToken ct = default)
    {
        Twp.Core.Backups.SavedFile f;
        lock (Saved) { f = new(++_savedNext, DateTimeOffset.UtcNow, caption, fileName, content.Length, 7000 + _savedNext); Saved.Add((f, content)); }
        return Task.FromResult(f);
    }

    public Task<IReadOnlyList<Twp.Core.Backups.SavedFile>> FindAsync(string tag, int limit, CancellationToken ct = default)
    {
        lock (Saved) return Task.FromResult<IReadOnlyList<Twp.Core.Backups.SavedFile>>([.. Saved.Select(x => x.File).Where(f => f.Caption.Contains(tag, StringComparison.Ordinal)).Reverse().Take(limit)]);
    }

    public Task<byte[]> DownloadAsync(Twp.Core.Backups.SavedFile file, int maxBytes, CancellationToken ct = default)
    {
        lock (Saved) return Task.FromResult(Saved.First(x => x.File.MessageId == file.MessageId).Bytes);
    }

    public Task DeleteAsync(IReadOnlyList<int> messageIds, CancellationToken ct = default)
    {
        lock (Saved) Saved.RemoveAll(x => messageIds.Contains(x.File.MessageId));
        return Task.CompletedTask;
    }

    /// <summary>0.4.2: thumbnails wait for this (the tiles show their previews meanwhile).</summary>
    public TaskCompletionSource? HoldThumbs;

    public async Task DownloadThumbAsync(ChannelImage image, Stream destination, CancellationToken ct = default)
    {
        lock (ThumbsAsked) ThumbsAsked.Add(image.Key);
        if (HoldThumbs is { } hold) await hold.Task.WaitAsync(ct);
        Interlocked.Increment(ref Thumbs);
        lock (ThumbKeys) ThumbKeys.Add(image.Key);
        await destination.WriteAsync(_png!, ct);
    }

    public Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default) => Task.FromResult<AccountInfo?>(new(1, "test"));
    public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => throw new NotSupportedException();
    public Task LogOutAsync(CancellationToken ct = default) => Task.CompletedTask;
    public void MarkConnectionStale() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal static class Wait
{
    /// <summary>Pumps the UI thread until the condition holds (async work posts its continuations there).</summary>
    public static void Until(Func<bool> done, int seconds = 20, [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!done() && DateTime.UtcNow < until) { Ui.Pump(); Thread.Sleep(10); }
        Ui.Pump();
        // A wait that ran out is time spent for nothing (or a condition never met): name it when asked.
        if (DateTime.UtcNow >= until && Environment.GetEnvironmentVariable("TWP_WAIT_LOG") is { Length: > 0 } log)
            lock (WaitLog) File.AppendAllText(log, $"{Path.GetFileName(file)}:{line} ran out after {seconds} s\n");
    }

    private static readonly object WaitLog = new();

    /// <summary>Pumps for a while (lets running loads settle).</summary>
    public static void For(int ms)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < until) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Ui.Pump();
    }
}

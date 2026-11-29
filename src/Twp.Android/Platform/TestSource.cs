#if TWP_TEST_APK
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.Android.Platform;

/// <summary>
/// Test APKs only (I3): a Telegram stand-in with three generated portrait pictures (1080×1920, noisy PNG ≈ 5 MB) in every
/// channel, so the smoke test can fill the cache without an account and check the background rotation and "Next" on a
/// real phone system. Never contacts anything.
/// </summary>
internal sealed class TestSource(int perChannel = TestSource.PerChannel) : ITelegramSource
{
    public const int PerChannel = 3, Width = 1080, Height = 1920;
    private readonly Dictionary<string, byte[]> _files = [];
    /// <summary>Many images (the gallery check, I4.3): no files made ahead, one small shared preview.</summary>
    private bool Light => perChannel > PerChannel;
    private byte[]? _thumb;

    public Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default) => Task.FromResult<AccountInfo?>(new(1, "test"));
    public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => throw new NotSupportedException();
    public Task LogOutAsync(CancellationToken ct = default) => Task.CompletedTask;
    public void MarkConnectionStale() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default) =>
        Task.FromResult(new ChannelRef(username, Math.Abs(username.GetHashCode()) + 1L, "Test " + username, false));

    public Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default)
    {
        var ids = Enumerable.Range(1, perChannel).Reverse()
            .Where(id => id > afterMessageId && (beforeMessageId == 0 || id < beforeMessageId)).Take(maxMessages).ToList();
        var images = ids.Select(id =>
        {
            var key = $"{channel.Username}_{id}";
            long size = 5_000_000;
            if (!Light)
            {
                if (!_files.TryGetValue(key, out var bytes)) _files[key] = bytes = Picture(key.GetHashCode());
                size = bytes.Length;
            }
            return new ChannelImage(channel.Username, id, null, DateTimeOffset.UtcNow.AddMinutes(-id), "", $"test_{id}.png", "image/png",
                size, 900_000 + id, Width, Height, !Light);
        }).ToList();
        // The start of the channel only when its first message (id 1) is in this page (the gallery loads on until then).
        return Task.FromResult(new HistoryScan(images, ids.Count == 0 ? 0 : ids.Max(), ids.Count == 0 ? 0 : ids.Min(), ids.Count == 0 || ids.Min() == 1));
    }

    public async Task DownloadThumbAsync(ChannelImage image, Stream destination, CancellationToken ct = default)
    {
        _thumb ??= Small(320, 568);
        await destination.WriteAsync(_thumb, ct);
    }

    private static byte[] Small(int width, int height)
    {
        using var ms = new MemoryStream();
        WritePicture(ms, 3, width, height, noise: 4);
        return ms.ToArray();
    }

    public async Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        var key = $"{image.Channel}_{image.MessageId}";
        if (!_files.TryGetValue(key, out var bytes)) _files[key] = bytes = Picture(key.GetHashCode());
        await destination.WriteAsync(bytes, ct);
        progress?.Report(bytes.Length);
    }

    /// <summary>A gradient with noise: about the size of a real photo as PNG, decoded like one.</summary>
    internal static byte[] Picture(int seed)
    {
        using var ms = new MemoryStream();
        WritePicture(ms, seed, Width, Height, noise: 24);
        return ms.ToArray();
    }

    /// <param name="noise">Independent noise per colour channel: 24 gives ≈ 5 MB at 1080×1920, 8 ≈ 35–40 MB at
    /// 6000×3990 (zlib estimates; the smoke test logs the real size).</param>
    internal static void WritePicture(Stream destination, int seed, int width, int height, int noise)
    {
        var random = new Random(seed);
        using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(width, height, global::Android.Graphics.Bitmap.Config.Argb8888!)!;
        var row = new int[width];
        var hue = random.Next(0, 360);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var v = 60 + 140 * y / height;
                int r = v + hue % 60 + random.Next(noise), g = v + random.Next(noise), b = 255 - v - random.Next(noise);
                row[x] = unchecked((int)0xFF000000) | (Math.Clamp(r, 0, 255) << 16) | (Math.Clamp(g, 0, 255) << 8) | Math.Clamp(b, 0, 255);
            }
            bitmap.SetPixels(row, 0, width, 0, y, width, 1);
        }
        bitmap.Compress(global::Android.Graphics.Bitmap.CompressFormat.Png!, 100, destination);
        bitmap.Recycle();
    }
}
#endif

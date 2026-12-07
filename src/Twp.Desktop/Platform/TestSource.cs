#if TWP_TEST_EXE
using SkiaSharp;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.0 — test builds only (<c>-p:TwpTestExe=true</c>, never a release): a Telegram stand-in with three
/// generated landscape pictures (2400×1600 PNG) in every channel, so the CI smoke can fill the cache without an account
/// and check that a wallpaper really reaches the desktop. Never contacts anything. The phone's test APK has its own
/// (portrait, Android bitmaps).
/// </summary>
internal sealed class TestSource : ITelegramSource
{
    public const int PerChannel = 3, Width = 2400, Height = 1600;
    private readonly Dictionary<string, byte[]> _files = [];

    public Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default) => Task.FromResult<AccountInfo?>(new(1, "test"));
    public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => throw new NotSupportedException();
    public Task LogOutAsync(CancellationToken ct = default) => Task.CompletedTask;
    public void MarkConnectionStale() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default) =>
        Task.FromResult(new ChannelRef(username, Math.Abs(username.GetHashCode()) + 1L, "Test " + username, false));

    public Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default)
    {
        var ids = Enumerable.Range(1, PerChannel).Reverse()
            .Where(id => id > afterMessageId && (beforeMessageId == 0 || id < beforeMessageId)).Take(maxMessages).ToList();
        var images = ids.Select(id =>
        {
            var bytes = File(channel.Username, id);
            return new ChannelImage(channel.Username, id, null, DateTimeOffset.UtcNow.AddMinutes(-id), "", $"test_{id}.png", "image/png",
                bytes.Length, 900_000 + id, Width, Height, true);
        }).ToList();
        // The start of the channel only when its first message (id 1) is in this page.
        return Task.FromResult(new HistoryScan(images, ids.Count == 0 ? 0 : ids.Max(), ids.Count == 0 ? 0 : ids.Min(), ids.Count == 0 || ids.Min() == 1));
    }

    public async Task DownloadThumbAsync(ChannelImage image, Stream destination, CancellationToken ct = default) =>
        await destination.WriteAsync(Png(image.MessageId, 320, 213), ct);

    public async Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        var bytes = File(image.Channel, image.MessageId);
        await destination.WriteAsync(bytes, ct);
        progress?.Report(bytes.Length);
    }

    private byte[] File(string channel, int id)
    {
        var key = $"{channel}_{id}";
        if (!_files.TryGetValue(key, out var bytes)) _files[key] = bytes = Png(key.GetHashCode(), Width, Height);
        return bytes;
    }

    /// <summary>A gradient with a little noise (a picture of its own per seed, decoded like a photo).</summary>
    private static byte[] Png(int seed, int width, int height)
    {
        var random = new Random(seed);
        var hue = random.Next(0, 60);
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var v = 60 + 140 * x / width;
                bitmap.SetPixel(x, y, new SKColor((byte)Math.Clamp(v + hue + random.Next(8), 0, 255), (byte)Math.Clamp(v + random.Next(8), 0, 255),
                    (byte)Math.Clamp(255 - v - random.Next(8), 0, 255)));
            }
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
#endif

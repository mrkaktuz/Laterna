using System.Buffers.Binary;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.Core.Tests;

public class ClassifierEdgeTests
{
    [Theory]
    [InlineData("Комплект шпалер для телефону", ImageTarget.Phone)]   // "Комплект" is not "комп'ютер"
    [InlineData("Композиція", ImageTarget.Unknown)]
    [InlineData("Шпалери на комп'ютер", ImageTarget.Desktop)]
    [InlineData("Шпалери на компʼютер", ImageTarget.Desktop)]
    [InlineData("Wallpapers for PCs", ImageTarget.Desktop)]
    [InlineData("#desktop", ImageTarget.Desktop)]
    [InlineData("ДЛЯ ТЕЛЕФОНУ", ImageTarget.Phone)]
    [InlineData("phones", ImageTarget.Phone)]
    public void SquareImagesUseCaption(string caption, ImageTarget expected) =>
        Assert.Equal(expected, ImageClassifier.Classify(1000, 1000, caption));

    [Theory]
    [InlineData(900, 1000)]   // exactly 0.9
    [InlineData(1100, 1000)]  // exactly 1.1
    public void BordersAreSquare(int w, int h) =>
        Assert.Equal(ImageTarget.Unknown, ImageClassifier.Classify(w, h, ""));

    [Theory]
    [InlineData(0, 100)]
    [InlineData(-5, 100)]
    public void InvalidSizesFallBackToCaption(int w, int h) =>
        Assert.Equal(ImageTarget.Phone, ImageClassifier.Classify(w, h, "phone"));
}

public class ChannelNameEdgeTests
{
    [Fact]
    public void HostIsCaseInsensitive()
    {
        Assert.True(TelegramNames.TryParseChannel("HTTPS://T.ME/vizualhub", out var ch));
        Assert.Equal("vizualhub", ch);
    }
}

public class ImageHeaderEdgeTests
{
    [Fact]
    public void BmpWithMinIntHeightIsRejectedWithoutException()
    {
        var b = new byte[54];
        b[0] = (byte)'B'; b[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(18), 100);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(22), int.MinValue);
        Assert.False(ImageHeader.TryReadSize(new MemoryStream(b), out _, out _));
    }

    [Fact]
    public void JpegEndingRightAfterSof()
    {
        byte[] b = [0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x02, 0x00, 0x03, 0x00];
        Assert.True(ImageHeader.TryReadSize(new MemoryStream(b), out var w, out var h));
        Assert.Equal((768, 512), (w, h));
    }

    [Fact]
    public void JpegTruncatedInsideSofIsRejected()
    {
        byte[] full = [0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x02, 0x00, 0x03, 0x00];
        var b = full[..9];
        Assert.False(ImageHeader.TryReadSize(new MemoryStream(b), out _, out _));
    }

    [Fact]
    public void JpegSkipsExifThumbnailSegment()
    {
        var b = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1, 0x00, 0x0D };
        // APP1 payload containing a fake SOF of a 160x120 thumbnail: must be skipped as data.
        b.AddRange([0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x78, 0x00, 0xA0, 0x00, 0x00]);
        b.AddRange([0xFF, 0xC0, 0x00, 0x11, 0x08, 0x0F, 0x00, 0x0A, 0x00]);           // main: 2560x3840
        Assert.True(ImageHeader.TryReadSize(new MemoryStream(b.ToArray()), out var w, out var h));
        Assert.Equal((2560, 3840), (w, h));
    }

    [Theory]
    [InlineData(24)]
    [InlineData(29)]
    public void TruncatedPngStillReadsIhdr(int length)
    {
        var b = new byte[length];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(b, 0);
        "IHDR"u8.CopyTo(b.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), 10);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), 20);
        Assert.True(ImageHeader.TryReadSize(new MemoryStream(b), out var w, out var h));
        Assert.Equal((10, 20), (w, h));
    }

    [Fact]
    public void PngWithoutIhdrChunkIsRejected()
    {
        var b = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(b, 0);
        "tEXt"u8.CopyTo(b.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), 65535);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), 1);
        Assert.False(ImageHeader.TryReadSize(new MemoryStream(b), out _, out _));
    }

    [Fact]
    public void WebpVp8AndVp8L()
    {
        var lossy = new byte[30];
        "RIFF"u8.CopyTo(lossy); "WEBP"u8.CopyTo(lossy.AsSpan(8)); "VP8 "u8.CopyTo(lossy.AsSpan(12));
        BinaryPrimitives.WriteUInt16LittleEndian(lossy.AsSpan(26), 1920);
        BinaryPrimitives.WriteUInt16LittleEndian(lossy.AsSpan(28), 1080);
        Assert.True(ImageHeader.TryReadSize(new MemoryStream(lossy), out var w, out var h));
        Assert.Equal((1920, 1080), (w, h));

        var lossless = new byte[30];
        "RIFF"u8.CopyTo(lossless); "WEBP"u8.CopyTo(lossless.AsSpan(8)); "VP8L"u8.CopyTo(lossless.AsSpan(12));
        uint bits = (uint)(1920 - 1) | ((uint)(1080 - 1) << 14);
        BinaryPrimitives.WriteUInt32LittleEndian(lossless.AsSpan(21), bits);
        Assert.True(ImageHeader.TryReadSize(new MemoryStream(lossless), out w, out h));
        Assert.Equal((1920, 1080), (w, h));
    }
}

public class RedactEdgeTests
{
    [Theory]
    [InlineData("+38 (050) 123-45-67", "[***]")]
    [InlineData("050.123.45.67", "[***]")]
    [InlineData("hash 0123456789abcdef0123456789abcdef end", "hash [***] end")]
    [InlineData("Start Laterna 0.0.1 on Microsoft Windows NT 10.0.19045.0.", "Start Laterna 0.0.1 on Microsoft Windows NT 10.0.19045.0.")]
    [InlineData("message 1177 of 1190", "message 1177 of 1190")]
    [InlineData("post date 2026-11-24 09:22", "post date 2026-11-24 09:22")]
    [InlineData("mtproto: Waiting for this QR code login to be accepted: tg://login?token=AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=",
                "mtproto: Waiting for this QR code login to be accepted: tg://login?token=[***]")]
    public void Redacts(string input, string expected) => Assert.Equal(expected, AppLog.Redact(input));
}

public class SessionContractTests
{
    private sealed class Plain : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.ToArray();
    }

    [Fact]
    public void WriteAtNonZeroPositionStillReplacesWholeSession()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-test");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            using (var s = new SecureSessionStream(path, new Plain()))
            {
                s.Write([1, 2, 3, 4, 5, 6], 0, 6);
                s.Position = 3;
                s.Write([7, 8], 0, 2);
            }
            Assert.Equal([7, 8], File.ReadAllBytes(path));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void WTelegramSaveSequenceKeepsOnlyLatestSession()
    {
        // WTelegramClient 4.4.x saves as: Position = 0; Write(whole session); SetLength(n).
        var dir = Directory.CreateTempSubdirectory("laterna-test");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            using (var s = new SecureSessionStream(path, new Plain()))
            {
                foreach (var session in new byte[][] { [1, 2, 3, 4, 5, 6], [9, 8, 7] })
                {
                    s.Position = 0;
                    s.Write(session, 0, session.Length);
                    s.SetLength(session.Length);
                }
            }
            using var r = new SecureSessionStream(path, new Plain());
            var buf = new byte[r.Length];
            r.ReadExactly(buf);
            Assert.Equal([9, 8, 7], buf);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void WriteAfterDisposeDoesNotRecreateDeletedFile()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-test");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            var s = new SecureSessionStream(path, new Plain());
            s.Write([1, 2, 3], 0, 3);
            s.Dispose();
            SecureSessionStream.Delete(path);
            s.Write([4, 5], 0, 2); // late save from the client
            Assert.False(File.Exists(path));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void EmptyFileIsALoadFailure()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-test");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            File.WriteAllBytes(path, []);
            using var s = new SecureSessionStream(path, new ThrowingOnEmpty());
            Assert.True(s.LoadFailed);
        }
        finally { dir.Delete(true); }
    }

    private sealed class ThrowingOnEmpty : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.Length == 0 ? throw new InvalidDataException() : d.ToArray();
    }
}

public class SignOutTests
{
    private sealed class FakeSource(Exception? logOutError) : ITelegramSource
    {
        public bool Disposed { get; private set; }
        public Task LogOutAsync(CancellationToken ct = default) => logOutError is null ? Task.CompletedTask : Task.FromException(logOutError);
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
        public Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default) => throw new NotImplementedException();
        public void MarkConnectionStale() { }
        public Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class Plain : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.ToArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LocalSessionIsAlwaysDeleted(bool offline)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-test");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            var pending = Path.Combine(dir.FullName, "session.pending.dat");
            File.WriteAllBytes(pending, [9]);                 // a session whose move from "pending" failed at sign-in
            var store = new SecureSessionStream(path, new Plain());
            store.Write([1, 2, 3], 0, 3);
            var source = new FakeSource(offline ? new System.Net.Sockets.SocketException() : null);

            var result = await SignOut.RunAsync(source, store, path, TestContext.Current.CancellationToken, pendingSessionFile: pending);

            Assert.Equal(offline ? SignOutResult.LocalOnly : SignOutResult.Done, result);
            Assert.True(source.Disposed);
            Assert.False(File.Exists(path));
            Assert.False(File.Exists(pending));
        }
        finally { dir.Delete(true); }
    }
}

public class NetworkErrorsTests
{
    [Fact]
    public void TransportIoExceptionWrappingSocketErrorIsNetwork() =>
        Assert.True(NetworkErrors.IsNetwork(new IOException(
            "Unable to read data from the transport connection",
            new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.TimedOut))));

    [Fact]
    public void TimeoutsAndAggregatesAreNetwork()
    {
        Assert.True(NetworkErrors.IsNetwork(new TimeoutException()));
        Assert.True(NetworkErrors.IsNetwork(new AggregateException(new InvalidOperationException(), new System.Net.Http.HttpRequestException())));
    }

    [Fact]
    public void OtherErrorsAreNotNetwork()
    {
        Assert.False(NetworkErrors.IsNetwork(new IOException("disk full")));
        Assert.False(NetworkErrors.IsNetwork(new InvalidOperationException("x", new ArgumentException())));
        Assert.False(NetworkErrors.IsNetwork(null));
    }
}

/// <summary>An unfinished QR sign-in never leaves a file that looks like a signed-in session (I4 manual test).</summary>
public class PendingSessionTests
{
    private sealed class Plain : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.ToArray();
    }

    [Fact]
    public void PromoteMovesTheSessionAndLaterWritesFollow()
    {
        using var t = new Twp.Core.Tests.Stage1.TempDir();
        var paths = new AppPaths(t.Dir.FullName);
        using var s = new SecureSessionStream(paths.PendingSessionFile, new Plain());
        s.Write([1, 2, 3]);
        Assert.True(File.Exists(paths.PendingSessionFile));
        Assert.False(File.Exists(paths.SessionFile));      // QR shown, not signed in yet

        s.Promote(paths.SessionFile);                       // sign-in finished
        Assert.False(File.Exists(paths.PendingSessionFile));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(paths.SessionFile));
        s.Write([4, 5]);                                    // the client keeps saving: to the real file
        Assert.Equal([4, 5], File.ReadAllBytes(paths.SessionFile));
        Assert.False(File.Exists(paths.PendingSessionFile));
    }
}

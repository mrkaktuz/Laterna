using System.Buffers.Binary;
using Twp.Core;

namespace Twp.Core.Tests;

public class ImageHeaderTests
{
    [Fact]
    public void Png()
    {
        var b = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(b, 0);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), 3840);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), 2160);
        AssertSize(b, 3840, 2160);
    }

    [Fact]
    public void JpegWithApp0BeforeSof()
    {
        var b = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        b.AddRange(new byte[14]);                                  // APP0 payload (16 - 2)
        b.AddRange([0xFF, 0xC0, 0x00, 0x11, 0x08, 0x05, 0xA0, 0x0A, 0x00]); // SOF0: h=1440, w=2560
        b.AddRange(new byte[20]);
        AssertSize(b.ToArray(), 2560, 1440);
    }

    [Fact]
    public void Bmp()
    {
        var b = new byte[54];
        b[0] = (byte)'B'; b[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(18), 1920);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(22), -1080); // top-down bitmap
        AssertSize(b, 1920, 1080);
    }

    [Fact]
    public void WebpVp8X()
    {
        var b = new byte[30];
        "RIFF"u8.CopyTo(b); "WEBP"u8.CopyTo(b.AsSpan(8)); "VP8X"u8.CopyTo(b.AsSpan(12));
        WriteUInt24(b, 24, 1920 - 1);
        WriteUInt24(b, 27, 1080 - 1);
        AssertSize(b, 1920, 1080);
    }

    [Fact]
    public void GarbageIsRejected()
    {
        Assert.False(ImageHeader.TryReadSize(new MemoryStream("not an image at all, sorry"u8.ToArray()), out _, out _));
        Assert.False(ImageHeader.TryReadSize(new MemoryStream([0x89, 0x50]), out _, out _));
    }

    private static void WriteUInt24(byte[] b, int at, int v)
    {
        b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); b[at + 2] = (byte)(v >> 16);
    }

    private static void AssertSize(byte[] data, int w, int h)
    {
        Assert.True(ImageHeader.TryReadSize(new MemoryStream(data), out var rw, out var rh));
        Assert.Equal((w, h), (rw, rh));
    }
}

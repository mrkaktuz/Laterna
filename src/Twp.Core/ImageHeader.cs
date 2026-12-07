using System.Buffers.Binary;

namespace Twp.Core;

/// <summary>Reads pixel size from PNG / JPEG / WebP / BMP headers without decoding the image.</summary>
public static class ImageHeader
{
    private const int MaxJpegScan = 1 << 20; // give up after 1 MiB of JPEG segments

    public static bool TryReadSize(string path, out int width, out int height)
    {
        using var fs = File.OpenRead(path);
        return TryReadSize(fs, out width, out height);
    }

    public static bool TryReadSize(Stream stream, out int width, out int height)
    {
        width = height = 0;
        Span<byte> head = stackalloc byte[30];
        var n = ReadAtLeast(stream, head);
        if (n < 10) return false;

        // PNG: signature + IHDR
        if (n >= 24 && head[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            if (!head[12..16].SequenceEqual("IHDR"u8)) return false;
            width = BinaryPrimitives.ReadInt32BigEndian(head[16..]);
            height = BinaryPrimitives.ReadInt32BigEndian(head[20..]);
            return Valid(width, height);
        }

        // BMP
        if (n >= 26 && head[0] == 'B' && head[1] == 'M')
        {
            width = BinaryPrimitives.ReadInt32LittleEndian(head[18..]);
            var rawHeight = BinaryPrimitives.ReadInt32LittleEndian(head[22..]);
            if (rawHeight == int.MinValue) return false;
            height = Math.Abs(rawHeight);
            return Valid(width, height);
        }

        // WebP: RIFF....WEBP + VP8 / VP8L / VP8X
        if (n >= 30 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8))
        {
            var chunk = head[12..16];
            if (chunk.SequenceEqual("VP8 "u8))
            {
                width = BinaryPrimitives.ReadUInt16LittleEndian(head[26..]) & 0x3FFF;
                height = BinaryPrimitives.ReadUInt16LittleEndian(head[28..]) & 0x3FFF;
            }
            else if (chunk.SequenceEqual("VP8L"u8))
            {
                var b = BinaryPrimitives.ReadUInt32LittleEndian(head[21..]);
                width = (int)(b & 0x3FFF) + 1;
                height = (int)((b >> 14) & 0x3FFF) + 1;
            }
            else if (chunk.SequenceEqual("VP8X"u8))
            {
                width = (head[24] | head[25] << 8 | head[26] << 16) + 1;
                height = (head[27] | head[28] << 8 | head[29] << 16) + 1;
            }
            return Valid(width, height);
        }

        // JPEG: walk segments until SOFn
        if (head[0] == 0xFF && head[1] == 0xD8)
        {
            return TryJpeg(head[..n].ToArray(), stream, out width, out height);
        }
        return false;
    }

    private static bool TryJpeg(byte[] prefix, Stream rest, out int width, out int height)
    {
        width = height = 0;
        using var ms = new MemoryStream();
        ms.Write(prefix);
        var buf = new byte[8192];
        int read;
        while (ms.Length < MaxJpegScan && (read = rest.Read(buf)) > 0) ms.Write(buf, 0, read);
        var d = ms.GetBuffer().AsSpan(0, (int)ms.Length);

        var i = 2;
        while (i + 4 <= d.Length)
        {
            if (d[i] != 0xFF) { i++; continue; }
            var marker = d[i + 1];
            if (marker == 0xFF) { i++; continue; }
            if (marker is 0xD8 or 0x01 || (marker >= 0xD0 && marker <= 0xD7)) { i += 2; continue; }
            var len = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 2)..]);
            var isSof = marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;
            if (isSof)
            {
                if (i + 9 > d.Length) return false;
                height = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 5)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 7)..]);
                return Valid(width, height);
            }
            if (len < 2) return false;
            i += 2 + len;
        }
        return false;
    }

    private static int ReadAtLeast(Stream s, Span<byte> buffer)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var r = s.Read(buffer[total..]);
            if (r == 0) break;
            total += r;
        }
        return total;
    }

    private static bool Valid(int w, int h) => w > 0 && h > 0 && w <= 65535 && h <= 65535;
}

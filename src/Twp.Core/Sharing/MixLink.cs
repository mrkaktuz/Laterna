using System.IO.Compression;
using System.Text;
using Twp.Core.Backups;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Core.Sharing;

/// <summary>A mix as it is shared: its name, its way of setting the wallpaper, its pictures (channel + post).</summary>
public sealed record MixShare(string Name, WallpaperFit Fit, IReadOnlyList<(string Channel, int MessageId)> Pictures)
{
    /// <summary>The channels of its pictures, in the order they first come.</summary>
    public IReadOnlyList<string> Channels => [.. Pictures.Select(p => p.Channel).Distinct(StringComparer.OrdinalIgnoreCase)];
}

/// <summary>
/// 0.4.4: a mix as a link — <c>laterna://mix/</c> and its data in base32 (letters and digits: they survive messengers,
/// and QR codes take them in their dense alphanumeric mode). The data: the format's version, the way of setting, the
/// name, then each channel with its posts (the newest first, as differences), deflated when that is shorter. Nothing
/// about the device, the account or the person. Not a secret: anyone with the link reads it.
/// </summary>
public static class MixLink
{
    public const string Prefix = "laterna://mix/";
    public const int Format = 1;
    /// <summary>Longer text is not read at all (a mix of 1000 pictures from 10 channels far apart takes ≈ 5 000).</summary>
    public const int MaxChars = 8192;
    private const int MaxData = 64 * 1024;

    public static string Encode(MixShare share)
    {
        var raw = new MemoryStream();
        raw.WriteByte(Format);
        raw.WriteByte((byte)share.Fit);
        WriteString(raw, Backup.CleanName(share.Name));
        var groups = share.Pictures.GroupBy(p => p.Channel.ToLowerInvariant()).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        WriteVarint(raw, (uint)groups.Count);
        foreach (var g in groups)
        {
            WriteString(raw, g.First().Channel);
            var ids = g.Select(p => p.MessageId).Distinct().OrderByDescending(i => i).ToList();
            WriteVarint(raw, (uint)ids.Count);
            WriteVarint(raw, (uint)ids[0]);
            for (var i = 1; i < ids.Count; i++) WriteVarint(raw, (uint)(ids[i - 1] - ids[i]));
        }
        var plain = raw.ToArray();
        var packed = new MemoryStream();
        using (var z = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) z.Write(plain);
        var body = packed.Length < plain.Length ? [1, .. packed.ToArray()] : (byte[])[0, .. plain];
        return Prefix + Base32(body);
    }

    /// <summary>
    /// The mix in a text nobody vouches for — a bare string, a link, or a message with the link in it (the first
    /// <c>laterna://</c>); spaces and line breaks inside ignored. Null when it is not a mix of Laterna. Never throws.
    /// </summary>
    public static MixShare? Decode(string? text)
    {
        try { return DecodeCore(text); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or OverflowException or FormatException or IndexOutOfRangeException or EndOfStreamException) { return null; }
    }

    private static MixShare? DecodeCore(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxChars * 4) return null;
        var at = text.IndexOf("laterna://", StringComparison.OrdinalIgnoreCase);
        string data;
        if (at >= 0)
        {
            var rest = text[(at + "laterna://".Length)..];
            if (!rest.StartsWith("mix/", StringComparison.OrdinalIgnoreCase)) return null;
            data = Letters(rest[4..], stopAtOther: true);
        }
        else
        {
            if (text.Contains("://", StringComparison.Ordinal)) return null;          // another scheme
            data = Letters(text, stopAtOther: false);
            if (data.Length == 0 || data.Length != text.Count(c => !char.IsWhiteSpace(c))) return null; // something else in it
        }
        if (data.Length is 0 or > MaxChars) return null;
        var body = FromBase32(data);
        if (body is null || body.Length < 2) return null;
        byte[] plain;
        if (body[0] == 1)
        {
            using var z = new DeflateStream(new MemoryStream(body, 1, body.Length - 1), CompressionMode.Decompress);
            using var ms = new MemoryStream();
            var buffer = new byte[4096];
            int n;
            while ((n = z.Read(buffer)) > 0) { ms.Write(buffer, 0, n); if (ms.Length > MaxData) return null; } // a «bomb»
            plain = ms.ToArray();
        }
        else if (body[0] == 0) plain = body[1..];
        else return null;
        var r = new Reader(plain);
        if (r.Byte() != Format) return null;                                            // another (newer) format
        var fitByte = r.Byte();
        var fit = Enum.IsDefined(typeof(WallpaperFit), (int)fitByte) ? (WallpaperFit)fitByte : WallpaperFit.Fill;
        var name = Backup.CleanName(r.String(256));
        var channels = r.Varint();
        if (channels > 64) return null;
        var pictures = new List<(string, int)>();
        var seenChannels = 0;
        for (var c = (uint)0; c < channels; c++)
        {
            var channel = r.String(64);
            var count = r.Varint();
            if (count > Mix.MaxManual) return null;
            var id = (long)r.Varint();
            var ok = TelegramNames.IsUsername(channel) && seenChannels < Settings.TwpSettings.MaxChannels;
            if (ok) seenChannels++;
            for (var i = (uint)0; i < count; i++)
            {
                if (i > 0) id -= r.Varint();
                if (ok && id is > 0 and <= Backup.MaxMessageId && pictures.Count < Mix.MaxManual) pictures.Add((channel, (int)id));
            }
        }
        var unique = pictures.Distinct().ToList();
        return unique.Count == 0 ? null : new MixShare(name, fit, unique);
    }

    // Base32 letters and digits (A–Z, 2–7), case ignored; spaces and line breaks skipped; with stopAtOther, the link ends at
    // the first other character (the rest of a sentence).
    private static string Letters(string s, bool stopAtOther)
    {
        var sb = new StringBuilder();
        foreach (var ch in s)
        {
            if (char.IsWhiteSpace(ch)) continue;
            var c = char.ToUpperInvariant(ch);
            if (c is >= 'A' and <= 'Z' or >= '2' and <= '7') { sb.Append(c); continue; }
            if (stopAtOther) break;
            return "";
        }
        return sb.ToString();
    }

    /// <summary>Tests: a link of a body made by hand (its first byte: 0 plain, 1 deflated).</summary>
    internal static string LinkOfBody(byte[] body) => Prefix + Base32(body);

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    private static string Base32(byte[] data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    private static byte[]? FromBase32(string s)
    {
        var bytes = new List<byte>(s.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in s)
        {
            var v = Alphabet.IndexOf(c);
            if (v < 0) return null;
            buffer = (buffer << 5) | v; bits += 5;
            if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; buffer &= (1 << bits) - 1; }
        }
        return [.. bytes];
    }

    private static void WriteVarint(Stream s, uint v)
    {
        while (v >= 0x80) { s.WriteByte((byte)(v | 0x80)); v >>= 7; }
        s.WriteByte((byte)v);
    }

    private static void WriteString(Stream s, string text)
    {
        var b = Encoding.UTF8.GetBytes(text);
        WriteVarint(s, (uint)b.Length);
        s.Write(b);
    }

    private sealed class Reader(byte[] data)
    {
        private int _at;
        public byte Byte() => _at < data.Length ? data[_at++] : throw new EndOfStreamException();
        public uint Varint()
        {
            uint v = 0;
            for (var shift = 0; shift < 35; shift += 7)
            {
                var b = Byte();
                v |= (uint)(b & 0x7F) << shift;
                if (b < 0x80) return v;
            }
            throw new InvalidDataException();
        }
        public string String(int max)
        {
            var n = Varint();
            if (n > max || _at + n > data.Length) throw new InvalidDataException();
            var s = Encoding.UTF8.GetString(data, _at, (int)n);
            _at += (int)n;
            return s;
        }
    }
}

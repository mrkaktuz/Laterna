using System.IO.Compression;
using System.Text;
using Twp.Core.Backups;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Core.Sharing;

/// <summary>
/// A mix as it is shared: its name, its way of setting the wallpaper, its pictures (channel + post) and (0.4.6) its rule
/// — an automatic mix is shared as its rule, with its channels named (never «all of mine»: the sender's list).
/// </summary>
public sealed record MixShare(string Name, WallpaperFit Fit, IReadOnlyList<(string Channel, int MessageId)> Pictures, MixRule? Rule = null)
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
    /// <summary>A mix of pictures only (0.4.4 reads it); <see cref="RuleFormat"/> — with its rule (0.4.6).</summary>
    public const int Format = 1;
    public const int RuleFormat = 2;
    /// <summary>A rule's words in a link: longer is not a mix of Laterna.</summary>
    public const int MaxKeywordChars = 512;
    /// <summary>Longer text is not read at all (a mix of 1000 pictures from 10 channels far apart takes ≈ 5 000).</summary>
    public const int MaxChars = 8192;
    private const int MaxData = 64 * 1024;

    /// <summary>
    /// The link. A mix with a rule past what a reader takes (<see cref="MaxChars"/>) drops its pictures added by hand
    /// (half at a time) — never anything of the rule; still too long — the link is longer than <see cref="MaxChars"/>
    /// (<see cref="Fits"/> false): the caller refuses to share it and says why.
    /// </summary>
    public static string Encode(MixShare share)
    {
        var link = Encode(share, pack: true);
        while (link.Length > MaxChars && share.Rule is not null && share.Pictures.Count > 0)
        {
            share = share with { Pictures = [.. share.Pictures.Take(share.Pictures.Count / 2)] };
            link = Encode(share, pack: true);
        }
        return link;
    }

    /// <summary>0.4.7: the link is one a reader takes (a rule with too many words is not).</summary>
    public static bool Fits(string link) => link.Length <= MaxChars;

    /// <summary>0.4.7: every list of the rule's words fits a link whole (longer ones would be cut on the way).</summary>
    public static bool RuleFits(MixRule? rule) =>
        rule is null || Backup.CleanName(rule.Keywords ?? "", int.MaxValue).Length <= MaxKeywordChars
        && (rule.PerChannel ?? []).Values.All(v => v.Keywords is null || Backup.CleanName(v.Keywords, int.MaxValue).Length <= MaxKeywordChars);

    /// <summary>Tests: <paramref name="pack"/> false — never deflated (a fuzz reaches the fields themselves).</summary>
    internal static string Encode(MixShare share, bool pack)
    {
        if (share.Rule is { } r)
        {
            // The rule's channels and the pictures' together within 10 (what a reader looks up): pictures of other
            // channels past that are left out.
            var allowed = (r.Channels ?? []).Where(TelegramNames.IsUsername).Distinct(StringComparer.OrdinalIgnoreCase).Take(TwpSettings.MaxChannels)
                .ToHashSet(StringComparer.OrdinalIgnoreCase); // the same channels WriteRule writes
            foreach (var c in share.Pictures.Select(p => p.Channel)) if (allowed.Count < TwpSettings.MaxChannels) allowed.Add(c);
            share = share with { Pictures = [.. share.Pictures.Where(p => allowed.Contains(p.Channel))] };
        }
        var raw = new MemoryStream();
        raw.WriteByte((byte)(share.Rule is null ? Format : RuleFormat));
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
        if (share.Rule is { } rule) WriteRule(raw, rule);
        var plain = raw.ToArray();
        var packed = new MemoryStream();
        using (var z = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) z.Write(plain);
        var body = pack && packed.Length < plain.Length ? [1, .. packed.ToArray()] : (byte[])[0, .. plain];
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
        var format = r.Byte();
        if (format is not (Format or RuleFormat)) return null;                         // another (newer) format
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
        var rule = format == RuleFormat ? ReadRule(r) : null;
        if (format == RuleFormat && rule is null) return null;
        // The pictures' channels and the rule's together are the channels looked up: within the same 10 as format 1.
        if (rule is not null && unique.Select(p => p.Item1).Concat(rule.Channels).Distinct(StringComparer.OrdinalIgnoreCase).Count() > TwpSettings.MaxChannels) return null;
        return unique.Count == 0 && rule is null ? null : new MixShare(name, fit, unique, rule);
    }

    // The rule (0.4.6): flags, what it takes, how many, the orientation, the words, the colours, its channels, and the
    // channels' own values in the mix.
    private static void WriteRule(Stream s, MixRule rule)
    {
        s.WriteByte((byte)(rule.AllChannels ? 1 : 0));
        s.WriteByte((byte)rule.Take);
        WriteVarint(s, (uint)Math.Clamp(rule.Count, 1, Mix.MaxManual));
        s.WriteByte((byte)rule.Orientation);
        WriteString(s, Backup.CleanName(rule.Keywords ?? "", MaxKeywordChars));
        var colors = (rule.Colors ?? []).Distinct().ToList();
        s.WriteByte((byte)colors.Count);
        foreach (var c in colors) s.WriteByte((byte)c);
        var channels = (rule.Channels ?? []).Where(TelegramNames.IsUsername).Distinct(StringComparer.OrdinalIgnoreCase).Take(TwpSettings.MaxChannels).ToList();
        WriteVarint(s, (uint)channels.Count);
        foreach (var c in channels) WriteString(s, c);
        var own = (rule.PerChannel ?? []).Where(e => TelegramNames.IsUsername(e.Key) && e.Value is { IsEmpty: false }).Take(TwpSettings.MaxChannels).ToList();
        WriteVarint(s, (uint)own.Count);
        foreach (var (channel, v) in own)
        {
            WriteString(s, channel);
            var mask = (v.Mode is null ? 0 : 1) | (v.LatestCount is null ? 0 : 2) | (v.LatestOrientation is null ? 0 : 4)
                | (v.Keywords is null ? 0 : 8) | (v.KeywordOrientation is null ? 0 : 16) | (v.Off is true ? 32 : 0);
            s.WriteByte((byte)mask);
            if (v.Mode is { } m) s.WriteByte((byte)m);
            if (v.LatestCount is { } n) WriteVarint(s, (uint)Math.Clamp(n, 1, Mix.MaxManual));
            if (v.LatestOrientation is { } lo) s.WriteByte((byte)lo);
            if (v.Keywords is { } k) WriteString(s, Backup.CleanName(k, MaxKeywordChars));
            if (v.KeywordOrientation is { } ko) s.WriteByte((byte)ko);
        }
    }

    // Nobody vouches for it: unknown values take the defaults, names and words are cleaned, too many words / channels or
    // a word list over its length — not a mix (null).
    private static MixRule? ReadRule(Reader r)
    {
        var flags = r.Byte();
        var take = r.Byte() is var t && Enum.IsDefined(typeof(MixTake), (int)t) ? (MixTake)t : MixTake.Latest;
        var count = (int)Math.Clamp(r.Varint(), 1, Mix.MaxManual);
        var orientation = Orientation(r.Byte()) ?? ImageOrientation.Portrait;
        var keywords = Words(r.String(MaxKeywordChars * 4));
        if (keywords is null) return null;
        var colorCount = r.Byte();
        if (colorCount > 32) return null;
        var colors = new List<ColorTag>();
        for (var i = 0; i < colorCount; i++) if (r.Byte() is var c && Enum.IsDefined(typeof(ColorTag), (int)c) && !colors.Contains((ColorTag)c)) colors.Add((ColorTag)c);
        var channelCount = r.Varint();
        if (channelCount > TwpSettings.MaxChannels) return null;
        var channels = new List<string>();
        for (var i = 0; i < channelCount; i++)
            if (r.String(64) is var name && TelegramNames.IsUsername(name) && !channels.Contains(name, StringComparer.OrdinalIgnoreCase)) channels.Add(name);
        var ownCount = r.Varint();
        if (ownCount > TwpSettings.MaxChannels) return null;
        Dictionary<string, ChannelSource>? own = null;
        for (var i = 0; i < ownCount; i++)
        {
            var channel = r.String(64);
            var mask = r.Byte();
            SourceMode? mode = (mask & 1) != 0 && r.Byte() is var mb && Enum.IsDefined(typeof(SourceMode), (int)mb) && (SourceMode)mb != SourceMode.Posts ? (SourceMode)mb : null;
            int? latest = (mask & 2) != 0 ? (int)Math.Clamp(r.Varint(), 1, Mix.MaxManual) : null;
            var latestOrientation = (mask & 4) != 0 ? Orientation(r.Byte()) : null;
            string? words = null;
            if ((mask & 8) != 0 && (words = Words(r.String(MaxKeywordChars * 4))) is null) return null;
            var keywordOrientation = (mask & 16) != 0 ? Orientation(r.Byte()) : null;
            var source = new ChannelSource { Mode = mode, LatestCount = latest, LatestOrientation = latestOrientation, Keywords = words, KeywordOrientation = keywordOrientation, Off = (mask & 32) != 0 ? true : null };
            if (TelegramNames.IsUsername(channel) && !source.IsEmpty) (own ??= new(StringComparer.OrdinalIgnoreCase))[channel] = source;
        }
        return new MixRule
        {
            AllChannels = (flags & 1) != 0 && channels.Count == 0, Channels = channels, Take = take, Count = count,
            Orientation = orientation, Keywords = keywords, Colors = colors, PerChannel = own,
        };
    }

    private static ImageOrientation? Orientation(byte b) => b is >= (byte)ImageOrientation.Landscape and <= (byte)ImageOrientation.All ? (ImageOrientation)b : null;

    private static string? Words(string text)
    {
        var clean = Backup.CleanName(text, int.MaxValue);
        return clean.Length > MaxKeywordChars || KeywordMatcher.CountRaw(clean) > KeywordMatcher.MaxKeywords ? null : clean;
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

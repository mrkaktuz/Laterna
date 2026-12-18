using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Core.Backups;

/// <summary>
/// 0.4.4: what a backup in the person's «Збережене» holds — the channels (their order and each one's own source and
/// photos choice), the mixes and «Не показувати»; never the session, the keys, the phone number, the screens or the app's
/// settings. The file: «LTRNBK», the format's version, then the JSON deflated. Not encrypted (Saved Messages are a cloud
/// chat — PRIVACY says so).
/// </summary>
public sealed class BackupData
{
    public const int CurrentFormat = 1;

    public int Format { get; set; } = CurrentFormat;
    /// <summary>The installation that made it (a random id kept on the device, not the hardware's).</summary>
    public string Install { get; set; } = "";
    public List<string> Channels { get; set; } = [];
    /// <summary>A channel's own source (what to take), as in the settings.</summary>
    public Dictionary<string, ChannelSource>? Sources { get; set; }
    /// <summary>The person's «Брати зменшені фото» per channel (only what they chose; Laterna's own choice is made again).</summary>
    public Dictionary<string, bool>? Photos { get; set; }
    public List<Mix> Mixes { get; set; } = [];
    public List<string> Hidden { get; set; } = [];
}

/// <summary>Why a backup cannot be read.</summary>
public enum BackupProblem { None, Broken, TooLarge, Newer }

public static class Backup
{
    private static readonly byte[] Magic = "LTRNBK"u8.ToArray();
    /// <summary>A backup file above this is not read (a real one is a few KB; 20 mixes of 1000 pictures ≈ 1 MB packed).</summary>
    public const int MaxPacked = 4 * 1024 * 1024;
    /// <summary>Unpacked above this — a «bomb»: not read on.</summary>
    public const int MaxUnpacked = 32 * 1024 * 1024;
    public const int MaxHidden = 20_000;

    public static byte[] Pack(BackupData data)
    {
        using var ms = new MemoryStream();
        ms.Write(Magic);
        ms.WriteByte((byte)data.Format);
        using (var z = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            JsonSerializer.Serialize(z, data, CoreJsonContext.Default.BackupData);
        return ms.ToArray();
    }

    /// <summary>Reads a file nobody vouches for: within the limits, cleaned (<see cref="Clean"/>); never throws.</summary>
    public static (BackupData? Data, BackupProblem Problem) Unpack(byte[] file)
    {
        if (file.Length > MaxPacked) return (null, BackupProblem.TooLarge);
        if (file.Length < Magic.Length + 2 || !file.AsSpan(0, Magic.Length).SequenceEqual(Magic)) return (null, BackupProblem.Broken);
        var format = file[Magic.Length];
        if (format > BackupData.CurrentFormat) return (null, BackupProblem.Newer);
        if (format == 0) return (null, BackupProblem.Broken);
        try
        {
            using var z = new DeflateStream(new MemoryStream(file, Magic.Length + 1, file.Length - Magic.Length - 1), CompressionMode.Decompress);
            using var json = new MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = z.Read(buffer)) > 0)
            {
                json.Write(buffer, 0, n);
                if (json.Length > MaxUnpacked) return (null, BackupProblem.TooLarge);
            }
            var data = JsonSerializer.Deserialize(json.ToArray(), CoreJsonContext.Default.BackupData);
            return data is null ? (null, BackupProblem.Broken) : (Clean(data), BackupProblem.None);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            return (null, BackupProblem.Broken);
        }
    }

    /// <summary>
    /// What a backup may hold, whatever came: valid @names only, no doubles, at most the app's channels; mixes with a
    /// clean name (no control or bidi characters, ≤ <see cref="Mix.MaxName"/>), their pictures from valid channels and
    /// posts, at most <see cref="Mix.MaxManual"/> each and <see cref="Mix.MaxCustom"/> mixes of one's own; «Не
    /// показувати» bounded.
    /// </summary>
    public static BackupData Clean(BackupData d)
    {
        var channels = (d.Channels ?? []).Where(TelegramNames.IsUsername).Distinct(StringComparer.OrdinalIgnoreCase).Take(TwpSettings.MaxChannels).ToList();
        var sources = d.Sources?.Where(e => channels.Contains(e.Key, StringComparer.OrdinalIgnoreCase) && e.Value is not null)
            .ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);
        var photos = d.Photos?.Where(e => channels.Contains(e.Key, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);
        var mixes = new List<Mix>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in d.Mixes ?? [])
        {
            if (m is null || !MixStore.Sane(m) || !ids.Add(m.Id)) continue;
            m.Kind = MixKind.Custom;                                   // a backup holds the person's own mixes only
            if (mixes.Count >= Mix.MaxCustom) continue;
            m.Name = CleanName(m.Name ?? "") is { Length: > 0 } name ? name : UnnamedMix; // the merge makes it free (« 2»…)
            m.Manual = [.. m.Manual.Where(i => TelegramNames.IsUsername(i.Channel) && i.MessageId is > 0 and <= MaxMessageId
                && i.MimeType is not null && i.FileName is not null && i.Caption is not null)
                .DistinctBy(i => i.Key).Take(Mix.MaxManual)];
            m.Excluded = [.. (m.Excluded ?? []).Where(k => k is { Length: > 0 and <= 128 }).Distinct().Take(Mix.MaxManual)];
            if (m.Rule is { } rule) rule.Channels = [.. (rule.Channels ?? []).Where(TelegramNames.IsUsername).Distinct(StringComparer.OrdinalIgnoreCase).Take(TwpSettings.MaxChannels)];
            mixes.Add(m);
        }
        var hidden = (d.Hidden ?? []).Where(k => k is { Length: > 0 and <= 128 }).Distinct(StringComparer.Ordinal).Take(MaxHidden).ToList();
        return new BackupData { Format = d.Format, Install = CleanName(d.Install ?? "", 64), Channels = channels, Sources = sources, Photos = photos, Mixes = mixes, Hidden = hidden };
    }

    /// <summary>0.4.6: the name of a mix that came without one (empty, spaces or control characters only) — any language.</summary>
    public const string UnnamedMix = "Laterna";

    /// <summary>Telegram's post numbers stay below this.</summary>
    public const int MaxMessageId = int.MaxValue / 2;

    /// <summary>A name with no control, format (bidi) or private-use characters, trimmed, at most <paramref name="max"/>.</summary>
    public static string CleanName(string name, int max = Mix.MaxName)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            var cat = char.GetUnicodeCategory(ch);
            if (cat is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.PrivateUse) continue;
            sb.Append(ch);
        }
        var s = sb.ToString().Trim();
        if (s.Length > max) s = s[..max];
        if (s.Length > 0 && char.IsHighSurrogate(s[^1])) s = s[..^1];
        return s;
    }

    /// <summary>
    /// The state's fingerprint: the same channels, mixes and «Не показувати» give the same one, whatever the order of
    /// «Не показувати» and whoever made it (the time and the installation are not in it).
    /// </summary>
    public static string Fingerprint(BackupData d)
    {
        var copy = new BackupData
        {
            Format = d.Format, Install = "", Channels = d.Channels, Mixes = d.Mixes,
            Sources = d.Sources is null ? null : new(d.Sources.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
            Photos = d.Photos is null ? null : new(d.Photos.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
            Hidden = [.. d.Hidden.Order(StringComparer.Ordinal)],
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(copy, CoreJsonContext.Default.BackupData)));
    }

    /// <summary>«As just installed»: the platform's default channels, no mix of one's own, nothing hidden — never backed up by itself.</summary>
    public static bool IsFresh(BackupData d) =>
        d.Channels.Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(TwpSettings.PlatformDefaultChannels.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)
        && !d.Mixes.Any(m => m.Kind == MixKind.Custom) && d.Hidden.Count == 0 && (d.Photos?.Count ?? 0) == 0 && (d.Sources?.Count ?? 0) == 0;
}

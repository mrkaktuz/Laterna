using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Core.Backups;

/// <summary>What «Додати» left out or changed — said to the person.</summary>
public sealed record MergeReport(
    IReadOnlyList<string> ChannelsAdded,
    IReadOnlyList<string> ChannelsOverLimit,
    IReadOnlyList<string> MixesAdded,
    IReadOnlyList<string> MixesOverLimit,
    IReadOnlyList<(string From, string To)> Renamed,
    int HiddenAdded);

/// <summary>
/// 0.4.4: the two ways back from a backup, on the data alone (the stores apply the result). «Замінити все»: the channels,
/// the mixes and «Не показувати» become the backup's (the built-in mixes it lacks stay). «Додати»: the channels joined
/// (no doubles, at most <see cref="TwpSettings.MaxChannels"/> — the rest named), the mixes missing by id added (one's
/// own up to <see cref="Mix.MaxCustom"/>; a taken name → «Назва 2»), the ones there unchanged, «Не показувати» joined.
/// </summary>
public static class BackupMerge
{
    public static BackupData Replace(BackupData current, BackupData backup)
    {
        var mixes = backup.Mixes.Select(Clone).ToList();
        foreach (var builtIn in current.Mixes.Where(m => m.Kind != MixKind.Custom))
            if (!mixes.Any(m => m.Kind == builtIn.Kind)) mixes.Add(Clone(builtIn));
        return new BackupData
        {
            Install = current.Install,
            Channels = backup.Channels.Count > 0 ? [.. backup.Channels] : [.. current.Channels], // never no channel at all
            Sources = backup.Sources is null ? null : new(backup.Sources, StringComparer.OrdinalIgnoreCase),
            Photos = backup.Photos is null ? null : new(backup.Photos, StringComparer.OrdinalIgnoreCase),
            Mixes = mixes,
            Hidden = [.. backup.Hidden],
        };
    }

    public static (BackupData Result, MergeReport Report) Add(BackupData current, BackupData backup)
    {
        var channels = current.Channels.ToList();
        var added = new List<string>();
        var over = new List<string>();
        foreach (var c in backup.Channels)
        {
            if (channels.Contains(c, StringComparer.OrdinalIgnoreCase)) continue;
            if (channels.Count >= TwpSettings.MaxChannels) { over.Add(c); continue; }
            channels.Add(c);
            added.Add(c);
        }
        var sources = current.Sources is null ? new Dictionary<string, ChannelSource>(StringComparer.OrdinalIgnoreCase) : new(current.Sources, StringComparer.OrdinalIgnoreCase);
        var photos = current.Photos is null ? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) : new(current.Photos, StringComparer.OrdinalIgnoreCase);
        foreach (var c in added)
        {
            if (backup.Sources?.TryGetValue(c, out var s) == true) sources[c] = s;
            if (backup.Photos?.TryGetValue(c, out var p) == true) photos[c] = p;
        }
        var mixes = current.Mixes.Select(Clone).ToList();
        var mixesAdded = new List<string>();
        var mixesOver = new List<string>();
        var renamed = new List<(string, string)>();
        foreach (var m in backup.Mixes.Where(m => m.Kind == MixKind.Custom))
        {
            if (mixes.Any(x => x.Id == m.Id)) continue;                                   // there: unchanged
            if (mixes.Count(x => x.Kind == MixKind.Custom) >= Mix.MaxCustom) { mixesOver.Add(m.Name); continue; }
            var copy = Clone(m);
            var name = FreeName(copy.Name, mixes);
            if (name != copy.Name) { renamed.Add((copy.Name, name)); copy.Name = name; }
            mixes.Add(copy);
            mixesAdded.Add(copy.Name);
        }
        var hidden = current.Hidden.ToList();
        var known = hidden.ToHashSet(StringComparer.Ordinal);
        var hiddenAdded = 0;
        foreach (var k in backup.Hidden) if (known.Add(k)) { hidden.Add(k); hiddenAdded++; }
        var result = new BackupData
        {
            Install = current.Install, Channels = channels, Mixes = mixes, Hidden = hidden,
            Sources = sources.Count > 0 ? sources : null, Photos = photos.Count > 0 ? photos : null,
        };
        return (result, new MergeReport(added, over, mixesAdded, mixesOver, renamed, hiddenAdded));
    }

    /// <summary>The name, else «Назва 2», «Назва 3»… — free among the mixes (case-insensitive), within the name's length.</summary>
    public static string FreeName(string name, IReadOnlyList<Mix> mixes)
    {
        bool Taken(string n) => mixes.Any(m => string.Equals(m.Name, n, StringComparison.OrdinalIgnoreCase));
        if (!Taken(name)) return name;
        for (var i = 2; ; i++)
        {
            var suffix = " " + i;
            var candidate = (name.Length + suffix.Length > Mix.MaxName ? name[..(Mix.MaxName - suffix.Length)] : name) + suffix;
            if (!Taken(candidate)) return candidate;
        }
    }

    private static Mix Clone(Mix m) => System.Text.Json.JsonSerializer.Deserialize(
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new MixesFile { Mixes = [m] }, CoreJsonContext.Default.MixesFile), CoreJsonContext.Default.MixesFile)!.Mixes[0];
}

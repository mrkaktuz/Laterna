using System.Text.Json;
using Twp.Core.Settings;

namespace Twp.Core.Mixes;

/// <summary>mixes.json: the list of mixes in their order.</summary>
public sealed class MixesFile
{
    public int Version { get; set; } = 1;
    public List<Mix> Mixes { get; set; } = [];
}

/// <summary>Why a change of the mixes was refused (the page says so at the field).</summary>
public enum MixError
{
    None,
    NameEmpty,
    NameTooLong,
    NameTaken,
    TooMany,
    NotFound,
    BuiltIn,
    ManualFull,
}

/// <summary>
/// 0.3.0: the mixes, kept in mixes.json (a damaged file is set aside). Every change is checked here and written at once.
/// 0.3.1: no built-in mixes — a new install has none, every mix can be renamed and removed, at most
/// <see cref="Mix.MaxCustom"/> in all. The built-in ones of 0.3.0-dev become own ones on load (same id, so the screens
/// keep them; named in the app's language; content, rule and way of placing kept); more than the limit stay, only no
/// new one can be made then.
/// </summary>
public sealed class MixStore
{
    public const long MaxBytes = 64L * 1024 * 1024;
    private readonly string _path;
    private readonly Lock _gate = new();
    private List<Mix> _mixes;

    /// <param name="builtInName">The name a 0.3.0-dev built-in mix gets (the app's language: mig.new / mig.fav / mig.bw).</param>
    public MixStore(string path, Func<MixKind, string>? builtInName = null)
    {
        _path = path;
        JsonFile.CleanStaleTemps(path);
        _mixes = Load(path, out _unreadable) ?? [];
        if (_mixes.Any(m => m.Kind != MixKind.Custom))
        {
            foreach (var m in _mixes.Where(m => m.Kind != MixKind.Custom))
            {
                var name = (builtInName?.Invoke(m.Kind) ?? m.Kind switch { MixKind.New => "New from channels", MixKind.Favorites => "Favourites", _ => "Black & white" }).Trim();
                if (name.Length > Mix.MaxName) name = name[..Mix.MaxName];
                // A name of one's own already taken: "Name 2", "Name 3"…
                var unique = name;
                for (var n = 2; _mixes.Any(o => o != m && string.Equals(o.Name.Trim(), unique, StringComparison.CurrentCultureIgnoreCase)); n++)
                {
                    var suffix = $" {n}";
                    unique = name[..Math.Min(name.Length, Mix.MaxName - suffix.Length)].TrimEnd() + suffix; // stays within MaxName
                }
                m.Name = unique;
                m.Kind = MixKind.Custom;
            }
            Migrated = true;
            try { Save(pictures: false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Mixes not saved after the move to 0.3.1 ({ex.GetType().Name})."); }
            AppLog.Info("Built-in mixes of 0.3.0-dev became own ones.");
        }
    }

    /// <summary>The built-in mixes of 0.3.0-dev were made own ones at this start.</summary>
    public bool Migrated { get; }

    /// <summary>No more mixes can be made (<see cref="Mix.MaxCustom"/> in all).</summary>
    public bool Full { get { lock (_gate) return _mixes.Count >= Mix.MaxCustom; } }

    private static List<Mix>? Load(string path, out bool unreadable)
    {
        unreadable = false;
        try
        {
            var bytes = JsonFile.ReadLimited(path, MaxBytes, "Mixes");
            if (bytes is null) return null;
            var file = JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.MixesFile);
            if (file?.Mixes is not { } list) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var ok = new List<Mix>();
            foreach (var m in list)
            {
                if (m is null || !seen.Add(m.Id ?? "") || !Sane(m)) continue;
                ok.Add(m);
            }
            return ok;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            JsonFile.SetAside(path, "Mixes", ex.GetType().Name);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The file is there but cannot be read now — it must not be written over with an empty list.
            AppLog.Warn($"Mixes not read ({ex.GetType().Name}); nothing is written over them in this run.");
            unreadable = true;
            return null;
        }
    }

    /// <summary>A snapshot of the mixes in their order.</summary>
    /// <summary>Copies (the sync reads them while the page edits the store; the store's own objects never leave it).</summary>
    public IReadOnlyList<Mix> All { get { lock (_gate) return [.. _mixes.Select(m => m.Copy())]; } }

    public Mix? Find(string id) { lock (_gate) return _mixes.FirstOrDefault(m => m.Id == id)?.Copy(); }

    /// <summary>The store's own object (changes go to it, under the lock).</summary>
    private Mix? Own(string id) { lock (_gate) return _mixes.FirstOrDefault(m => m.Id == id); }

    public event Action? Changed;

    /// <summary>What the mixes give changed (not a new name or way of placing): the engine works out what to download.</summary>
    public event Action? PicturesChanged;

    /// <summary>The file could not be read (I/O): this run keeps its changes in memory and writes nothing over it.</summary>
    private readonly bool _unreadable;

    private MixError Save(bool pictures = true)
    {
        if (_unreadable)
        {
            Changed?.Invoke();
            if (pictures) PicturesChanged?.Invoke();
            return MixError.None;
        }
        byte[] bytes;
        lock (_gate) bytes = JsonSerializer.SerializeToUtf8Bytes(new MixesFile { Mixes = _mixes }, CoreJsonContext.Default.MixesFile);
        lock (JsonFile.LockFor(_path)) JsonFile.WriteAtomic(_path, bytes);
        Changed?.Invoke();
        if (pictures) PicturesChanged?.Invoke();
        return MixError.None;
    }

    private MixError CheckName(string name, string? except)
    {
        var n = name.Trim();
        if (n.Length == 0) return MixError.NameEmpty;
        if (n.Length > Mix.MaxName) return MixError.NameTooLong;
        lock (_gate)
            if (_mixes.Any(m => m.Id != except && string.Equals(m.Name.Trim(), n, StringComparison.CurrentCultureIgnoreCase)))
                return MixError.NameTaken;
        return MixError.None;
    }

    /// <summary>0.4.4: the mixes become these (a backup's way back; the caller merged them — <see cref="Twp.Core.Backups.BackupMerge"/>).</summary>
    public MixError ReplaceAll(IReadOnlyList<Mix> mixes)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ok = mixes.Select(m => m.Copy()).Where(m => seen.Add(m.Id ?? "") && Sane(m)).Take(Mix.MaxCustom).ToList();
        lock (_gate) { _mixes.Clear(); _mixes.AddRange(ok); }
        return Save();
    }

    /// <summary>
    /// A mix as it may be kept (the file, a backup — nobody vouches for either): an id, a known kind and way of placing,
    /// a name, its lists, a rule with its lists and its count in range; automatic only with a rule. False — left out.
    /// </summary>
    public static bool Sane(Mix m)
    {
        if (string.IsNullOrWhiteSpace(m.Id) || m.Id.Length > 64 || !Enum.IsDefined(m.Kind) || !Enum.IsDefined(m.Fit)) return false;
        m.Name ??= "";
        m.Manual = m.Manual?.Where(i => i is not null).Take(Mix.MaxManual).ToList() ?? [];
        m.Excluded ??= [];
        if (m.Auto && m.Rule is null) m.Auto = false;
        if (m.Rule is { } r)
        {
            r.Channels ??= [];
            r.Colors = r.Colors?.Where(Enum.IsDefined).ToList() ?? [];
            r.Keywords ??= "";
            if (!Enum.IsDefined(r.Take)) r.Take = MixTake.Latest;
            if (!Enum.IsDefined(r.Orientation)) r.Orientation = ImageOrientation.Portrait;
            r.Count = Math.Clamp(r.Count, 1, Mix.MaxManual);
        }
        return true;
    }

    /// <summary>A new mix of the person's own: automatic with a rule, or static (a snapshot of <paramref name="pictures"/>, or empty).</summary>
    public (MixError Error, Mix? Mix) Create(string name, MixRule? rule, bool auto, IReadOnlyList<ChannelImage>? pictures = null, WallpaperFit fit = WallpaperFit.Fill)
    {
        if (CheckName(name, null) is var e and not MixError.None) return (e, null);
        var mix = new Mix { Name = name.Trim(), Auto = auto && rule is not null, Rule = rule, Manual = [.. (pictures ?? []).Take(Mix.MaxManual)], Fit = fit };
        lock (_gate)
        {
            if (_mixes.Count >= Mix.MaxCustom) return (MixError.TooMany, null);
            _mixes.Add(mix);
        }
        return (Save(), mix);
    }

    public MixError Rename(string id, string name)
    {
        var mix = Own(id);
        if (mix is null) return MixError.NotFound;
        if (!mix.Renamable) return MixError.BuiltIn;
        if (CheckName(name, id) is var e and not MixError.None) return e;
        lock (_gate) mix.Name = name.Trim();
        return Save(pictures: false);
    }

    public MixError Remove(string id)
    {
        lock (_gate)
        {
            var mix = _mixes.FirstOrDefault(m => m.Id == id);
            if (mix is null) return MixError.NotFound;
            if (!mix.Removable) return MixError.BuiltIn;
            _mixes.Remove(mix);
        }
        return Save();
    }

    /// <summary>Pictures put into a mix by hand (taken out of its "excluded" if they were there).</summary>
    public MixError Add(string id, IReadOnlyList<ChannelImage> pictures)
    {
        lock (_gate)
        {
            var mix = _mixes.FirstOrDefault(m => m.Id == id);
            if (mix is null) return MixError.NotFound;
            var have = new HashSet<string>(mix.Manual.Select(i => i.Key), StringComparer.Ordinal);
            var fresh = pictures.Where(p => have.Add(p.Key)).ToList();
            if (mix.Manual.Count + fresh.Count > Mix.MaxManual) return MixError.ManualFull;
            mix.Manual.AddRange(fresh);
            var keys = new HashSet<string>(pictures.Select(p => p.Key), StringComparer.Ordinal);
            mix.Excluded.RemoveAll(keys.Contains);
        }
        return Save();
    }

    /// <summary>"Remove from this mix": out of the hand-added ones; one the rule gives is excluded from this mix.</summary>
    public MixError Take(string id, IReadOnlyList<ChannelImage> pictures)
    {
        lock (_gate)
        {
            var mix = _mixes.FirstOrDefault(m => m.Id == id);
            if (mix is null) return MixError.NotFound;
            var keys = new HashSet<string>(pictures.Select(p => p.Key), StringComparer.Ordinal);
            mix.Manual.RemoveAll(i => keys.Contains(i.Key));
            if (mix.Auto) foreach (var k in keys) if (!mix.Excluded.Contains(k)) mix.Excluded.Add(k);
        }
        return Save();
    }

    /// <summary>
    /// "Add" from a channel's choice: as many as fit (a mix holds at most <see cref="Mix.MaxManual"/> by hand); the new
    /// ones added and the ones that did not fit. Already there — not counted, not doubled.
    /// </summary>
    public (MixError Error, IReadOnlyList<ChannelImage> Added, int Left) AddUpTo(string id, IReadOnlyList<ChannelImage> pictures, Func<ChannelImage, bool> alreadyIn)
    {
        List<ChannelImage> fresh;
        int left;
        lock (_gate)
        {
            var mix = _mixes.FirstOrDefault(m => m.Id == id);
            if (mix is null) return (MixError.NotFound, [], 0);
            var have = new HashSet<string>(mix.Manual.Select(i => i.Key), StringComparer.Ordinal);
            var wanted = pictures.Where(p => !alreadyIn(p) && have.Add(p.Key)).ToList();
            var room = Math.Max(0, Mix.MaxManual - mix.Manual.Count);
            fresh = wanted.Take(room).ToList();
            left = wanted.Count - fresh.Count;
            mix.Manual.AddRange(fresh);
            var keys = new HashSet<string>(pictures.Select(p => p.Key), StringComparer.Ordinal);
            mix.Excluded.RemoveAll(keys.Contains);
        }
        Save();
        return (left > 0 ? MixError.ManualFull : MixError.None, fresh, left);
    }

    /// <summary>"Undo" of an "Add": the hand-added ones go (nothing is excluded).</summary>
    public MixError Unadd(string id, IReadOnlyCollection<string> keys)
    {
        lock (_gate)
        {
            var mix = _mixes.FirstOrDefault(m => m.Id == id);
            if (mix is null) return MixError.NotFound;
            mix.Manual.RemoveAll(i => keys.Contains(i.Key));
        }
        return Save();
    }

    /// <summary>"Undo" of a removal from an automatic mix: the rule gives the picture again (it is not added by hand).</summary>
    public MixError Unexclude(string id, IReadOnlyCollection<string> keys)
    {
        lock (_gate)
        {
            var mix = _mixes.FirstOrDefault(m => m.Id == id);
            if (mix is null) return MixError.NotFound;
            mix.Excluded.RemoveAll(keys.Contains);
        }
        return Save();
    }

    public MixError SetFit(string id, WallpaperFit fit)
    {
        var mix = Own(id);
        if (mix is null) return MixError.NotFound;
        // Windows 0.4.1: Tile and Center too (only Windows offers them); Span is not a mix's way.
        lock (_gate) mix.Fit = fit is WallpaperFit.Fit or WallpaperFit.Stretch or WallpaperFit.Tile or WallpaperFit.Center ? fit : WallpaperFit.Fill;
        return Save(pictures: false);
    }

    public MixError SetRule(string id, MixRule rule)
    {
        var mix = Own(id);
        if (mix is null) return MixError.NotFound;
        if (!mix.Auto) return MixError.BuiltIn; // a static mix has no rule (turning one into the other: backlog)
        lock (_gate) mix.Rule = rule;
        return Save();
    }

    /// <summary>
    /// 0.4.6 («Видалити звідусіль»): the channel's pictures leave every mix (added by hand and taken out), the rules stop
    /// naming it; a rule left with no channel stays — an empty mix, not removed. Whether anything changed.
    /// </summary>
    public bool ForgetChannel(string channel)
    {
        var name = channel.Trim().TrimStart('@');
        var keyPrefix = name.ToLowerInvariant() + "/";
        var changed = false;
        lock (_gate)
            foreach (var m in _mixes)
            {
                changed |= m.Manual.RemoveAll(i => string.Equals(i.Channel, name, StringComparison.OrdinalIgnoreCase)) > 0;
                changed |= m.Excluded.RemoveAll(k => k.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase)) > 0;
                if (m.Rule is not { } r) continue;
                changed |= r.Channels.RemoveAll(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase)) > 0;
                if (r.PerChannel is { } own && own.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) is { } key)
                {
                    own.Remove(key);
                    if (own.Count == 0) r.PerChannel = null;
                    changed = true;
                }
            }
        if (changed) Save();
        return changed;
    }
}

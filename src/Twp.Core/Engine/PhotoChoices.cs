using System.Text.Json;

namespace Twp.Core.Engine;

/// <summary>
/// 0.4.2: per channel, whether its compressed photos (posts with a photo, not a file) are taken — photos.json. The
/// person's choice («Брати стиснені фото»), or, untouched, what Laterna decided once from the channel's newest posts
/// (no files, some photos → on). Laterna never changes a choice the person made.
/// </summary>
public sealed class PhotoChoices(string file)
{
    private readonly object _gate = new();
    private readonly object _saving = new(); // one write at a time, always of the newest state
    private Dictionary<string, Entry>? _map;
    private bool _damaged;

    /// <summary>One channel: the person's choice (null — untouched), Laterna's own decision, and whether it looked.</summary>
    public sealed record Entry(bool? Chosen = null, bool Auto = false, bool Checked = false);

    public Entry Of(string channel)
    {
        lock (_gate) return Map().TryGetValue(channel, out var e) ? e : new Entry();
    }

    /// <summary>Photos are taken from this channel: the person's choice, else Laterna's.</summary>
    public bool Takes(string channel) => Of(channel) is { } e && (e.Chosen ?? e.Auto);

    /// <summary>The person's choice (from then on Laterna's own decision does not count).</summary>
    public void Choose(string channel, bool on) => Change(channel, e => e with { Chosen = on });

    /// <summary>Laterna looked at the channel's newest posts: photos on when it had no files but some photos.</summary>
    public bool Decide(string channel, int files, int photos)
    {
        // A damaged photos.json (set aside as .corrupt) may have held the person's choices: Laterna turns nothing on by
        // itself after it — never photos against a choice it lost (looked at, so not asked again); the switch still works.
        bool damaged;
        lock (_gate) { Map(); damaged = _damaged; }
        var on = !damaged && files == 0 && photos > 0;
        Change(channel, e => e.Checked ? e : e with { Auto = on, Checked = true });
        return on;
    }

    /// <summary>0.4.4: the person's own choices (a backup holds these; Laterna's own are made again).</summary>
    public IReadOnlyDictionary<string, bool> Chosen()
    {
        lock (_gate) return Map().Where(e => e.Value.Chosen is not null).ToDictionary(e => e.Key, e => e.Value.Chosen!.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The channels in the list keep their choices; the others' go (with a sync, as the index's).</summary>
    public void Keep(IEnumerable<string> channels)
    {
        var keep = channels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        lock (_gate) { if (Map().Keys.Where(k => !keep.Contains(k)).ToList() is not { Count: > 0 } gone) return; foreach (var k in gone) _map!.Remove(k); }
        Save();
    }

    /// <summary>«Почати з нуля»: every choice goes (Laterna looks at each channel again); the channels that had one.</summary>
    public IReadOnlyList<string> Clear()
    {
        List<string> had;
        bool wasDamaged;
        lock (_gate) { had = [.. Map().Keys]; wasDamaged = _damaged; _map!.Clear(); _damaged = false; }
        // As a new install: the damaged file's trace goes too, Laterna decides again.
        if (wasDamaged) try { File.Delete(file + ".corrupt"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (had.Count > 0 || wasDamaged) Save();
        return had;
    }

    private void Change(string channel, Func<Entry, Entry> change)
    {
        lock (_gate)
        {
            var map = Map();
            var before = map.TryGetValue(channel, out var e) ? e : new Entry();
            var after = change(before);
            if (after == before) return;
            map[channel] = after;
        }
        Save();
    }

    private Dictionary<string, Entry> Map()
    {
        if (_map is not null) return _map;
        _map = new(StringComparer.OrdinalIgnoreCase);
        _damaged = File.Exists(file + ".corrupt");
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(file)) is { } read)
                foreach (var (k, v) in read)
                    if (k.Length is > 0 and <= 64 && v is not null) _map[k] = v;
        }
        catch (JsonException ex)
        {
            AppLog.Warn($"photos.json not read ({ex.GetType().Name}): set aside; no photos taken until chosen again, none turned on by Laterna.");
            _damaged = true;
            try { File.Move(file, file + ".corrupt", overwrite: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"photos.json not read ({ex.GetType().Name}): no photos taken until chosen again.");
        }
        return _map;
    }

    private void Save()
    {
        lock (_saving) // the copy is taken inside: a later write never loses to an earlier one
        {
            Dictionary<string, Entry> copy;
            lock (_gate) copy = new(Map(), StringComparer.OrdinalIgnoreCase);
            try
            {
                var tmp = file + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(copy));
                File.Move(tmp, file, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn($"photos.json not saved ({ex.GetType().Name}).");
            }
        }
    }
}

using System.Text;

namespace Twp.Core.Engine;

/// <summary>
/// 0.4.2: the tiny inline preview Telegram sends with each post (a ~1 KB JPEG, "stripped thumbnail"), kept per channel in
/// previews\&lt;channel&gt;.bin — a tile shows it blurred at once, also offline, before its thumbnail comes. One small file
/// a channel (≈ 0.5–1 MB for its 500 pictures), written whole (a temp file moved into place); a damaged or missing
/// file is simply no previews.
/// </summary>
public sealed class PreviewStore(string dir)
{
    private const string Magic = "LTPV1";
    /// <summary>A preview larger than this is not one (Telegram's are ~0.5–2 KB once made a JPEG).</summary>
    public const int MaxBytes = 8 * 1024;
    /// <summary>At most this many a channel (its newest by the order they came).</summary>
    public const int MaxPerChannel = 1500;

    private readonly object _gate = new();
    private readonly object _saving = new(); // one write at a time, always of the newest state
    private readonly Dictionary<string, OrderedDictionary<string, byte[]>> _channels = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _dirty = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The preview of a picture (its <see cref="ChannelImage.Key"/>), or null.</summary>
    public byte[]? Of(ChannelImage image)
    {
        lock (_gate) return Load(image.Channel).TryGetValue(image.Key, out var jpeg) ? jpeg : null;
    }

    /// <summary>Keeps the previews that came (written by <see cref="Save"/>).</summary>
    public void Add(IEnumerable<(ChannelImage Image, byte[] Jpeg)> previews) =>
        Add(previews.Select(p => (p.Image.Channel, p.Image.Key, p.Jpeg)));

    /// <summary>The same by a picture's channel and key (<see cref="ChannelImage.Key"/>: "channel/documentId").</summary>
    public void Add(IEnumerable<(string Channel, string Key, byte[] Jpeg)> previews)
    {
        lock (_gate)
            foreach (var (channel, key, jpeg) in previews)
            {
                if (jpeg is not { Length: > 0 and <= MaxBytes }) continue;
                var map = Load(channel);
                if (map.TryGetValue(key, out var had) && had.AsSpan().SequenceEqual(jpeg)) continue;
                if (!map.ContainsKey(key) && map.Count >= MaxPerChannel) map.RemoveAt(0); // the oldest kept
                map[key] = jpeg;
                _dirty.Add(channel);
            }
    }

    /// <summary>Writes the channels that changed.</summary>
    public void Save()
    {
        lock (_saving) // the copies are taken inside: a later write never loses to an earlier one
        {
            List<(string Channel, List<KeyValuePair<string, byte[]>> Map)> todo;
            lock (_gate)
            {
                todo = [.. _dirty.Select(c => (c, _channels[c].ToList()))];
                _dirty.Clear();
            }
            foreach (var (channel, map) in todo)
            {
                try { Write(channel, map); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    AppLog.Warn($"Previews not saved ({ex.GetType().Name}).");
                    lock (_gate) _dirty.Add(channel); // tried again with the next save
                }
            }
        }
    }

    /// <summary>Reads a channel's file now (off the UI thread, before its page shows tiles).</summary>
    public void Warm(string channel)
    {
        lock (_gate) if (_channels.ContainsKey(channel)) return;
        var read = Read(channel); // outside the lock: the UI's Of for other channels does not wait for the disk
        lock (_gate) _channels.TryAdd(channel, read);
    }

    /// <summary>The channels in the list keep their files; the others' go (with a sync, as the index's).</summary>
    public void Keep(IEnumerable<string> channels)
    {
        lock (_saving) KeepUnderSave(channels);
    }

    private void KeepUnderSave(IEnumerable<string> channels) // a save in progress never writes a removed channel's file again
    {
        var keep = channels.Select(c => c.ToLowerInvariant() + ".bin").ToHashSet(StringComparer.OrdinalIgnoreCase);
        lock (_gate)
            foreach (var c in _channels.Keys.Where(c => !keep.Contains(c.ToLowerInvariant() + ".bin")).ToList()) { _channels.Remove(c); _dirty.Remove(c); }
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.bin", SearchOption.TopDirectoryOnly))
                if (!keep.Contains(f.Name) && !f.Attributes.HasFlag(FileAttributes.ReparsePoint)) f.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Previews of removed channels not deleted ({ex.GetType().Name})."); }
    }

    /// <summary>Tests: the file of a channel.</summary>
    internal string? PathOf(string channel) =>
        channel.Length is > 0 and <= 64 && channel.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? Path.Combine(dir, channel.ToLowerInvariant() + ".bin") : null;

    private OrderedDictionary<string, byte[]> Load(string channel)
    {
        if (_channels.TryGetValue(channel, out var map)) return map;
        map = Read(channel);
        _channels[channel] = map;
        return map;
    }

    private OrderedDictionary<string, byte[]> Read(string channel)
    {
        OrderedDictionary<string, byte[]> map = [];
        if (PathOf(channel) is not { } path || !File.Exists(path)) return map;
        try
        {
            using var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8);
            if (r.ReadString() != Magic) return map;
            var count = r.ReadInt32();
            if (count is < 0 or > MaxPerChannel) return map;
            for (var i = 0; i < count; i++)
            {
                var key = r.ReadString();
                var len = r.ReadInt32();
                if (len is <= 0 or > MaxBytes) { map.Clear(); return map; }
                map[key] = r.ReadBytes(len);
            }
        }
        catch (Exception ex) when (ex is IOException or EndOfStreamException or UnauthorizedAccessException or FormatException)
        {
            map.Clear(); // a damaged file: no previews (the next pages bring them again)
        }
        return map;
    }

    private void Write(string channel, List<KeyValuePair<string, byte[]>> map)
    {
        if (PathOf(channel) is not { } path) return;
        Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        using (var w = new BinaryWriter(File.Create(tmp), Encoding.UTF8))
        {
            w.Write(Magic);
            w.Write(map.Count);
            foreach (var (key, jpeg) in map)
            {
                w.Write(key);
                w.Write(jpeg.Length);
                w.Write(jpeg);
            }
        }
        File.Move(tmp, path, overwrite: true);
    }
}

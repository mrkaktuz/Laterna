using System.Text.Json;
using Twp.Core.Settings;

namespace Twp.Core;

public interface IBlacklist
{
    bool Contains(string imageKey);
}

/// <summary>
/// "Don't show this": image keys (<see cref="ChannelImage.Key"/>) kept in hidden.json across restarts.
/// One instance per file in the app (the engine owns it): instances do not see each other's changes.
/// </summary>
public sealed class Blacklist : IBlacklist
{
    private readonly string _path;
    private readonly HashSet<string> _keys;
    private readonly Lock _gate = new();

    private Blacklist(string path, HashSet<string> keys)
    {
        _path = path;
        _keys = keys;
    }

    public const long MaxBytes = 4 * 1024 * 1024;

    /// <summary>rc.12: how many pictures of the channel are hidden (keys are "channel/document").</summary>
    public int CountIn(string channel)
    {
        var prefix = channel.ToLowerInvariant() + "/";
        lock (_gate) return _keys.Count(k => k.StartsWith(prefix, StringComparison.Ordinal));
    }

    public static Blacklist Load(string path)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        JsonFile.CleanStaleTemps(path);
        try
        {
            var bytes = JsonFile.ReadLimited(path, MaxBytes, "Hidden images list");
            if (bytes is not null)
                foreach (var k in JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.StringArray) ?? [])
                    if (!string.IsNullOrWhiteSpace(k)) keys.Add(k);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            JsonFile.SetAside(path, "Hidden images list", ex.GetType().Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Hidden images list cannot be read ({ex.GetType().Name}); starting empty.");
        }
        return new Blacklist(path, keys);
    }

    public int Count { get { lock (_gate) return _keys.Count; } }

    public bool Contains(string imageKey) { lock (_gate) return _keys.Contains(imageKey); }

    /// <summary>Hides an image. The list changes in memory only after it was written to disk.</summary>
    public void Add(string imageKey)
    {
        lock (_gate)
        {
            if (_keys.Contains(imageKey)) return;
            Save(_keys.Append(imageKey));
            _keys.Add(imageKey);
        }
    }

    /// <summary>Shows a hidden image again (ticked in the gallery). False when it was not hidden.</summary>
    public bool Remove(string imageKey)
    {
        lock (_gate)
        {
            if (!_keys.Contains(imageKey)) return false;
            Save(_keys.Where(k => k != imageKey));
            _keys.Remove(imageKey);
            return true;
        }
    }

    /// <summary>0.4.4: the hidden pictures' keys (a backup).</summary>
    public IReadOnlyList<string> Keys { get { lock (_gate) return [.. _keys]; } }

    /// <summary>0.4.4: the list becomes these keys (a backup's way back).</summary>
    public void ReplaceAll(IEnumerable<string> keys)
    {
        lock (_gate)
        {
            var list = keys.Distinct(StringComparer.Ordinal).ToList();
            Save(list);
            _keys.Clear();
            foreach (var k in list) _keys.Add(k);
        }
    }

    /// <summary>Clears the list ("Show hidden images again").</summary>
    public void Clear()
    {
        lock (_gate)
        {
            Save([]);
            _keys.Clear();
        }
    }

    private void Save(IEnumerable<string> keys) =>
        JsonFile.WriteAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(keys.Order(StringComparer.Ordinal).ToArray(), CoreJsonContext.Default.StringArray));
}

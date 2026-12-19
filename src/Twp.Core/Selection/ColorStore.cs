using System.Text.Json;
using Twp.Core.Settings;

namespace Twp.Core;

/// <summary>
/// 0.3.0: colour labels of the downloaded pictures, by their cache file name (unique and stable per picture), kept in
/// colors.json: the label and the tone shares it came from. Written in batches (a label a second at most).
/// </summary>
public sealed class ColorStore
{
    public const long MaxBytes = 32 * 1024 * 1024; // 0.4.8: 10 channels × 3000 labels take ≈ 10 MB (was 8 MiB for 500 a channel)

    /// <summary>Labels of another version of the classifier are decided again (kept with each label as "v").</summary>
    public const int Algorithm = 1;
    private readonly string _path;
    private readonly Dictionary<string, ColorInfo> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private bool _dirty;
    private Task _flush = Task.CompletedTask;

    public ColorStore(string path)
    {
        _path = path;
        JsonFile.CleanStaleTemps(path);
        try
        {
            var bytes = JsonFile.ReadLimited(path, MaxBytes, "Colour labels");
            if (bytes is null) return;
            using var doc = JsonDocument.Parse(bytes);
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.Object || !p.Value.TryGetProperty("v", out var ver) || !ver.TryGetInt32(out var vn) || vn != Algorithm
                    || !p.Value.TryGetProperty("tag", out var t)
                    || !Enum.TryParse<ColorTag>(t.GetString(), ignoreCase: true, out var tag) || !Enum.IsDefined(tag)) continue;
                var shares = new Dictionary<ColorTag, double>();
                if (p.Value.TryGetProperty("shares", out var sh) && sh.ValueKind == JsonValueKind.Object)
                    foreach (var s in sh.EnumerateObject())
                        if (Enum.TryParse<ColorTag>(s.Name, ignoreCase: true, out var st) && s.Value.TryGetDouble(out var v)) shares[st] = v;
                var colourful = p.Value.TryGetProperty("colourful", out var c) && c.TryGetDouble(out var cv) ? cv : 0;
                _items[p.Name] = new ColorInfo(tag, shares, colourful);
            }
        }
        catch (JsonException) { JsonFile.SetAside(path, "Colour labels", "JsonException"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Colour labels not read ({ex.GetType().Name})."); }
    }

    public ColorInfo? Of(string cacheFileName)
    {
        lock (_gate) return _items.TryGetValue(cacheFileName, out var i) ? i : null;
    }

    public int Count { get { lock (_gate) return _items.Count; } }

    public void Set(string cacheFileName, ColorInfo info)
    {
        lock (_gate)
        {
            _items[cacheFileName] = info;
            _dirty = true;
            if (_flush.IsCompleted) _flush = Task.Delay(1000).ContinueWith(_ => Flush(), TaskScheduler.Default);
        }
    }

    /// <summary>Labels of pictures no longer in the cache go (the file stays small).</summary>
    public void Keep(ISet<string> cacheFileNames)
    {
        lock (_gate)
        {
            foreach (var k in _items.Keys.Where(k => !cacheFileNames.Contains(k)).ToList()) { _items.Remove(k); _dirty = true; }
        }
        Flush();
    }

    public void Flush()
    {
        byte[] bytes;
        lock (_gate)
        {
            if (!_dirty) return;
            _dirty = false;
            // Written by hand (no reflection: the phone's trimmed build has none).
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = false }))
            {
                w.WriteStartObject();
                foreach (var (name, info) in _items)
                {
                    w.WriteStartObject(name);
                    w.WriteNumber("v", Algorithm);
                    w.WriteString("tag", info.Tag.ToString().ToLowerInvariant());
                    w.WriteStartObject("shares");
                    foreach (var (tone, share) in info.Shares) w.WriteNumber(tone.ToString().ToLowerInvariant(), share);
                    w.WriteEndObject();
                    w.WriteNumber("colourful", info.Colourful);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            bytes = ms.ToArray();
        }
        try { lock (JsonFile.LockFor(_path)) JsonFile.WriteAtomic(_path, bytes); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Colour labels not saved ({ex.GetType().Name})."); lock (_gate) _dirty = true; }
    }
}

using System.Text.Json;
using Twp.Core.Settings;

namespace Twp.Core;

/// <summary>
/// Images ticked in the gallery (stage 2), kept in selection.json with what is needed to download them again (the
/// index may be reset or lost), saved on every change. The file is not trusted: invalid entries are dropped on load.
/// One instance per file in the app (the engine owns it).
/// </summary>
public sealed class PickedImages
{
    /// <summary>At most this many images can be ticked.</summary>
    public const int Max = 1000;
    /// <summary>As index.json: 1000 entries with escaped captions fit easily.</summary>
    public const long MaxBytes = 32L * 1024 * 1024;
    /// <summary>Captions are kept short here (the gallery shows two lines): the file stays small.</summary>
    public const int MaxCaption = 256;

    private readonly string _path;
    private readonly Dictionary<string, ChannelImage> _images;
    private readonly Lock _gate = new();
    /// <summary>The file exists but could not be read (locked, I/O error): it is never overwritten until it is read.</summary>
    private bool _unread;

    private PickedImages(string path, Dictionary<string, ChannelImage> images, bool unread)
    {
        _path = path;
        _images = images;
        _unread = unread;
    }

    public static PickedImages Load(string path)
    {
        var (images, unread) = Read(path);
        return new PickedImages(path, images, unread);
    }

    private static (Dictionary<string, ChannelImage> Images, bool Unread) Read(string path)
    {
        var images = new Dictionary<string, ChannelImage>(StringComparer.Ordinal);
        JsonFile.CleanStaleTemps(path);
        try
        {
            var bytes = JsonFile.ReadLimited(path, MaxBytes, "Selection");
            if (bytes is not null)
            {
                var dropped = 0;
                foreach (var i in JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.ListChannelImage) ?? [])
                {
                    if (Clean(i) is { } c && images.Count < Max) images.TryAdd(c.Key, c);
                    else dropped++;
                }
                if (dropped > 0) AppLog.Warn($"Selection: {dropped} invalid entries dropped.");
            }
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            JsonFile.SetAside(path, "Selection", ex.GetType().Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Selection cannot be read ({ex.GetType().Name}); it is not overwritten until it can be.");
            return (images, true);
        }
        return (images, false);
    }

    /// <summary>Before a change: a file that could not be read is read again; if it still cannot, nothing is written.</summary>
    private void EnsureRead()
    {
        if (!_unread) return;
        var (images, unread) = Read(_path);
        if (unread) throw new IOException("selection.json cannot be read; not overwritten.");
        _images.Clear();
        foreach (var (k, v) in images) _images[k] = v;
        _unread = false;
    }

    /// <summary>The same checks as the index: a valid channel and message id, a supported image type.</summary>
    private static ChannelImage? Clean(ChannelImage? i)
    {
        if (i is null || !TelegramNames.TryParseChannel(i.Channel, out var channel)) return null;
        if (i.MessageId is <= 0 or > TelegramNames.MaxMessageId || i.Caption is null || i.FileName is null || !MimeTypes.IsSupportedImage(i.MimeType)) return null;
        var caption = i.Caption.Length > MaxCaption ? i.Caption[..MaxCaption] : i.Caption;
        if (caption.Length > 0 && char.IsHighSurrogate(caption[^1])) caption = caption[..^1];
        var fileName = i.FileName.Length > MaxCaption ? i.FileName[..MaxCaption] : i.FileName;
        return i with { Channel = channel.ToLowerInvariant(), Caption = caption, FileName = fileName };
    }

    public int Count { get { lock (_gate) return _images.Count; } }

    public bool Contains(string key) { lock (_gate) return _images.ContainsKey(key); }

    public IReadOnlyList<ChannelImage> Snapshot() { lock (_gate) return [.. _images.Values]; }

    /// <summary>Ticks an image. False when <see cref="Max"/> are ticked already. Changes memory only after the file was written.</summary>
    public bool Add(ChannelImage image)
    {
        if (Clean(image) is not { } c) throw new ArgumentException("Not a valid image.", nameof(image));
        lock (_gate)
        {
            EnsureRead();
            if (_images.ContainsKey(c.Key)) return true;
            if (_images.Count >= Max) return false;
            Save(_images.Values.Append(c));
            _images[c.Key] = c;
            return true;
        }
    }

    /// <summary>Unticks an image. False when it was not ticked.</summary>
    public bool Remove(string key)
    {
        lock (_gate)
        {
            EnsureRead();
            if (!_images.ContainsKey(key)) return false;
            Save(_images.Values.Where(i => i.Key != key));
            _images.Remove(key);
            return true;
        }
    }

    /// <summary>
    /// A mass action of the gallery (I8 Ф6) as one write: unticks <paramref name="remove"/>, then ticks
    /// <paramref name="add"/> in the given order (newest first) while fewer than <see cref="Max"/> are ticked.
    /// Changes memory only after the file was written. Returns how many were ticked and unticked.
    /// </summary>
    public (int Added, int Removed) Change(IEnumerable<ChannelImage> add, IEnumerable<string> remove)
    {
        var adds = add.Select(i => Clean(i) ?? throw new ArgumentException("Not a valid image.", nameof(add))).ToList();
        lock (_gate)
        {
            EnsureRead();
            var next = new Dictionary<string, ChannelImage>(_images, StringComparer.Ordinal);
            var removed = remove.Count(next.Remove);
            var added = 0;
            foreach (var c in adds)
            {
                if (next.ContainsKey(c.Key)) continue;
                if (next.Count >= Max) break;
                next[c.Key] = c;
                added++;
            }
            if (added == 0 && removed == 0) return (0, 0);
            Save(next.Values);
            _images.Clear();
            foreach (var (k, v) in next) _images[k] = v;
            return (added, removed);
        }
    }

    /// <summary>How many times selection.json was written (tests: one mass action = one write).</summary>
    internal int Writes;

    private void Save(IEnumerable<ChannelImage> images)
    {
        Interlocked.Increment(ref Writes);
        JsonFile.WriteAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(images.OrderBy(i => i.Key, StringComparer.Ordinal).ToList(), CoreJsonContext.Default.ListChannelImage));
    }
}

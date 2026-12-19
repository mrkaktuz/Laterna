using System.Text.RegularExpressions;

namespace Twp.Core.Engine;

/// <summary>
/// Downloaded images in the app's own cache folder. Only top-level files with the app's naming pattern are
/// ever written or deleted; links/reparse points and anything outside the folder are never touched. If the
/// cache folder itself (or its parent) is a link/junction, the cache refuses to work.
/// </summary>
public sealed partial class ImageCache
{
    private readonly string _dir;
    private readonly bool _external;
    private long _goneCheckedAt = -1;
    private bool _gone;

    /// <param name="external">
    /// Windows 0.4.1: a folder the person chose (another drive). When it is not there (the drive unplugged), the
    /// cache is <see cref="Gone"/> — nothing is read, written or deleted — until it comes back.
    /// </param>
    public ImageCache(string dir, bool external = false)
    {
        _dir = Path.GetFullPath(dir);
        _external = external;
        // A chosen folder is never made here: missing, it is gone (another drive under the same letter gets nothing).
        if (!external) Directory.CreateDirectory(_dir);
        var self = new DirectoryInfo(_dir);
        IsUnsafe = self.Exists && (IsLink(self) || (self.Parent is { } parent && IsLink(parent)));
        if (IsUnsafe) AppLog.Warn("Cache folder is a link/junction: nothing is downloaded or deleted there.");
    }

    public string Folder => _dir;

    /// <summary>The cache folder is a link/junction: downloads and eviction are disabled.</summary>
    public bool IsUnsafe { get; }

    /// <summary>
    /// Windows 0.4.1: the chosen folder is not there (its drive is gone, or the folder deleted); looked at again every
    /// few seconds — back when the folder is back. It is never made again here.
    /// </summary>
    public bool Gone
    {
        get
        {
            if (!_external) return false;
            var now = Environment.TickCount64;
            if (_goneCheckedAt >= 0 && now - _goneCheckedAt < 3000) return _gone;
            _goneCheckedAt = now;
            bool gone;
            try { gone = !Directory.Exists(_dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { gone = true; }
            if (gone != _gone) AppLog.Info(gone ? "Cache folder gone (its drive is not there)." : "Cache folder back.");
            return _gone = gone;
        }
    }

    /// <summary>
    /// Windows 0.4.1: while the cache is being moved — no new downloads or deletions (reading goes on). 0.4.7: setting it
    /// waits for the engine's own holds (a clearing, a channel removed) to end; a hold never lifts it.
    /// </summary>
    public bool Frozen
    {
        get { lock (_holdGate) return _frozen; }
        set
        {
            lock (_holdGate)
            {
                // 0.4.8: while it waits, no new file starts moving in and no new hold is given (0.4.7: they still could).
                if (value) _freezing++;
                try { while (value && (_holds > 0 || _writers > 0)) Monitor.Wait(_holdGate); }
                finally { if (value) _freezing--; }
                _frozen = value;
            }
        }
    }
    private bool _frozen;
    private int _freezing;

    /// <summary>0.4.8: frozen, or a freeze waits for the holds and the moves under way (nothing new starts).</summary>
    public bool FrozenOrFreezing { get { lock (_holdGate) return _frozen || _freezing > 0; } }
    private int _holds;
    private readonly object _holdGate = new();

    /// <summary>
    /// 0.4.7: the engine's own short freeze (no download lands meanwhile) while it deletes — null when the cache is being
    /// moved (or not there): nothing is deleted then. Disposed — the downloads go on.
    /// </summary>
    public IDisposable? Hold()
    {
        lock (_holdGate)
        {
            if (_frozen || _freezing > 0 || Off) return null;
            _holds++;
            while (_writers > 0) Monitor.Wait(_holdGate);                        // a file moving in now lands first (then is cleared)
            return new Release(this);
        }
    }

    private sealed class Release(ImageCache cache) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 1) return;
            lock (cache._holdGate) { cache._holds--; Monitor.PulseAll(cache._holdGate); }
        }
    }

    /// <summary>Nothing may be written here now: a link, the folder gone, the cache being moved, or the engine deleting.</summary>
    public bool NoWrites { get { lock (_holdGate) if (_frozen || _freezing > 0 || _holds > 0) return true; return IsUnsafe || Gone; } }

    private bool Off => IsUnsafe || Gone;

    // channel_message_document.ext — exactly what ChannelImage.CacheFileName produces.
    [GeneratedRegex(@"^[a-z0-9_]{4,32}_\d{1,10}_-?\d{1,20}\.(png|jpg|webp|bmp)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex OwnFile();

    // rc.13: a file made from an original (a small copy for the player, a wallpaper ready for the screen) in derived\:
    // the original's own name + "." + a tag (letters, digits, '-') + ".png" / ".jpg".
    [GeneratedRegex(@"^(?<own>[a-z0-9_]{4,32}_\d{1,10}_-?\d{1,20}\.(png|jpg|webp|bmp))\.[a-z0-9-]{1,40}\.(png|jpg)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DerivedFile();

    [GeneratedRegex(@"^[a-z0-9-]{1,40}\.(png|jpg)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DerivedTag();

    /// <summary>rc.13: the folder of files made from the originals (inside the cache, counted in its size).</summary>
    public const string DerivedFolder = "derived";

    /// <summary>
    /// rc.13: where a file made from the original at <paramref name="originalPath"/> lives — derived\&lt;name&gt;.&lt;tag&gt;; null
    /// when the original is not an own cache file or the tag is not a plain one ("small.png", "ready-fill-1220x2712.jpg").
    /// </summary>
    public static string? DerivedFor(string originalPath, string tag)
    {
        var name = Path.GetFileName(originalPath);
        var dir = Path.GetDirectoryName(Path.GetFullPath(originalPath));
        if (dir is null || !OwnFile().IsMatch(name) || !DerivedTag().IsMatch(tag)) return null;
        return Path.Combine(dir, DerivedFolder, name + "." + tag);
    }

    private string DerivedDir => Path.Combine(_dir, DerivedFolder);

    /// <summary>Own derived files (no links, nothing outside derived\).</summary>
    public IReadOnlyList<FileInfo> DerivedFiles()
    {
        if (Off || !Directory.Exists(DerivedDir) || IsLink(new DirectoryInfo(DerivedDir))) return [];
        return new DirectoryInfo(DerivedDir).EnumerateFiles("*", SearchOption.TopDirectoryOnly)
            .Where(f => !IsLink(f) && DerivedFile().IsMatch(f.Name)).ToList();
    }

    /// <summary>The files made from one original (its name); deleted with it.</summary>
    private IEnumerable<FileInfo> DerivedOf(string originalName, IReadOnlyList<FileInfo> derived) =>
        derived.Where(f => DerivedFile().Match(f.Name) is { Success: true } m && string.Equals(m.Groups["own"].Value, originalName, StringComparison.OrdinalIgnoreCase));

    /// <summary>rc.13, at start: derived files whose original is gone (an older version deleted it, an interrupted run).</summary>
    public int CleanOrphanDerived()
    {
        var originals = new HashSet<string>(Files().Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        var n = 0;
        foreach (var f in DerivedFiles())
            if (DerivedFile().Match(f.Name) is { Success: true } m && !originals.Contains(m.Groups["own"].Value) && TryDelete(f)) n++;
        // Writes interrupted half way (a file is written as <name>.tmp and moved into place).
        if (!Off && Directory.Exists(DerivedDir) && !IsLink(new DirectoryInfo(DerivedDir)))
            foreach (var f in new DirectoryInfo(DerivedDir).EnumerateFiles("*.tmp", SearchOption.TopDirectoryOnly))
                if (!IsLink(f)) TryDelete(f);
        return n;
    }

    // Download in progress: own name + random suffix (never an existing file or link).
    [GeneratedRegex(@"^(?<own>[a-z0-9_]{4,32}_\d{1,10}_-?\d{1,20}\.(png|jpg|webp|bmp))\.[0-9a-f]{32}\.part\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PartFile();

    /// <summary>Full path of an image in the cache. Throws if the name would not be an own top-level file.</summary>
    public string PathOf(ChannelImage image)
    {
        var name = image.CacheFileName;
        var path = Path.GetFullPath(Path.Combine(_dir, name));
        if (!OwnFile().IsMatch(name) || !string.Equals(Path.GetDirectoryName(path), _dir, StringComparison.Ordinal))
            throw new InvalidOperationException("Unexpected cache file name.");
        return path;
    }

    public bool Has(ChannelImage image)
    {
        if (Off || !OwnFile().IsMatch(image.CacheFileName)) return false;
        var fi = new FileInfo(PathOf(image));
        return fi.Exists && fi.Length > 0 && !IsLink(fi);
    }

    /// <summary>
    /// Opens a brand-new temp file for a download (CreateNew: never writes through an existing file or link).
    /// Commit with <see cref="Commit"/>.
    /// </summary>
    public (FileStream Stream, string PartPath) CreatePart(ChannelImage image)
    {
        if (NoWrites) throw new InvalidOperationException(IsUnsafe ? "Cache folder is a link/junction." : "Cache folder is being moved or not there.");
        var part = $"{PathOf(image)}.{Guid.NewGuid():N}.part";
        return (new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None), part);
    }

    /// <summary>Moves a finished download into place (retried briefly: antivirus/indexer may hold files).</summary>
    public void Commit(string partPath, ChannelImage image)
    {
        // 0.4.6: a download that was on its way when the cache froze (cleared, moved) does not land in it; 0.4.7: a hold
        // or a freeze waits for a move into the cache already started (the check and the move are one step for them).
        using var writing = Writing();
        BeforeMove?.Invoke(); // tests: a move under way
        var target = PathOf(image);
        if (File.Exists(target) && IsLink(new FileInfo(target))) File.Delete(target); // replace a link, never follow it
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(partPath, target, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 3 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100 * attempt);
            }
        }
    }

    private int _writers;

    /// <summary>Tests: runs inside <see cref="Commit"/> once the move counts as under way.</summary>
    internal Action? BeforeMove { get; set; }

    /// <summary>0.4.7: a file being moved into the cache — refused while held or frozen; a hold and a freeze wait for it.</summary>
    private IDisposable Writing()
    {
        lock (_holdGate)
        {
            if (_frozen || _freezing > 0 || _holds > 0 || IsUnsafe || Gone) throw new IOException("The cache takes no files now.");
            _writers++;
        }
        return new WriterDone(this);
    }

    private sealed class WriterDone(ImageCache cache) : IDisposable
    {
        public void Dispose() { lock (cache._holdGate) { cache._writers--; Monitor.PulseAll(cache._holdGate); } }
    }

    /// <summary>The cache folder.</summary>
    public string Dir => _dir;

    /// <summary>An own top-level image name (channel_message_document.ext).</summary>
    public bool IsOwnName(string name) => OwnFile().IsMatch(name);

    /// <summary>0.3.1: a master copy (a part file) moved over its original, as a download is (never through a link).</summary>
    public void CommitFile(string partPath, string name)
    {
        if (!OwnFile().IsMatch(name)) throw new InvalidOperationException("Unexpected cache file name.");
        using var writing = Writing();
        var target = Path.Combine(_dir, name);
        if (File.Exists(target) && IsLink(new FileInfo(target))) File.Delete(target);
        for (var attempt = 1; ; attempt++)
        {
            try { File.Move(partPath, target, overwrite: true); return; }
            catch (Exception ex) when (attempt < 3 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(100 * attempt); }
        }
    }

    /// <summary>Removes leftovers of interrupted downloads (only own temp files, never links).</summary>
    public void CleanPartials()
    {
        if (NoWrites) return;
        foreach (var f in new DirectoryInfo(_dir).EnumerateFiles("*.part", SearchOption.TopDirectoryOnly))
            if (!IsLink(f) && PartFile().IsMatch(f.Name)) TryDelete(f);
    }

    /// <summary>Own image files in the cache (no links, nothing outside the folder).</summary>
    public IReadOnlyList<FileInfo> Files() =>
        Off ? [] : new DirectoryInfo(_dir).EnumerateFiles("*", SearchOption.TopDirectoryOnly).Where(IsOwnPlainFile).ToList();

    /// <summary>The originals and the files made from them (rc.13).</summary>
    public long TotalBytes() => Files().Sum(f => f.Length) + DerivedFiles().Sum(f => f.Length);

    /// <summary>
    /// Deletes files until the total is ≤ <paramref name="limitBytes"/>: first files not in
    /// <paramref name="keep"/>, oldest first, then the oldest kept ones. <paramref name="protect"/>
    /// (the wallpaper on screen) is never deleted; with <paramref name="onlyUnkept"/> kept files are not touched
    /// either. Names compare case-insensitively. Returns the deleted file names.
    /// </summary>
    public IReadOnlyList<string> Evict(long limitBytes, ISet<string> keep, string? protect, bool onlyUnkept = false)
    {
        if (Frozen) return []; // 0.4.1: the cache is being moved — what is copied stays
        var keepCi = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
        var files = Files();
        var derived = DerivedFiles();
        var total = files.Sum(f => f.Length) + derived.Sum(f => f.Length);
        var deleted = new List<string>();
        if (total <= limitBytes) return deleted;
        var order = files
            .Where(f => !string.Equals(f.Name, protect, StringComparison.OrdinalIgnoreCase))
            .Where(f => !onlyUnkept || !keepCi.Contains(f.Name))
            .OrderBy(f => keepCi.Contains(f.Name) ? 1 : 0)
            .ThenBy(f => f.LastWriteTimeUtc);
        foreach (var f in order)
        {
            if (total <= limitBytes) break;
            var size = f.Length;
            if (!TryDelete(f)) continue;
            total -= size;
            deleted.Add(f.Name);
            // rc.13: what was made from it goes with it.
            foreach (var d in DerivedOf(f.Name, derived)) { var ds = d.Length; if (TryDelete(d)) total -= ds; }
        }
        return deleted;
    }

    /// <summary>0.3.2: removes a picture's file and what was made from it (a channel's older pictures beyond its limit).</summary>
    public bool Remove(ChannelImage image)
    {
        if (NoWrites) return false;
        var f = new FileInfo(PathOf(image));
        if (!f.Exists || !IsOwnPlainFile(f)) return false;
        var derived = DerivedFiles();
        if (!TryDelete(f)) return false;
        foreach (var d in DerivedOf(f.Name, derived)) TryDelete(d);
        return true;
    }

    /// <summary>
    /// 0.4.6: the clearing with its progress — every file not in <paramref name="keep"/> and not <paramref name="protect"/>
    /// (with what was made from it), one by one; <paramref name="step"/> after each with (files done, files in all, bytes
    /// done, bytes in all). Returns the bytes freed and the files that could not go (in use).
    /// </summary>
    public (long Freed, int Left) Clear(ISet<string> keep, string? protect, Action<int, int, long, long>? step)
    {
        if (Off) return (0, 0); // frozen by the clearing itself is fine: nothing else writes meanwhile
        var derived = DerivedFiles();
        var keepCi = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
        var files = Files().Where(f => !keepCi.Contains(f.Name) && !string.Equals(f.Name, protect, StringComparison.OrdinalIgnoreCase))
            .Select(f => (File: f, With: DerivedOf(f.Name, derived).ToList())).ToList();
        var total = files.Sum(x => x.File.Length + x.With.Sum(d => d.Length));
        long freed = 0;
        var left = 0;
        for (var i = 0; i < files.Count; i++)
        {
            var (f, with) = files[i];
            var size = f.Length;
            if (TryDelete(f)) { freed += size; foreach (var d in with) { var ds = d.Length; if (TryDelete(d)) freed += ds; } }
            else left++;
            step?.Invoke(i + 1, files.Count, freed, total);
        }
        return (freed, left);
    }

    /// <summary>0.4.6: removes the files whose name <paramref name="match"/> takes, with what was made from them; how many.</summary>
    public int RemoveWhere(Func<string, bool> match)
    {
        if (Off) return 0; // frozen by the caller is fine: it removes, nothing lands meanwhile
        var derived = DerivedFiles();
        var removed = 0;
        foreach (var f in Files().Where(f => match(f.Name)))
        {
            if (!TryDelete(f)) continue;
            removed++;
            foreach (var d in DerivedOf(f.Name, derived)) TryDelete(d);
        }
        return removed;
    }

    private bool IsOwnPlainFile(FileInfo f) =>
        !IsLink(f) && string.Equals(Path.GetDirectoryName(f.FullName), _dir, StringComparison.Ordinal) && OwnFile().IsMatch(f.Name);

    private static bool IsLink(FileSystemInfo f) => f.Attributes.HasFlag(FileAttributes.ReparsePoint) || f.LinkTarget is not null;

    private static bool TryDelete(FileInfo f)
    {
        try { f.Delete(); return true; }
        catch (IOException) { return false; }          // e.g. open without FILE_SHARE_DELETE
        catch (UnauthorizedAccessException) { return false; }
    }
}

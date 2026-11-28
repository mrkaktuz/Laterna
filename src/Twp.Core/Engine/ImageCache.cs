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

    public ImageCache(string dir)
    {
        _dir = Path.GetFullPath(dir);
        Directory.CreateDirectory(_dir);
        var self = new DirectoryInfo(_dir);
        IsUnsafe = IsLink(self) || (self.Parent is { } parent && IsLink(parent));
        if (IsUnsafe) AppLog.Warn("Cache folder is a link/junction: nothing is downloaded or deleted there.");
    }

    public string Folder => _dir;

    /// <summary>The cache folder is a link/junction: downloads and eviction are disabled.</summary>
    public bool IsUnsafe { get; }

    // channel_message_document.ext — exactly what ChannelImage.CacheFileName produces.
    [GeneratedRegex(@"^[a-z0-9_]{4,32}_\d{1,10}_-?\d{1,20}\.(png|jpg|webp|bmp)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex OwnFile();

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
        if (IsUnsafe || !OwnFile().IsMatch(image.CacheFileName)) return false;
        var fi = new FileInfo(PathOf(image));
        return fi.Exists && fi.Length > 0 && !IsLink(fi);
    }

    /// <summary>
    /// Opens a brand-new temp file for a download (CreateNew: never writes through an existing file or link).
    /// Commit with <see cref="Commit"/>.
    /// </summary>
    public (FileStream Stream, string PartPath) CreatePart(ChannelImage image)
    {
        if (IsUnsafe) throw new InvalidOperationException("Cache folder is a link/junction.");
        var part = $"{PathOf(image)}.{Guid.NewGuid():N}.part";
        return (new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None), part);
    }

    /// <summary>Moves a finished download into place (retried briefly: antivirus/indexer may hold files).</summary>
    public void Commit(string partPath, ChannelImage image)
    {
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

    /// <summary>Removes leftovers of interrupted downloads (only own temp files, never links).</summary>
    public void CleanPartials()
    {
        if (IsUnsafe) return;
        foreach (var f in new DirectoryInfo(_dir).EnumerateFiles("*.part", SearchOption.TopDirectoryOnly))
            if (!IsLink(f) && PartFile().IsMatch(f.Name)) TryDelete(f);
    }

    /// <summary>Own image files in the cache (no links, nothing outside the folder).</summary>
    public IReadOnlyList<FileInfo> Files() =>
        IsUnsafe ? [] : new DirectoryInfo(_dir).EnumerateFiles("*", SearchOption.TopDirectoryOnly).Where(IsOwnPlainFile).ToList();

    public long TotalBytes() => Files().Sum(f => f.Length);

    /// <summary>
    /// Deletes files until the total is ≤ <paramref name="limitBytes"/>: first files not in
    /// <paramref name="keep"/>, oldest first, then the oldest kept ones. <paramref name="protect"/>
    /// (the wallpaper on screen) is never deleted; with <paramref name="onlyUnkept"/> kept files are not touched
    /// either. Names compare case-insensitively. Returns the deleted file names.
    /// </summary>
    public IReadOnlyList<string> Evict(long limitBytes, ISet<string> keep, string? protect, bool onlyUnkept = false)
    {
        var keepCi = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
        var files = Files();
        var total = files.Sum(f => f.Length);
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
            if (TryDelete(f)) { total -= size; deleted.Add(f.Name); }
        }
        return deleted;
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

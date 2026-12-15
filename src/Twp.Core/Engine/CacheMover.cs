namespace Twp.Core.Engine;

/// <summary>Why a folder is not taken for the cache (nothing is started then).</summary>
public enum CacheMoveRefusal { None, ReadOnly, Space, Nested, Same, Network, Link }

public enum CacheMoveStage { Copying, Checking, Cleaning }

public enum CacheMoveResult { Moved, MovedOldLeft, Stopped, Failed, FailedSpace }

public readonly record struct CacheMoveProgress(CacheMoveStage Stage, long Done, long Total);

/// <summary>
/// Windows 0.4.1: moves the downloaded pictures to a folder the person chose — copies the own files (the originals and
/// derived\), copies again what changed meanwhile, checks every size, then switches the cache there and only then
/// deletes the old files. Stopped or failed — what was copied is deleted, and the cache stays where it was. Only the
/// cache's own files are ever copied or deleted (the patterns of <see cref="ImageCache"/>), never a link.
/// </summary>
public static class CacheMover
{
    /// <summary>The cache goes into its own folder inside the chosen one (the person's files there are never touched).</summary>
    public const string FolderName = "Laterna cache";

    /// <summary>The room kept free on the new drive beyond the cache's size.</summary>
    public const long Reserve = 1L << 30;

    public static string TargetIn(string picked) => Path.Combine(Path.GetFullPath(picked), FolderName);

    /// <summary>
    /// Whether <paramref name="target"/> can take a cache of <paramref name="size"/> now in <paramref name="current"/>:
    /// a local folder (not a network one), not the same folder, not one inside the other — also under another name (a
    /// junction, a link, subst, a short name: found by a probe file, not by the paths' spelling), no link on its way,
    /// enough room (size + 1 GB), writable.
    /// </summary>
    /// <param name="freeOf">The free space of a folder's drive (tests); null — the drive's own.</param>
    public static (CacheMoveRefusal Refusal, long Need, long Free) Check(string current, string target, long size, Func<string, long?>? freeOf = null)
    {
        if (IsNetwork(target)) return (CacheMoveRefusal.Network, 0, 0);
        string a = Norm(current), b = Norm(target);
        if (b.Length >= MaxPath) return (CacheMoveRefusal.ReadOnly, 0, 0); // the next start would not take it (AppPaths)
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return (CacheMoveRefusal.Same, 0, 0);
        if (Inside(a, b) || Inside(b, a)) return (CacheMoveRefusal.Nested, 0, 0);
        if (LinkOnTheWay(b)) return (CacheMoveRefusal.Link, 0, 0); // the cache refuses a linked folder (ImageCache.IsUnsafe)
        var need = size + Reserve;
        var free = (freeOf ?? DriveFree)(b);
        if (free is { } f && f < need) return (CacheMoveRefusal.Space, need, f);
        var made = !Directory.Exists(b);
        try
        {
            Directory.CreateDirectory(b);
            var probe = Path.Combine(b, $".laterna-probe-{Guid.NewGuid():N}");
            File.WriteAllBytes(probe, [1]);
            File.Delete(probe);
            if (Alias(a, b) is { } alias) { if (made) Directory.Delete(b); return (alias, 0, 0); }
            if (made) Directory.Delete(b); // made again by the move itself (a cancelled question leaves nothing)
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            if (made) try { Directory.Delete(b); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return (CacheMoveRefusal.ReadOnly, 0, 0);
        }
        return (CacheMoveRefusal.None, need, free ?? 0);
    }

    /// <summary>Paths the next start reads back (<see cref="AppPaths"/>): shorter than this.</summary>
    public const int MaxPath = 260;

    /// <summary>A UNC path or a mapped network drive: refused (a gone share would hang the checks of the window).</summary>
    public static bool IsNetwork(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)) return true;
        try { return Path.GetPathRoot(path) is { Length: > 0 } root && OperatingSystem.IsWindows() && new DriveInfo(root).DriveType == DriveType.Network; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>The folder or one above it is a link / junction (a cloud folder's placeholder too).</summary>
    private static bool LinkOnTheWay(string dir)
    {
        for (var d = new DirectoryInfo(dir); d is not null; d = d.Parent)
        {
            if (!d.Exists) continue;
            if (d.Parent is null) break; // the drive's root
            if (d.Attributes.HasFlag(FileAttributes.ReparsePoint) || d.LinkTarget is not null) return true;
        }
        return false;
    }

    /// <summary>
    /// The two folders are one (or one is inside the other) under other names: a probe file written in one is looked for
    /// through the other's path and its parents.
    /// </summary>
    internal static CacheMoveRefusal? Alias(string current, string target)
    {
        if (!Directory.Exists(current) || !Directory.Exists(target)) return null;
        bool SeenFrom(string writeIn, string lookFrom, out bool itself)
        {
            itself = false;
            var name = $".laterna-same-{Guid.NewGuid():N}";
            var probe = Path.Combine(writeIn, name);
            File.WriteAllBytes(probe, [1]);
            try
            {
                var at = 0;
                for (var d = new DirectoryInfo(lookFrom); d is not null; d = d.Parent, at++)
                    if (File.Exists(Path.Combine(d.FullName, name))) { itself = at == 0; return true; }
                return false;
            }
            finally { try { File.Delete(probe); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }
        if (SeenFrom(current, target, out var same)) return same ? CacheMoveRefusal.Same : CacheMoveRefusal.Nested; // the target is in the cache
        if (SeenFrom(target, current, out _)) return CacheMoveRefusal.Nested;                                       // the cache is in the target
        return null;
    }

    /// <summary>
    /// Copies <paramref name="from"/> (frozen by the caller: no downloads, no deletions meanwhile) to
    /// <paramref name="to"/>, calls <paramref name="switchTo"/> once all is there and checked, then deletes the old files.
    /// </summary>
    public static async Task<CacheMoveResult> MoveAsync(ImageCache from, string to, Func<string, Task> switchTo, IProgress<CacheMoveProgress>? progress, CancellationToken ct)
    {
        to = Norm(to);
        var made = new List<string>();
        var files = Own(from);
        var total = files.Sum(f => f.File.Length);
        long done = 0;
        try
        {
            Directory.CreateDirectory(to);
            var lastReport = 0L;
            foreach (var (file, rel) in files)
            {
                ct.ThrowIfCancellationRequested();
                await CopyAsync(file, Path.Combine(to, rel), made, n =>
                {
                    done += n;
                    if (done - lastReport >= 4L << 20 || done == total) { lastReport = done; progress?.Report(new(CacheMoveStage.Copying, done, total)); }
                }, ct).ConfigureAwait(false);
            }
            progress?.Report(new(CacheMoveStage.Copying, total, total));
            // What came or changed meanwhile (a download that was half way, a master copy written over its original).
            progress?.Report(new(CacheMoveStage.Checking, 0, 0));
            ct.ThrowIfCancellationRequested();
            foreach (var (file, rel) in Own(from))
            {
                file.Refresh();
                if (!file.Exists) continue;
                var dest = new FileInfo(Path.Combine(to, rel));
                if (!dest.Exists || dest.Length != file.Length || dest.LastWriteTimeUtc != file.LastWriteTimeUtc)
                    await CopyAsync(file, dest.FullName, made, _ => { }, ct).ConfigureAwait(false);
            }
            foreach (var (file, rel) in Own(from))
            {
                file.Refresh();
                var dest = new FileInfo(Path.Combine(to, rel));
                if (file.Exists && (!dest.Exists || dest.Length != file.Length))
                {
                    AppLog.Warn("Cache move: a copied file does not match its original.");
                    Undo(to, made);
                    return CacheMoveResult.Failed;
                }
            }
        }
        catch (OperationCanceledException)
        {
            Undo(to, made);
            AppLog.Info("Cache move stopped.");
            return CacheMoveResult.Stopped;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Undo(to, made);
            var full = ex is IOException io && IsDiskFull(io);
            AppLog.Warn($"Cache move failed ({ex.GetType().Name}{(full ? ", disk full" : "")}).");
            return full ? CacheMoveResult.FailedSpace : CacheMoveResult.Failed;
        }
        // Once more before the switch: the copy is not the cache itself under another name, and the cache can work there.
        bool? alias;
        try { alias = Alias(Norm(from.Dir), to) is not null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { alias = null; } // not known: nothing is deleted
        if (alias != false || new ImageCache(to, external: true).IsUnsafe)
        {
            AppLog.Warn(alias is null ? "Cache move: the folders could not be compared." : "Cache move: the new folder is the old one under another name, or a linked folder.");
            if (alias == false) Undo(to, made); // never delete through an alias of the cache (or what may be one)
            return CacheMoveResult.Failed;
        }
        await switchTo(to).ConfigureAwait(false); // the cache there, the screens' pictures put again from it
        progress?.Report(new(CacheMoveStage.Cleaning, 0, 0));
        // The old files: only now (the new cache is in use); what cannot go is left and said.
        var left = 0;
        foreach (var (file, _) in Own(from))
            try { file.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { left++; }
        foreach (var dir in new[] { Path.Combine(from.Dir, ImageCache.DerivedFolder), from.Dir })
            try { if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        AppLog.Info($"Cache moved: {files.Count} files, {total / 1048576} MB{(left > 0 ? $"; {left} old files left" : "")}.");
        return left > 0 ? CacheMoveResult.MovedOldLeft : CacheMoveResult.Moved;
    }

    /// <summary>
    /// A move interrupted by the process's end: what was copied to <paramref name="to"/> goes (own files only); the
    /// cache stayed where it was.
    /// </summary>
    public static void CleanInterrupted(string to, string cacheNow)
    {
        try
        {
            if (!Directory.Exists(to)) return;
            if (Directory.Exists(cacheNow) && Alias(Norm(cacheNow), Norm(to)) is not null) return; // the cache itself under another name: nothing goes
            var cache = new ImageCache(to, external: true);
            if (cache.IsUnsafe) return;
            Undo(Norm(to), [.. Own(cache).Select(f => f.File.FullName)]);
            foreach (var dir in new[] { to, Path.Combine(to, ImageCache.DerivedFolder) })
                if (Directory.Exists(dir))
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.copying", SearchOption.TopDirectoryOnly))
                        if (!f.Attributes.HasFlag(FileAttributes.ReparsePoint) && cache.IsOwnName(OwnNameOf(f.Name))) f.Delete();
            Undo(Norm(to), []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Cache move leftovers not removed ({ex.GetType().Name})."); }
    }

    /// <summary>"x.jpg.copying" → "x.jpg"; a derived "x.jpg.small.jpg.copying" → "x.jpg" (the original's name).</summary>
    private static string OwnNameOf(string copying)
    {
        var name = copying[..^".copying".Length];
        var parts = name.Split('.');
        return parts.Length >= 2 ? parts[0] + "." + parts[1] : name;
    }

    private static List<(FileInfo File, string Rel)> Own(ImageCache cache) =>
        [.. cache.Files().Select(f => (f, f.Name)), .. cache.DerivedFiles().Select(f => (f, Path.Combine(ImageCache.DerivedFolder, f.Name)))];

    private static async Task<bool> CopyAsync(FileInfo source, string dest, List<string> made, Action<long> copied, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var part = dest + ".copying";
        try
        {
            await using (var input = new FileStream(source.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, useAsync: true))
            await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 20];
                int n;
                while ((n = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    copied(n);
                }
            }
            File.Move(part, dest, overwrite: true);
            File.SetLastWriteTimeUtc(dest, source.LastWriteTimeUtc); // the eviction's order is by this time
            if (!made.Contains(dest)) made.Add(dest);
            return true;
        }
        catch (FileNotFoundException)
        {
            TryDelete(part); // the original went meanwhile: nothing to move
            return false;
        }
        catch
        {
            TryDelete(part);
            throw;
        }
    }

    private static void Undo(string to, List<string> made)
    {
        foreach (var f in made) TryDelete(f);
        foreach (var dir in new[] { Path.Combine(to, ImageCache.DerivedFolder), to })
            try { if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>ERROR_DISK_FULL / ERROR_HANDLE_DISK_FULL on Windows, ENOSPC elsewhere.</summary>
    internal static bool IsDiskFull(IOException ex) => (ex.HResult & 0xFFFF) is 112 or 39 || ex.HResult == 28;

    private static long? DriveFree(string folder)
    {
        try { return Path.GetPathRoot(folder) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private static string Norm(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool Inside(string dir, string maybeParent) =>
        dir.StartsWith(maybeParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}

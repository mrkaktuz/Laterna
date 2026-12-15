using Twp.Core.Engine;

namespace Twp.Core.Tests.Windows;

/// <summary>Windows 0.4.1: moving the cache to another folder — copied, checked, switched, the old files deleted.</summary>
public sealed class CacheMoverTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("laterna-move");
    private string Old => Path.Combine(_root.FullName, "cache");
    private string New => Path.Combine(_root.FullName, "other", CacheMover.FolderName);

    public void Dispose() { try { _root.Delete(true); } catch (IOException) { } }

    private ImageCache Filled(int files = 3, int size = 1000)
    {
        var cache = new ImageCache(Old);
        Directory.CreateDirectory(Path.Combine(Old, ImageCache.DerivedFolder));
        for (var i = 1; i <= files; i++)
        {
            var name = $"vizualhub_{i}_{100 + i}.jpg";
            File.WriteAllBytes(Path.Combine(Old, name), Enumerable.Repeat((byte)i, size).ToArray());
            File.SetLastWriteTimeUtc(Path.Combine(Old, name), new DateTime(2026, 12, i, 0, 0, 0, DateTimeKind.Utc));
            File.WriteAllBytes(Path.Combine(Old, ImageCache.DerivedFolder, name + ".small.jpg"), [9, 9]);
        }
        File.WriteAllText(Path.Combine(Old, "notes.txt"), "not ours");                // never copied or deleted
        return cache;
    }

    [Fact]
    public async Task AllIsCopiedCheckedSwitchedAndTheOldFilesGo()
    {
        var cache = Filled();
        string? switched = null;
        var stages = new List<CacheMoveStage>();
        var result = await CacheMover.MoveAsync(cache, New, d => { switched = d; return Task.CompletedTask; }, new SyncProgress(p => stages.Add(p.Stage)), TestContext.Current.CancellationToken);
        Assert.Equal(CacheMoveResult.Moved, result);
        Assert.Equal(New, switched);
        Assert.Equal(3, Directory.GetFiles(New, "*.jpg").Length);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(New, ImageCache.DerivedFolder)).Length);
        Assert.Equal(new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Combine(New, "vizualhub_2_102.jpg"))); // the eviction's order kept
        Assert.Empty(Directory.GetFiles(Old, "*.jpg"));
        Assert.True(File.Exists(Path.Combine(Old, "notes.txt")));                       // not ours: stays (and so does the folder)
        Assert.Equal([CacheMoveStage.Copying, CacheMoveStage.Checking, CacheMoveStage.Cleaning], stages.Distinct());
    }

    [Fact]
    public async Task StoppedTheCopiesGoAndTheCacheStays()
    {
        var cache = Filled();
        using var cts = new CancellationTokenSource();
        string? switched = null;
        var result = await CacheMover.MoveAsync(cache, New, d => { switched = d; return Task.CompletedTask; }, new SyncProgress(p => { if (p.Stage == CacheMoveStage.Copying && p.Done > 0) cts.Cancel(); }), cts.Token);
        Assert.Equal(CacheMoveResult.Stopped, result);
        Assert.Null(switched);
        Assert.False(Directory.Exists(New) && Directory.EnumerateFiles(New, "*", SearchOption.AllDirectories).Any());
        Assert.Equal(3, Directory.GetFiles(Old, "*.jpg").Length);
    }

    [Fact]
    public void SameNestedAndSpaceAreRefusedBeforeAnything()
    {
        Filled();
        Assert.Equal(CacheMoveRefusal.Same, CacheMover.Check(Old, Old + Path.DirectorySeparatorChar, 10).Refusal);
        Assert.Equal(CacheMoveRefusal.Nested, CacheMover.Check(Old, Path.Combine(Old, "x"), 10).Refusal);
        Assert.Equal(CacheMoveRefusal.Nested, CacheMover.Check(Old, _root.FullName, 10).Refusal);
        var (refusal, need, free) = CacheMover.Check(Old, New, 5L << 30, _ => 2L << 30);
        Assert.Equal(CacheMoveRefusal.Space, refusal);
        Assert.Equal((5L << 30) + CacheMover.Reserve, need);
        Assert.Equal(2L << 30, free);
        Assert.False(Directory.Exists(New));                                            // nothing made
        Assert.Equal(CacheMoveRefusal.None, CacheMover.Check(Old, New, 10, _ => 100L << 30).Refusal);
        Assert.False(Directory.Exists(New));                                            // the check leaves no folder behind
    }

    [Fact]
    public void TheChosenFolderGetsItsOwnSubfolder() =>
        Assert.Equal(Path.Combine(Path.GetFullPath(_root.FullName), "Laterna cache"), CacheMover.TargetIn(_root.FullName));

    [Fact]
    public void AnInterruptedMoveLeavesNothingOfItsOwnBehind()
    {
        Directory.CreateDirectory(Path.Combine(New, ImageCache.DerivedFolder));
        File.WriteAllBytes(Path.Combine(New, "vizualhub_1_101.jpg"), [1]);
        File.WriteAllBytes(Path.Combine(New, "vizualhub_2_102.jpg.copying"), [1]);
        File.WriteAllBytes(Path.Combine(New, ImageCache.DerivedFolder, "vizualhub_1_101.jpg.small.jpg"), [1]);
        CacheMover.CleanInterrupted(New, Old);
        Assert.False(Directory.Exists(New));
    }

    [Fact]
    public void AGoneFolderIsNotReadOrWritten()
    {
        var dir = Path.Combine(_root.FullName, "nowhere-drive-folder");
        var gone = new ImageCache(dir, external: true);
        Assert.True(gone.Gone);                                                         // not there: gone, and not made here
        Assert.False(Directory.Exists(dir));
        Assert.True(gone.NoWrites);
        Directory.CreateDirectory(dir);
        var back = new ImageCache(dir, external: true);
        Assert.False(back.Gone);                                                        // the folder is back
        Assert.False(back.NoWrites);
        back.Frozen = true;
        gone = back;
        Assert.True(gone.NoWrites);
        Assert.Throws<InvalidOperationException>(() => gone.CreatePart(Gallery.MultiTelegram.Img("vizualhub", 1)));
    }

    [Fact]
    public void TheChosenFolderIsRememberedAndTheDefaultComesBack()
    {
        var paths = new AppPaths(_root.FullName);
        Assert.False(paths.CacheMoved);
        paths.SetCacheDir(New);
        Assert.True(paths.CacheMoved);
        Assert.Equal(New, new AppPaths(_root.FullName).CacheDir);                       // the next start reads it
        paths.SetCacheDir(null);
        Assert.False(File.Exists(paths.CacheLocationFile));
        Assert.Equal(paths.DefaultCacheDir, new AppPaths(_root.FullName).CacheDir);
        File.WriteAllText(paths.CacheLocationFile, "relative\\path");                   // not a full path: the default
        Assert.Equal(paths.DefaultCacheDir, new AppPaths(_root.FullName).CacheDir);
    }

    [Fact] // the same folder under another name (a link here; subst, a share or a short name on Windows) is found by a probe
    public void AnAliasOfTheCacheIsFound()
    {
        Filled();
        var link = Path.Combine(_root.FullName, "alias");
        Directory.CreateSymbolicLink(link, Old);
        Assert.Equal(CacheMoveRefusal.Same, CacheMover.Alias(Old, link));
        Directory.CreateDirectory(Path.Combine(Old, "inner"));
        Assert.Equal(CacheMoveRefusal.Nested, CacheMover.Alias(Old, Path.Combine(link, "inner")));
        Assert.Null(CacheMover.Alias(Old, Path.Combine(_root.FullName, "other-real")) );
        Assert.Equal(CacheMoveRefusal.Link, CacheMover.Check(Old, Path.Combine(link, "x"), 10, _ => 100L << 30).Refusal); // a link on the way
        Assert.Equal(3, Directory.GetFiles(Old, "*.jpg").Length);                       // the cache untouched
    }

    [Fact]
    public void ANetworkShareIsRefused() =>
        Assert.Equal(CacheMoveRefusal.Network, CacheMover.Check(Old, @"\\server\share\Laterna cache", 10, _ => 100L << 30).Refusal);

    [Fact]
    public void AnInterruptedMoveNeverDeletesTheCacheUnderAnotherName()
    {
        Filled();
        var link = Path.Combine(_root.FullName, "alias2");
        Directory.CreateSymbolicLink(link, Old);
        CacheMover.CleanInterrupted(link, Old);
        Assert.Equal(3, Directory.GetFiles(Old, "*.jpg").Length);
    }

    private sealed class SyncProgress(Action<CacheMoveProgress> report) : IProgress<CacheMoveProgress>
    {
        public void Report(CacheMoveProgress value) => report(value);
    }
}

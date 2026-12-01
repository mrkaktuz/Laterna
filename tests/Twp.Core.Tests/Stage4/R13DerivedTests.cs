using Twp.Core.Engine;

namespace Twp.Core.Tests.Stage4;

/// <summary>rc.13: files made from the originals (small copies, ready wallpapers) live and go with them.</summary>
public class R13DerivedTests
{
    private static string Dir() => Directory.CreateTempSubdirectory("laterna-derived").FullName;

    private static string Original(string dir, string name, int bytes)
    {
        var p = Path.Combine(dir, name);
        File.WriteAllBytes(p, new byte[bytes]);
        return p;
    }

    [Fact]
    public void ADerivedPathIsOnlyForOwnFilesAndPlainTags()
    {
        var dir = Dir();
        var own = Path.Combine(dir, "vizualhub_12_345.png");
        Assert.Equal(Path.Combine(dir, ImageCache.DerivedFolder, "vizualhub_12_345.png.small.png"), ImageCache.DerivedFor(own, "small.png"));
        Assert.Equal(Path.Combine(dir, ImageCache.DerivedFolder, "vizualhub_12_345.png.ready-fill-1220x2712.jpg"), ImageCache.DerivedFor(own, "ready-fill-1220x2712.jpg"));
        Assert.Null(ImageCache.DerivedFor(Path.Combine(dir, "notes.txt"), "small.png"));     // not an own file
        Assert.Null(ImageCache.DerivedFor(own, "../x.png"));                                   // no paths in a tag
        Assert.Null(ImageCache.DerivedFor(own, "small.exe"));
    }

    [Fact]
    public void DerivedFilesCountAndGoWithTheirOriginal()
    {
        var dir = Dir();
        var cache = new ImageCache(dir);
        var a = Original(dir, "vizualhub_1_11.png", 1000);
        var b = Original(dir, "vizualhub_2_22.png", 1000);
        File.SetLastWriteTimeUtc(a, DateTime.UtcNow.AddDays(-2));
        Directory.CreateDirectory(Path.Combine(dir, ImageCache.DerivedFolder));
        File.WriteAllBytes(ImageCache.DerivedFor(a, "small.png")!, new byte[300]);
        File.WriteAllBytes(ImageCache.DerivedFor(a, "ready-fill-10x20.jpg")!, new byte[200]);
        File.WriteAllBytes(ImageCache.DerivedFor(b, "small.png")!, new byte[300]);
        Assert.Equal(2800, cache.TotalBytes());                                                 // counted in the cache's size
        var deleted = cache.Evict(1500, new HashSet<string>(), protect: null);                  // the oldest original goes…
        Assert.Equal(["vizualhub_1_11.png"], deleted);
        Assert.False(File.Exists(ImageCache.DerivedFor(a, "small.png")));                        // …with what was made from it
        Assert.False(File.Exists(ImageCache.DerivedFor(a, "ready-fill-10x20.jpg")));
        Assert.True(File.Exists(ImageCache.DerivedFor(b, "small.png")));
        Assert.Equal(1300, cache.TotalBytes());
    }

    [Fact]
    public void OrphansAndInterruptedWritesAreCleanedAtStart()
    {
        var dir = Dir();
        var cache = new ImageCache(dir);
        var a = Original(dir, "vizualhub_1_11.png", 10);
        Directory.CreateDirectory(Path.Combine(dir, ImageCache.DerivedFolder));
        var kept = ImageCache.DerivedFor(a, "small.png")!;
        File.WriteAllBytes(kept, [1]);
        var orphan = ImageCache.DerivedFor(Path.Combine(dir, "vizualhub_9_99.png"), "small.png")!;
        File.WriteAllBytes(orphan, [1]);
        var half = kept + ".tmp";
        File.WriteAllBytes(half, [1]);
        var foreign = Path.Combine(dir, ImageCache.DerivedFolder, "notes.txt");
        File.WriteAllBytes(foreign, [1]);
        Assert.Equal(1, cache.CleanOrphanDerived());
        Assert.True(File.Exists(kept));
        Assert.False(File.Exists(orphan));
        Assert.False(File.Exists(half));
        Assert.True(File.Exists(foreign));                                                       // not ours: never touched
    }
}

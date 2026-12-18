using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Engine;

/// <summary>0.4.6: clearing the cache with its progress; the kept files stay; downloads wait meanwhile.</summary>
public sealed class CacheClearTests
{
    private sealed class Sync : IProgress<WallpaperEngine.ClearProgress>
    {
        public readonly List<WallpaperEngine.ClearProgress> Seen = [];
        public void Report(WallpaperEngine.ClearProgress value) { lock (Seen) Seen.Add(value); }
    }

    [Fact]
    public async Task ClearingReportsItsProgressAndKeepsWhatItShould()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("aa_pics", 1, 2, 3, 4, 5);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["aa_pics"], LatestCount = 10 }));
        f.Engine.SetSource(t);
        await f.SyncAsync();
        var files = Directory.GetFiles(f.Paths.CacheDir).Select(Path.GetFileName).ToList();
        var keep = f.Engine.KnownImages("aa_pics")[0].CacheFileName;
        Assert.Contains(keep, files);
        var progress = new Sync();
        var (freed, left) = f.Engine.ClearCache([keep], progress);
        Assert.True(freed > 0);
        Assert.Equal(0, left);
        Assert.Contains(keep, Directory.GetFiles(f.Paths.CacheDir).Select(Path.GetFileName));
        var last = progress.Seen[^1];
        Assert.Equal(last.TotalFiles, last.Files);                                         // the end reported
        Assert.Equal(freed, last.Bytes);
        // after: downloads write again (nothing stays frozen)
        f.Engine.ClearCache([], null);
        await f.SyncAsync();
        Assert.NotEmpty(Directory.GetFiles(f.Paths.CacheDir));
    }
}

using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>0.3.1 (RC14 В7, Е3): master copies — the Core side (the platform's maker is a fake here).</summary>
public class R031MasterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A maker that writes a copy of 100 bytes (a "smaller picture"), or keeps pictures of ≤ 2000 bytes.</summary>
    private sealed class Maker
    {
        public List<string> Made { get; } = [];
        public (int W, int H) Need = (1080, 2400);
        public Exception? Fail;

        public MasterResult? Make(string path, string part, (int W, int H) need)
        {
            lock (Made) Made.Add(Path.GetFileName(path));
            if (Fail is { } e) throw e;
            if (new FileInfo(path).Length <= 2000) return new MasterResult(false, 1000, 1000);
            File.WriteAllBytes(part, [.. File.ReadAllBytes(path).Take(100)]);
            return new MasterResult(true, need.W, need.H * 2);
        }
    }

    private static async Task<(EngineFixture F, MultiTelegram T, Maker M)> Ready(Action<MultiTelegram> posts, Action<EngineFixture, Maker>? before = null)
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        var m = new Maker();
        posts(t);
        f.Engine.MakeMaster = m.Make;
        f.Engine.MasterNeed = () => m.Need;
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        before?.Invoke(f, m);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask;
        return (f, t, m);
    }

    private static ChannelImage Big(int id, long size = 50_000) => MultiTelegram.Img("a_pics", id, size: size);

    private static string PathOf(EngineFixture f, ChannelImage i) => Path.Combine(f.Paths.CacheDir, i.CacheFileName);

    [Fact] // В7: a big original becomes its master; the label stays; the cache takes less
    public async Task ADownloadedOriginalIsReplacedByItsMaster()
    {
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1), Big(2)));
        await using var _ = f;
        foreach (var i in t.Channels["a_pics"].Images.Values)
        {
            Assert.True(f.Engine.IsMaster(i));
            Assert.Equal(100, new FileInfo(PathOf(f, i)).Length);
        }
        Assert.Equal(2, f.Engine.MastersMade);
        Assert.Empty(Directory.GetFiles(f.Paths.CacheDir, "*.part"));
        Assert.True(File.Exists(f.Paths.MastersFile));
        // A restart reads it back: nothing is made twice.
        await f.RestartAsync();
        f.Engine.MakeMaster = m.Make;
        f.Engine.MasterNeed = () => m.Need;
        f.Engine.ProcessOldCache();
        await f.Engine.MasterTask;
        Assert.Equal(2, m.Made.Count);
        Assert.True(f.Engine.IsMaster(t.Channels["a_pics"].Images[1]));
    }

    [Fact] // В7: not bigger than needed / BMP → the original byte for byte
    public async Task ASmallPictureAndABmpStayTheOriginal()
    {
        var bmp = MultiTelegram.Img("a_pics", 3, size: 60_000) with { FileName = "IMG_3.BMP", MimeType = "image/bmp" };
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1, 1500), bmp));
        await using var _ = f;
        Assert.False(f.Engine.IsMaster(t.Channels["a_pics"].Images[1]));
        Assert.Equal(1500, new FileInfo(PathOf(f, t.Channels["a_pics"].Images[1])).Length);
        Assert.False(f.Engine.IsMaster(bmp));
        Assert.Equal(60_000, new FileInfo(PathOf(f, bmp)).Length);
        Assert.DoesNotContain(bmp.CacheFileName, m.Made); // a BMP is not even tried
    }

    [Fact] // В7: an interruption leaves the original (never half a file)
    public async Task AFailedMasterLeavesTheOriginal()
    {
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1)), (_, m) => m.Fail = new IOException("disk full"));
        await using var _ = f;
        var i = t.Channels["a_pics"].Images[1];
        Assert.Equal(50_000, new FileInfo(PathOf(f, i)).Length);
        Assert.False(f.Engine.IsMaster(i));
        Assert.Empty(Directory.GetFiles(f.Paths.CacheDir, "*.part"));
    }

    [Fact] // В7 + review: a larger screen → the wanted ones get their originals again (written over the masters, none removed first)
    public async Task ALargerScreenDownloadsTheOriginalAgain()
    {
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1), Big(2)));
        await using var _ = f;
        var downloads = t.Downloads.Count;
        t.HoldDownloads = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        m.Need = (1440, 3200);
        f.Engine.ProcessOldCache();
        // While the originals download, the masters are still there (nothing is lost if the post is gone).
        Assert.All(t.Channels["a_pics"].Images.Values, i => Assert.True(File.Exists(PathOf(f, i))));
        t.HoldDownloads.SetResult();
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask;
        Assert.Equal(downloads + 2, t.Downloads.Count);
        // 0.3.5 (a CI run on Ubuntu): the masters of the downloaded originals may start after MasterTask was read — wait.
        for (var i = 0; i < 100 && !t.Channels["a_pics"].Images.Values.All(f.Engine.IsMaster); i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            await f.Engine.MasterTask;
        }
        Assert.All(t.Channels["a_pics"].Images.Values, i => Assert.True(f.Engine.IsMaster(i)));
        Assert.Equal(4, f.Engine.MastersMade);
        // The smaller screen again (a foldable folded): nothing goes back and forth.
        m.Need = (1080, 2400);
        var made = m.Made.Count;
        f.Engine.ProcessOldCache();
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask;
        Assert.Equal(made, m.Made.Count);
        Assert.Equal(downloads + 2, t.Downloads.Count);
    }

    [Fact] // review: a record lost with a killed process — the file's length tells a master; "Save" downloads the original
    public async Task AMasterWithoutItsRecordIsStillAMaster()
    {
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1)));
        await using var _ = f;
        var i = t.Channels["a_pics"].Images[1];
        await f.RestartAsync();
        File.Delete(f.Paths.MastersFile);
        await f.RestartAsync();
        f.Engine.MakeMaster = m.Make; // a phone (Windows has no masters: IsMaster is false there)
        f.Engine.MasterNeed = () => m.Need;
        Assert.True(f.Engine.IsMaster(i));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask; // the sync may fetch the original again and make its master (a race in the test)
        long saved = -1;
        Assert.True(await f.Engine.SaveOriginalAsync(i, p => { saved = new FileInfo(p).Length; return Task.FromResult(true); }, null, Ct));
        Assert.Equal(50_000, saved);
    }

    [Fact] // review: a "master" not smaller than the original is no gain — the original stays
    public async Task AMasterNotSmallerThanTheOriginalIsNotKept()
    {
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1)), (f, m) => f.Engine.MakeMaster = (path, part, need) =>
        {
            File.WriteAllBytes(part, new byte[60_000]);
            return new MasterResult(true, need.W, need.H);
        });
        await using var _ = f;
        var i = t.Channels["a_pics"].Images[1];
        Assert.False(f.Engine.IsMaster(i));
        Assert.Equal(50_000, new FileInfo(PathOf(f, i)).Length);
        Assert.Empty(Directory.GetFiles(f.Paths.CacheDir, "*.part"));
    }

    [Fact] // В7: "Save" of a master hands over the original Telegram has; the cache keeps its master
    public async Task SavingAMasterDownloadsTheOriginal()
    {
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1)));
        await using var _ = f;
        var i = t.Channels["a_pics"].Images[1];
        var downloads = t.Downloads.Count;
        long saved = -1;
        string? savedPath = null;
        var ok = await f.Engine.SaveOriginalAsync(i, p => { savedPath = p; saved = new FileInfo(p).Length; return Task.FromResult(true); }, null, Ct);
        Assert.True(ok);
        Assert.Equal(50_000, saved);                  // the original's size, not the master's
        Assert.Equal(downloads + 1, t.Downloads.Count);
        Assert.False(File.Exists(savedPath));         // the temp file is gone
        Assert.Equal(100, new FileInfo(PathOf(f, i)).Length);
        Assert.Empty(Directory.GetFiles(f.Paths.CacheDir, "*.part"));
        // An original in the cache is handed over as it is (no request).
        var small = await Ready(t => t.Post("a_pics", Big(5, 1500)));
        await using var __ = small.F;
        var before = small.T.Downloads.Count;
        Assert.True(await small.F.Engine.SaveOriginalAsync(small.T.Channels["a_pics"].Images[5], p => Task.FromResult(new FileInfo(p).Length == 1500), null, Ct));
        Assert.Equal(before, small.T.Downloads.Count);
    }

    [Fact] // В7 + Е3: the old cache is made into masters, but not while the tour runs
    public async Task TheOldCacheIsDoneOutsideTheTour()
    {
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1), Big(2)), (f, _) => f.Engine.MakeMaster = null); // 0.3.0: no masters
        await using var _ = f;
        Assert.Empty(m.Made);
        var tour = true;
        f.Engine.MakeMaster = m.Make;
        f.Engine.MastersHeld = () => tour;
        f.Engine.ProcessOldCache();
        await f.Engine.MasterTask;
        Assert.Empty(m.Made);
        tour = false;
        f.Engine.ProcessOldCache();
        await f.Engine.MasterTask;
        Assert.Equal(2, m.Made.Count);
        Assert.All(t.Channels["a_pics"].Images.Values, i => Assert.True(f.Engine.IsMaster(i)));
    }

    [Fact] // review 0.3.1: a channel that restricts saving now — "Save" writes nothing, not even the file in the cache
    public async Task SavingFromAProtectedChannelWritesNothing()
    {
        var (f, t, m) = await Ready(t => t.Post("a_pics", Big(1, 1500)), (f, _) => f.Engine.MakeMaster = null);
        await using var _ = f;
        var i = t.Channels["a_pics"].Images[1];
        t.Channels["a_pics"].Protected = true;
        var saved = false;
        await Assert.ThrowsAsync<ContentProtectedException>(() => f.Engine.SaveOriginalAsync(i, _ => { saved = true; return Task.FromResult(true); }, null, Ct));
        Assert.False(saved);
    }
}

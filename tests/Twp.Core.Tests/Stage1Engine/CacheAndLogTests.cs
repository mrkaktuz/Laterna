using Twp.Core.Engine;
using Twp.Core.Settings;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage1Engine;

public class ImageCacheTests
{
    private static string Touch(string path, long size, DateTime time)
    {
        using (var fs = File.Create(path)) fs.SetLength(size);
        File.SetLastWriteTimeUtc(path, time);
        return path;
    }

    [Fact] // I2-3 (K16)
    public void EvictsOldestOwnFilesOnlyAndNeverTheCurrentOne()
    {
        var root = Directory.CreateTempSubdirectory("laterna-cache");
        try
        {
            var dir = Directory.CreateDirectory(Path.Combine(root.FullName, "cache")).FullName;
            var outside = Touch(Path.Combine(root.FullName, "vizualhub_1_1.png"), 500, DateTime.UtcNow.AddYears(-5));
            var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Touch(Path.Combine(dir, "vizualhub_1_101.png"), 100, t0);              // oldest, but on screen
            Touch(Path.Combine(dir, "vizualhub_2_102.png"), 100, t0.AddDays(1));
            Touch(Path.Combine(dir, "vizualhub_3_103.png"), 100, t0.AddDays(2));   // wanted
            Touch(Path.Combine(dir, "vizualhub_4_104.png"), 100, t0.AddDays(3));
            Touch(Path.Combine(dir, "notes.txt"), 1000, t0);                       // not ours: never deleted, not counted
            Directory.CreateDirectory(Path.Combine(dir, "sub"));
            Touch(Path.Combine(dir, "sub", "vizualhub_5_105.png"), 100, t0);        // not top level
            File.CreateSymbolicLink(Path.Combine(dir, "vizualhub_9_109.png"), outside); // link to a file outside

            var cache = new ImageCache(dir);
            Assert.Equal(400, cache.TotalBytes());
            var deleted = cache.Evict(200, new HashSet<string> { "vizualhub_3_103.png" }, protect: "vizualhub_1_101.png");

            Assert.Equal(["vizualhub_2_102.png", "vizualhub_4_104.png"], deleted);
            Assert.True(File.Exists(Path.Combine(dir, "vizualhub_1_101.png")));
            Assert.True(File.Exists(Path.Combine(dir, "vizualhub_3_103.png")));
            Assert.True(File.Exists(Path.Combine(dir, "notes.txt")));
            Assert.True(File.Exists(Path.Combine(dir, "sub", "vizualhub_5_105.png")));
            Assert.True(File.Exists(outside));
            Assert.Equal(500, new FileInfo(outside).Length);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void CurrentImageIsKeptEvenIfTheLimitCannotBeMet()
    {
        var root = Directory.CreateTempSubdirectory("laterna-cache");
        try
        {
            Touch(Path.Combine(root.FullName, "vizualhub_1_101.png"), 1000, DateTime.UtcNow);
            var cache = new ImageCache(root.FullName);
            Assert.Empty(cache.Evict(10, new HashSet<string>(), protect: "vizualhub_1_101.png"));
        }
        finally { root.Delete(true); }
    }

    [Fact] // engine level: limit respected, newest kept, the wallpaper on screen kept
    public async Task EngineStaysWithinTheCacheLimit()
    {
        await using var f = new EngineFixture();
        // 1 GB limit; 15 images of 90 MB (sparse files) → at most 11 fit.
        f.Telegram.Post(Enumerable.Range(1, 15).Select(i => Img(i, size: 90L * 1024 * 1024)).ToArray());
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { CacheLimitGb = 1 }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var cache = new ImageCache(f.Paths.CacheDir);
        Assert.True(cache.TotalBytes() <= 1024L * 1024 * 1024);
        Assert.True(File.Exists(Path.Combine(f.Paths.CacheDir, f.Wallpaper.Set[0])));
        Assert.Contains("vizualhub_15_50015.png", cache.Files().Select(x => x.Name)); // newest kept
    }

    [Fact]
    public async Task LoweringTheLimitEvictsAtOnce()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, 15).Select(i => Img(i, size: 90L * 1024 * 1024)).ToArray());
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { CacheLimitGb = 2, LatestCount = 100 }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.True(new ImageCache(f.Paths.CacheDir).TotalBytes() > 1024L * 1024 * 1024);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { CacheLimitGb = 1, LatestCount = 100 }));
        await f.Engine.EvictTask;
        Assert.True(new ImageCache(f.Paths.CacheDir).TotalBytes() <= 1024L * 1024 * 1024);
        Assert.NotNull(f.Engine.Current);
    }
}

[CollectionDefinition("AppLog", DisableParallelization = true)]
public sealed class AppLogCollection;

[Collection("AppLog")]
public class EngineLogTests
{
    [Fact] // I2-7
    public async Task ExpectedFailuresAreWarningsUnexpectedAreErrors()
    {
        await using var f = new EngineFixture();
        AppLog.Init(f.Paths.LogDir);
        var log = Path.Combine(f.Paths.LogDir, "laterna.log");
        f.Telegram.Post(Img(1));
        f.Engine.SetSource(f.Telegram);

        foreach (var e in new Exception[]
        {
            new IOException("transport", new System.Net.Sockets.SocketException(10060)),
            new TimeoutException(),
            new FloodWaitException(5, new Exception()),
        })
        {
            f.Telegram.FailNextCall = e;
            await f.SyncAsync();
            f.Clock.Advance(TimeSpan.FromMinutes(2));
        }
        Assert.DoesNotContain(" ERROR ", File.ReadAllText(log));
        Assert.Contains(" WARN ", File.ReadAllText(log));

        f.Telegram.FailNextCall = new InvalidOperationException("bug");
        await f.SyncAsync();
        // Stage 2: an unexpected error while syncing a channel is that channel's ERROR (the others go on).
        Assert.Matches(@" ERROR (Sync|Channel @\w+) failed", File.ReadAllText(log));
    }

    [Fact]
    public async Task EachWallpaperChangeIsLoggedWithItsReason()
    {
        await using var f = new EngineFixture();
        AppLog.Init(f.Paths.LogDir);
        var log = Path.Combine(f.Paths.LogDir, "laterna.log");
        f.Telegram.Post(Img(1), Img(2), Img(3));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.Contains("(first).", File.ReadAllText(log));
        await f.Engine.NextAsync();
        Assert.Contains("(next).", File.ReadAllText(log));
        f.Clock.Advance(TimeSpan.FromHours(1));
        await f.Engine.TickAsync();
        Assert.Contains("(schedule).", File.ReadAllText(log));
        Assert.Matches(@"INFO Wallpaper: \S+ post \d+, .*MB \(next\)\.", File.ReadAllText(log));
        Assert.DoesNotContain("[***]", File.ReadAllText(log).Split('\n').First(l => l.Contains("Wallpaper:")));
    }

    [Fact]
    public void DescribeIsNotHiddenByTheLogFilter()
    {
        var img = new ChannelImage("vizualhub", 77, null, DateTimeOffset.UnixEpoch, "", "a.png", "image/png", 36_973_000, 5362050988683335953, 6000, 3990, true);
        var s = WallpaperEngine.Describe(img);
        Assert.Equal("vizualhub post 77, 6000x3990, 35.3 MB", s);
        Assert.Equal(s, AppLog.Redact(s));
    }
}

/// <summary>0.3.5–0.3.6 (Khrystia's review): the log's detail by build, its levels, and "Save log" as a stream.</summary>
[Collection("AppLog")]
public class AppLogDetailTests
{
    [Theory]
    [InlineData("0.3.6-dev", LogDetail.Dev)]
    [InlineData("0.3.6-dev+abc123", LogDetail.Dev)]
    [InlineData("0.3.6-beta", LogDetail.Beta)]
    [InlineData("0.2.0-rc.13", LogDetail.Beta)]
    [InlineData("0.2.0-test.42+abc", LogDetail.Beta)]
    [InlineData("0.3.6", LogDetail.Stable)]
    [InlineData("0.3.6+abc123", LogDetail.Stable)]
    public void TheDetailFollowsTheVersion(string version, LogDetail detail) => Assert.Equal(detail, AppLog.DetailFor(version));

    [Fact]
    public async Task EachLevelKeepsItsLinesAndTheCopyHasBothFiles()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-log");
        var before = AppLog.Detail;
        try
        {
            AppLog.Init(dir.FullName);
            File.WriteAllText(Path.Combine(dir.FullName, "laterna.log.1"), "older line\n");
            AppLog.Detail = LogDetail.Stable;
            AppLog.Info("stable-info"); AppLog.Debug("stable-debug"); AppLog.Key("stable-key"); AppLog.Warn("stable-warn");
            AppLog.Detail = LogDetail.Beta;
            AppLog.Info("beta-info"); AppLog.Debug("beta-debug");
            AppLog.Detail = LogDetail.Dev;
            AppLog.Debug("dev-debug");
            using var copy = new MemoryStream();
            await AppLog.CopyToAsync(copy, TestContext.Current.CancellationToken);
            var text = System.Text.Encoding.UTF8.GetString(copy.ToArray());
            Assert.StartsWith("older line", text);                       // the previous file first
            foreach (var kept in new[] { "stable-key", "stable-warn", "beta-info", "dev-debug" }) Assert.Contains(kept, text);
            foreach (var left in new[] { "stable-info", "stable-debug", "beta-debug" }) Assert.DoesNotContain(left, text);
        }
        finally
        {
            AppLog.Detail = before;
            dir.Delete(true);
        }
    }
}

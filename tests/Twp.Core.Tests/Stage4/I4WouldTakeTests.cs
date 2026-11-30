using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage4;

/// <summary>Stage 4 / I4b: "what this channel would take" — the rotation's own selection for a draft, read only.</summary>
public class I4WouldTakeTests
{
    private static async Task<EngineFixture> Synced(int images)
    {
        var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, images).Select(i => Img(i, w: i % 3 == 0 ? 1080 : 1920, h: i % 3 == 0 ? 1920 : 1080, caption: i % 4 == 0 ? "forest" : "")).ToArray());
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { LatestCount = 1000, LatestOrientation = ImageOrientation.All }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        return f;
    }

    [Theory] // I4b.1: the marks are exactly what Save then takes
    [InlineData(SourceMode.Latest, 10, ImageOrientation.All, "")]
    [InlineData(SourceMode.Latest, 20, ImageOrientation.Portrait, "")]
    [InlineData(SourceMode.Latest, 50, ImageOrientation.Landscape, "")]
    [InlineData(SourceMode.Keywords, 10, ImageOrientation.All, "forest")]
    [InlineData(SourceMode.Keywords, 10, ImageOrientation.Landscape, "forest")]
    public async Task TheMarksAreWhatSaveTakes(SourceMode mode, int n, ImageOrientation o, string words)
    {
        await using var f = await Synced(60);
        var draft = new ChannelSource { Mode = mode, LatestCount = n, LatestOrientation = o, Keywords = words, KeywordOrientation = o };
        var marked = f.Engine.WouldTake("vizualhub", draft);
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("vizualhub", draft)));
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        Assert.Equal(marked.Order(), f.Engine.WouldTake("vizualhub", f.Engine.Settings.SourceOf("vizualhub")!).Order());
        Assert.Equal(marked.Count, f.Engine.CountsByChannel().GetValueOrDefault("vizualhub"));   // all downloaded: the mix = the marks
    }

    [Fact] // I4b.2: asking saves nothing and asks Telegram nothing
    public async Task AskingChangesNothing()
    {
        await using var f = await Synced(30);
        var files = Directory.GetFiles(f.Paths.Root).Where(p => !p.Contains("log")).ToDictionary(p => p, File.ReadAllBytes);
        var calls = f.Telegram.Calls;
        for (var i = 0; i < 100; i++) f.Engine.WouldTake("vizualhub", new ChannelSource { Mode = SourceMode.Latest, LatestCount = 10 + i });
        Assert.Equal(calls, f.Telegram.Calls);
        foreach (var (p, bytes) in files) Assert.Equal(bytes, File.ReadAllBytes(p));
    }

    [Fact] // I4b.5: 5000 posts in the index — one answer well within 200 ms
    public async Task FiveThousandPostsAreQuick()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, 5000).Select(i => Img(i, caption: i % 7 == 0 ? "sea" : "")).ToArray());
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { LatestCount = 10 }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var draft = new ChannelSource { Mode = SourceMode.Keywords, Keywords = "sea", KeywordOrientation = ImageOrientation.All };
        f.Engine.WouldTake("vizualhub", draft);                                       // warm up
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var taken = f.Engine.WouldTake("vizualhub", draft);
        watch.Stop();
        Assert.True(taken.Count > 0);
        Assert.True(watch.ElapsedMilliseconds <= 200, $"{watch.ElapsedMilliseconds} ms");
    }
}

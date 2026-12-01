using System.Text.Json;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>rc.12 (RC11 п.5, "None"): a channel turned off stays in the list, gives nothing and is not synced.</summary>
public class I9ChannelOffTests
{
    private static async Task<(EngineFixture F, MultiTelegram T)> Ready()
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("a_pics", 1, 2, 3);
        t.Post("b_pics", 1, 2, 3, 4);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_pics"], LatestCount = 10, LatestOrientation = ImageOrientation.All, IntervalMinutes = 30 }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        return (f, t);
    }

    private static int ResolvesOf(MultiTelegram t, string channel) { lock (t.Resolves) return t.Resolves.GetValueOrDefault(channel); }

    [Fact]
    public async Task AnOffChannelGivesNothingAndIsNotSynced()
    {
        var (f, t) = await Ready();
        await using var _f = f;
        var own = new ChannelSource { Mode = SourceMode.Keywords, Keywords = "кіт", KeywordOrientation = ImageOrientation.Portrait };
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", own with { Off = true })));
        await f.Engine.WhenIdleAsync();
        Assert.Equal(0, f.Engine.CountsByChannel().GetValueOrDefault("a_pics"));
        Assert.Equal(4, f.Engine.Status.ImageCount);
        for (var i = 0; i < 10; i++) { await f.Engine.NextAsync(); Assert.Equal("b_pics", f.Engine.Current!.Channel, ignoreCase: true); }

        var before = ResolvesOf(t, "a_pics");
        await f.SyncAsync();                                                   // "Refresh" / the background sync
        Assert.Equal(before, ResolvesOf(t, "a_pics"));                         // never asked
        Assert.Contains("a_pics", f.Engine.Settings.AllChannels, StringComparer.OrdinalIgnoreCase); // still in the list

        // On again: its own mode and words come back as they were.
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", f.Engine.Settings.SourceOf("a_pics")! with { Off = null })));
        var rule = f.Engine.Settings.RuleOf("a_pics");
        Assert.False(rule.Off);
        Assert.Equal((SourceMode.Keywords, "кіт", ImageOrientation.Portrait), (rule.Mode, rule.Keywords, rule.KeywordOrientation));
    }

    [Fact]
    public async Task EveryChannelOffLeavesTheMixEmpty()
    {
        var (f, _) = await Ready();
        await using var _f = f;
        var off = new ChannelSource { Off = true };
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", off).WithSource("b_pics", off)));
        await f.Engine.WhenIdleAsync();
        Assert.Equal(0, f.Engine.Status.ImageCount);
        await f.SyncAsync();                                                   // nothing to sync is not a failure
        Assert.Null(f.Engine.Status.FloodUntil);
    }

    [Fact] // settings.json: only "off": true is written; anything else reads as on
    public void OffIsKeptInTheSettingsFile()
    {
        var s = new TwpSettings { Channels = ["a_pics"] }.WithSource("a_pics", new ChannelSource { Mode = SourceMode.Posts, Off = true });
        var json = JsonSerializer.Serialize(s);
        Assert.Contains("\"off\":true", json);
        var back = JsonSerializer.Deserialize<TwpSettings>(json)!;
        Assert.True(back.RuleOf("a_pics").Off);
        Assert.Equal(SourceMode.Posts, back.RuleOf("a_pics").Mode);
        var odd = JsonSerializer.Deserialize<TwpSettings>(json.Replace("\"off\":true", "\"off\":\"yes\""))!;
        Assert.False(odd.RuleOf("a_pics").Off);
        var onlyOff = new TwpSettings { Channels = ["a_pics"] }.WithSource("a_pics", new ChannelSource { Off = true });
        Assert.True(onlyOff.SourceOf("a_pics") is { IsEmpty: false });          // "off" alone is a source of its own
    }

    [Fact] // review rc.12: A turned off while B gives nothing yet — "Back" does not bring A's pictures back
    public async Task BackDoesNotGoToAnOffChannel()
    {
        var f = new EngineFixture();
        await using var _f = f;
        var t = new MultiTelegram();
        t.Post("a_pics", 1, 2, 3, 4);
        t.Post("b_pics", Array.Empty<int>());
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_pics"], LatestCount = 10, LatestOrientation = ImageOrientation.All, IntervalMinutes = 30 }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        for (var i = 0; i < 4; i++) await f.Engine.NextAsync();
        var shown = f.Engine.Current!.Key;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", new ChannelSource { Off = true })));
        await f.Engine.WhenIdleAsync();
        Assert.Equal(0, f.Engine.Status.ImageCount);
        for (var i = 0; i < 2; i++)
        {
            await f.Engine.PreviousAsync();
            Assert.Equal(shown, f.Engine.Current!.Key);                                  // stays on the picture on screen
        }
    }
}

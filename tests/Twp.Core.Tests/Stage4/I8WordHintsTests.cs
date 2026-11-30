using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>rc.10 (п. 17): the words and tags of a channel's captions as hints for "By word".</summary>
public class I8WordHintsTests
{
    [Fact]
    public async Task TheHintsComeFromThisChannelsCaptions()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("a_pics",
            MultiTelegram.Img("a_pics", 1, "Осінній ліс #осінь"),
            MultiTelegram.Img("a_pics", 2, "Осінь у горах #осінь #гори"),
            MultiTelegram.Img("a_pics", 3, "Море 2024"),
            MultiTelegram.Img("a_pics", 4, ""));
        t.Post("b_pics", MultiTelegram.Img("b_pics", 1, "Остання осінь #остров"));
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_pics"], LatestCount = 10, LatestOrientation = ImageOrientation.All }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();

        var hints = f.Engine.WordHints("a_pics", "ос", []);
        Assert.Equal("#осінь", hints[0].Text);                                   // a tag in 2 posts first
        Assert.Contains(hints, h => h.Text == "осінній");
        Assert.DoesNotContain(hints, h => h.Text.Contains("остров") || h.Text == "остання"); // another channel's
        Assert.Equal(["#осінь"], f.Engine.WordHints("a_pics", "#ос", []).Select(h => h.Text));           // "#": tags only
        Assert.DoesNotContain(f.Engine.WordHints("a_pics", "ос", ["осінь"]), h => h.Text == "#осінь");     // already in the field
        Assert.DoesNotContain(f.Engine.WordHints("a_pics", "", []), h => h.Text == "2024");                // no numbers
        Assert.Empty(f.Engine.WordHints("a_pics", "zz", []));
        Assert.Empty(f.Engine.WordHints("unknown", "ос", []));
    }
}

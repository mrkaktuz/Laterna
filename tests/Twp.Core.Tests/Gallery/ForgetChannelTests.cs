using Twp.Core.Engine;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Engine;

namespace Twp.Core.Tests.Gallery;

/// <summary>0.4.6: «Видалити звідусіль» — nothing of the channel is left; a channel whose name starts the same stays.</summary>
public sealed class ForgetChannelTests
{
    [Fact]
    public async Task NothingOfTheChannelIsLeft()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("aa_pics", 1, 2, 3);
        t.Post("aa_pics_two", 1, 2, 3);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["aa_pics", "aa_pics_two"], LatestCount = 10 }));
        f.Engine.SetSource(t);
        await f.SyncAsync();
        var gone = f.Engine.KnownImages("aa_pics");
        Assert.Equal(3, gone.Count);
        f.Engine.SetHidden([gone[0].Key, f.Engine.KnownImages("aa_pics_two")[0].Key]);
        string[] Files(string ch) => [.. Directory.GetFiles(f.Paths.CacheDir).Select(Path.GetFileName).Where(n => n!.StartsWith(ch + "_", StringComparison.Ordinal) && char.IsDigit(n[ch.Length + 1]))!];
        Assert.NotEmpty(Files("aa_pics"));
        var keptBefore = Files("aa_pics_two");

        var onScreen = gone.FirstOrDefault(i => i.Key == f.Engine.Status.CurrentKey)?.CacheFileName;   // the wallpaper now: stays
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["aa_pics_two"], Channel = "aa_pics_two" }));
        Assert.True(f.Engine.ForgetChannel("aa_pics") >= (onScreen is null ? 3 : 2));
        Assert.Equal(onScreen is null ? [] : [onScreen], Files("aa_pics"));
        Assert.Equal(keptBefore, Files("aa_pics_two"));                                  // the other channel untouched
        Assert.DoesNotContain(f.Engine.HiddenKeys, k => k.StartsWith("aa_pics/", StringComparison.Ordinal));
        Assert.Single(f.Engine.HiddenKeys);
        Assert.Empty(f.Engine.KnownImages("aa_pics"));                                   // its index is gone

        // added again: from nothing — every picture downloaded again
        var downloads = t.Downloads.Count;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["aa_pics_two", "aa_pics"] }));
        await f.SyncAsync();
        Assert.Equal(downloads + (onScreen is null ? 3 : 2), t.Downloads.Count);         // the one on screen was kept
    }

    [Fact] // the mixes: added and taken-out pictures go, rules stop naming it, a rule with no channel left stays
    public void TheMixesForgetIt()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("laterna-forget").FullName, "mixes.json");
        var mixes = new MixStore(file);
        var a = MultiTelegram.Img("aa_pics", 1);
        var b = MultiTelegram.Img("bb_pics", 1);
        Assert.Equal(MixError.None, mixes.Create("Hand", null, auto: false, [a, b]).Error);
        var rule = new MixRule { AllChannels = false, Channels = ["aa_pics"], PerChannel = new(StringComparer.OrdinalIgnoreCase) { ["aa_pics"] = new ChannelSource { LatestCount = 3 } } };
        var (_, auto) = mixes.Create("Rule", rule, auto: true);
        Assert.Equal(MixError.None, mixes.Take(auto!.Id, [a]));
        Assert.True(mixes.ForgetChannel("@AA_pics"));
        var hand = mixes.All.Single(m => m.Name == "Hand");
        Assert.Equal([b.Key], hand.Manual.Select(i => i.Key));
        var left = mixes.All.Single(m => m.Name == "Rule");
        Assert.Empty(left.Rule!.Channels);
        Assert.Null(left.Rule.PerChannel);
        Assert.Empty(left.Excluded);
        Assert.False(mixes.ForgetChannel("aa_pics"));                                     // nothing more to change
        Assert.Equal(2, new MixStore(file).All.Count);                                    // saved
    }
}

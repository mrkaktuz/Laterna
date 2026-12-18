using Twp.Core.Settings;
using Twp.Core.Tests.Engine;

namespace Twp.Core.Tests.Mixes;

/// <summary>Every channel its own source (mode, N, orientation, words); the rotation is the union.</summary>
public class I1SourcesTests
{
    private sealed class NoBlacklist : IBlacklist { public bool Contains(string k) => false; }

    private static ChannelImage Img(string channel, int id, int w = 1080, int h = 2400, string caption = "") =>
        new(channel, id, null, DateTimeOffset.UnixEpoch.AddMinutes(id), caption, $"IMG_{id}.PNG", "image/png", 1000, id * 1000L + channel.Length, w, h, true);

    private static string Temp() => Path.Combine(Path.GetTempPath(), $"laterna-i1-{Guid.NewGuid():N}.json");

    private static TwpSettings ThreeChannels() =>
        new TwpSettings { Channel = "aaaaa", Channels = ["aaaaa", "bbbbb", "ccccc"] }
            .WithSource("aaaaa", new ChannelSource { Mode = SourceMode.Latest, LatestCount = 10, LatestOrientation = ImageOrientation.Portrait })
            .WithSource("bbbbb", new ChannelSource { Mode = SourceMode.Posts })
            .WithSource("ccccc", new ChannelSource { Mode = SourceMode.Keywords, Keywords = "neon", KeywordOrientation = ImageOrientation.All });

    [Fact]
    public void EveryChannelKeepsItsOwnSourceThroughTheFile()
    {
        var file = Temp();
        try
        {
            var store = new SettingsStore(file);
            store.Save(ThreeChannels());
            var back = new SettingsStore(file).Load();
            Assert.Equal(new ChannelRule("aaaaa", SourceMode.Latest, 10, ImageOrientation.Portrait, back.Keywords, back.KeywordOrientation), back.RuleOf("aaaaa"));
            Assert.Equal(SourceMode.Posts, back.RuleOf("bbbbb").Mode);
            Assert.Equal((SourceMode.Keywords, "neon", ImageOrientation.All), (back.RuleOf("ccccc").Mode, back.RuleOf("ccccc").Keywords, back.RuleOf("ccccc").KeywordOrientation));
            Assert.True(back.SameSource(ThreeChannels()));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void TheRotationIsTheUnionOfWhatEveryChannelTakes()
    {
        var known = new List<ChannelImage>();
        for (var i = 1; i <= 30; i++) known.Add(Img("aaaaa", i, caption: i is 30 or 5 ? "neon" : ""));          // portrait; 5: "neon", not newest
        known.Add(Img("aaaaa", 31, 3840, 2160));                                                                 // landscape: not for aaa
        for (var i = 1; i <= 8; i++) known.Add(Img("bbbbb", i, caption: "neon"));
        for (var i = 1; i <= 6; i++) known.Add(Img("ccccc", i, i % 2 == 0 ? 3840 : 1080, i % 2 == 0 ? 2160 : 2400, i <= 4 ? "neon city" : "sea"));
        var picked = new[] { known.First(i => i.Channel == "bbbbb" && i.MessageId == 2), known.First(i => i.Channel == "bbbbb" && i.MessageId == 5),
            known.First(i => i.Channel == "bbbbb" && i.MessageId == 7) };
        var valid = SettingsValidator.Validate(ThreeChannels(), pickedIn: c => c == "bbbbb").Valid!;
        var r = ImageSelector.Select(known, valid, new NoBlacklist(), picked);
        Assert.Equal(Enumerable.Range(21, 10).Reverse(), r.Where(i => i.Channel == "aaaaa").Select(i => i.MessageId)); // the newest 10 portraits
        Assert.Equal([7, 5, 2], r.Where(i => i.Channel == "bbbbb").Select(i => i.MessageId));                          // its ticks, not its "neon"
        Assert.Equal([4, 3, 2, 1], r.Where(i => i.Channel == "ccccc").Select(i => i.MessageId));                       // "neon", any orientation
        Assert.Equal(17, r.Count);
        Assert.DoesNotContain(r, i => i.Channel == "aaaaa" && i.MessageId == 5);                                      // "Latest": no words
    }

    [Fact]
    public void ANewChannelTakesTheTenNewestOfThePlatformOrientation()
    {
        var s = new TwpSettings { Channel = "aaaaa", Channels = ["aaaaa"] };
        var rule = s.RuleOf("zzzzz");
        Assert.Equal((SourceMode.Latest, 10, TwpSettings.PlatformOrientation), (rule.Mode, rule.LatestCount, rule.LatestOrientation));
        Assert.Equal(10, TwpSettings.ForNewInstall().RuleOf(TwpSettings.DefaultChannels[1]).LatestCount);
    }

    [Fact] // An rc.8 file (names only, common values) reads without an error; no channel has its own source
    public void AnRc8FileReadsWithItsChannels()
    {
        var file = Temp();
        try
        {
            File.WriteAllText(file, """{"channel":"aaaaa","channels":["aaaaa","bbbbb"],"mode":"Latest","latestCount":40,"syncNetwork":"Any"}""");
            var s = new SettingsStore(file).Load();
            Assert.Equal(["aaaaa", "bbbbb"], s.AllChannels);
            Assert.Null(s.Sources);
            Assert.Equal(SyncNetwork.Any, s.SyncNetwork);
        }
        finally { File.Delete(file); }
    }

    [Theory] // a damaged "sources" resets only itself (or the bad field)
    [InlineData("""{"channels":["aaaaa"],"sources":7}""", null)]
    [InlineData("""{"channels":["aaaaa"],"sources":{"aaaaa":"x"}}""", null)]
    [InlineData("""{"channels":["aaaaa"],"sources":{"aaaaa":{"mode":"Sideways","latestCount":"x"}}}""", null)]
    [InlineData("""{"channels":["aaaaa"],"sources":{"aaaaa":{"mode":"Posts","extra":[1,{"a":2}],"latestCount":30}}}""", SourceMode.Posts)]
    public void ADamagedSourceReadsAsTheCommonValues(string json, SourceMode? mode)
    {
        var file = Temp();
        try
        {
            File.WriteAllText(file, json);
            var s = new SettingsStore(file).Load();
            Assert.Equal(mode, s.SourceOf("aaaaa")?.Mode);
            if (mode is not null) Assert.Equal(30, s.SourceOf("aaaaa")!.LatestCount);
        }
        finally { File.Delete(file); }
    }

    [Fact] // rc.10: a channel's "Selected" with no tick, or "By word" with no words, is kept — it gives nothing
    public void AChannelWithNothingToTakeIsKept()
    {
        var (valid, problems) = SettingsValidator.Validate(ThreeChannels(), pickedIn: c => c == "aaaaa");
        Assert.Empty(problems);
        Assert.Equal(SourceMode.Posts, valid!.Settings.RuleOf("bbbbb").Mode);
        var empty = ThreeChannels().WithSource("ccccc", new ChannelSource { Mode = SourceMode.Keywords, Keywords = " , " });
        var kept = SettingsValidator.Validate(empty, pickedIn: _ => true).Valid!.Settings.RuleOf("ccccc");
        Assert.Equal((SourceMode.Keywords, ""), (kept.Mode, kept.Keywords));             // its own "no words", not the common ones
        var many = ThreeChannels().WithSource("aaaaa", new ChannelSource { LatestCount = 5000 });
        Assert.Equal("aaaaa", SettingsValidator.Validate(many, pickedIn: _ => true).Problems.Single().Channel);
    }

    [Fact] // the sources follow the list: a removed channel's own source is dropped, names are normalized
    public void SourcesOfChannelsNotInTheListAreDropped()
    {
        var s = ThreeChannels() with { Channels = ["@AAAAA", "ccccc"], Channel = "aaaaa" };
        var valid = SettingsValidator.Validate(s, pickedIn: _ => true).Valid!;
        Assert.Equal(["aaaaa", "ccccc"], valid.Settings.Sources!.Keys.Select(k => k.ToLowerInvariant()).Order()); // under the names of the list
        Assert.Equal(SourceMode.Latest, valid.Settings.RuleOf("bbbbb").Mode);
    }

    [Fact] // removing a channel takes it out of the rotation at once; its files stay until evicted
    public async Task ARemovedChannelLeavesTheRotationAtOnce()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, 4).Select(i => FakeTelegram.Img(i)).ToArray());
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.True(f.Engine.Status.ImageCount == 4, $"{f.Engine.Status} downloads {f.Telegram.Downloads.Count}"); // what it was, if it fails again
        var files = Directory.GetFiles(f.Paths.CacheDir).Length;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["other"], Channel = "other" }));
        Assert.Equal(files, Directory.GetFiles(f.Paths.CacheDir).Length);
    }

    [Fact] // core part: Windows' one source for all — the first channel's shown, Save clears every channel's own
    public void WindowsEditsOneSourceForAll()
    {
        var s = ThreeChannels();
        var shown = s.WithCommonFromFirst();
        Assert.Equal((SourceMode.Latest, 10, ImageOrientation.Portrait), (shown.Mode, shown.LatestCount, shown.LatestOrientation));
        var saved = (shown with { Mode = SourceMode.Keywords, Keywords = "sea" }).WithOneSourceForAll();
        Assert.All(saved.AllChannels, c => Assert.Equal((SourceMode.Keywords, "sea"), (saved.RuleOf(c).Mode, saved.RuleOf(c).Keywords)));
    }

    [Fact] // as built: an rc.8 file's common values become every channel's source (nothing lost)
    public void AnRc8FileKeepsItsCommonSourceForEveryChannel()
    {
        var file = Temp();
        try
        {
            File.WriteAllText(file, """{"channel":"aaaaa","channels":["aaaaa","bbbbb"],"mode":"Keywords","keywords":"x"}""");
            var s = new SettingsStore(file).Load();
            Assert.All(s.AllChannels, c => Assert.Equal((SourceMode.Keywords, "x"), (s.RuleOf(c).Mode, s.RuleOf(c).Keywords)));
        }
        finally { File.Delete(file); }
    }

    [Theory] // No channel at all → the channels of a new installation, 10 newest each
    [InlineData("{}")]
    [InlineData("""{"intervalMinutes":60}""")]
    public void AFileWithoutChannelsGetsTheDefaultOnes(string json)
    {
        var file = Temp();
        try
        {
            File.WriteAllText(file, json);
            var s = new SettingsStore(file).Load();
            Assert.Equal(TwpSettings.DefaultChannels, s.AllChannels);
            Assert.All(s.AllChannels, c => Assert.Equal(10, s.RuleOf(c).LatestCount));
        }
        finally { File.Delete(file); }
    }

    [Theory] // a channel's own source that would not pass falls back to the common values; the channel list stays
    [InlineData("""{"latestCount":5}""")]
    [InlineData("""{"keywords":"a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p,q,r,s,t,u,v,w,x,y,z"}""", "Keywords")]
    public async Task ABadOwnSourceNeverLosesTheChannels(string own, string common = "Latest")
    {
        await using var f = new EngineFixture();
        File.WriteAllText(f.Paths.SettingsFile, """{"channel":"aaaaa","channels":["aaaaa","bbbbb"],"keywords":""" + (common == "Keywords" ? "\"cat\"" : "\"\"")
            + ""","mode":""" + "\"" + common + "\"" + ""","sources":{"bbbbb":""" + own + "}}");
        await f.RestartAsync();
        Assert.Equal(["aaaaa", "bbbbb"], f.Engine.Settings.AllChannels);
        Assert.Null(f.Engine.Settings.SourceOf("bbbbb"));
    }

    [Fact] // the common "Selected"/"By word" needs nothing when every channel has its own mode
    public void UnusedCommonValuesAreNotChecked()
    {
        var s = new TwpSettings { Channel = "aaaaa", Channels = ["aaaaa"], Mode = SourceMode.Posts }
            .WithSource("aaaaa", new ChannelSource { Mode = SourceMode.Latest });
        Assert.NotNull(SettingsValidator.Validate(s, hasPicked: false).Valid);
    }

    [Theory] // "By word" with unusable common words in the file: the common mode is repaired, the channels stay
    [InlineData("")]
    [InlineData("a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p,q,r,s,t,u,v,w,x,y,z")]
    public async Task EmptyCommonWordsNeverLoseTheChannels(string words)
    {
        await using var f = new EngineFixture();
        File.WriteAllText(f.Paths.SettingsFile, """{"channel":"aaaaa","channels":["aaaaa","bbbbb"],"mode":"Keywords","keywords":""" + "\"" + words + "\"}");
        await f.RestartAsync();
        Assert.Equal(["aaaaa", "bbbbb"], f.Engine.Settings.AllChannels);
    }

    [Fact] // rc.10: a channel's "By word" with no words of its own and none common is kept: it gives nothing
    public void ByWordWithNoWordsAnywhereGivesNothing()
    {
        var s = new TwpSettings { Channel = "aaaaa", Channels = ["aaaaa", "bbbbb"], Mode = SourceMode.Keywords, Keywords = "" }
            .WithSource("aaaaa", new ChannelSource { Mode = SourceMode.Latest })
            .WithSource("bbbbb", new ChannelSource { Mode = SourceMode.Keywords });
        Assert.Empty(SettingsValidator.Validate(s).Problems);
    }

    [Theory] // rc.10: a file with a channel's own "By word" and no words keeps it (the phone may write it), the list stays
    [InlineData("""{"mode":"Keywords","keywords":" , "}""")]
    [InlineData("""{"mode":"Keywords"}""")]
    [InlineData("""{"keywords":" , "}""", "Keywords")]
    public async Task AnOwnSourceWithNoWordsIsKept(string own, string common = "Latest")
    {
        await using var f = new EngineFixture();
        File.WriteAllText(f.Paths.SettingsFile, """{"channel":"aaaaa","channels":["aaaaa","bbbbb"],"keywords":""" + (common == "Keywords" ? "\"cat\"" : "\"\"")
            + ""","mode":""" + "\"" + common + "\"" + ""","sources":{"bbbbb":""" + own + "}}");
        await f.RestartAsync();
        Assert.Equal(["aaaaa", "bbbbb"], f.Engine.Settings.AllChannels);
        Assert.Equal(SourceMode.Keywords, f.Engine.Settings.RuleOf("bbbbb").Mode);
    }
}

using System.Diagnostics;
using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Sharing;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Backups;

/// <summary>0.4.6: a mix with a rule is shared as its rule (format 2); a mix of pictures only stays format 1.</summary>
public sealed class MixLinkRuleTests
{
    private static MixRule FullRule() => new()
    {
        AllChannels = false,
        Channels = ["vizualhub", "Esthetic_ForYou"],
        Take = MixTake.Keywords,
        Count = 25,
        Orientation = ImageOrientation.Landscape,
        Keywords = "море, гори, sea",
        Colors = [ColorTag.Blue, ColorTag.Teal],
        PerChannel = new(StringComparer.OrdinalIgnoreCase)
        {
            ["vizualhub"] = new ChannelSource { Mode = SourceMode.Latest, LatestCount = 7, LatestOrientation = ImageOrientation.Portrait },
            ["Esthetic_ForYou"] = new ChannelSource { Keywords = "ліс", KeywordOrientation = ImageOrientation.All, Off = true },
        },
    };

    [Fact] // every field of the rule, its pictures by hand, the name and the way — back without loss
    public void ARuleBothWays()
    {
        var share = new MixShare("Море", WallpaperFit.Fit, [("vizualhub", 120), ("vizualhub", 118)], FullRule());
        var back = MixLink.Decode(MixLink.Encode(share))!;
        Assert.Equal(("Море", WallpaperFit.Fit), (back.Name, back.Fit));
        Assert.Equal(share.Pictures, back.Pictures);
        var r = back.Rule!;
        Assert.Equal((false, MixTake.Keywords, 25, ImageOrientation.Landscape, "море, гори, sea"), (r.AllChannels, r.Take, r.Count, r.Orientation, r.Keywords));
        Assert.Equal(["vizualhub", "Esthetic_ForYou"], r.Channels);
        Assert.Equal([ColorTag.Blue, ColorTag.Teal], r.Colors);
        Assert.Equal(FullRule().PerChannel!["vizualhub"], r.PerChannel!["vizualhub"]);
        Assert.Equal(FullRule().PerChannel!["esthetic_foryou"], r.PerChannel!["esthetic_foryou"]);
        // a rule without pictures is a mix too
        var bare = MixLink.Decode(MixLink.Encode(new MixShare("Нове", WallpaperFit.Fill, [], new MixRule { AllChannels = false, Channels = ["vizualhub"] })))!;
        Assert.Empty(bare.Pictures);
        Assert.Equal(["vizualhub"], bare.Rule!.Channels);
    }

    [Fact] // a mix of pictures only is still format 1 (0.4.4/0.4.5 read it), and their links read as before
    public void PicturesOnlyStayFormatOne()
    {
        var link = MixLink.Encode(new MixShare("M", WallpaperFit.Fill, [("vizualhub", 5)]));
        var again = MixLink.Decode(link)!;
        Assert.Null(again.Rule);
        Assert.Equal([("vizualhub", 5)], again.Pictures);
        Assert.Equal(link, MixLink.Encode(again));
    }

    [Fact] // what nobody vouches for — too many words or channels, junk in the words, unknown values; never throws
    public void AnUntrustedRule()
    {
        string Link(MixRule rule) => MixLink.Encode(new MixShare("M", WallpaperFit.Fill, [("vizualhub", 3)], rule));
        Assert.Null(MixLink.Decode(Link(new MixRule { Keywords = string.Join(",", Enumerable.Range(0, KeywordMatcher.MaxKeywords + 1).Select(i => $"w{i}")) })));
        var words = MixLink.Decode(Link(new MixRule { Keywords = "мо‮ре\u0007, sea" }))!.Rule!.Keywords;
        Assert.Equal("море, sea", words);
        var unknown = MixLink.Decode(Link(new MixRule { Take = (MixTake)9, Orientation = (ImageOrientation)9, Colors = [(ColorTag)77, ColorTag.Red], Count = 999_999 }))!.Rule!;
        Assert.Equal((MixTake.Latest, ImageOrientation.Portrait, Mix.MaxManual), (unknown.Take, unknown.Orientation, unknown.Count));
        Assert.Equal([ColorTag.Red], unknown.Colors);
        // eleven channels: the encoder keeps ten; a hand-made body with eleven is not a mix
        var eleven = MixLink.Decode(Link(new MixRule { AllChannels = false, Channels = [.. Enumerable.Range(0, 11).Select(i => $"chan{i:00}x")] }))!;
        Assert.Equal(TwpSettings.MaxChannels, eleven.Rule!.Channels.Count);
        // fuzz: random cuts and flips of a full rule's link
        var good = MixLink.Encode(new MixShare("Море", WallpaperFit.Fit, [("vizualhub", 120)], FullRule()));
        var rnd = new Random(46);
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 10_000; i++)
        {
            var chars = good.ToCharArray();
            for (var k = 0; k < 1 + rnd.Next(4); k++) chars[MixLink.Prefix.Length + rnd.Next(chars.Length - MixLink.Prefix.Length)] = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"[rnd.Next(32)];
            var text = new string(chars, 0, MixLink.Prefix.Length + rnd.Next(chars.Length - MixLink.Prefix.Length + 1));
            _ = MixLink.Decode(text);                                                                  // never throws
        }
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10));
        // fuzz of a body not deflated: the flips reach the rule's fields themselves
        var plain = MixLink.Encode(new MixShare("Море", WallpaperFit.Fit, [("vizualhub", 120)], FullRule()), pack: false);
        for (var i = 0; i < 20_000; i++)
        {
            var chars = plain.ToCharArray();
            for (var k = 0; k < 1 + rnd.Next(3); k++) chars[MixLink.Prefix.Length + rnd.Next(chars.Length - MixLink.Prefix.Length)] = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"[rnd.Next(32)];
            _ = MixLink.Decode(new string(chars, 0, MixLink.Prefix.Length + rnd.Next(chars.Length - MixLink.Prefix.Length + 1)));
        }
    }

    [Fact] // the pictures' channels and the rule's together within 10: the encoder keeps them so; a body past that is no mix
    public void TenChannelsInAll()
    {
        var rule = new MixRule { AllChannels = false, Channels = [.. Enumerable.Range(0, 10).Select(i => $"rule{i:00}xx")] };
        var pictures = Enumerable.Range(0, 10).Select(i => ($"pics{i:00}xx", 5)).ToList();
        var back = MixLink.Decode(MixLink.Encode(new MixShare("M", WallpaperFit.Fill, pictures, rule)))!;
        Assert.Empty(back.Pictures);                                                                    // the rule's 10 first
        Assert.Equal(10, back.Rule!.Channels.Count);
        // a body made past the encoder: 10 channels of pictures + 10 other channels of the rule
        var ms = new MemoryStream();
        void V(uint v) { while (v >= 0x80) { ms.WriteByte((byte)(v | 0x80)); v >>= 7; } ms.WriteByte((byte)v); }
        void S(string t) { var bytes = System.Text.Encoding.UTF8.GetBytes(t); V((uint)bytes.Length); ms.Write(bytes); }
        ms.WriteByte(MixLink.RuleFormat); ms.WriteByte(0); S("M");
        V(10); foreach (var (c, id) in pictures) { S(c); V(1); V((uint)id); }
        ms.WriteByte(0); ms.WriteByte(0); V(5); ms.WriteByte((byte)ImageOrientation.Portrait); S(""); ms.WriteByte(0);
        V(10); foreach (var c in rule.Channels) S(c);
        V(0);
        Assert.Null(MixLink.Decode(MixLink.LinkOfBody([0, .. ms.ToArray()])));
    }

    [Fact] // the import keeps the rule with the channels that open; none opens and no pictures — nothing to add
    public async Task TheImportKeepsTheRule()
    {
        var t = new MultiTelegram();
        t.Post("vizualhub", 1, 2, 3);
        foreach (var i in new[] { 1, 2, 3 }) t.Channels["vizualhub"].Messages.Add(i);
        var ct = TestContext.Current.CancellationToken;
        var rule = new MixRule { AllChannels = false, Channels = ["vizualhub", "gone_chan"], Count = 3, PerChannel = new(StringComparer.OrdinalIgnoreCase) { ["gone_chan"] = new ChannelSource { LatestCount = 2 } } };
        var plan = await MixImport.PrepareAsync(new MixShare("M", WallpaperFit.Fill, [], rule), t, ["other_chan"], ct);
        Assert.Equal(["vizualhub"], plan.Rule!.Channels);                                           // the sender's channels, the one that opens
        Assert.Null(plan.Rule.PerChannel);                                                          // the gone one's values go with it
        Assert.Equal(["gone_chan"], plan.Skipped.Select(s => s.Channel));
        Assert.Equal(["vizualhub"], plan.ChannelsToAdd.Select(c => c.Channel));
        var none = await MixImport.PrepareAsync(new MixShare("M", WallpaperFit.Fill, [], new MixRule { AllChannels = false, Channels = ["gone_chan"] }), t, [], ct);
        Assert.Null(none.Rule);
        Assert.Empty(none.Pictures);
    }
}

/// <summary>0.4.7: a link is never longer than a reader takes.</summary>
public sealed class MixLinkLengthTests
{
    [Fact] // the pictures by hand go (half at a time); the rule never changes, and the biggest one fits
    public void AHugeRuleIsRefusedNotChanged()
    {
        var rnd = new Random(47);
        string Words(int n) => string.Join(",", Enumerable.Range(0, n).Select(_ => new string([.. Enumerable.Range(0, 24).Select(_ => (char)('a' + rnd.Next(26)))])));
        var chans = Enumerable.Range(0, 10).Select(i => $"chan{i:00}xx").ToArray();
        var small = new MixRule { AllChannels = false, Channels = [.. chans], Take = MixTake.Keywords, Keywords = Words(3) };
        var pictures = chans.SelectMany(c => Enumerable.Range(0, 100).Select(_ => (c, rnd.Next(1, 100_000_000)))).Distinct().ToList();
        var link = MixLink.Encode(new MixShare("M", WallpaperFit.Fill, pictures, small));
        Assert.True(MixLink.Fits(link));
        var back = MixLink.Decode(link)!;
        Assert.Equal(small.Keywords, back.Rule!.Keywords);                              // the rule as it was
        var whole = MixLink.Encode(new MixShare("M", WallpaperFit.Fill, pictures, small), pack: true);
        if (!MixLink.Fits(whole)) Assert.True(back.Pictures.Count < pictures.Count);     // some pictures by hand left out
        var huge = new MixRule
        {
            AllChannels = false, Channels = [.. chans], Take = MixTake.Keywords, Keywords = Words(20),
            PerChannel = chans.ToDictionary(c => c, _ => new ChannelSource { Keywords = Words(20) }, StringComparer.OrdinalIgnoreCase),
        };
        // the biggest rule the limits allow (20 words of 24 letters in each of its 11 lists) still fits whole
        var biggest = MixLink.Encode(new MixShare("M", WallpaperFit.Fill, pictures, huge));
        Assert.True(MixLink.Fits(biggest), $"{biggest.Length}");
        Assert.Equal(huge.PerChannel!.Count, MixLink.Decode(biggest)!.Rule!.PerChannel!.Count);
    }
}

/// <summary>0.4.8: the words a field takes keep the biggest rule shareable in any script.</summary>
public sealed class MixLinkWordLimitTests
{
    /// <summary>20 words of random letters in <paramref name="from"/>..<paramref name="to"/>, the field's whole length.</summary>
    private static string Longest(Random rnd, char from, char to)
    {
        if (from == '\0') return Mixed(rnd);
        var per = System.Text.Encoding.UTF8.GetByteCount(new string(from, 1));
        var letters = Math.Min(KeywordMatcher.MaxKeywordBytes / per, MixLink.MaxKeywordChars) - KeywordMatcher.MaxKeywords; // and the commas
        var words = Enumerable.Range(0, KeywordMatcher.MaxKeywords)
            .Select(_ => new string([.. Enumerable.Range(0, letters / KeywordMatcher.MaxKeywords).Select(_ => Letter(rnd, from, to))]));
        var text = string.Join(",", words);
        Assert.Null(KeywordMatcher.FieldProblem(text));                                       // the field takes it
        return text;
    }

    /// <summary>A random letter of the range (no marks or format characters — a typed word has none of its own).</summary>
    private static char Letter(Random rnd, char from, char to)
    {
        while (true) { var c = (char)rnd.Next(from, to + 1); if (char.IsLetter(c)) return c; }
    }

    /// <summary>Cyrillic, Latin and digits mixed, up to the field's limit in bytes.</summary>
    private static string Mixed(Random rnd)
    {
        const string pool = "абвгґдеєжзиіїйклмнопрстуфхцчшщьюяАБВГҐДЕЄЖЗИІЇЙКЛМНОПРСТУФХЦЧШЩЬЮЯ0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var text = string.Join(",", Enumerable.Range(0, KeywordMatcher.MaxKeywords)
            .Select(_ => new string([.. Enumerable.Range(0, 40).Select(_ => pool[rnd.Next(pool.Length)])])));
        while (KeywordMatcher.FieldProblem(text) is not null) text = text[..^1];             // as much as the field takes
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(text) > KeywordMatcher.MaxKeywordBytes - 4);
        return text;
    }

    [Theory] // the biggest rule a person can type — 11 lists at the field's limit, the longest names — fits whole and reads back
    [InlineData('а', 'я')]
    [InlineData('a', 'z')]
    [InlineData('一', '鿿')]
    [InlineData('\u0400', '\u07ff')]                                                    // random 2-byte letters of any script
    [InlineData('\0', '\0')]                                                            // Cyrillic, Latin and digits mixed
    public void TheBiggestRuleFitsInAnyScript(char from, char to)
    {
        var rnd = new Random(48);
        var chans = Enumerable.Range(0, 10).Select(i => $"channel_name_long_{i:00}_xxxxxxxxxxxx"[..32]).ToArray();
        var rule = new MixRule
        {
            AllChannels = false, Channels = [.. chans], Take = MixTake.Keywords, Keywords = Longest(rnd, from, to), Colors = [.. Enum.GetValues<ColorTag>()],
            PerChannel = chans.ToDictionary(c => c, _ => new ChannelSource
            {
                Mode = SourceMode.Keywords, Keywords = Longest(rnd, from, to), LatestCount = 99,
                LatestOrientation = ImageOrientation.Landscape, KeywordOrientation = ImageOrientation.Portrait,
            }, StringComparer.OrdinalIgnoreCase),
        };
        var link = MixLink.Encode(new MixShare(new string('Ж', Mix.MaxName), WallpaperFit.Fill, [], rule));
        Assert.True(MixLink.Fits(link), $"{link.Length}");
        Assert.True(MixLink.RuleFits(rule));
        var back = MixLink.Decode(link)!.Rule!;
        Assert.Equal(rule.Keywords, back.Keywords);
        Assert.All(chans, c => Assert.Equal(rule.PerChannel![c].Keywords, back.PerChannel![c].Keywords));
    }

    [Fact] // a field says why it does not take words: more than 20, or longer than its limit; a rule saved before stays as it is
    public void AFieldSaysWhyAndASavedRuleStays()
    {
        Assert.Equal("set.src.wordTooMany", KeywordMatcher.FieldProblem(string.Join(",", Enumerable.Range(0, 21).Select(i => $"w{i}"))));
        var cyrillic = string.Join(",", Enumerable.Range(0, 20).Select(i => new string('ж', 16) + i));
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(cyrillic) > KeywordMatcher.MaxKeywordBytes);
        Assert.Equal("set.src.wordTooLong", KeywordMatcher.FieldProblem(cyrillic));
        Assert.Null(KeywordMatcher.FieldProblem("море, гори, ліс"));
        // A rule of 0.4.7 past the limit: its words are all there for the matching (20 of them), nothing cut on loading.
        Assert.Equal(20, KeywordMatcher.Parse(cyrillic).Count);
        var mix = new Mix { Name = "Стара", Auto = true, Rule = new MixRule { Take = MixTake.Keywords, Keywords = cyrillic } };
        var dir = Directory.CreateTempSubdirectory("laterna-words").FullName;
        try
        {
            var path = Path.Combine(dir, "mixes.json");
            var store = new MixStore(path);
            var (error, made) = store.Create(mix.Name, mix.Rule, auto: true);
            Assert.Equal(MixError.None, error);
            Assert.Equal(cyrillic, new MixStore(path).Find(made!.Id)!.Rule!.Keywords);
        }
        finally { Directory.Delete(dir, true); }
    }
}

/// <summary>0.4.8: a shared rule made for the other kind of screen is offered turned for this one.</summary>
public sealed class ImportOrientationTests
{
    private static MixRule Rule(ImageOrientation o, ImageOrientation? own = null) => new()
    {
        AllChannels = false, Channels = ["aa_pics", "bb_pics"], Take = MixTake.Keywords, Keywords = "море", Orientation = o,
        PerChannel = own is null ? null : new Dictionary<string, ChannelSource>(StringComparer.OrdinalIgnoreCase) { ["bb_pics"] = new() { KeywordOrientation = own, LatestCount = 7 } },
    };

    [Fact]
    public void APhonesRuleIsTurnedForAComputerAndBack()
    {
        Assert.Equal(ImageOrientation.Landscape, MixImport.OtherScreen(Rule(ImageOrientation.Portrait), desktop: true));
        Assert.Null(MixImport.OtherScreen(Rule(ImageOrientation.Portrait), desktop: false));
        Assert.Equal(ImageOrientation.Portrait, MixImport.OtherScreen(Rule(ImageOrientation.Landscape), desktop: false));
        Assert.Null(MixImport.OtherScreen(Rule(ImageOrientation.Landscape), desktop: true));
        Assert.Null(MixImport.OtherScreen(Rule(ImageOrientation.All), desktop: true));                       // all: nothing to offer
        Assert.Equal(ImageOrientation.Landscape, MixImport.OtherScreen(Rule(ImageOrientation.All, ImageOrientation.Portrait), desktop: true)); // a channel's own

        var turned = MixImport.Turned(Rule(ImageOrientation.Portrait, ImageOrientation.Portrait), ImageOrientation.Landscape);
        Assert.Equal(ImageOrientation.Landscape, turned.Orientation);
        Assert.Equal(ImageOrientation.Landscape, turned.PerChannel!["bb_pics"].KeywordOrientation);
        Assert.Equal(7, turned.PerChannel!["bb_pics"].LatestCount);                                       // the rest as it was
        Assert.Equal(["aa_pics", "bb_pics"], turned.Channels);
        Assert.Equal("море", turned.Keywords);
        var all = MixImport.Turned(Rule(ImageOrientation.All), ImageOrientation.Portrait);
        Assert.Equal(ImageOrientation.All, all.Orientation);
    }
}

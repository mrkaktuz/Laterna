using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>0.3.0: a mix's pictures and the mixes' store.</summary>
public class R030MixTests
{
    // a: posts 1–12 portrait; b: 1–4 portrait. Captions "ліс" on even posts.
    private static ChannelImage P(string channel, int id, bool forest = false) =>
        MultiTelegram.Img(channel, id) with { Width = 1080, Height = 1920, Caption = forest ? "осінній ліс" : "море" };

    private static readonly Dictionary<string, List<ChannelImage>> Index = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a_pics"] = [.. Enumerable.Range(1, 12).Select(i => P("a_pics", i, i % 2 == 0))],
        ["b_pics"] = [.. Enumerable.Range(1, 4).Select(i => P("b_pics", i))],
    };

    private static IReadOnlyList<ChannelImage> Of(Mix mix, IReadOnlyCollection<string>? channels = null, ISet<string>? hidden = null, Func<ChannelImage, ColorTag?>? color = null) =>
        MixSelector.Select(mix, channels ?? ["a_pics", "b_pics"], c => Index.TryGetValue(c, out var l) ? l : [], k => hidden?.Contains(k) == true, color ?? (_ => null));

    [Fact]
    public void NewFromChannelsTakesTheNewestOfEach()
    {
        var mix = Mix.Defaults().Single(m => m.Kind == MixKind.New);
        var got = Of(mix);
        Assert.Equal(10 + 4, got.Count);
        Assert.Equal(Enumerable.Range(3, 10).Reverse(), got.Where(i => i.Channel == "a_pics").Select(i => i.MessageId));
    }

    [Fact]
    public void BlackAndWhiteTakesTheNewestFiveLabelledOfEach()
    {
        var mix = Mix.Defaults().Single(m => m.Kind == MixKind.Mono);
        ColorTag? Color(ChannelImage i) => i.Channel == "a_pics" ? (i.MessageId % 3 == 0 ? ColorTag.Mono : ColorTag.Blue) : i.MessageId == 2 ? ColorTag.Mono : null;
        var got = Of(mix, color: Color);
        Assert.Equal([12, 9, 6, 3], got.Where(i => i.Channel == "a_pics").Select(i => i.MessageId));   // only 4 are black and white
        Assert.Equal([2], got.Where(i => i.Channel == "b_pics").Select(i => i.MessageId));            // unlabelled ones never count
    }

    [Fact]
    public void ByWordPerChannelOffAndChosenChannels()
    {
        var mix = new Mix { Auto = true, Rule = new MixRule { Take = MixTake.Keywords, Keywords = "ліс",
            PerChannel = new() { ["b_pics"] = new ChannelSource { Off = true } } } };
        Assert.All(Of(mix), i => Assert.Equal("a_pics", i.Channel));
        Assert.Equal(6, Of(mix).Count);                                                                // posts 2,4,…,12
        mix.Rule.AllChannels = false;
        mix.Rule.Channels = ["b_pics"];
        Assert.Empty(Of(mix));                                                                          // the chosen one is off
    }

    [Fact]
    public void HandAddedExcludedHiddenAndChannelsOutOfTheList()
    {
        var mix = Mix.Defaults().Single(m => m.Kind == MixKind.New);
        mix.Manual = [P("a_pics", 1), P("c_pics", 7)];
        mix.Excluded = [P("a_pics", 12).Key];
        var got = Of(mix, hidden: new HashSet<string> { P("a_pics", 11).Key });
        Assert.Contains(got, i => i.Key == P("a_pics", 1).Key);                                       // by hand
        Assert.DoesNotContain(got, i => i.Key == P("a_pics", 12).Key);                                // taken out of this mix
        Assert.DoesNotContain(got, i => i.Key == P("a_pics", 11).Key);                                // hidden everywhere
        Assert.DoesNotContain(got, i => i.Channel == "c_pics");                                       // its channel is not in the list
        Assert.Contains(Of(mix, channels: ["a_pics", "b_pics", "c_pics"]), i => i.Channel == "c_pics"); // added again: back
        Assert.Equal(10, got.Count(i => i.Channel == "a_pics"));                                      // hidden ones do not use up the count
    }

    [Fact]
    public void AStaticMixIsItsPicturesOnly()
    {
        var mix = new Mix { Auto = false, Rule = new MixRule(), Manual = [P("b_pics", 3)] };
        Assert.Equal([P("b_pics", 3).Key], Of(mix).Select(i => i.Key));
    }

    [Fact]
    public void TheStoreChecksAndKeeps()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("laterna-mixes").FullName, "mixes.json");
        var store = new MixStore(path);
        Assert.Equal([MixKind.New, MixKind.Favorites, MixKind.Mono], store.All.Select(m => m.Kind));
        var (e, night) = store.Create("Ніч", new MixRule { Colors = [ColorTag.Blue] }, auto: true);
        Assert.Equal(MixError.None, e);
        Assert.Equal(MixError.NameTaken, store.Create(" ніч ", null, auto: false).Error);
        Assert.Equal(MixError.NameEmpty, store.Create("  ", null, auto: false).Error);
        Assert.Equal(MixError.NameTooLong, store.Create(new string('x', 41), null, auto: false).Error);
        Assert.Equal(MixError.BuiltIn, store.Remove("new"));
        Assert.Equal(MixError.BuiltIn, store.Rename("favorites", "x"));
        Assert.Equal(MixError.None, store.Remove("mono"));                                             // the demo one can go
        Assert.Equal(MixError.None, store.SetFit(night!.Id, WallpaperFit.Fit));
        Assert.Equal(MixError.None, store.Add("favorites", [P("a_pics", 5), P("a_pics", 5)]));
        Assert.Equal(MixError.None, store.Take(night.Id, [P("a_pics", 6)]));
        var again = new MixStore(path);
        Assert.Equal([MixKind.New, MixKind.Favorites, MixKind.Custom], again.All.Select(m => m.Kind)); // removed stays removed
        Assert.Equal(WallpaperFit.Fit, again.Find(night.Id)!.Fit);
        Assert.Single(again.Find("favorites")!.Manual);
        Assert.Equal([P("a_pics", 6).Key], again.Find(night.Id)!.Excluded);
        Assert.Equal([ColorTag.Blue], again.Find(night.Id)!.Rule!.Colors);
        for (var i = 0; i < Mix.MaxCustom - 1; i++) Assert.Equal(MixError.None, again.Create($"m{i}", null, auto: false).Error);
        Assert.Equal(MixError.TooMany, again.Create("one more", null, auto: false).Error);
    }

    [Fact]
    public void ADamagedFileGivesTheBuiltInOnes()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("laterna-mixes").FullName, "mixes.json");
        File.WriteAllText(path, "{oops");
        Assert.Equal(3, new MixStore(path).All.Count);
        File.WriteAllText(path, """{"mixes":[{"id":"x","kind":"Custom","name":"Mine","fit":"Fill"}]}""");
        var s = new MixStore(path);
        Assert.Equal([MixKind.New, MixKind.Favorites, MixKind.Custom], s.All.Select(m => m.Kind));
    }
}

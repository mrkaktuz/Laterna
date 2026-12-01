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
        var mix = OldBuiltIns.New();
        var got = Of(mix);
        Assert.Equal(10 + 4, got.Count);
        Assert.Equal(Enumerable.Range(3, 10).Reverse(), got.Where(i => i.Channel == "a_pics").Select(i => i.MessageId));
    }

    [Fact]
    public void BlackAndWhiteTakesTheNewestFiveLabelledOfEach()
    {
        var mix = OldBuiltIns.Mono();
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
        var mix = OldBuiltIns.New();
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

    [Fact] // 0.3.1 (Е4.1): no built-in mixes; any can be renamed and removed; 20 in all
    public void TheStoreChecksAndKeeps()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("laterna-mixes").FullName, "mixes.json");
        var store = new MixStore(path);
        Assert.Empty(store.All);
        Assert.Empty(Mix.Defaults());
        var (e, night) = store.Create("Ніч", new MixRule { Colors = [ColorTag.Blue] }, auto: true);
        Assert.Equal(MixError.None, e);
        var (_, fav) = store.Create("Вибране", null, auto: false);
        Assert.Equal(MixError.NameTaken, store.Create(" ніч ", null, auto: false).Error);
        Assert.Equal(MixError.NameEmpty, store.Create("  ", null, auto: false).Error);
        Assert.Equal(MixError.NameTooLong, store.Create(new string('x', 41), null, auto: false).Error);
        Assert.Equal(MixError.None, store.SetFit(night!.Id, WallpaperFit.Fit));
        Assert.Equal(MixError.None, store.Add(fav!.Id, [P("a_pics", 5), P("a_pics", 5)]));
        Assert.Equal(MixError.None, store.Take(night.Id, [P("a_pics", 6)]));
        var again = new MixStore(path);
        Assert.Equal(2, again.All.Count);                                                               // nothing added by itself
        Assert.False(again.Migrated);
        Assert.Equal(WallpaperFit.Fit, again.Find(night.Id)!.Fit);
        Assert.Single(again.Find(fav.Id)!.Manual);
        Assert.Equal([P("a_pics", 6).Key], again.Find(night.Id)!.Excluded);
        Assert.Equal([ColorTag.Blue], again.Find(night.Id)!.Rule!.Colors);
        Assert.Equal(MixError.None, again.Rename(fav.Id, "Улюблене"));
        Assert.Equal(MixError.None, again.Remove(fav.Id));
        for (var i = again.All.Count; i < Mix.MaxCustom; i++) Assert.Equal(MixError.None, again.Create($"m{i}", null, auto: false).Error);
        Assert.True(again.Full);
        Assert.Equal(MixError.TooMany, again.Create("one more", null, auto: false).Error);              // the 21st
    }

    [Fact]
    public void ADamagedFileGivesNoMixes()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("laterna-mixes").FullName, "mixes.json");
        File.WriteAllText(path, "{oops");
        Assert.Empty(new MixStore(path).All);
        File.WriteAllText(path, """{"mixes":[{"id":"x","kind":"Custom","name":"Mine","fit":"Fill"}]}""");
        Assert.Equal(["x"], new MixStore(path).All.Select(m => m.Id));
    }

    [Fact] // 0.3.1 (Е4.2): the built-in ones of 0.3.0-dev become own ones — same ids, content, rules; named in the app's language
    public void TheBuiltInOnesOfTheDevBuildBecomeOwnOnes()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("laterna-mixes").FullName, "mixes.json");
        var mono = OldBuiltIns.Mono();
        mono.Rule!.Count = 7;
        mono.Fit = WallpaperFit.Fit;
        var fav = OldBuiltIns.Favorites();
        fav.Manual = [P("a_pics", 3)];
        OldBuiltIns.Write(path, own: [new Mix { Id = "o1", Name = "Вибране" }, new Mix { Id = "o2", Name = "Море", Auto = true, Rule = new MixRule { Keywords = "море", Take = MixTake.Keywords } }],
            builtIns: [OldBuiltIns.New(), fav, mono]);
        string Name(MixKind k) => k switch { MixKind.New => "Нове з каналів", MixKind.Favorites => "Вибране", _ => "Чорно-білі" };
        var store = new MixStore(path, Name);
        Assert.True(store.Migrated);
        Assert.All(store.All, m => Assert.Equal(MixKind.Custom, m.Kind));
        Assert.Equal(["new", "favorites", "mono", "o1", "o2"], store.All.Select(m => m.Id));
        Assert.Equal(["Нове з каналів", "Вибране 2", "Чорно-білі", "Вибране", "Море"], store.All.Select(m => m.Name)); // a taken name gets " 2"
        Assert.Equal(7, store.Find("mono")!.Rule!.Count);
        Assert.Equal([ColorTag.Mono], store.Find("mono")!.Rule!.Colors);
        Assert.Equal(WallpaperFit.Fit, store.Find("mono")!.Fit);
        Assert.Equal([P("a_pics", 3).Key], store.Find("favorites")!.Manual.Select(i => i.Key));
        Assert.True(store.Find("new")!.Auto);
        // Saved as own ones: the next start has nothing to move.
        var again = new MixStore(path, Name);
        Assert.False(again.Migrated);
        Assert.Equal(store.All.Select(m => m.Name), again.All.Select(m => m.Name));
        Assert.Equal(MixError.None, again.Remove("new"));
    }

    [Fact] // 0.3.1 (Е4.2): 3 built-in + 20 own → 23, nothing removed, no new one
    public void MoreThanTheLimitStayButNoNewOne()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("laterna-mixes").FullName, "mixes.json");
        OldBuiltIns.Write(path, own: Enumerable.Range(1, 20).Select(i => new Mix { Id = $"o{i}", Name = $"Моя {i}" }));
        var store = new MixStore(path);
        Assert.Equal(23, store.All.Count);
        Assert.True(store.Full);
        Assert.Equal(MixError.TooMany, store.Create("ще одна", null, auto: false).Error);
        for (var i = 1; i <= 4; i++) Assert.Equal(MixError.None, store.Remove($"o{i}"));
        Assert.Equal(MixError.None, store.Create("ще одна", null, auto: false).Error);                  // 19 → the 20th
    }
}

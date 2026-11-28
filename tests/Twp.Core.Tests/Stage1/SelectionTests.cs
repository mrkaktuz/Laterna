using Twp.Core.Settings;

namespace Twp.Core.Tests.Stage1;

public class SelectionTests
{
    private sealed class NoBlacklist : IBlacklist { public bool Contains(string k) => false; }
    private sealed class SetBlacklist(params string[] keys) : IBlacklist { public bool Contains(string k) => keys.Contains(k); }

    private static ChannelImage Img(int id, int w, int h, string caption = "", long? group = null, string channel = "vizualhub", long? doc = null) =>
        new(channel, id, group, DateTimeOffset.UnixEpoch, caption, $"IMG_{id}.PNG", "image/png", 1000, doc ?? 10_000 + id, w, h, true);

    private static ValidSettings Valid(TwpSettings s) => SettingsValidator.Validate(s).Valid ?? throw new InvalidOperationException();

    private static readonly ChannelImage[] Mixed =
    [
        Img(1, 3840, 2160),
        Img(2, 1080, 2400),
        Img(3, 1500, 1500, "desktop"),
        Img(4, 1500, 1500, "iphone"),
        Img(5, 1500, 1500),
    ];

    [Fact] // the former "Desktop only" on = Landscape, the default
    public void LandscapeKeepsLandscapeAndHintedSquares()
    {
        var r = ImageSelector.Select(Mixed, Valid(new TwpSettings()), new NoBlacklist());
        Assert.Equal([3, 1], r.Select(i => i.MessageId));
    }

    [Fact] // the former "Desktop only" off = All
    public void AllTakesEverything()
    {
        var r = ImageSelector.Select(Mixed, Valid(new TwpSettings { LatestOrientation = ImageOrientation.All }), new NoBlacklist());
        Assert.Equal([5, 4, 3, 2, 1], r.Select(i => i.MessageId));
    }

    [Fact] // I8 Ф11: portrait and hinted phone squares; an unknown square only in "All"
    public void PortraitKeepsPortraitAndHintedSquares()
    {
        var r = ImageSelector.Select(Mixed, Valid(new TwpSettings { LatestOrientation = ImageOrientation.Portrait }), new NoBlacklist());
        Assert.Equal([4, 2], r.Select(i => i.MessageId));
    }

    [Fact] // I8 Ф11 (QA I8д): "Portrait" takes N portrait images from each channel separately, landscape ones skipped
    public void PortraitTakesNFromEachChannel()
    {
        var known = new List<ChannelImage>();
        foreach (var ch in new[] { "a_pics", "b_pics" })
            for (var id = 1; id <= 24; id++)
                known.Add(id % 2 == 0 ? Img(id, 1080, 2400, channel: ch) : Img(id, 3840, 2160, channel: ch));
        var s = Valid(new TwpSettings { Channels = ["a_pics", "b_pics"], LatestCount = 10, LatestOrientation = ImageOrientation.Portrait });
        var r = ImageSelector.Select(known, s, new NoBlacklist());
        Assert.Equal(20, r.Count);
        Assert.All(r, i => Assert.Equal(ImageTarget.Phone, i.Target));
        Assert.Equal(10, r.Count(i => i.Channel == "a_pics"));
        Assert.Equal(Enumerable.Range(3, 10).Select(k => k * 2).Reverse(), r.Where(i => i.Channel == "b_pics").Select(i => i.MessageId)); // the newest 10
    }

    [Theory] // I8 Ф11: "By word" has its own orientation, "Latest"'s does not apply to it
    [InlineData(ImageOrientation.Landscape, new[] { 3, 1 })]
    [InlineData(ImageOrientation.Portrait, new[] { 4, 2 })]
    [InlineData(ImageOrientation.All, new[] { 5, 4, 3, 2, 1 })]
    public void ByWordUsesItsOwnOrientation(ImageOrientation o, int[] expected)
    {
        var known = Mixed.Select(i => i with { Caption = (i.Caption + " sea").Trim() }).ToArray();
        var s = Valid(new TwpSettings { Mode = SourceMode.Keywords, Keywords = "sea", KeywordOrientation = o, LatestOrientation = ImageOrientation.Landscape });
        Assert.Equal(expected, ImageSelector.Select(known, s, new NoBlacklist()).Select(i => i.MessageId));
    }

    [Fact]
    public void LatestTakesNewestNAfterTheFilter()
    {
        var many = Enumerable.Range(1, 40).Select(i => Img(i, i % 2 == 0 ? 1920 : 1080, i % 2 == 0 ? 1080 : 1920)).ToList();
        var r = ImageSelector.Select(many, Valid(new TwpSettings { LatestCount = 10 }), new NoBlacklist());
        Assert.Equal(10, r.Count);
        Assert.All(r, i => Assert.Equal(ImageTarget.Desktop, i.Target));
        Assert.Equal(40, r[0].MessageId);
    }

    [Fact]
    public void OtherChannelsAreIgnored()
    {
        var r = ImageSelector.Select([Img(1, 1920, 1080, channel: "otherwalls"), Img(2, 1920, 1080)], Valid(new TwpSettings()), new NoBlacklist());
        Assert.Equal([2], r.Select(i => i.MessageId));
    }

    [Fact]
    public void SelectedGivesTheTickedImagesOnly()
    {
        // I8 Ф4: no links, no albums: a ticked album member does not bring the rest of its album.
        var known = new[]
        {
            Img(10, 1920, 1080, "album A", group: 1), Img(11, 1920, 1080, group: 1), Img(12, 1920, 1080, group: 1),
            Img(30, 1920, 1080, "single"),
            Img(40, 1920, 1080, "not ticked"),
        };
        var s = SettingsValidator.Validate(new TwpSettings { Mode = SourceMode.Posts }, hasPicked: true).Valid!;
        Assert.Equal([11, 30], ImageSelector.Select(known, s, new NoBlacklist(), picked: [known[1], known[3]]).Select(i => i.MessageId));
        Assert.Empty(ImageSelector.Select(known, s, new NoBlacklist(), picked: []));
    }

    [Theory]
    [InlineData("SPACE", new[] { 3, 1 })]
    [InlineData("#space", new[] { 3, 1 })]
    [InlineData("кіт", new[] { 2 })]
    [InlineData("cats, space", new[] { 3, 2, 1 })]
    [InlineData("deep space", new[] { 1 })]
    [InlineData("dog", new int[0])]
    public void KeywordsMatchCaptionsCaseInsensitive(string words, int[] expected)
    {
        var known = new[]
        {
            Img(1, 1920, 1080, "Deep Space wallpapers"),
            Img(2, 1920, 1080, "Кітики і #cats"),
            Img(3, 1920, 1080, "#space"),
        };
        var r = ImageSelector.Select(known, Valid(new TwpSettings { Mode = SourceMode.Keywords, Keywords = words }), new NoBlacklist());
        Assert.Equal(expected, r.Select(i => i.MessageId));
    }

    [Fact]
    public void AlbumCaptionCountsForEveryImageOfTheAlbum()
    {
        // Captions are spread over the album by the Telegram adapter (AlbumCaptions.Spread).
        var album = AlbumCaptions.Spread([Img(10, 1920, 1080, "Space set", group: 5), Img(11, 1920, 1080, "", group: 5)]);
        var r = ImageSelector.Select(album, Valid(new TwpSettings { Mode = SourceMode.Keywords, Keywords = "space" }), new NoBlacklist());
        Assert.Equal([11, 10], r.Select(i => i.MessageId));
    }

    [Fact]
    public void BlacklistedImagesAreNeverSelected()
    {
        var r = ImageSelector.Select(Mixed, Valid(new TwpSettings()), new SetBlacklist(Mixed[0].Key));
        Assert.Equal([3], r.Select(i => i.MessageId));
    }

    [Fact]
    public void RepostOfTheSameDocumentIsTheSameImage()
    {
        var a = Img(1, 1920, 1080, doc: 777);
        var b = Img(2, 1920, 1080, doc: 777);
        Assert.Equal(a.Key, b.Key);
        Assert.Single(ImageSelector.Select([a, b], Valid(new TwpSettings()), new NoBlacklist()));
        Assert.Empty(ImageSelector.Select([a, b], Valid(new TwpSettings()), new SetBlacklist(a.Key)));
    }
}

public class RotationTests
{
    [Fact]
    public void EveryImageOncePerRound()
    {
        var q = new RotationQueue(new Random(1));
        var keys = Enumerable.Range(1, 25).Select(i => $"k{i}").ToList();
        q.Update(keys);
        for (var round = 0; round < 3; round++)
        {
            var shown = Enumerable.Range(0, keys.Count).Select(_ => q.Next()!).ToList();
            Assert.Equal(keys.Order(), shown.Order());
        }
    }

    [Fact]
    public void NewRoundDoesNotRepeatTheCurrentImage()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var q = new RotationQueue(new Random(seed));
            q.Update(["a", "b", "c"]);
            string? last = null;
            for (var i = 0; i < 12; i++)
            {
                var n = q.Next();
                Assert.NotEqual(last, n);
                last = n;
            }
        }
    }

    [Fact]
    public void NextNeedsTwoImages()
    {
        var q = new RotationQueue();
        Assert.False(q.CanAdvance);
        Assert.Null(q.Next());
        q.Update(["only"]);
        Assert.False(q.CanAdvance);
        Assert.Equal("only", q.Next());
        q.Update(["only", "second"]);
        Assert.True(q.CanAdvance);
    }

    [Fact]
    public void EmptyUpdateKeepsThePreviousRotation()
    {
        var q = new RotationQueue(new Random(2));
        q.Update(["a", "b"]);
        Assert.False(q.Update([]));
        Assert.Equal(2, q.Count);
        Assert.NotNull(q.Next());
    }

    [Fact]
    public void UpdateMidRoundKeepsShownOutAndAddsNew()
    {
        var q = new RotationQueue(new Random(3));
        q.Update(["a", "b", "c", "d"]);
        var first = q.Next()!;
        var second = q.Next()!;
        q.Update(["a", "b", "c", "d", "e"]);
        var rest = new[] { q.Next()!, q.Next()!, q.Next()! };
        Assert.Equal(new[] { "a", "b", "c", "d", "e" }.Except([first, second]).Order(), rest.Order());
    }

    [Fact]
    public void RemovedImageNeverComesBack()
    {
        var q = new RotationQueue(new Random(4));
        q.Update(["a", "b", "c"]);
        q.Remove("b");
        var shown = Enumerable.Range(0, 20).Select(_ => q.Next()).ToList();
        Assert.DoesNotContain("b", shown);
    }
}

public class BlacklistTests
{
    [Fact]
    public void SurvivesRestartAndResync()
    {
        using var t = new TempDir();
        var path = t.File("hidden.json");
        var bl = Blacklist.Load(path);
        bl.Add("vizualhub/777");
        bl.Add("vizualhub/777");
        Assert.Equal(1, bl.Count);

        var again = Blacklist.Load(path);           // restart
        Assert.True(again.Contains("vizualhub/777"));

        var resynced = new ChannelImage("vizualhub", 999, null, DateTimeOffset.UnixEpoch, "", "x.png", "image/png", 1, 777, 1920, 1080, true);
        Assert.True(again.Contains(resynced.Key));  // same document in a new post is still hidden

        again.Clear();
        Assert.False(Blacklist.Load(path).Contains("vizualhub/777"));
    }

    [Fact]
    public void CorruptFileStartsEmpty()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("hidden.json"), "[[[");
        Assert.Equal(0, Blacklist.Load(t.File("hidden.json")).Count);
    }
}

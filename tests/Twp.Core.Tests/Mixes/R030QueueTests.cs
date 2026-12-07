using Twp.Core.Mixes;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Mixes;

/// <summary>0.3.0: a screen's queue — mixes take turns, each picture once a round, two orders.</summary>
public class R030QueueTests
{
    private static ChannelImage P(string c, int id) => MultiTelegram.Img(c, id);
    private static IReadOnlyList<ChannelImage> Newest(string c, params int[] ids) => [.. ids.OrderDescending().Select(i => P(c, i))];

    private static List<string> Run(IReadOnlyList<(string, IReadOnlyList<ChannelImage>)> mixes, QueueOrder order, int n, ScreenQueueState? state = null)
    {
        state ??= new ScreenQueueState { Seed = 7 };
        var got = new List<string>();
        string? current = null;
        for (var i = 0; i < n; i++)
        {
            var pick = ScreenQueue.Next(mixes, order, state, current);
            if (pick is null) break;
            current = pick.Image.Key;
            got.Add($"{pick.MixId}:{pick.Image.MessageId}");
        }
        return got;
    }

    [Fact]
    public void NewestFirstRoundAndRound()
    {
        var got = Run([("a", Newest("x", 1, 2, 3))], QueueOrder.Newest, 6);
        Assert.Equal(["a:3", "a:2", "a:1", "a:3", "a:2", "a:1"], got);
    }

    [Fact]
    public void MixesTakeTurnsSoASmallOneIsNotDrowned()
    {
        var big = Newest("x", Enumerable.Range(1, 50).ToArray());
        var small = Newest("y", 1, 2);
        var got = Run([("big", big), ("small", small)], QueueOrder.Newest, 6);
        Assert.Equal(["big:50", "small:2", "big:49", "small:1", "big:48", "big:47"], got); // small is through: big goes on
    }

    [Fact]
    public void APictureInTwoMixesIsShownOnceARound()
    {
        var a = Newest("x", 1, 2, 3);
        var b = Newest("x", 3, 4);
        var got = Run([("a", a), ("b", b)], QueueOrder.Newest, 4);
        Assert.Equal(["a:3", "b:4", "a:2", "a:1"], got);   // b's 3 was shown by a: b is through, a goes on
    }

    [Fact]
    public void RandomShowsEachOnceARoundAndANewOneJoinsTheRestOfIt()
    {
        var pics = Newest("x", Enumerable.Range(1, 10).ToArray());
        var state = new ScreenQueueState { Seed = 42 };
        var first = Run([("a", pics)], QueueOrder.Random, 5, state);
        Assert.Equal(5, first.Distinct().Count());
        var withNew = Newest("x", Enumerable.Range(1, 11).ToArray());       // post 11 appears mid-round
        var rest = Run([("a", withNew)], QueueOrder.Random, 6, state);
        Assert.Equal(6, rest.Count);
        Assert.Contains("a:11", rest);                                       // in this round, not the next
        Assert.Empty(first.Intersect(rest));                                 // nothing twice in a round
        Assert.NotEqual(first, Run([("a", pics)], QueueOrder.Newest, 5));    // shuffled, not by date
    }

    [Fact]
    public void EmptyMixesAndASinglePicture()
    {
        Assert.Empty(Run([("a", []), ("b", [])], QueueOrder.Random, 3));
        Assert.Equal(["b:1"], Run([("a", []), ("b", Newest("y", 1))], QueueOrder.Newest, 3)); // the one on screen is not repeated
    }
}

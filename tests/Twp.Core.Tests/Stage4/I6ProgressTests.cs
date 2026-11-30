using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>Stage 4 / П11: the first sync's "m of n" over all channels.</summary>
public class I6ProgressTests
{
    [Fact] // a channel that is done keeps its total: "m of n" never goes back and ends at n of n
    public async Task TheFirstSyncCountNeverGoesBack()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("a_pics", 1, 2, 3);
        t.Post("b_pics", 1, 2, 3, 4, 5, 6, 7);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_pics"], LatestCount = 10, LatestOrientation = ImageOrientation.All }));
        var seen = new List<(int M, int N)>();
        void Count()
        {
            var p = f.Engine.SyncProgress.Values.Where(p => p.Step is SyncStep.Loading or SyncStep.Done).ToList();
            var n = p.Sum(x => x.Total);
            if (n > 0) lock (seen) seen.Add((p.Sum(x => x.Step == SyncStep.Done ? x.Total : x.Done), n));
        }
        f.Engine.StatusChanged += _ => Count();
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        Count();
        Assert.NotEmpty(seen);
        for (var i = 1; i < seen.Count; i++)
        {
            Assert.True(seen[i].M >= seen[i - 1].M, string.Join(" → ", seen.Select(s => $"{s.M}/{s.N}")));
            Assert.Equal(10, seen[i].N);
        }
        Assert.Equal((10, 10), seen[^1]);
    }
}

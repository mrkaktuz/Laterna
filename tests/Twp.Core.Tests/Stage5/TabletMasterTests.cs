using Twp.Core.Engine;
using Twp.Core.Platform;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage5;

/// <summary>
/// Stage 5 / T2.3: masters on a tablet cover a square of the longer side; a phone's master there wants its original again
/// (the rule of 0.3.1), and a tablet's master is not fetched again on a phone-sized need (a foldable folded).
/// </summary>
public class TabletMasterTests
{
    private sealed class Maker
    {
        public List<(int W, int H)> Needs { get; } = [];
        public (int W, int H) Need = ScreenClass.MasterNeed(1080, 2400, tablet: false);

        public MasterResult? Make(string path, string part, (int W, int H) need)
        {
            lock (Needs) Needs.Add(need);
            File.WriteAllBytes(part, [.. File.ReadAllBytes(path).Take(100)]);
            return new MasterResult(true, need.W, need.H);
        }
    }

    private static async Task<(EngineFixture F, MultiTelegram T, Maker M)> Ready()
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        var m = new Maker();
        t.Post("a_pics", MultiTelegram.Img("a_pics", 1, size: 50_000), MultiTelegram.Img("a_pics", 2, size: 50_000));
        f.Engine.MakeMaster = m.Make;
        f.Engine.MasterNeed = () => m.Need;
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask;
        return (f, t, m);
    }

    [Fact]
    public async Task APhonesMastersAreFetchedAgainForATabletsSquare()
    {
        var (f, t, m) = await Ready();
        await using var _ = f;
        Assert.All(m.Needs, n => Assert.Equal((1080, 2400), n));
        var downloads = t.Downloads.Count;
        m.Need = ScreenClass.MasterNeed(2560, 1600, tablet: true);
        f.Engine.ProcessOldCache();
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask;
        Assert.Equal(downloads + 2, t.Downloads.Count);
        Assert.Equal(2, m.Needs.Count(n => n == (2560, 2560)));
        Assert.All(t.Channels["a_pics"].Images.Values, i => Assert.True(f.Engine.IsMaster(i)));
    }

    [Fact]
    public async Task ATabletsMastersAreNotFetchedAgainForAPhone()
    {
        var (f, t, m) = await Ready();
        await using var _ = f;
        m.Need = ScreenClass.MasterNeed(1600, 2560, tablet: true);
        f.Engine.ProcessOldCache();
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask;
        var downloads = t.Downloads.Count;
        var made = m.Needs.Count;
        m.Need = ScreenClass.MasterNeed(1080, 2400, tablet: false);
        f.Engine.ProcessOldCache();
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask;
        Assert.Equal(downloads, t.Downloads.Count);
        Assert.Equal(made, m.Needs.Count);
        // A turned tablet asks for the same square: nothing again either.
        m.Need = ScreenClass.MasterNeed(2560, 1600, tablet: true);
        f.Engine.ProcessOldCache();
        await f.Engine.WhenIdleAsync();
        await f.Engine.MasterTask;
        Assert.Equal(downloads, t.Downloads.Count);
    }
}

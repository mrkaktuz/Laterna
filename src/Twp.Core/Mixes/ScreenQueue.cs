namespace Twp.Core.Mixes;

/// <summary>The two screens; each has its own plan, queue, history, pause and "Next at".</summary>
public enum ScreenKind
{
    Home,
    Lock,
}

/// <summary>What a screen does.</summary>
public enum ScreenMode
{
    /// <summary>Nothing chosen yet ("Not set up yet"): Laterna does not touch it.</summary>
    None,
    /// <summary>One picture that stays until changed.</summary>
    Single,
    /// <summary>1–5 mixes, changed every interval in the chosen order.</summary>
    Mixes,
    /// <summary>The lock screen only: the home screen's picture on both, in one call.</summary>
    LikeHome,
    /// <summary>Turned off by the person ("Off"): Laterna does not touch it.</summary>
    Off,
}

/// <summary>How a screen goes through its mixes' pictures.</summary>
public enum QueueOrder
{
    /// <summary>Every picture once a round, shuffled; a new one joins the part of the round not shown yet.</summary>
    Random,
    /// <summary>By the post's date, newest first, round and round; a new one comes next.</summary>
    Newest,
}

/// <summary>0.3.0: a screen's plan (what the person chose).</summary>
public sealed class ScreenPlan
{
    public const int MaxMixes = 5;
    public ScreenMode Mode { get; set; }
    public List<string> MixIds { get; set; } = [];
    public int IntervalMinutes { get; set; } = 30;
    public QueueOrder Order { get; set; } = QueueOrder.Random;
    /// <summary>"One picture": the picture and how it is placed (kept with it).</summary>
    public ChannelImage? Single { get; set; }
    public Twp.Core.Settings.WallpaperFit SingleFit { get; set; } = Twp.Core.Settings.WallpaperFit.Fill;
    /// <summary>The mixes the screen followed before "Set" put one picture on it ("Bring back mix «X»"); null — none.</summary>
    public List<string>? MixIdsBefore { get; set; }
    public bool Paused { get; set; }
}

/// <summary>0.3.0: where a screen is in its round (kept between starts).</summary>
public sealed class ScreenQueueState
{
    /// <summary>Which of the screen's mixes gives the next picture (they take turns).</summary>
    public int NextMix { get; set; }
    /// <summary>Pictures shown in this round (each once a round, also when it is in two mixes).</summary>
    public List<string> Shown { get; set; } = [];
    /// <summary>The next one, decided in advance (the right thumbnail is what "Next" sets).</summary>
    public string? PlannedKey { get; set; }
    public string? PlannedMix { get; set; }
    /// <summary>A number for the shuffle of "Random" (a new one each round).</summary>
    public int Seed { get; set; } = Environment.TickCount;
}

/// <summary>A picture and the mix whose turn gave it (its way of placing comes from that mix).</summary>
public sealed record QueuePick(ChannelImage Image, string MixId);

/// <summary>
/// 0.3.0: the order of a screen's pictures. Pure: the engine gives each mix's pictures that can be set (downloaded),
/// newest first, in the screen's order of mixes.
/// </summary>
public static class ScreenQueue
{
    /// <summary>
    /// The next picture: the mixes take turns (A, B, A, B…: a small mix is not drowned by a big one); within a mix the
    /// screen's order; a picture shown this round (from any mix) waits for the next round; an empty mix is skipped.
    /// A new round starts when every mix is through. Null when no mix has a picture. The state moves on.
    /// </summary>
    public static QueuePick? Next(IReadOnlyList<(string MixId, IReadOnlyList<ChannelImage> Pictures)> mixes, QueueOrder order, ScreenQueueState state, string? currentKey)
    {
        if (mixes.All(m => m.Pictures.Count == 0)) return null;
        for (var round = 0; round < 2; round++)
        {
            var shown = new HashSet<string>(state.Shown, StringComparer.Ordinal);
            if (currentKey is not null) shown.Add(currentKey);
            for (var k = 0; k < mixes.Count; k++)
            {
                var i = (state.NextMix + k) % mixes.Count;
                var (mixId, pictures) = mixes[i];
                var left = pictures.Where(p => !shown.Contains(p.Key)).ToList();
                if (left.Count == 0) continue;
                var pick = order == QueueOrder.Newest ? left[0] : left[Shuffle(state.Seed, mixId, left)];
                state.NextMix = (i + 1) % mixes.Count;
                state.Shown.Add(pick.Key);
                return new QueuePick(pick, mixId);
            }
            // Everything was shown: a new round (shuffled anew); the picture on screen is not repeated at once.
            state.Shown.Clear();
            state.Seed = unchecked(state.Seed * 1103515245 + 12345);
            if (mixes.Sum(m => m.Pictures.Count(p => p.Key != currentKey)) == 0) return null; // only the current one
        }
        return null;
    }

    /// <summary>
    /// "Random" without keeping a shuffled list: each picture's place in the round comes from the round's seed and its
    /// key, so a picture added to the mix lands somewhere in the part not shown yet.
    /// </summary>
    private static int Shuffle(int seed, string mixId, IReadOnlyList<ChannelImage> left)
    {
        var best = 0;
        var bestScore = ulong.MaxValue;
        for (var i = 0; i < left.Count; i++)
        {
            var score = Mix64((ulong)(uint)seed ^ Hash(mixId) * 31 ^ Hash(left[i].Key));
            if (score < bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    private static ulong Hash(string s)
    {
        ulong h = 1469598103934665603;
        foreach (var c in s) { h ^= c; h *= 1099511628211; }
        return h;
    }

    private static ulong Mix64(ulong x)
    {
        x ^= x >> 33; x *= 0xff51afd7ed558ccd; x ^= x >> 33; x *= 0xc4ceb9fe1a85ec53; x ^= x >> 33;
        return x;
    }
}

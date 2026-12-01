using Twp.Core.Settings;

namespace Twp.Core;

/// <summary>Picks the images for the rotation from what is known about the channel.</summary>
public static class ImageSelector
{
    /// <summary>"By word" takes at most this many newest matches of each channel.</summary>
    public const int MaxKeywordMatches = 1000;

    /// <summary>
    /// Images that should be in the rotation, newest first. An empty result means "nothing found":
    /// the caller keeps the previous rotation (<see cref="RotationQueue.Update"/> ignores empty sets).
    /// </summary>
    /// <param name="picked">Images ticked in the gallery (stage 2): "Selected" = these.</param>
    public static IReadOnlyList<ChannelImage> Select(IEnumerable<ChannelImage> known, ValidSettings valid, IBlacklist blacklist,
        IReadOnlyCollection<ChannelImage>? picked = null)
    {
        var s = valid.Settings;
        // Stage 4: every channel takes what its own source says; the rotation is the union. Channels of one mode are
        // taken together as before (one source for all = exactly the earlier result).
        // rc.12: a channel turned off ("None") gives nothing.
        var rules = s.AllChannels.Select(valid.RuleOf).Where(r => !r.Rule.Off).ToList();
        var byMode = rules.ToLookup(r => r.Rule.Mode);
        var known1 = known as IReadOnlyCollection<ChannelImage> ?? known.ToList();
        var result = new List<ChannelImage>();
        foreach (var mode in new[] { SourceMode.Latest, SourceMode.Posts, SourceMode.Keywords })
            if (byMode[mode].ToList() is { Count: > 0 } group)
                result.AddRange(SelectMode(mode, known1, group.ToDictionary(r => r.Rule.Channel, StringComparer.OrdinalIgnoreCase), blacklist, picked));
        return result.DistinctBy(i => i.Key).ToList();
    }

    private static IEnumerable<ChannelImage> SelectMode(SourceMode mode, IEnumerable<ChannelImage> known,
        Dictionary<string, (ChannelRule Rule, IReadOnlyList<string> Words)> rules, IBlacklist blacklist, IReadOnlyCollection<ChannelImage>? picked)
    {
        // Newest first (per channel: message ids are per channel), so DistinctBy keeps the newest post of a re-posted file.
        var inChannel = known
            .Where(i => rules.ContainsKey(i.Channel))
            .OrderByDescending(i => i.MessageId)
            .ToList();

        bool Visible(ChannelImage i) => !blacklist.Contains(i.Key);
        // The orientation of "Latest" / "By word" (I8 Ф11); selected images have none: the user ticked them on purpose.
        bool Fits(ChannelImage i) => ImageClassifier.Fits(i.Target, rules[i.Channel].Rule.Orientation);

        // Picture de-duplication comes last, so a re-post elsewhere never hides a matching post.
        return mode switch
        {
            // "Latest": the newest N of every channel (stage 2; stage 4: each channel its own N).
            SourceMode.Latest => inChannel.Where(Visible).Where(Fits)
                .GroupBy(i => i.Channel, StringComparer.OrdinalIgnoreCase)
                .SelectMany(g => g.DistinctBy(i => i.Key).Take(rules[g.Key].Rule.LatestCount))
                .DistinctBy(i => i.Key).ToList(),
            // "Selected": the ticked images of the channels in the list, newest first.
            SourceMode.Posts => (picked ?? []).Where(i => rules.ContainsKey(i.Channel)).OrderByDescending(i => i.Date)
                .Where(Visible).DistinctBy(i => i.Key).ToList(),
            // Stage 4: up to 1000 matches per channel (its newest), the channels in turns.
            SourceMode.Keywords => Interleaved(inChannel.Where(Visible).Where(Fits).Where(i => KeywordMatcher.Matches(i.Caption, rules[i.Channel].Words))
                .DistinctBy(i => i.Key)
                .GroupBy(i => i.Channel, StringComparer.OrdinalIgnoreCase).SelectMany(g => g.Take(MaxKeywordMatches)).ToList()).ToList(),
            _ => [],
        };
    }

    /// <summary>The images of every channel in turn (1st of each, 2nd of each…), keeping each channel's own order.</summary>
    public static IEnumerable<ChannelImage> Interleaved(IReadOnlyList<ChannelImage> images)
    {
        var queues = images.GroupBy(i => i.Channel, StringComparer.OrdinalIgnoreCase).Select(g => new Queue<ChannelImage>(g)).ToList();
        while (queues.Count > 0)
        {
            foreach (var q in queues) yield return q.Dequeue();
            queues.RemoveAll(q => q.Count == 0);
        }
    }
}

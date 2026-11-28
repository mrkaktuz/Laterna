using Twp.Core.Settings;

namespace Twp.Core;

/// <summary>Picks the images for the rotation from what is known about the channel.</summary>
public static class ImageSelector
{
    /// <summary>"By word" looks at most at this many newest matches.</summary>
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
        var channels = s.AllChannels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Newest first (per channel: message ids are per channel), so DistinctBy keeps the newest post of a re-posted file.
        var inChannel = known
            .Where(i => channels.Contains(i.Channel))
            .OrderByDescending(i => i.MessageId)
            .ToList();

        bool Visible(ChannelImage i) => !blacklist.Contains(i.Key);
        // The orientation of "Latest" / "By word" (I8 Ф11); selected images have none: the user ticked them on purpose.
        bool Fits(ChannelImage i) => ImageClassifier.Fits(i.Target, s.Mode == SourceMode.Keywords ? s.KeywordOrientation : s.LatestOrientation);

        // Picture de-duplication comes last, so a re-post elsewhere never hides a matching post.
        return s.Mode switch
        {
            // "Latest": the newest N of every channel (stage 2).
            SourceMode.Latest => inChannel.Where(Visible).Where(Fits)
                .GroupBy(i => i.Channel, StringComparer.OrdinalIgnoreCase)
                .SelectMany(g => g.DistinctBy(i => i.Key).Take(s.LatestCount))
                .DistinctBy(i => i.Key).ToList(),
            // "Selected": the ticked images of the channels in the list, newest first.
            SourceMode.Posts => (picked ?? []).Where(i => channels.Contains(i.Channel)).OrderByDescending(i => i.Date)
                .Where(Visible).DistinctBy(i => i.Key).ToList(),
            // Message ids are per channel: the 1000 are taken in turns across channels, not by id over all of them.
            SourceMode.Keywords => Interleaved(inChannel.Where(Visible).Where(Fits).Where(i => KeywordMatcher.Matches(i.Caption, valid.Keywords))
                .DistinctBy(i => i.Key).ToList()).Take(MaxKeywordMatches).ToList(),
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

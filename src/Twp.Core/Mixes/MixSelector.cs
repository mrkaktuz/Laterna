namespace Twp.Core.Mixes;

/// <summary>
/// 0.3.0: a mix's pictures from what is known — the channels' indexes, the colour labels, the hidden list. Pure: the
/// engine hands everything in. Newest first.
/// </summary>
public static class MixSelector
{
    public const int MaxKeywordMatches = 1000;

    /// <param name="channels">The channels of the list now (a channel taken out of it gives nothing — its pictures come back if it is added again).</param>
    /// <param name="imagesOf">A channel's known posts (its index).</param>
    /// <param name="colorOf">A picture's colour label, or null while it is not known (then no colour rule takes it).</param>
    public static IReadOnlyList<ChannelImage> Select(Mix mix, IReadOnlyCollection<string> channels, Func<string, IReadOnlyList<ChannelImage>> imagesOf,
        Func<string, bool> hidden, Func<ChannelImage, ColorTag?> colorOf)
    {
        var inList = new HashSet<string>(channels, StringComparer.OrdinalIgnoreCase);
        var excluded = new HashSet<string>(mix.Excluded, StringComparer.Ordinal);
        var result = new List<ChannelImage>();
        if (mix.Auto && mix.Rule is { } rule)
        {
            var colors = rule.Colors.Count == 0 ? null : new HashSet<ColorTag>(rule.Colors);
            foreach (var channel in rule.AllChannels ? channels : rule.Channels.Where(inList.Contains))
                result.AddRange(FromChannel(rule, channel, imagesOf(channel), hidden, colors, colorOf));
        }
        result.AddRange(mix.Manual.Where(i => inList.Contains(i.Channel)));
        return result.Where(i => !excluded.Contains(i.Key) && !hidden(i.Key))
            .DistinctBy(i => i.Key)
            .OrderByDescending(i => i.Date).ThenByDescending(i => i.MessageId)
            .ToList();
    }

    private static IEnumerable<ChannelImage> FromChannel(MixRule rule, string channel, IReadOnlyList<ChannelImage> posts, Func<string, bool> hidden,
        HashSet<ColorTag>? colors, Func<ChannelImage, ColorTag?> colorOf)
    {
        var own = rule.PerChannel is { } map && map.TryGetValue(channel, out var o) ? o : null;
        if (own?.Off == true) return [];
        var take = own?.Mode switch
        {
            Twp.Core.Settings.SourceMode.Keywords => MixTake.Keywords,
            Twp.Core.Settings.SourceMode.Latest => MixTake.Latest,
            _ => rule.Take,
        };
        var orientation = take == MixTake.Keywords ? own?.KeywordOrientation ?? rule.Orientation : own?.LatestOrientation ?? rule.Orientation;
        // Hidden pictures do not use up the count ("the newest 5 black-and-white" are 5 shown ones); the colour condition
        // is part of what is counted too.
        var fitting = posts.OrderByDescending(i => i.MessageId)
            .Where(i => ImageClassifier.Fits(i.Target, orientation) && !hidden(i.Key))
            .Where(i => colors is null || colorOf(i) is { } c && colors.Contains(c))
            .DistinctBy(i => i.Key);
        if (take == MixTake.Keywords)
        {
            var words = KeywordMatcher.Parse(own?.Keywords ?? rule.Keywords);
            return words.Count == 0 ? [] : fitting.Where(i => KeywordMatcher.Matches(i.Caption, words)).Take(MaxKeywordMatches);
        }
        return fitting.Take(Math.Clamp(own?.LatestCount ?? rule.Count, 1, 1000));
    }
}

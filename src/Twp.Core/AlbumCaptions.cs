namespace Twp.Core;

public static class AlbumCaptions
{
    /// <summary>
    /// Telegram stores an album caption on one message only. Gives every image of an album
    /// the album caption (all non-empty captions of the album joined, in message order).
    /// </summary>
    public static IReadOnlyList<ChannelImage> Spread(IEnumerable<ChannelImage> images)
    {
        var list = images.ToList();
        var captions = list
            .Where(i => i.GroupId is not null)
            .GroupBy(i => (i.Channel, i.GroupId))
            .ToDictionary(
                g => g.Key,
                g => string.Join("\n", g.OrderBy(i => i.MessageId).Select(i => i.Caption).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct()));
        return list
            .Select(i => i.GroupId is not null && captions.TryGetValue((i.Channel, i.GroupId), out var c) && c != i.Caption ? i with { Caption = c } : i)
            .ToList();
    }
}

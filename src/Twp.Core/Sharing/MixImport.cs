using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Core.Sharing;

/// <summary>What adding a shared mix will do — shown before «Додати»; nothing changes until then.</summary>
public sealed record ImportPlan(
    string Name,
    WallpaperFit Fit,
    IReadOnlyList<ChannelImage> Pictures,
    IReadOnlyList<(string Channel, int Pictures)> ChannelsToAdd,
    IReadOnlyList<(string Channel, int Pictures)> ChannelsThere,
    IReadOnlyList<(string Channel, int Pictures)> OverLimit,
    IReadOnlyList<(string Channel, int Pictures)> Skipped)
{
    /// <summary>0.4.6: the shared mix's rule, its channels the ones that opened (null — a mix of pictures only).</summary>
    public Mixes.MixRule? Rule { get; init; }
}

/// <summary>
/// 0.4.4: a shared mix looked up — each channel by its @name (a channel that does not open — private, renamed, gone,
/// closed to this account — is skipped and named with its pictures), the posts' pictures (≤ 100 a request), which
/// channels are new to the list (within <see cref="TwpSettings.MaxChannels"/>: the ones with more pictures first; the
/// rest named, their pictures hidden until the channel is added). The requests are the screen's, after its pictures.
/// </summary>
public static class MixImport
{
    public static async Task<ImportPlan> PrepareAsync(MixShare share, ITelegramSource source, IReadOnlyList<string> channels, CancellationToken ct = default)
    {
        using var kind = RequestPace.As(RequestKind.Wanted);
        var pictures = new List<ChannelImage>();
        var found = new List<(string Channel, int Pictures)>();
        var skipped = new List<(string, int)>();
        var opened = new List<string>();
        // The pictures' channels, then (0.4.6) the rule's that have no pictures here — each looked up once.
        var groups = share.Pictures.GroupBy(p => p.Channel, StringComparer.OrdinalIgnoreCase).Select(g => (Channel: g.Key, Ids: g.Select(p => p.MessageId).ToList())).ToList();
        foreach (var c in share.Rule?.Channels ?? [])
            if (!groups.Any(g => string.Equals(g.Channel, c, StringComparison.OrdinalIgnoreCase))) groups.Add((c, []));
        foreach (var (name, ids) in groups)
        {
            try
            {
                var channel = await source.ResolveChannelAsync(name, ct).ConfigureAwait(false);
                if (channel.ContentProtected) { skipped.Add((name, ids.Count)); continue; }
                if (ids.Count == 0) { opened.Add(channel.Username); found.Add((channel.Username, 0)); continue; }
                var images = await source.GetPostsAsync(channel, ids, ct).ConfigureAwait(false);
                var wanted = ids.ToHashSet();
                var mine = images.Where(i => wanted.Contains(i.MessageId)).ToList();
                opened.Add(channel.Username);
                if (mine.Count == 0) { skipped.Add((channel.Username, ids.Count)); continue; }
                pictures.AddRange(mine);
                found.Add((channel.Username, mine.Count));
            }
            catch (Exception ex) when (ex is ChannelNotFoundException or ContentProtectedException) { skipped.Add((name, ids.Count)); }
        }
        // The rule keeps the channels that opened (in its order); none left and no pictures — nothing to add.
        Mixes.MixRule? rule = null;
        if (share.Rule is { } r)
        {
            var keep = r.Channels.Where(c => opened.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
            if (keep.Count > 0 || r.Channels.Count == 0)
                rule = new Mixes.MixRule
                {
                    AllChannels = r.Channels.Count == 0 && r.AllChannels, Channels = keep, Take = r.Take, Count = r.Count, Orientation = r.Orientation,
                    Keywords = r.Keywords, Colors = [.. r.Colors],
                    PerChannel = r.PerChannel?.Where(e => keep.Contains(e.Key, StringComparer.OrdinalIgnoreCase)).ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase) is { Count: > 0 } own ? own : null,
                };
        }
        var there = found.Where(f => channels.Contains(f.Channel, StringComparer.OrdinalIgnoreCase)).ToList();
        var room = Math.Max(0, TwpSettings.MaxChannels - channels.Count);
        var fresh = found.Where(f => !channels.Contains(f.Channel, StringComparer.OrdinalIgnoreCase)).OrderByDescending(f => f.Pictures).ToList();
        return new ImportPlan(share.Name, share.Fit, pictures, [.. fresh.Take(room)], there, [.. fresh.Skip(room)], skipped) { Rule = rule };
    }

    /// <summary>
    /// 0.4.8: a shared rule made for the other kind of screen — portrait pictures on a computer, landscape ones on a phone
    /// (the rule's or a channel's own) — gives the orientation this screen wants instead; null when it fits (or takes all).
    /// </summary>
    public static ImageOrientation? OtherScreen(MixRule rule, bool desktop)
    {
        var wrong = desktop ? ImageOrientation.Portrait : ImageOrientation.Landscape;
        var own = (rule.PerChannel ?? []).Values.Where(v => v is not null);
        return rule.Orientation == wrong || own.Any(v => v.LatestOrientation == wrong || v.KeywordOrientation == wrong)
            ? desktop ? ImageOrientation.Landscape : ImageOrientation.Portrait : null;
    }

    /// <summary>0.4.8: the rule with the other screen's orientation turned to <paramref name="to"/> (all-orientation values stay).</summary>
    public static MixRule Turned(MixRule rule, ImageOrientation to)
    {
        var from = to == ImageOrientation.Landscape ? ImageOrientation.Portrait : ImageOrientation.Landscape;
        ImageOrientation? Turn(ImageOrientation? o) => o == from ? to : o;
        return new MixRule
        {
            AllChannels = rule.AllChannels, Channels = [.. rule.Channels], Take = rule.Take, Count = rule.Count,
            Orientation = rule.Orientation == from ? to : rule.Orientation, Keywords = rule.Keywords, Colors = [.. rule.Colors],
            PerChannel = rule.PerChannel?.ToDictionary(e => e.Key,
                e => e.Value with { LatestOrientation = Turn(e.Value.LatestOrientation), KeywordOrientation = Turn(e.Value.KeywordOrientation) },
                StringComparer.OrdinalIgnoreCase),
        };
    }
}

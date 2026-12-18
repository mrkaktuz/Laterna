using Twp.Core.Abstractions;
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
    IReadOnlyList<(string Channel, int Pictures)> Skipped);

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
        foreach (var group in share.Pictures.GroupBy(p => p.Channel, StringComparer.OrdinalIgnoreCase))
        {
            var ids = group.Select(p => p.MessageId).ToList();
            try
            {
                var channel = await source.ResolveChannelAsync(group.Key, ct).ConfigureAwait(false);
                if (channel.ContentProtected) { skipped.Add((group.Key, ids.Count)); continue; }
                var images = await source.GetPostsAsync(channel, ids, ct).ConfigureAwait(false);
                var wanted = ids.ToHashSet();
                var mine = images.Where(i => wanted.Contains(i.MessageId)).ToList();
                if (mine.Count == 0) { skipped.Add((channel.Username, ids.Count)); continue; }
                pictures.AddRange(mine);
                found.Add((channel.Username, mine.Count));
            }
            catch (Exception ex) when (ex is ChannelNotFoundException or ContentProtectedException) { skipped.Add((group.Key, ids.Count)); }
        }
        var there = found.Where(f => channels.Contains(f.Channel, StringComparer.OrdinalIgnoreCase)).ToList();
        var room = Math.Max(0, TwpSettings.MaxChannels - channels.Count);
        var fresh = found.Where(f => !channels.Contains(f.Channel, StringComparer.OrdinalIgnoreCase)).OrderByDescending(f => f.Pictures).ToList();
        return new ImportPlan(share.Name, share.Fit, pictures, [.. fresh.Take(room)], there, [.. fresh.Skip(room)], skipped);
    }
}

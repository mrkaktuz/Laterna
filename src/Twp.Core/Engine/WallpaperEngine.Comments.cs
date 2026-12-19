using Twp.Core.Abstractions;

namespace Twp.Core.Engine;

/// <summary>
/// 0.4.4: originals in a post's comments — a compressed photo whose post has open comments with replies (the post
/// says so: no request) gets its thread looked at once, in the deep run (the background's share; the channel on screen
/// first); an image file posted by the channel or its group's anonymous admin with the photo's proportion (± 2 %)
/// becomes its original — the same picture (its key, its place in mixes and «Не показувати»), now a file, not
/// «зменшене». A channel whose first <see cref="CommentsProbe"/> threads had no such file is not asked any more; a post
/// younger than <see cref="CommentsAfter"/> waits (its original may come a moment later).
/// </summary>
public sealed partial class WallpaperEngine
{
    public const int CommentsProbe = 5;
    public static readonly TimeSpan CommentsAfter = TimeSpan.FromHours(1);
    private const int CommentsBatch = 5;

    /// <summary>Tests: the threads asked.</summary>
    internal int CommentRequests;

    private List<(string Channel, ChannelImage Post)> CommentCandidates(int max)
    {
        List<string> channels;
        string? open;
        lock (_gate)
        {
            var s = _settings.Settings;
            channels = [.. s.AllChannels.Where(c => !s.RuleOf(c).Off && !_channelProblems.ContainsKey(c))];
            open = _openChannel;
        }
        if (open is not null && channels.FindIndex(c => string.Equals(c, open, StringComparison.OrdinalIgnoreCase)) is var at and > 0)
        {
            var o = channels[at];
            channels.RemoveAt(at);
            channels.Insert(0, o);
        }
        var due = _clock.UtcNow - CommentsAfter;
        var found = new List<(string, ChannelImage)>();
        foreach (var c in channels)
        {
            if (_index.Existing(c) is not { } idx || idx.CommentsMisses >= CommentsProbe && !idx.CommentsFound) continue;
            var looked = (idx.CommentsLooked ?? []).ToHashSet();
            foreach (var i in _index.Images(c))
            {
                if (!i.IsPhoto || i.Comments <= 0 || i.Date > due || looked.Contains(i.MessageId)) continue;
                found.Add((c, i));
                if (found.Count >= max) return found;
            }
        }
        return found;
    }

    private bool CommentsPending() => CommentCandidates(1).Count > 0;

    /// <summary>Looks at a few threads; false when there is nothing to look at.</summary>
    private async Task<bool> CommentsSomeAsync(ITelegramSource source, Dictionary<string, ChannelRef> refs, CancellationToken ct)
    {
        var batch = CommentCandidates(CommentsBatch);
        if (batch.Count == 0) return false;
        foreach (var (name, post) in batch)
        {
            ct.ThrowIfCancellationRequested();
            if (!await PaceAsync(ct)) return false;
            var idx = _index.For(name);
            if (idx.CommentsMisses >= CommentsProbe && !idx.CommentsFound) continue; // its probe ended in this batch
            Doing(ActivityKind.Comments, name);
            try
            {
                if (!refs.TryGetValue(name, out var channel)) refs[name] = channel = await source.ResolveChannelAsync(name, ct);
                Interlocked.Increment(ref CommentRequests);
                lock (_gate) _lastDeepRequest = _clock.UtcNow;
                var files = await source.GetCommentFilesAsync(channel, post.MessageId, ct);
                // The post's photo, or an album's photos (its thread is the album's).
                var photos = _index.Images(name).Where(i => i.IsPhoto && (i.MessageId == post.MessageId || post.GroupId is { } g && i.GroupId == g))
                    .OrderBy(i => i.MessageId).ToList();
                var matched = Match(photos, files);
                _index.CommentsLooked(name, post.MessageId, found: matched.Count > 0, closed: false, CommentsProbe);
                if (matched.Count > 0)
                {
                    _index.Merge(name, matched);
                    AppLog.Info($"Originals found in a post's comments: {matched.Count}.");
                    RebuildRotation();
                    FillChanged();
                    Raise();
                }
            }
            catch (Exception ex) when (ex is ChannelNotFoundException or ContentProtectedException)
            {
                // The discussion group is closed to this account (or protected): no originals from this channel — not
                // asked again (one line a channel).
                _index.CommentsLooked(name, post.MessageId, found: false, closed: true, CommentsProbe);
                AppLog.Info($"A channel's comments are closed to this account ({ex.GetType().Name}); no originals looked for there.");
            }
            catch (TelegramRequestException ex) when (ex.Code >= 500)
            {
                break; // Telegram's own trouble: nothing marked, the next round tries again
            }
            catch (Exception ex) when (ex is ImageGoneException or TelegramRequestException)
            {
                // That post only (deleted meanwhile, MSG_ID_INVALID…): looked at, a miss; the deep run goes on.
                _index.CommentsLooked(name, post.MessageId, found: false, closed: false, CommentsProbe);
            }
        }
        foreach (var name in batch.Select(b => b.Channel).Distinct()) PhotosLookAfterComments(name); // SaveIndexQuietly();
        return true;
    }

    /// <summary>
    /// Each photo its file by proportion (± 2 %), in the thread's order; a file without a pair is not a picture. 0.4.6:
    /// a post of one photo with exactly one file under it — that file, whatever its proportion (a channel may post a
    /// square preview of a phone wallpaper).
    /// </summary>
    internal static List<ChannelImage> Match(IReadOnlyList<ChannelImage> photos, IReadOnlyList<CommentFile> files)
    {
        var left = files.Where(f => f.Width is > 0 && f.Height is > 0 && f.Size is > 0 and <= ChannelImage.MaxDownloadBytes).ToList();
        if (photos.Count == 1 && left.Count == 1) return [WithOriginal(photos[0], left[0])];
        var result = new List<ChannelImage>();
        foreach (var p in photos)
        {
            if (p.Width is not > 0 || p.Height is not > 0) continue;
            var ratio = (double)p.Width.Value / p.Height.Value;
            var f = left.FirstOrDefault(f => Math.Abs((double)f.Width!.Value / f.Height!.Value / ratio - 1) <= 0.02);
            if (f is null) continue;
            left.Remove(f);
            result.Add(WithOriginal(p, f));
        }
        return result;
    }

    private static ChannelImage WithOriginal(ChannelImage p, CommentFile f) => p with
    {
        OriginalId = f.DocumentId, OriginalChat = f.Chat, OriginalMessage = f.MessageId,
        MimeType = f.MimeType, FileName = f.FileName, Size = f.Size, Width = f.Width, Height = f.Height, SizeIsExact = f.SizeIsExact,
        OriginalLikePhoto = SameShape(p, f),
    };

    private static bool SameShape(ChannelImage p, CommentFile f) =>
        p.Width is > 0 && p.Height is > 0 && f.Width is > 0 && f.Height is > 0
        && Math.Abs((double)f.Width.Value / f.Height.Value / ((double)p.Width.Value / p.Height.Value) - 1) <= 0.02;
}

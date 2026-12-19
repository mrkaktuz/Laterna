using TL;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.Telegram;

/// <summary>
/// 0.4.4: originals in a post's comments (@oboi_iphone_ua posts a compressed photo and its PNG under it). One request
/// for the thread (messages.getReplies, ≤ 20); only image documents posted as the channel or the group itself (an
/// anonymous admin) count. The download takes the file from the discussion group's message (its InputChannel comes with
/// the replies, else from the channel's full info). Nothing is marked read; the group is not joined.
/// </summary>
public sealed partial class WTelegramSource
{
    private readonly Dictionary<long, InputChannel> _discussions = [];
    /// <summary>0.4.6: the discussion groups' admins (in memory only), an hour long.</summary>
    internal readonly GroupAdmins GroupAdmins;

    public async Task<IReadOnlyList<CommentFile>> GetCommentFilesAsync(ChannelRef channelRef, int messageId, CancellationToken ct = default)
    {
        var channel = await GetChannelAsync(channelRef.Username, ct);
        if (TlMapping.IsProtected(channel)) return [];
        var res = await Rpc(() => _client.Messages_GetReplies(channel, messageId, limit: 20), ct);
        var chats = res switch { Messages_ChannelMessages cm => cm.chats, Messages_Messages mm => mm.chats, _ => null };
        if (chats is not null) foreach (var chat in chats.Values.OfType<Channel>()) lock (_discussions) _discussions[chat.id] = chat;
        var protectedGroups = chats?.Values.OfType<Channel>().Where(TlMapping.IsProtected).Select(c => c.id).ToHashSet() ?? [];
        return await CommentFilesAsync([.. res.Messages.OfType<Message>()], channel.id, protectedGroups,
            chats?.Values.OfType<Channel>() ?? [], g => GroupAdmins.OfAsync(g, ct));
    }

    /// <summary>
    /// The thread's files that may be originals. 0.4.6: a person's file counts only when they are the group's admin —
    /// the admins are asked only when such a file is there.
    /// </summary>
    internal static async Task<IReadOnlyList<CommentFile>> CommentFilesAsync(IReadOnlyList<Message> messages, long channelId, ISet<long> protectedGroups,
        IEnumerable<Channel> chats, Func<Channel, Task<HashSet<long>>> admins)
    {
        Func<long, bool>? isAdmin = null;
        if (messages.FirstOrDefault(m => TlMapping.ByPerson(m) && TlMapping.CommentFileOf(m, channelId, protectedGroups, _ => true) is not null) is { } byPerson
            && byPerson.peer_id is PeerChannel { channel_id: var groupId } && chats.FirstOrDefault(c => c.id == groupId) is { } group)
        {
            var ids = await admins(group);
            isAdmin = ids.Contains;
        }
        var found = new List<CommentFile>();
        foreach (var m in messages)
            if (TlMapping.CommentFileOf(m, channelId, protectedGroups, isAdmin) is { } file) found.Add(file);
        return found;
    }

    /// <summary>
    /// The original's document from the discussion group's message (checked to be the same file). 0.4.7: remembered as the
    /// posts' documents are, and asked with the other tiles of the moment — one request for the group's messages.
    /// </summary>
    private async Task<Document> GetOriginalDocumentAsync(ChannelImage image, CancellationToken ct, bool refresh = false)
    {
        // A channel that turned «restrict saving» on meanwhile gives nothing more (as its own posts).
        var owner = await GetChannelAsync(image.Channel, ct);
        if (TlMapping.IsProtected(owner)) throw new ContentProtectedException(image.Channel);
        lock (_gate)
            if (!refresh && _documents.TryGetValue(image.OriginalId, out var cached) && Environment.TickCount64 - cached.At < (long)DocumentTtl.TotalMilliseconds) return cached.Doc;
        var key = $"{image.Channel}|{image.OriginalChat.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        var m = await _originalBatch.GetAsync(key, image.OriginalMessage, RequestPace.KindHere(RequestKind.Document), ct);
        if (m is { media: MessageMediaDocument { document: Document doc } } && doc.id == image.OriginalId) return doc;
        throw new ImageGoneException(image);
    }

    /// <summary>
    /// 0.4.7: the messages of a discussion group that hold originals (its channel and the group in the batch's key), in one
    /// request; protected ones give none; a group that restricts saving now — nothing.
    /// </summary>
    private async Task<IReadOnlyDictionary<int, Message>> FetchOriginalsAsync(string key, IReadOnlyList<int> ids, RequestKind? kind, CancellationToken ct)
    {
        var at = key.LastIndexOf('|');
        var channelName = key[..at];
        var groupId = long.Parse(key[(at + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        var owner = await GetChannelAsync(channelName, ct);
        if (TlMapping.IsProtected(owner)) throw new ContentProtectedException(channelName);
        InputChannel? group;
        lock (_discussions) group = _discussions.TryGetValue(groupId, out var known) ? known : null;
        if (group is null)
        {
            var full = await Rpc(() => _client.Channels_GetFullChannel(owner), ct);
            foreach (var chat in full.chats.Values.OfType<Channel>()) lock (_discussions) _discussions[chat.id] = chat;
            lock (_discussions) group = _discussions.TryGetValue(groupId, out var again) ? again : null;
            if (group is null) return new Dictionary<int, Message>();
        }
        var res = await Rpc(() => _client.Channels_GetMessages(group, [.. ids.Select(id => (InputMessage)new InputMessageID { id = id })]), ct, kind: kind, counted: kind is null);
        var chats = res switch { Messages_ChannelMessages cm => cm.chats, Messages_Messages mm => mm.chats, _ => null };
        if (chats?.Values.OfType<Channel>().FirstOrDefault(c => c.id == groupId) is { } now && TlMapping.IsProtected(now))
            throw new ContentProtectedException(channelName); // the group restricts saving now
        var found = new Dictionary<int, Message>();
        foreach (var m in res.Messages.OfType<Message>())
        {
            if (m.flags.HasFlag(Message.Flags.noforwards) || m.media is not MessageMediaDocument { document: Document doc }) continue;
            found[m.id] = m;
            lock (_gate)
            {
                if (_documents.Count >= MaxCachedDocuments) _documents.Clear();
                _documents[doc.id] = (doc, Environment.TickCount64);
            }
        }
        return found;
    }
}

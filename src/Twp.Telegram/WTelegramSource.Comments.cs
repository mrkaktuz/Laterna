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

    public async Task<IReadOnlyList<CommentFile>> GetCommentFilesAsync(ChannelRef channelRef, int messageId, CancellationToken ct = default)
    {
        var channel = await GetChannelAsync(channelRef.Username, ct);
        if (TlMapping.IsProtected(channel)) return [];
        var res = await Rpc(() => _client.Messages_GetReplies(channel, messageId, limit: 20), ct);
        var chats = res switch { Messages_ChannelMessages cm => cm.chats, Messages_Messages mm => mm.chats, _ => null };
        if (chats is not null) foreach (var chat in chats.Values.OfType<Channel>()) lock (_discussions) _discussions[chat.id] = chat;
        var protectedGroups = chats?.Values.OfType<Channel>().Where(TlMapping.IsProtected).Select(c => c.id).ToHashSet() ?? [];
        var found = new List<CommentFile>();
        foreach (var m in res.Messages.OfType<Message>())
            if (TlMapping.CommentFileOf(m, channel.id, protectedGroups) is { } file) found.Add(file);
        return found;
    }

    /// <summary>The original's document from the discussion group's message (checked to be the same file).</summary>
    private async Task<Document> GetOriginalDocumentAsync(ChannelImage image, CancellationToken ct)
    {
        // A channel that turned «restrict saving» on meanwhile gives nothing more (as its own posts).
        var owner = await GetChannelAsync(image.Channel, ct);
        if (TlMapping.IsProtected(owner)) throw new ContentProtectedException(image.Channel);
        InputChannel? group;
        lock (_discussions) group = _discussions.TryGetValue(image.OriginalChat, out var known) ? known : null;
        if (group is null)
        {
            var full = await Rpc(() => _client.Channels_GetFullChannel(owner), ct);
            foreach (var chat in full.chats.Values.OfType<Channel>()) lock (_discussions) _discussions[chat.id] = chat;
            lock (_discussions) group = _discussions.TryGetValue(image.OriginalChat, out var again) ? again : null;
            if (group is null) throw new ImageGoneException(image);
        }
        var res = await Rpc(() => _client.Channels_GetMessages(group, [new InputMessageID { id = image.OriginalMessage }]), ct);
        var groupChat = res switch { Messages_ChannelMessages cm => cm.chats, Messages_Messages mm => mm.chats, _ => null };
        if (groupChat?.Values.OfType<Channel>().FirstOrDefault(c => c.id == image.OriginalChat) is { } now && TlMapping.IsProtected(now))
            throw new ContentProtectedException(image.Channel); // the group restricts saving now
        if (res.Messages.OfType<Message>().FirstOrDefault() is { media: MessageMediaDocument { document: Document doc } } m
            && !m.flags.HasFlag(Message.Flags.noforwards) && doc.id == image.OriginalId) return doc;
        throw new ImageGoneException(image);
    }
}

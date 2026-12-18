using TL;
using Twp.Core;
using Twp.Core.Backups;

namespace Twp.Telegram;

/// <summary>
/// 0.4.4: the person's «Збережене» — the backups' files. Sending a file (its parts go to the media servers; the message
/// is one request), finding the files with the tag (one search request), downloading one (file parts) and deleting
/// Laterna's own (one request). Nothing else is read there: the search asks for documents with the tag only.
/// </summary>
public sealed partial class WTelegramSource : ISavedMessages
{
    private readonly Dictionary<int, Document> _savedDocs = [];

    public async Task<SavedFile> SendFileAsync(byte[] content, string fileName, string caption, CancellationToken ct = default)
    {
        await ConnectAsync(ct);
        using var stream = new MemoryStream(content);
        var file = await Rpc(() => _client.UploadFileAsync(stream, fileName), ct, timeout: TimeSpan.FromMinutes(2), file: true);
        var media = new InputMediaUploadedDocument(file, "application/octet-stream", new DocumentAttributeFilename { file_name = fileName }) { flags = InputMediaUploadedDocument.Flags.force_file };
        // 0.4.6: bold first line and labels, the tag a hashtag (given explicitly: with entities set, Telegram parses none).
        MessageEntity[] entities = [.. Twp.Core.Backups.CaptionStyle.Of(caption).Select(s => s.Kind == Twp.Core.Backups.CaptionStyle.Kind.Bold
            ? (MessageEntity)new MessageEntityBold { offset = s.Offset, length = s.Length } : new MessageEntityHashtag { offset = s.Offset, length = s.Length })];
        var sent = await Rpc(() => _client.Messages_SendMedia(InputPeer.Self, media, caption, System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue) * 4294967296L + System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue), entities: entities), ct);
        foreach (var update in sent.UpdateList)
            if (update is UpdateNewMessage { message: Message { media: MessageMediaDocument { document: Document doc } } m })
            {
                lock (_savedDocs) _savedDocs[m.id] = doc;
                return new SavedFile(m.id, m.date, m.message ?? "", fileName, doc.size, doc.id);
            }
        throw new InvalidOperationException("The backup was sent but its message did not come back.");
    }

    public async Task<IReadOnlyList<SavedFile>> FindAsync(string tag, int limit, CancellationToken ct = default)
    {
        await ConnectAsync(ct);
        var res = await Rpc(() => _client.Messages_Search(InputPeer.Self, tag, new InputMessagesFilterDocument(), limit: Math.Clamp(limit, 1, 100)), ct);
        var found = new List<SavedFile>();
        foreach (var m in res.Messages.OfType<Message>())
        {
            if (m.media is not MessageMediaDocument { document: Document doc }) continue;
            var name = doc.attributes.OfType<DocumentAttributeFilename>().FirstOrDefault()?.file_name ?? "";
            lock (_savedDocs) _savedDocs[m.id] = doc;
            found.Add(new SavedFile(m.id, m.date, m.message ?? "", name, doc.size, doc.id));
        }
        return found;
    }

    public async Task<byte[]> DownloadAsync(SavedFile file, int maxBytes, CancellationToken ct = default)
    {
        Document? doc;
        lock (_savedDocs) _savedDocs.TryGetValue(file.MessageId, out doc);
        if (doc is null || doc.id != file.DocumentId) throw new InvalidOperationException("The backup is not among the files found.");
        if (doc.size > maxBytes) throw new InvalidDataException("The backup is larger than a backup can be.");
        await ConnectAsync(ct);
        using var ms = new MemoryStream();
        await Rpc(() => _client.DownloadFileAsync(doc, ms), ct, timeout: TimeSpan.FromMinutes(2), file: true);
        return ms.ToArray();
    }

    /// <summary>0.4.4: a shared mix's posts (one request per 100).</summary>
    public async Task<IReadOnlyList<ChannelImage>> GetPostsAsync(Twp.Core.Abstractions.ChannelRef channelRef, IReadOnlyList<int> messageIds, CancellationToken ct = default)
    {
        var channel = await GetChannelAsync(channelRef.Username, ct);
        if (TlMapping.IsProtected(channel)) throw new ContentProtectedException(channelRef.Username);
        var found = new List<ChannelImage>();
        foreach (var chunk in messageIds.Distinct().Chunk(100))
        {
            var res = await Rpc(() => _client.Channels_GetMessages(channel, [.. chunk.Select(id => (InputMessage)new InputMessageID { id = id })]), ct);
            foreach (var m in res.Messages.OfType<Message>())
                if (!m.flags.HasFlag(Message.Flags.noforwards) && TlMapping.ToImage(channelRef.Username, m) is { } image) found.Add(image);
        }
        return found;
    }

    public async Task DeleteAsync(IReadOnlyList<int> messageIds, CancellationToken ct = default)
    {
        if (messageIds.Count == 0) return;
        // Only messages found in «Збережене» by this source (message ids are the account's, shared by every private chat).
        lock (_savedDocs) if (messageIds.Any(id => !_savedDocs.ContainsKey(id))) throw new InvalidOperationException("Only backups found in Saved Messages are deleted.");
        await ConnectAsync(ct);
        await Rpc(() => _client.Messages_DeleteMessages([.. messageIds], revoke: true), ct);
        lock (_savedDocs) foreach (var id in messageIds) _savedDocs.Remove(id);
    }
}

using TL;
using Twp.Core;
using Twp.Core.Abstractions;
using WTelegram;

namespace Twp.Telegram;

public sealed partial class WTelegramSource : ITelegramSource, IPreviewSource
{
    private const int PageSize = 100;

    private readonly TelegramOptions _options;
    private readonly Stream _sessionStore;
    private readonly Client _client;
    /// <summary>Thumbnails' and originals' transfers (0.4.2: their own slots; the request first, then a slot).</summary>
    private readonly TransferSlots _slots = new(ThumbSlots, 2, DownloadIdleTimeout);
    /// <summary>
    /// 0.4.2: the thumbnails' own slots — small files; an original downloaded ahead (up to 100 MB) never holds the tiles
    /// on screen back.
    /// </summary>
    internal const int ThumbSlots = 3;
    private readonly DocumentBatcher<MessageMedia> _documentBatch;
    /// <summary>0.4.2: the tiles' documents asked for within this time go as one request.</summary>
    internal static readonly TimeSpan DocumentGather = TimeSpan.FromMilliseconds(40);
    private readonly DocumentBatcher<Message> _originalBatch; // 0.4.7: originals in the comments, a group's at a time
    private readonly Dictionary<long, (Document Doc, long At)> _documents = new(); // At: Environment.TickCount64 (not the wall clock)
    private readonly Dictionary<long, (Photo Photo, long At)> _photos = new(); // 0.4.8: as the documents (a photo's file reference expires too)
    // rc.11: a remembered document's file reference expires after some hours; the night's sync then
    // met FILE_REFERENCE_EXPIRED on every download (one of the library's parallel parts failed unobserved). Older than
    // this, the message is read again first.
    private static readonly TimeSpan DocumentTtl = TimeSpan.FromHours(1);
    private readonly Dictionary<string, (Channel Channel, DateTime At)> _channels = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan ChannelTtl = TimeSpan.FromMinutes(10);
    private const int MaxCachedDocuments = 5000;
    private readonly Dictionary<string, DateTime> _notFound = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>names among <see cref="_notFound"/> that are public groups (said so again from the cache).</summary>
    private readonly HashSet<string> _groups = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private ILoginUi? _loginUi;
    private int _passwordAsks;

    // Network resilience: a dead TCP connection (e.g. after Wi-Fi was off) can stall calls for minutes.
    // Every call has a timeout; after a network failure the connection is reset before the next call.
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DownloadIdleTimeout = TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim _reconnect = new(1, 1);
    private volatile bool _broken;

    static WTelegramSource()
    {
        // Library log: warnings and errors only, through our redacting log. Never write to console.
        Helpers.Log = (level, message) =>
        {
            // 0.4.1: a FLOOD_WAIT the library sits out itself reaches the pages (their countdown, no requests meanwhile).
            if (level > 2 && TelegramWait.SecondsIn(message) is { } wait) TelegramWait.Notice(wait);
            if (LibraryLine(level, message, AppLog.Verbose) is not { } line || LibraryLogThrottle.ShouldSkip(message, DateTime.UtcNow)) return;
            if (level == 2) AppLog.Debug(line); else AppLog.Warn(line);
        };
    }

    /// <summary>
    /// What of a library's line goes to the log; null — nothing. Its debug lines (every request) never; its info lines
    /// (connects, disconnects, DC moves) only in a dev build (0.3.5: the cuts are looked for); warnings and errors always.
    /// A line that may name the account is left out — of a warning a mark stays (its level and DC). The stack is dropped
    /// before that is asked: a frame like "Foo(User user)" names nobody.
    /// </summary>
    internal static string? LibraryLine(int level, string message, bool verbose)
    {
        if (level < 2 || level == 2 && !verbose) return null;
        // Routine protocol events the library reports as warnings.
        if (level > 2 && (message.Contains("Server salt has changed", StringComparison.Ordinal)
            || message.Contains("Waiting for this QR code login", StringComparison.Ordinal))) return null; // every 30 s while the QR is shown
        var text = WithoutStackTrace(message);
        if (!NamesTheAccount(text)) return "mtproto: " + RedactLibraryMessage(text);
        if (level == 2) return null;
        var dc = DcPrefix().Match(text);
        return $"mtproto: {(dc.Success ? dc.Value : "")}a line of level {level} left out (it may name the account).";
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^-?\d+>")]
    private static partial System.Text.RegularExpressions.Regex DcPrefix();

    /// <summary>
    /// 0.3.6: the library's info lines after a sign-in may name the account ("Connected as …",
    /// "User …") — never in the log, whatever the build.
    /// </summary>
    internal static bool NamesTheAccount(string message) =>
        message.Contains("Connected as", StringComparison.OrdinalIgnoreCase) || message.Contains("as user", StringComparison.OrdinalIgnoreCase)
        || message.Contains("User ", StringComparison.Ordinal) || message.Contains("@", StringComparison.Ordinal);

    /// <summary>
    /// The library appends full stack traces to routine connection errors (network gone): keep the error lines,
    /// drop the "at …" frames.
    /// </summary>
    // A .NET stack frame: indented "at Name.Method(...)" or the async separator line.
    [System.Text.RegularExpressions.GeneratedRegex(@"^(\s+at .+\(.*\)|\s*--- End of .*---)", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex StackFrame();

    internal static string WithoutStackTrace(string message)
    {
        var lines = message.Split('\n');
        var kept = lines.Where(l => !StackFrame().IsMatch(l)).Select(l => l.TrimEnd('\r')).ToList();
        var dropped = lines.Length - kept.Count;
        var text = string.Join(" ", kept.Where(l => l.Length > 0));
        return dropped > 0 ? $"{text} [stack: {dropped} lines]" : text;
    }

    /// <summary>
    /// The library appends the cloud password HINT to "This account has enabled 2FA. A password is needed. &lt;hint&gt;".
    /// A hint can reveal the password: never log it.
    /// </summary>
    internal static string RedactLibraryMessage(string message)
    {
        const string marker = "A password is needed.";
        var i = message.IndexOf(marker, StringComparison.Ordinal);
        return i < 0 ? message : message[..(i + marker.Length)] + " [hint hidden]";
    }

    public WTelegramSource(TelegramOptions options, Stream sessionStore)
    {
        _options = options;
        _sessionStore = sessionStore;
        _documentBatch = new DocumentBatcher<MessageMedia>(FetchDocumentsAsync, DocumentGather);
        _originalBatch = new DocumentBatcher<Message>(FetchOriginalsAsync, DocumentGather);
        GroupAdmins = new GroupAdmins(async (g, ct) =>
            (await Rpc(() => _client.Channels_GetParticipants(g, new ChannelParticipantsAdmins(), limit: 200), ct)).participants.Select(p => p.UserId),
            () => DateTime.UtcNow);
        _client = new Client(Config, sessionStore)
        {
            FloodRetryThreshold = options.FloodWaitAutoSeconds,
            MaxAutoReconnects = 5,
        };
        _client.OnOther += o =>
        {
            if (o is ReactorError) _broken = true; // connection lost; reset before the next call
            return Task.CompletedTask;
        };
    }

    private string? Config(string what) => what switch
    {
        "api_id" => _options.ApiId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "api_hash" => _options.ApiHash,
        "device_model" => _options.DeviceModel,
        "app_version" => _options.AppVersion,
        "system_version" => Environment.OSVersion.VersionString,
        "lang_code" => _options.LangCode,
        "system_lang_code" => _options.LangCode,
        "password" => AskPassword(),
        // Anything else (phone_number, verification_code, ...) is not used: we only log in by QR.
        _ => null,
    };

    private string? AskPassword()
    {
        var ui = _loginUi ?? throw new InvalidOperationException("Password requested outside of login.");
        var retry = Interlocked.Increment(ref _passwordAsks) > 1;
        return ui.AskPassword(retry) ?? throw new OperationCanceledException("Password entry cancelled.");
    }

    public async Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default)
    {
        if (_sessionStore.Length == 0) return null;
        try
        {
            await ConnectAsync(ct);
            if (_client.UserId == 0) return null;
            // Confirms the authorization is still valid on the server.
            var users = await Rpc(() => _client.Users_GetUsers(InputUser.Self), ct);
            return users.FirstOrDefault() is User u ? ToAccount(u) : null;
        }
        catch (NotAuthorizedException ex)
        {
            AppLog.Warn($"Session is no longer authorized ({ex.Message}).");
            return null;
        }
    }

    public async Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default)
    {
        _loginUi = ui;
        _passwordAsks = 0;
        try
        {
            // Login waits for the user (no timeout), but must not start on a dead connection.
            await ConnectAsync(ct);
            var user = await _client.LoginWithQRCode(ui.ShowQr, logoutFirst: false, ct: ct);
            AppLog.Info("Logged in by QR.");
            return ToAccount(user);
        }
        // The login runs in the library itself (not through Rpc): map its errors to Core types here.
        catch (RpcException ex) when (ex.Code == 420)
        {
            TelegramWait.Notice(ex.X); // longer than the library sits out: the whole account waits too
            throw new FloodWaitException(ex.X, ex);
        }
        catch (RpcException ex)
        {
            throw new TelegramRequestException(ex.Code, ex.Message, ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ConnectionFailure.Is(ex, ct))
        {
            _broken = true;
            throw new TelegramConnectionException($"Telegram connection failed during login ({ex.GetType().Name}).", ex);
        }
        finally
        {
            _loginUi = null;
        }
    }

    public async Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default)
    {
        var channel = await GetChannelAsync(username, ct);
        // Images are labelled with the name from the settings (a channel may have several usernames).
        return new ChannelRef(username.ToLowerInvariant(), channel.id, channel.title, TlMapping.IsProtected(channel),
            channel.photo is ChatPhoto photo ? photo.photo_id : 0);
    }

    /// <summary>The small profile photo of a channel. Same 2-download limit as images.</summary>
    public async Task<bool> DownloadChannelPhotoAsync(ChannelRef channelRef, Stream destination, CancellationToken ct = default)
    {
        var channel = await GetChannelAsync(channelRef.Username, ct);
        if (TlMapping.IsProtected(channel)) throw new ContentProtectedException(channelRef.Username);
        if (channel.photo is not ChatPhoto) return false;
        return await _slots.RunAsync(thumb: false, _ => Task.FromResult(channel), async (c, started) =>
            await Rpc(() => Started(_client.DownloadProfilePhotoAsync(c, destination, big: false), started), ct) != 0, ct);
    }

    private async Task<Channel> GetChannelAsync(string username, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_channels.TryGetValue(username, out var cached) && DateTime.UtcNow - cached.At < ChannelTtl) return cached.Channel;
            // A typo must not hit contacts.resolveUsername (strict limits) again and again.
            if (_notFound.TryGetValue(username, out var at) && DateTime.UtcNow - at < ChannelTtl) throw new ChannelNotFoundException(username, isGroup: _groups.Contains(username));
        }
        // 0.4.8: the documents of 100 files asked for at once ask for their channel at once — one resolve for all of them.
        return await _resolving.RunAsync(username, () => ResolveChannelNowAsync(username), ct);
    }

    private readonly SingleFlight<string, Channel> _resolving = new(StringComparer.OrdinalIgnoreCase);

    private async Task<Channel> ResolveChannelNowAsync(string username)
    {
        var ct = CancellationToken.None; // shared by every caller waiting: one that gives up never cancels it for the others (the call has its timeout)
        Contacts_ResolvedPeer resolved;
        try
        {
            resolved = await Rpc(() => _client.Contacts_ResolveUsername(username), ct);
        }
        catch (Exception ex) when (ex is ChannelNotFoundException || ex is TelegramRequestException { Code: 400 })
        {
            lock (_gate) _notFound[username] = DateTime.UtcNow;
            throw new ChannelNotFoundException(username, ex);
        }
        // Re-resolving refreshes the content-protection flag too.
        if (resolved.Chat is not Channel channel || !TlMapping.IsBroadcast(channel)) // a user, a bot or a group: not a channel
        {
            var group = resolved.Chat is Channel or Chat; // a supergroup or a basic group (Windows names it)
            lock (_gate)
            {
                _notFound[username] = DateTime.UtcNow;
                if (group) _groups.Add(username); else _groups.Remove(username);
            }
            throw new ChannelNotFoundException(username, isGroup: group);
        }
        lock (_gate)
        {
            _channels[username] = (channel, DateTime.UtcNow);
            _notFound.Remove(username);
        }
        return channel;
    }

    public async Task<HistoryScan> GetImagesAsync(ChannelRef channelRef, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default)
    {
        var channel = await GetChannelAsync(channelRef.Username, ct);
        if (TlMapping.IsProtected(channel)) throw new ContentProtectedException(channelRef.Username);
        var result = new List<ChannelImage>();
        var inline = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var offsetId = beforeMessageId;
        int seen = 0, newest = 0, oldest = 0;
        var reachedStart = false;
        while (seen < maxMessages)
        {
            ct.ThrowIfCancellationRequested();
            var limit = Math.Min(PageSize, maxMessages - seen);
            var page = await Rpc(() => _client.Messages_GetHistory(channel, offset_id: offsetId, limit: limit, min_id: afterMessageId), ct);
            if (page.Messages.Length == 0) { reachedStart = afterMessageId == 0; break; }
            foreach (var mb in page.Messages)
            {
                seen++;
                newest = Math.Max(newest, mb.ID);
                oldest = oldest == 0 ? mb.ID : Math.Min(oldest, mb.ID);
                if (mb is Message m && ToImage(channelRef.Username, m) is { } img)
                {
                    result.Add(img);
                    if (m.media is MessageMediaDocument { document: Document doc } && StrippedThumb.Of(doc) is { } jpeg) inline[img.Key] = jpeg;
                    else if (m.media is MessageMediaPhoto { photo: Photo photo } && StrippedThumb.Of(photo) is { } pj) inline[img.Key] = pj;
                }
            }
            offsetId = page.Messages.Min(m => m.ID);
            if (offsetId <= 1) { reachedStart = true; break; }
            if (offsetId <= afterMessageId + 1) break;
            // A short page is not proof of the channel start (only id 1 or an empty page is).
        }
        // An album may be cut at the page border; the engine spreads captions again over its whole index.
        // 0.4.2: a photo beside a file of the same post or album is that file compressed — only the file.
        var images = TlMapping.WithoutPhotoTwins(result);
        return new HistoryScan(AlbumCaptions.Spread(images).OrderByDescending(i => i.MessageId).ToList(), newest, oldest, reachedStart) { Inline = inline };
    }

    // Note: cancellation only stops waiting (WaitAsync); the library transfer may finish in the background.
    // This keeps the semaphore until the transfer really ends before passing tokens from the UI.
    public async Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        if (image.IsTooLarge) throw new ImageTooLargeException(image);
        await RequestPace.TurnAsync(RequestPace.KindHere(RequestKind.Page), ct); // an original counts in the account's pace
        if (image.IsPhoto) { await DownloadPhotoAsync(image, destination, ct, thumb: false); return; }
        // 0.4.4: the original from the post's comments — its document from the discussion group's message.
        Func<bool, CancellationToken, Task<Document>> get = image.HasOriginal ? (refresh, c) => GetOriginalDocumentAsync(image, c, refresh) : (refresh, c) => GetDocumentAsync(image, refresh, c);
        // 0.4.2: the document before the slot — a request waiting for the account's turn never holds a download slot.
        await _slots.RunAsync(thumb: false, c => get(false, c), async (doc, started) =>
        {
            // The size in the local index is not trusted: check the document itself.
            if (doc.size is <= 0 or > ChannelImage.MaxDownloadBytes) throw new ImageTooLargeException(image with { Size = doc.size });
            try
            {
                await DownloadDocumentAsync(doc, destination, progress, ct, started);
            }
            catch (TelegramRequestException ex) when (ex.Error.StartsWith("FILE_REFERENCE_", StringComparison.Ordinal))
            {
                // File references expire; re-read the message for a fresh one and retry once.
                destination.SetLength(0);
                doc = await get(true, ct);
                if (doc.size is <= 0 or > ChannelImage.MaxDownloadBytes) throw new ImageTooLargeException(image with { Size = doc.size });
                await DownloadDocumentAsync(doc, destination, progress, ct, started);
            }
            return true;
        }, ct);
    }

    /// <summary>gallery: the document's own thumbnail (≤ 1 MB), in the thumbnails' own slots (0.4.2).</summary>
    public async Task DownloadThumbAsync(ChannelImage image, Stream destination, CancellationToken ct = default)
    {
        // 0.4.4: a photo with its original in the comments — the post's photo gives the thumbnail; 0.4.7: an original of
        // another shape — its own file's thumbnail (the group's message, as its download).
        if (image.HasOriginal && !image.OriginalLikePhoto) { await DownloadOriginalThumbAsync(image, destination, ct); return; }
        if (image.IsPhoto || image.HasOriginal) { await DownloadPhotoAsync(image, destination, ct, thumb: true); return; }
        // 0.4.2: the document first (asked for with the page's other tiles), then a slot for the transfer only.
        await _slots.RunAsync(thumb: true, c => GetDocumentAsync(image, refresh: false, c), async (doc, started) =>
        {
            var thumb = TlMapping.LargestThumb(doc) ?? throw new ImageGoneException(image);
            try
            {
                await Rpc(() => Started(_client.DownloadFileAsync(doc, destination, thumb), started), ct, file: true);
            }
            catch (TelegramRequestException ex) when (ex.Error.StartsWith("FILE_REFERENCE_", StringComparison.Ordinal))
            {
                destination.SetLength(0);
                doc = await GetDocumentAsync(image, refresh: true, ct);
                thumb = TlMapping.LargestThumb(doc) ?? throw new ImageGoneException(image);
                await Rpc(() => Started(_client.DownloadFileAsync(doc, destination, thumb), started), ct, file: true);
            }
            return true;
        }, ct);
    }

    /// <summary>0.4.7: the thumbnail of an original in the comments — from the group's message, checked as its download.</summary>
    private async Task DownloadOriginalThumbAsync(ChannelImage image, Stream destination, CancellationToken ct)
    {
        await _slots.RunAsync(thumb: true, c => GetOriginalDocumentAsync(image, c), async (doc, started) =>
        {
            var thumb = TlMapping.LargestThumb(doc) ?? throw new ImageGoneException(image);
            try { await Rpc(() => Started(_client.DownloadFileAsync(doc, destination, thumb), started), ct, file: true); }
            catch (TelegramRequestException ex) when (ex.Error.StartsWith("FILE_REFERENCE_", StringComparison.Ordinal))
            {
                destination.SetLength(0);
                doc = await GetOriginalDocumentAsync(image, ct, refresh: true);
                thumb = TlMapping.LargestThumb(doc) ?? throw new ImageGoneException(image);
                await Rpc(() => Started(_client.DownloadFileAsync(doc, destination, thumb), started), ct, file: true);
            }
            return true;
        }, ct);
    }

    /// <summary>
    /// 0.4.2: a post's photo — its biggest size (an original's slot), or a smaller one for a tile (a thumbnail's slot);
    /// an expired file reference is read again once, as for a document.
    /// </summary>
    private async Task DownloadPhotoAsync(ChannelImage image, Stream destination, CancellationToken ct, bool thumb)
    {
        await _slots.RunAsync(thumb, c => GetPhotoAsync(image, c), async (photo, started) =>
        {
            PhotoSizeBase Size(Photo p) => (thumb ? TlMapping.ThumbSize(p) : TlMapping.LargestSize(p)) ?? throw new ImageGoneException(image);
            var size = Size(photo);
            if (!thumb && TlMapping.BytesOf(size) > ChannelImage.MaxDownloadBytes) throw new ImageTooLargeException(image);
            try
            {
                await Rpc(() => Started(_client.DownloadFileAsync(photo, destination, size), started), ct, file: true);
            }
            catch (TelegramRequestException ex) when (ex.Error.StartsWith("FILE_REFERENCE_", StringComparison.Ordinal))
            {
                destination.SetLength(0);
                photo = await GetPhotoAsync(image, ct, refresh: true); // the batch asks again
                size = Size(photo);
                await Rpc(() => Started(_client.DownloadFileAsync(photo, destination, size), started), ct, file: true);
            }
            return true;
        }, ct);
    }

    private static Task<T> Started<T>(Task<T> task, Action<Task> started)
    {
        started(task);
        return task;
    }

    private async Task<Document> GetDocumentAsync(ChannelImage image, bool refresh, CancellationToken ct)
    {
        // The channel first, also for a remembered document: a channel that turned "restrict saving" on meanwhile
        // gives nothing more (resolved at most every 10 min, so usually no request).
        var channel = await GetChannelAsync(image.Channel, ct);
        if (TlMapping.IsProtected(channel)) throw new ContentProtectedException(image.Channel);
        lock (_gate)
            if (!refresh && _documents.TryGetValue(image.DocumentId, out var cached) && Environment.TickCount64 - cached.At < (long)DocumentTtl.TotalMilliseconds) return cached.Doc;
        // 0.4.2: with the other tiles of the moment, one request for the channel (DocumentBatcher).
        var media = await _documentBatch.GetAsync(image.Channel, image.MessageId, RequestPace.KindHere(RequestKind.Document), ct);
        if (media is not MessageMediaDocument { document: Document doc } || doc.id != image.DocumentId) throw new ImageGoneException(image);
        return doc;
    }

    /// <summary>0.4.2: a post's photo (asked for with the other tiles, as documents are).</summary>
    private async Task<Photo> GetPhotoAsync(ChannelImage image, CancellationToken ct, bool refresh = false)
    {
        var channel = await GetChannelAsync(image.Channel, ct);
        if (TlMapping.IsProtected(channel)) throw new ContentProtectedException(image.Channel);
        lock (_gate)
            if (!refresh && _photos.TryGetValue(-image.DocumentId, out var cached) && Environment.TickCount64 - cached.At < (long)DocumentTtl.TotalMilliseconds) return cached.Photo;
        var media = await _documentBatch.GetAsync(image.Channel, image.MessageId, RequestPace.KindHere(RequestKind.Document), ct);
        if (media is not MessageMediaPhoto { photo: Photo photo } || -photo.id != image.DocumentId) throw new ImageGoneException(image);
        return photo;
    }

    /// <summary>The documents of several posts of a channel in one request (protected posts give none).</summary>
    /// <remarks>0.4.4: a null kind — the batch took its turn of the pace already (<see cref="DocumentBatcher{TResult}"/>).</remarks>
    private async Task<IReadOnlyDictionary<int, MessageMedia>> FetchDocumentsAsync(string username, IReadOnlyList<int> ids, RequestKind? kind, CancellationToken ct)
    {
        var channel = await GetChannelAsync(username, ct);
        if (TlMapping.IsProtected(channel)) throw new ContentProtectedException(username);
        var res = await Rpc(() => _client.Channels_GetMessages(channel, [.. ids.Select(id => (InputMessage)new InputMessageID { id = id })]), ct, kind: kind, counted: kind is null);
        var found = new Dictionary<int, MessageMedia>();
        var previews = new List<(string, string, byte[])>();
        foreach (var m in res.Messages.OfType<Message>())
        {
            if (m.flags.HasFlag(Message.Flags.noforwards)) continue;
            if (m.media is MessageMediaDocument { document: Document doc } md)
            {
                found[m.id] = md;
                Remember(doc);
                if (StrippedThumb.Of(doc) is { } jpeg) previews.Add((username, $"{username.ToLowerInvariant()}/{doc.id}", jpeg));
            }
            else if (m.media is MessageMediaPhoto { photo: Photo photo } mp)
            {
                found[m.id] = mp;
                RememberPhoto(photo);
                if (StrippedThumb.Of(photo) is { } jpeg) previews.Add((username, $"{username.ToLowerInvariant()}/{-photo.id}", jpeg));
            }
        }
        if (previews.Count > 0) PreviewsSeen?.Invoke(previews); // 0.4.2: an index of 0.4.1 gets its previews this way
        return found;
    }

    /// <summary>0.4.2: the inline previews met while asking for the tiles' documents.</summary>
    public event Action<IReadOnlyList<(string Channel, string Key, byte[] Jpeg)>>? PreviewsSeen;


    public void MarkConnectionStale() => _broken = true;

    public async Task LogOutAsync(CancellationToken ct = default)
    {
        await ConnectAsync(ct);
        if (_client.UserId != 0) await Rpc(() => _client.Auth_LogOut(), ct);
    }

    private ChannelImage? ToImage(string channel, Message m)
    {
        var img = TlMapping.ToImage(channel, m);
        if (img is not null && m.media is MessageMediaDocument { document: Document doc })
            Remember(doc);
        return img;
    }

    private void RememberPhoto(Photo photo)
    {
        lock (_gate)
        {
            if (_photos.Count >= MaxCachedDocuments) _photos.Clear();
            _photos[photo.id] = (photo, Environment.TickCount64);
        }
    }

    /// <summary>
    /// 0.4.8: the documents (photos, originals in the comments) of the files about to be downloaded, not remembered yet —
    /// asked for together, so the batchers make one request per channel / group of them (on the kind in force, the
    /// downloads ahead's). What fails is left to the download (it asks again and reports).
    /// </summary>
    public async Task PrepareAsync(IReadOnlyList<ChannelImage> images, CancellationToken ct = default)
    {
        var asks = new List<Task>();
        foreach (var image in images)
        {
            if (image.IsTooLarge) continue;
            bool known;
            lock (_gate)
            {
                var now = Environment.TickCount64;
                var ttl = (long)DocumentTtl.TotalMilliseconds;
                known = image.IsPhoto ? _photos.TryGetValue(-image.DocumentId, out var p) && now - p.At < ttl
                    : _documents.TryGetValue(image.HasOriginal ? image.OriginalId : image.DocumentId, out var d) && now - d.At < ttl;
            }
            if (known) continue;
            asks.Add(image.IsPhoto ? GetPhotoAsync(image, ct) : image.HasOriginal ? GetOriginalDocumentAsync(image, ct) : GetDocumentAsync(image, refresh: false, ct));
        }
        if (asks.Count == 0) return;
        try { await Task.WhenAll(asks); }
        catch (Exception) when (!ct.IsCancellationRequested) { } // each download asks again for what failed here
    }

    private void Remember(Document doc)
    {
        lock (_gate)
        {
            if (_documents.Count >= MaxCachedDocuments) _documents.Clear(); // refetched on demand
            _documents[doc.id] = (doc, Environment.TickCount64);
        }
    }

    /// <summary>Connects (resetting a broken connection first) with a timeout.</summary>
    private async Task ConnectAsync(CancellationToken ct)
    {
        if (_poisoned) throw new TelegramConnectionException("The Telegram client is being made again.");
        try
        {
            await EnsureFreshConnectionAsync(ct);
            var connect = _client.ConnectAsync();
            connect.ObserveLater();
            await connect.WaitAsync(CallTimeout, ct);
        }
        catch (RpcException ex) when (ex.Code == 401)
        {
            throw new NotAuthorizedException(ex.Message, ex);
        }
        catch (Exception ex) when (IsPoison(ex) && !_disposed)
        {
            throw Poison(ex);
        }
        catch (Exception ex) when (ConnectionFailure.Is(ex, ct))
        {
            _broken = true;
            throw new TelegramConnectionException($"Telegram connection failed ({ex.GetType().Name}).", ex);
        }
    }

    /// <summary>
    /// 0.3.2: the client could not save its session any more (the session's stream was
    /// closed under it; the library's JSON writer stays broken after that) — every call failed until the app was killed.
    /// The holder (the app) is told to make a new client on the saved session.
    /// </summary>
    public event Action? Broken;

    private volatile bool _poisoned;

    /// <summary>The client is broken (a new one is to be made).</summary>
    public bool IsBroken => _poisoned;

    /// <summary>
    /// The library's session could not be written: its JSON writer is broken for good (JsonException), or the session's
    /// store was closed under it (an ObjectDisposedException thrown from the session's saving) — not a closed socket.
    /// </summary>
    internal static bool IsPoison(Exception ex) =>
        ex is System.Text.Json.JsonException || ex.InnerException is System.Text.Json.JsonException
        || ex is ObjectDisposedException && ex.StackTrace is { } st
            && (st.Contains("WTelegram.Session.", StringComparison.Ordinal) || st.Contains("SecureSessionStream", StringComparison.Ordinal));

    private TelegramConnectionException Poison(Exception ex)
    {
        if (!_poisoned)
        {
            _poisoned = true;
            AppLog.Warn($"The Telegram client is broken ({ex.GetType().Name}{(ex.InnerException is { } i ? "/" + i.GetType().Name : "")}); a new one is made.");
            try { Broken?.Invoke(); }
            catch (Exception e) when (e is not OutOfMemoryException) { AppLog.Warn($"A new Telegram client not asked for ({e.GetType().Name})."); }
        }
        return new TelegramConnectionException($"The Telegram client is broken ({ex.GetType().Name}).", ex);
    }

    private async Task EnsureFreshConnectionAsync(CancellationToken ct)
    {
        if (!_broken) return;
        await _reconnect.WaitAsync(ct);
        try
        {
            if (!_broken) return;
            AppLog.Info("Resetting the Telegram connection after a network failure.");
            await _client.ResetAsync(resetUser: false, resetSessions: true).WaitAsync(CallTimeout, ct);
            _broken = false;
        }
        finally
        {
            _reconnect.Release();
        }
    }

    /// <summary>
    /// Runs a call with a timeout. A FLOOD_WAIT longer than the client's auto-wait becomes
    /// <see cref="FloodWaitException"/>; network failures and timeouts mark the connection for reset.
    /// </summary>
    /// <param name="file">
    /// 0.3.4: a file's transfer runs on another data centre's connection — when it is
    /// cut, only it is tried again; the whole client is not reset (that cut every other transfer too).
    /// </param>
    private async Task<T> Rpc<T>(Func<Task<T>> call, CancellationToken ct, TimeSpan? timeout = null, bool file = false, RequestKind? kind = null, bool counted = false)
    {
        // 0.4.1: the account's one pace (file parts only wait out a FLOOD_WAIT; an original's download is counted once,
        // at its start). 0.4.4: a request whose turn was taken already (a batch of documents) only waits out a FLOOD_WAIT.
        if (file || counted) await RequestPace.WaitOutFloodAsync(ct);
        else await RequestPace.TurnAsync(kind ?? RequestPace.KindHere(RequestKind.Page), ct);
        await ConnectAsync(ct);
        Task<T>? task = null;
        try
        {
            task = call();
            return await task.WaitAsync(timeout ?? CallTimeout, ct);
        }
        catch (RpcException ex) when (ex.Code == 420)
        {
            TelegramWait.Notice(ex.X); // longer than the library sits out: the whole account waits too
            throw new FloodWaitException(ex.X, ex);
        }
        catch (RpcException ex) when (ex.Code == 401)
        {
            throw new NotAuthorizedException(ex.Message, ex);
        }
        catch (RpcException ex) when (ex.Message is "CHANNEL_PRIVATE" or "CHANNEL_INVALID" or "CHANNEL_PUBLIC_GROUP_NA")
        {
            throw new ChannelNotFoundException("", ex); // the caller knows the channel name; the code is in Inner
        }
        catch (RpcException ex)
        {
            throw new TelegramRequestException(ex.Code, ex.Message, ex);
        }
        catch (Exception ex) when (IsPoison(ex) && !_disposed)
        {
            throw Poison(ex);
        }
        catch (Exception ex) when (ConnectionFailure.Is(ex, ct))
        {
            if (!file) _broken = true;
            // Callers see a Core type, never the MTProto library's exceptions.
            throw new TelegramConnectionException($"Telegram connection failed ({ex.GetType().Name}).", ex);
        }
        finally
        {
            // Stopped waiting (timeout, cancel, dispose): its own failure later is expected, not "unobserved".
            if (task is { IsCompleted: false }) task.ObserveLater();
        }
    }

    /// <summary>Download with an idle watchdog: fails when no bytes arrive for <see cref="DownloadIdleTimeout"/>.</summary>
    private async Task DownloadDocumentAsync(Document doc, Stream destination, IProgress<long>? progress, CancellationToken ct, Action<Task> started)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        idle.CancelAfter(DownloadIdleTimeout);
        Client.ProgressCallback cb = (done, _) =>
        {
            idle.CancelAfter(DownloadIdleTimeout);
            progress?.Report(done);
        };
        try
        {
            await Rpc(() => Started(_client.DownloadFileAsync(doc, destination, (PhotoSizeBase?)null, cb), started), idle.Token, Timeout.InfiniteTimeSpan, file: true);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TelegramConnectionException($"Download stalled for {DownloadIdleTimeout.TotalSeconds:0} s.", new TimeoutException());
        }
    }

    private static AccountInfo ToAccount(User u)
    {
        var name = string.Join(' ', new[] { u.first_name, u.last_name }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return new AccountInfo(u.id, string.IsNullOrEmpty(name) ? (u.username ?? u.id.ToString(System.Globalization.CultureInfo.InvariantCulture)) : name);
    }

    private volatile bool _disposed;

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        await _client.DisposeAsync();
        _slots.Dispose();
        _reconnect.Dispose();
        GroupAdmins.Dispose();
    }
}

/// <summary>
/// The library logs every failed reconnect ("SocketException HostUnreachable…") while offline. The same message
/// is written at most once per <see cref="Window"/>.
/// </summary>
internal static class LibraryLogThrottle
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, DateTime> LastSeen = new(StringComparer.Ordinal);

    public static bool ShouldSkip(string message, DateTime now)
    {
        var key = message.Length > 80 ? message[..80] : message;
        lock (Gate)
        {
            if (LastSeen.TryGetValue(key, out var last) && now - last < Window && now >= last) return true;
            if (LastSeen.Count > 200) LastSeen.Clear();
            LastSeen[key] = now;
            return false;
        }
    }
}

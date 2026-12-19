using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Basics;
using Twp.Core.Tests.Engine;

namespace Twp.Core.Tests.Gallery;

/// <summary>Several public channels for the: each with its posts, or missing, or restricting saving.</summary>
public sealed class MultiTelegram : ITelegramSource
{
    public sealed class Chan
    {
        public long Id;
        public bool Protected;
        public SortedSet<int> Messages { get; } = [];
        public Dictionary<int, ChannelImage> Images { get; } = [];
    }

    public Dictionary<string, Chan> Channels { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>0.3.0: the inline thumbnails of posts, by image key (what a scan returns with them).</summary>
    public Dictionary<string, byte[]> InlineThumbs { get; } = new(StringComparer.Ordinal);
    public List<string> Downloads { get; } = [];
    /// <summary>0.4.4: the downloads stopped while held.</summary>
    public List<string> Cancelled { get; } = [];
    public Dictionary<string, int> Resolves { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> MaxPerScan { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Exception? FailHistoryOf { get; set; }
    public string? FailChannel { get; set; }
    private int _parallel, _maxParallel;
    public int MaxParallelDownloads => _maxParallel;

    public static ChannelImage Img(string channel, int id, string caption = "", long? group = null, long size = 1000) =>
        new(channel, id, group, DateTimeOffset.UnixEpoch.AddMinutes(id), caption, $"IMG_{id}.PNG", "image/png", size,
            Math.Abs(channel.GetHashCode()) % 1000 * 100_000 + id, 1920, 1080, true);

    public void Post(string channel, params int[] ids) => Post(channel, ids.Select(i => Img(channel, i)).ToArray());

    public void Post(string channel, params ChannelImage[] images)
    {
        if (!Channels.TryGetValue(channel, out var c)) Channels[channel] = c = new Chan { Id = Channels.Count + 1 };
        foreach (var i in images) { c.Messages.Add(i.MessageId); c.Images[i.MessageId] = i; }
    }

    public Exception? ResolveError { get; set; }
    public Dictionary<string, string> Titles { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>0.4.4: a post's comments' files from the channel (by channel and post); the threads asked.</summary>
    public Func<string, int, IReadOnlyList<CommentFile>>? CommentFiles { get; set; }
    public List<(string Channel, int Post)> CommentsAsked { get; } = [];

    public Task<IReadOnlyList<CommentFile>> GetCommentFilesAsync(ChannelRef channel, int messageId, CancellationToken ct = default)
    {
        lock (CommentsAsked) CommentsAsked.Add((channel.Username, messageId));
        return Task.FromResult(CommentFiles?.Invoke(channel.Username, messageId) ?? []);
    }

    public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default)
    {
        lock (Resolves) Resolves[username] = Resolves.GetValueOrDefault(username) + 1;
        if (ResolveError is { } e) throw e;
        if (!Channels.TryGetValue(username, out var c)) throw new ChannelNotFoundException(username);
        return Task.FromResult(new ChannelRef(username, c.Id, Titles.GetValueOrDefault(username, username), c.Protected, Photos.GetValueOrDefault(username)));
    }

    /// <summary>Profile photo ids; none = no photo.</summary>
    public Dictionary<string, long> Photos { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Bytes a profile photo download writes (default: a small JPEG-sized blob).</summary>
    public int PhotoBytes { get; set; } = 3000;
    public List<string> PhotoDownloads { get; } = [];

    public Exception? PhotoError { get; set; }

    public async Task<bool> DownloadChannelPhotoAsync(ChannelRef channel, Stream destination, CancellationToken ct = default)
    {
        lock (PhotoDownloads) PhotoDownloads.Add(channel.Username);
        if (PhotoError is { } e) throw e;
        if (Channels.TryGetValue(channel.Username, out var c) && c.Protected) throw new ContentProtectedException(channel.Username);
        if (!Photos.ContainsKey(channel.Username)) return false;
        await destination.WriteAsync(new byte[PhotoBytes], ct);
        return true;
    }

    public Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default)
    {
        if (FailHistoryOf is { } e && channel.Username.Equals(FailChannel, StringComparison.OrdinalIgnoreCase)) throw e;
        OnHistory?.Invoke(channel.Username, afterMessageId, beforeMessageId);
        lock (HistoryCalls) HistoryCalls.Add((channel.Username, beforeMessageId));
        lock (MaxPerScan) MaxPerScan[channel.Username] = Math.Max(MaxPerScan.GetValueOrDefault(channel.Username), maxMessages);
        var c = Channels[channel.Username];
        var ids = c.Messages.Reverse().Where(id => id > afterMessageId && (beforeMessageId == 0 || id < beforeMessageId)).Take(maxMessages).ToList();
        var images = ids.Where(c.Images.ContainsKey).Select(id => c.Images[id]).ToList();
        var reachedStart = ids.Count == 0 ? afterMessageId == 0 : ids.Min() == c.Messages.Min;
        var inline = images.Where(i => InlineThumbs.ContainsKey(i.Key)).ToDictionary(i => i.Key, i => InlineThumbs[i.Key]);
        return Task.FromResult(new HistoryScan(images, ids.Count == 0 ? 0 : ids.Max(), ids.Count == 0 ? 0 : ids.Min(), reachedStart) { Inline = inline });
    }


    /// <summary>0.3.2: a download fails with this (once per call that returns it).</summary>
    public Func<ChannelImage, Exception?>? FailDownload { get; set; }

    /// <summary>
    /// 0.4.8: the account's turns the files took, as the real source takes them — a download one (its start) plus one
    /// for its document unless asked for ahead; asking ahead one per channel and 100 documents.
    /// </summary>
    public int FileTurns => Volatile.Read(ref _fileTurns);
    private int _fileTurns;
    private readonly HashSet<string> _documentsAhead = new(StringComparer.Ordinal);
    public List<int> PreparedBatches { get; } = [];

    public Task PrepareAsync(IReadOnlyList<ChannelImage> images, CancellationToken ct = default)
    {
        lock (_documentsAhead)
        {
            var asked = images.Where(i => _documentsAhead.Add(i.Key)).ToList();
            foreach (var g in asked.GroupBy(i => i.Channel, StringComparer.OrdinalIgnoreCase))
            {
                var turns = (g.Count() + 99) / 100;
                Interlocked.Add(ref _fileTurns, turns);
                PreparedBatches.Add(g.Count());
            }
        }
        return Task.CompletedTask;
    }

    public async Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        lock (_documentsAhead) Interlocked.Add(ref _fileTurns, _documentsAhead.Contains(image.Key) ? 1 : 2);
        if (FailDownload?.Invoke(image) is { } fail) throw fail;
        var now = Interlocked.Increment(ref _parallel);
        lock (Downloads) { Downloads.Add($"{image.Channel}/{image.MessageId}"); _maxParallel = Math.Max(_maxParallel, now); }
        await Task.Yield();
        if (HoldDownloads is { } hold && (HoldOnly?.Invoke(image) ?? true))
        {
            try { await hold.Task.WaitAsync(ct); }
            catch { Interlocked.Decrement(ref _parallel); lock (Cancelled) Cancelled.Add($"{image.Channel}/{image.MessageId}"); throw; }
        }
        destination.SetLength(image.Size);
        destination.Position = 0;
        destination.Write("\x89PNG"u8);
        Interlocked.Decrement(ref _parallel);
    }

    // ---- gallery ----
    public List<(string Channel, int Before)> HistoryCalls { get; } = [];
    /// <summary>0.3.1: runs before each history request (channel, after, before); may throw (a FLOOD_WAIT).</summary>
    public Action<string, int, int>? OnHistory { get; set; }
    public List<string> Thumbs { get; } = [];
    public int ThumbBytes { get; set; } = 2000;
    public Exception? ThumbError { get; set; }
    public TaskCompletionSource? HoldThumbs { get; set; }
    public TaskCompletionSource? HoldDownloads { get; set; }
    /// <summary>0.4.4: only these downloads wait for <see cref="HoldDownloads"/> (null: all).</summary>
    public Func<ChannelImage, bool>? HoldOnly { get; set; }
    private int _thumbParallel, _maxThumbParallel;
    public int MaxParallelThumbs => _maxThumbParallel;

    public async Task DownloadThumbAsync(ChannelImage image, Stream destination, CancellationToken ct = default)
    {
        var now = Interlocked.Increment(ref _thumbParallel);
        lock (Thumbs) { Thumbs.Add($"{image.Channel}/{image.MessageId}"); _maxThumbParallel = Math.Max(_maxThumbParallel, now); }
        try
        {
            if (HoldThumbs is { } h) await h.Task.WaitAsync(ct);
            if (ThumbError is { } e) throw e;
            await destination.WriteAsync(new byte[ThumbBytes], ct);
        }
        finally { Interlocked.Decrement(ref _thumbParallel); }
    }

    public Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default) => Task.FromResult<AccountInfo?>(new(1, "test"));
    public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => throw new NotSupportedException();
    public Task LogOutAsync(CancellationToken ct = default) => Task.CompletedTask;
    public void MarkConnectionStale() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public class ChannelSettingsTests
{
    [Fact]
    public void AFileOfOneChannelReadsAsAListOfIt()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), """{"channel":"pics","mode":"Latest","latestCount":50,"desktopOnly":true,"intervalMinutes":60,"cacheLimitGb":3,"language":"Uk"}""");
        var s = new SettingsStore(t.File("settings.json")).Load();
        Assert.Equal(["pics"], s.AllChannels);
        Assert.Equal(50, s.LatestCount);
        Assert.Equal(60, s.IntervalMinutes);
        Assert.Equal(UiLanguage.Uk, s.Language);
    }

    [Fact]
    public void AListSurvivesSaveAndLoadAndTheFirstIsMirrored()
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.File("settings.json"));
        var (valid, _) = SettingsValidator.Validate(new TwpSettings { Channels = ["a_pics", "t.me/b_pics", "@c_pics"] });
        store.Save(valid!.Settings);
        var back = store.Load();
        Assert.Equal(["a_pics", "b_pics", "c_pics"], back.AllChannels);
        Assert.Equal("a_pics", back.Channel); // 0.1.0 reads this one
        Assert.Contains("\"channel\": \"a_pics\"", File.ReadAllText(t.File("settings.json")));
    }

    [Theory]
    [InlineData(new string[0], SettingsError.ChannelsEmpty)]
    [InlineData(new[] { "a_pics", "t.me/a_pics" }, SettingsError.ChannelDuplicate)]
    [InlineData(new[] { "a_pics", "@A_PICS" }, SettingsError.ChannelDuplicate)]
    [InlineData(new[] { "a_pics", "bad channel!" }, SettingsError.ChannelInvalid)]
    public void BadListsAreRejected(string[] channels, SettingsError error)
    {
        var (valid, problems) = SettingsValidator.Validate(new TwpSettings { Channels = channels });
        Assert.Null(valid);
        Assert.Contains(problems, p => p.Error == error);
    }

    [Fact]
    public void ElevenChannelsAreTooMany()
    {
        var (valid, problems) = SettingsValidator.Validate(new TwpSettings { Channels = [.. Enumerable.Range(1, 11).Select(i => $"chan_{i:00}")] });
        Assert.Null(valid);
        Assert.Contains(problems, p => p.Error == SettingsError.ChannelsTooMany);
    }
}

public class ChannelsEngineTests
{
    private static async Task<(EngineFixture F, MultiTelegram T)> Ready(TwpSettings settings, Action<MultiTelegram> posts)
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        posts(t);
        Assert.Empty(f.Engine.ApplySettings(settings));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        return (f, t);
    }

    [Fact]
    public async Task LatestTakesNFromEveryChannel()
    {
        // N = 10 (the minimum of the UI): 14 + 12 + 2 posts → 10 + 10 + 2 in the rotation.
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "b_pics", "c_pics"], LatestCount = 10 }, t =>
        {
            t.Post("a_pics", Enumerable.Range(1, 14).ToArray());
            t.Post("b_pics", Enumerable.Range(1, 12).ToArray());
            t.Post("c_pics", 1, 2);
        });
        await using var _ = f;
        Assert.Equal(22, f.Engine.Status.ImageCount);
        Assert.Equal(10, t.Downloads.Count(d => d.StartsWith("a_pics/")));
        Assert.Equal(10, t.Downloads.Count(d => d.StartsWith("b_pics/")));
        Assert.Equal(2, t.Downloads.Count(d => d.StartsWith("c_pics/")));
    }

    [Fact]
    public async Task ATightCacheIsSharedBetweenChannels()
    {
        const long size = 100 * 1024 * 1024; // 100 MB each; 1 GB limit holds 10, but only 6 fit next to each other below
        var settings = new TwpSettings { Channels = ["a_pics", "b_pics", "c_pics"], LatestCount = 10, CacheLimitGb = 1 };
        var (f, t) = await Ready(settings, t =>
        {
            t.Post("a_pics", Enumerable.Range(1, 10).Select(i => MultiTelegram.Img("a_pics", i, size: size - 1)).ToArray());
            t.Post("b_pics", Enumerable.Range(1, 10).Select(i => MultiTelegram.Img("b_pics", i, size: size - 1)).ToArray());
            t.Post("c_pics", Enumerable.Range(1, 10).Select(i => MultiTelegram.Img("c_pics", i, size: size - 1)).ToArray());
        });
        await using var _ = f;
        var per = t.Downloads.GroupBy(d => d.Split('/')[0]).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(3, per.Count);
        Assert.True(per.Values.Max() - per.Values.Min() <= 1, string.Join(", ", per)); // in turn, not 10 of one channel
    }

    [Fact]
    public async Task WordsAreFoundInEveryChannel()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "b_pics"], Mode = SourceMode.Keywords, Keywords = "forest" }, t =>
        {
            t.Post("a_pics", MultiTelegram.Img("a_pics", 1, "Forest"), MultiTelegram.Img("a_pics", 2, "Sea"));
            t.Post("b_pics", MultiTelegram.Img("b_pics", 1, "Dark forest"));
        });
        await using var _ = f;
        Assert.Equal(2, f.Engine.Status.ImageCount);
        Assert.False(f.Engine.Status.NothingFound);
        f.Engine.ApplySettings(f.Engine.Settings with { Keywords = "desert" });
        await f.SyncAsync();
        Assert.True(f.Engine.Status.NothingFound); // only when no channel has a match
    }

    [Fact]
    public async Task SelectedImagesFromTwoChannels()
    {
        var settings = new TwpSettings { Channels = ["a_pics", "b_pics"] };
        var (f, t) = await Ready(settings, t =>
        {
            t.Post("a_pics", MultiTelegram.Img("a_pics", 5, group: 1), MultiTelegram.Img("a_pics", 6, group: 1), MultiTelegram.Img("a_pics", 7));
            t.Post("b_pics", MultiTelegram.Img("b_pics", 5), MultiTelegram.Img("b_pics", 6));
        });
        await using var _ = f;
        foreach (var channel in new[] { "a_pics", "b_pics" })
        {
            var page = (await f.Engine.LoadGalleryPageAsync(channel, 0, TestContext.Current.CancellationToken)).Images;
            Assert.Equal(PickResult.Ok, f.Engine.SetPicked(page.Single(i => i.MessageId == 5), true));
        }
        await f.Engine.PickTask;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Mode = SourceMode.Posts }));
        await f.SyncAsync();
        Assert.Equal(2, f.Engine.Status.ImageCount); // a/5 and b/5: same ids in other channels are not mixed up, no album added
    }

    [Fact]
    public async Task AProblemChannelDoesNotStopTheOthers()
    {
        var settings = new TwpSettings { Channels = ["gone_pics", "locked_pics", "ok_pics"] };
        var (f, t) = await Ready(settings, t =>
        {
            t.Post("locked_pics", 1, 2);
            t.Channels["locked_pics"].Protected = true;
            t.Post("ok_pics", 1, 2, 3);
        });
        await using var _ = f;
        var st = f.Engine.Status;
        Assert.Equal(3, st.ImageCount);                               // the rotation goes on from ok_pics
        Assert.Equal(EngineState.Ok, st.State);
        Assert.Equal(ChannelProblem.NotFound, st.ChannelProblems["gone_pics"]);
        Assert.Equal(ChannelProblem.Protected, st.ChannelProblems["locked_pics"]);
        Assert.False(st.ProtectedChannel || st.ChannelNotFound);      // not "no channel works"
        Assert.DoesNotContain(t.Downloads, d => d.StartsWith("locked_pics/"));

        // Ticks within the problem channels' backoff do not ask Telegram about them again.
        var asked = t.Resolves["gone_pics"];
        for (var i = 0; i < 5; i++) { f.Clock.Advance(TimeSpan.FromMinutes(1)); await f.Engine.TickAsync(); await f.Engine.WhenIdleAsync(); }
        Assert.Equal(asked, t.Resolves["gone_pics"]);
    }

    [Fact]
    public async Task WhenNoChannelWorksTheNoChannelFlagsAreSet()
    {
        var (f, _) = await Ready(new TwpSettings { Channels = ["gone_pics", "also_gone"] }, _ => { });
        await using var __ = f;
        Assert.True(f.Engine.Status.ChannelNotFound);
    }

    [Fact]
    public async Task ARemovedChannelLeavesTheRotationAtOnceItsFilesAndHiddenStay()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "b_pics"], LatestCount = 10 }, t =>
        {
            t.Post("a_pics", 1, 2, 3);
            t.Post("b_pics", 1, 2, 3);
        });
        await using var _ = f;
        Assert.Equal(6, f.Engine.Status.ImageCount);
        var downloads = t.Downloads.Count;
        f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["a_pics"] });
        Assert.Equal(3, f.Engine.Status.ImageCount);                  // at once, before any sync
        await f.SyncAsync();
        f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["a_pics", "b_pics"] });
        await f.SyncAsync();
        Assert.Equal(6, f.Engine.Status.ImageCount);
        Assert.Equal(downloads, t.Downloads.Count);                   // b's files were still in the cache: nothing again
    }

    [Fact]
    public async Task SeveralChannelsKeepTheLimitsAndAFloodPausesAll()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "b_pics"], LatestCount = 20 }, t =>
        {
            t.Post("a_pics", Enumerable.Range(1, 20).ToArray());
            t.Post("b_pics", Enumerable.Range(1, 20).ToArray());
        });
        await using var _ = f;
        Assert.True(t.MaxParallelDownloads <= 2);
        Assert.All(t.MaxPerScan.Values, m => Assert.True(m <= WallpaperEngine.ScanBudgetPerSync));
        t.FailChannel = "a_pics";
        t.FailHistoryOf = new FloodWaitException(120, new Exception());
        t.Post("b_pics", 21);
        await f.SyncAsync();
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);      // one account: the whole sync waits
        Assert.DoesNotContain("b_pics/21", t.Downloads);
    }
}

/// <summary>Edge cases.</summary>
public class ChannelsEdgeTests
{
    private sealed class NoBlacklist : IBlacklist { public bool Contains(string k) => false; }

    private static async Task<(EngineFixture F, MultiTelegram T)> Ready(TwpSettings settings, Action<MultiTelegram> posts)
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        posts(t);
        Assert.Empty(f.Engine.ApplySettings(settings));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        return (f, t);
    }

    [Fact]
    public async Task AnUnexpectedErrorOfOneChannelDoesNotStopTheOthers()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "b_pics"] }, t =>
        {
            t.Post("a_pics", 1);
            t.Post("b_pics", 1, 2);
            t.FailChannel = "a_pics";
            t.FailHistoryOf = new TelegramRequestException(400, "SOMETHING_NEW");
        });
        await using var _ = f;
        Assert.Contains("b_pics/1", t.Downloads);
        Assert.Equal(ChannelProblem.Failed, f.Engine.Status.ChannelProblems["a_pics"]);
        t.Post("b_pics", 3, 4);
        for (var i = 0; i < 4; i++) { f.Clock.Advance(TimeSpan.FromHours(7)); await f.SyncAsync(); }
        Assert.Contains("b_pics/4", t.Downloads);                     // the others keep syncing
        Assert.False(f.Engine.Status.ChannelNotFound || f.Engine.Status.ProtectedChannel);
    }

    [Fact]
    public void ByWordTakesItsLimitInTurnsAcrossChannels()
    {
        var images = Enumerable.Range(10_001, 1100).Select(i => MultiTelegram.Img("big_pics", i, "forest"))
            .Concat(Enumerable.Range(1, 5).Select(i => MultiTelegram.Img("small_pics", i, "forest"))).ToList();
        var valid = SettingsValidator.Validate(new TwpSettings { Channels = ["big_pics", "small_pics"], Mode = SourceMode.Keywords, Keywords = "forest" }).Valid!;
        var picked = ImageSelector.Select(images, valid, new NoBlacklist());
        // The limit is per channel — the big one gives its newest 1000, the small one all 5.
        Assert.Equal(ImageSelector.MaxKeywordMatches + 5, picked.Count);
        Assert.Equal(5, picked.Count(i => i.Channel == "small_pics"));
        Assert.Equal(11_100, picked.Where(i => i.Channel == "big_pics").Max(i => i.MessageId));
    }

    [Fact]
    public async Task AllChannelsBrokenForDifferentReasonsIsNotNotFound()
    {
        var (f, _) = await Ready(new TwpSettings { Channels = ["locked_pics", "gone_pics"] }, t =>
        {
            t.Post("locked_pics", 1);
            t.Channels["locked_pics"].Protected = true;
        });
        await using var __ = f;
        var st = f.Engine.Status;
        Assert.False(st.ChannelNotFound || st.ProtectedChannel);      // the tray says "Some channels are unavailable (2)"
        Assert.Equal(2, st.ChannelProblems.Count);
    }

    [Fact]
    public async Task AFloodDuringAChannelCheckPausesFurtherChecks()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1));
        await using var _ = f;
        t.ResolveError = new FloodWaitException(300, new Exception());
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(ChannelCheck.Unknown, await f.Engine.CheckChannelAsync("new_pics", ct));
        var asked = t.Resolves.GetValueOrDefault("new_pics");
        Assert.Equal(ChannelCheck.Unknown, await f.Engine.CheckChannelAsync("new_pics", ct));
        Assert.Equal(asked, t.Resolves.GetValueOrDefault("new_pics"));    // not asked again during the wait
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);
    }

    [Fact]
    public async Task TheChannelTitleIsKeptCleanedAndSurvivesARestart()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t =>
        {
            t.Post("a_pics", 1);
            t.Titles["a_pics"] = "  Art\u202E daily\n\u0007pics  ";
        });
        await using var _ = f;
        Assert.Equal("Art daily pics", f.Engine.TitleOf("a_pics"));
        await f.RestartAsync();
        Assert.Equal("Art daily pics", f.Engine.TitleOf("a_pics"));   // from index.json
        Assert.Null(f.Engine.TitleOf("unknown_pics"));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("\u202E\u200B", null)]
    [InlineData("Котики 🐈‍⬛", "Котики 🐈‍⬛")]
    public void TitlesAreCleaned(string? raw, string? clean) => Assert.Equal(clean, ChannelTitle.Clean(raw));

    [Fact]
    public void ALongTitleIsCutAtATextElement()
    {
        var t = ChannelTitle.Clean(new string('a', 127) + "🐈‍⬛🐈‍⬛")!;
        Assert.Equal(new string('a', 127), t);
    }

    [Theory]
    [InlineData("\"abc\"", "pics")]
    [InlineData("[1, \"b_pics\"]", "b_pics")]
    [InlineData("{\"x\":1}", "pics")]
    public void ADamagedChannelsValueResetsOnlyThatField(string channels, string first)
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), $$"""{"channel":"pics","channels":{{channels}},"latestCount":50,"intervalMinutes":60}""");
        var s = new SettingsStore(t.File("settings.json")).Load();
        Assert.Equal(first, s.AllChannels[0]);
        Assert.Equal(50, s.LatestCount);                               // the rest of the file is kept
        Assert.False(File.Exists(t.File("settings.json.corrupt")));
    }
}

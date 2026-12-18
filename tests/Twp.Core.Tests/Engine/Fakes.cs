using Twp.Core.Abstractions;
using Twp.Core.Engine;

namespace Twp.Core.Tests.Engine;

public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = start;
    public void Advance(TimeSpan by) => UtcNow += by;
}

public sealed class FakeWallpaper : IWallpaperSetter
{
    /// <summary>The frame ready files are made for (a turned tablet changes it).</summary>
    public string FrameKey { get; set; } = "";
    public List<string> Set { get; } = [];
    public Exception? Fail { get; set; }
    /// <summary>Windows 0.4.0: <see cref="Fail"/> only for this screen (null: every screen).</summary>
    public WallpaperScreen? FailScreen { get; set; }
    public int Attempts;
    public string? OnScreen { get; set; }
    /// <summary>When set, SetAsync waits for it (a slow, huge image).</summary>
    public TaskCompletionSource? Gate { get; set; }
    /// <summary>Position set before each SetAsync.</summary>
    public Twp.Core.Settings.WallpaperFit Fit { get; set; }
    public List<Twp.Core.Settings.WallpaperFit> Fits { get; } = [];
    /// <summary>Windows: positions; a phone places images its own way.</summary>
    public bool FitSupported { get; set; } = true;
    public bool SupportsFit => FitSupported;
    public string? CurrentPath() => OnScreen;
    /// <summary>The screens this platform can set (Windows: the desktop only; a phone: all three).</summary>
    public HashSet<WallpaperScreen> Screens { get; } = [WallpaperScreen.Home];
    /// <summary>The screen of every successful SetAsync.</summary>
    public List<WallpaperScreen> SetScreens { get; } = [];
    public bool Supports(WallpaperScreen screen) => Screens.Contains(screen);
    /// <summary>rc.13: the images prepared ahead (file names, in order) with the placement of that moment.</summary>
    public List<(string File, Twp.Core.Settings.WallpaperFit Fit)> Prepared { get; } = [];
    /// <summary>rc.13: the images kept around (the last call).</summary>
    public IReadOnlyCollection<string> Around { get; private set; } = [];
    public int AroundCalls;
    public void KeepAround(IReadOnlyCollection<string> imagePaths) { Around = [.. imagePaths.Select(Path.GetFileName).OfType<string>()]; Interlocked.Increment(ref AroundCalls); }
    public Task PrepareAsync(string imagePath, CancellationToken ct = default)
    {
        lock (Prepared) Prepared.Add((Path.GetFileName(imagePath), Fit));
        return Task.CompletedTask;
    }
    public async Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default)
    {
        if (Gate is { } g) await g.Task;
        Interlocked.Increment(ref Attempts);
        if (Fail is { } e && (FailScreen is null || FailScreen == screen)) throw e;
        lock (Set) { Set.Add(Path.GetFileName(imagePath)); Fits.Add(Fit); SetScreens.Add(screen); }
        OnScreen = imagePath;
    }
}

/// <summary>In-memory channel: message ids (all posts) and the images among them.</summary>
public sealed class FakeTelegram : ITelegramSource
{
    public string Channel { get; set; } = "vizualhub";
    /// <summary>0.4.3: every post comes with its tiny inline preview.</summary>
    public bool Previews { get; set; }
    public bool Protected { get; set; }
    public SortedSet<int> Messages { get; } = [];
    public Dictionary<int, ChannelImage> Images { get; } = [];
    public List<(int After, int Before, int Max)> HistoryCalls { get; } = [];
    public List<int> Downloads { get; } = [];
    public int Calls;
    public int StaleMarks;
    public Exception? FailNextCall { get; set; }
    public Exception? FailAllCalls { get; set; }
    /// <summary>Downloads after the first one wait for this gate (to observe the state in between).</summary>
    public TaskCompletionSource? HoldDownloadsAfterFirst { get; set; }
    /// <summary>History calls wait for this gate.</summary>
    public TaskCompletionSource? HoldHistory { get; set; }

    public static ChannelImage Img(int id, int w = 1920, int h = 1080, string caption = "", long? group = null, long size = 1000) =>
        new("vizualhub", id, group, DateTimeOffset.UnixEpoch.AddMinutes(id), caption, $"IMG_{id}.PNG", "image/png", size, 50_000 + id, w, h, true);

    public void Post(params ChannelImage[] images)
    {
        foreach (var i in images) { Messages.Add(i.MessageId); Images[i.MessageId] = i; }
    }

    public void TextPost(int id) => Messages.Add(id);

    private void Call()
    {
        Interlocked.Increment(ref Calls);
        if (FailAllCalls is { } all) throw all;
        if (FailNextCall is { } e) { FailNextCall = null; throw e; }
    }

    public bool Revoked { get; set; }
    public Exception? FailAccountCheck { get; set; }
    public TaskCompletionSource? HoldAccountCheck { get; set; }
    public int AccountChecks;
    public bool AccountCheckCancelled;
    public async Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default)
    {
        Interlocked.Increment(ref AccountChecks);
        if (HoldAccountCheck is { } hold)
        {
            try { await hold.Task.WaitAsync(ct); }
            catch (OperationCanceledException) { AccountCheckCancelled = true; throw; }
        }
        if (FailAccountCheck is { } e) throw e;
        return Revoked ? null : new(1, "test");
    }
    public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default)
    {
        Call();
        if (!username.Equals(Channel, StringComparison.OrdinalIgnoreCase)) throw new ChannelNotFoundException(username);
        return Task.FromResult(new ChannelRef(Channel, 1, "Test", Protected));
    }

    public async Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default)
    {
        Call();
        lock (HistoryCalls) HistoryCalls.Add((afterMessageId, beforeMessageId, maxMessages));
        if (HoldHistory is { } hold) await hold.Task.WaitAsync(ct);
        var ids = Messages.Reverse().Where(id => id > afterMessageId && (beforeMessageId == 0 || id < beforeMessageId)).Take(maxMessages).ToList();
        var images = ids.Where(Images.ContainsKey).Select(id => Images[id]).ToList();
        var reachedStart = ids.Count == 0 ? afterMessageId == 0 : ids.Min() == Messages.Min;
        return new HistoryScan(AlbumCaptions.Spread(images), ids.Count == 0 ? 0 : ids.Max(), ids.Count == 0 ? 0 : ids.Min(), reachedStart)
        {
            Inline = Previews ? images.ToDictionary(i => i.Key, _ => new byte[] { 0xFF, 0xD8, 1, 2, 3 }) : null, // 0.4.3: the posts' tiny previews
        };
    }


    public async Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        Call();
        int count;
        lock (Downloads) { Downloads.Add(image.MessageId); count = Downloads.Count; }
        if (count > 1 && HoldDownloadsAfterFirst is { } gate) await gate.Task.WaitAsync(ct);
        destination.SetLength(image.Size); // sparse: logical size without writing it all
        destination.Position = 0;
        destination.Write("\x89PNG"u8);
    }

    public Task LogOutAsync(CancellationToken ct = default) => Task.CompletedTask;
    public void MarkConnectionStale() => Interlocked.Increment(ref StaleMarks);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public sealed class EngineFixture : IAsyncDisposable
{
    public DirectoryInfo Dir { get; } = Directory.CreateTempSubdirectory("laterna-engine");
    public AppPaths Paths { get; }
    public FakeClock Clock { get; } = new(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));
    public FakeWallpaper Wallpaper { get; } = new();
    public FakeTelegram Telegram { get; } = new();
    public WallpaperEngine Engine { get; private set; }

    public EngineFixture()
    {
        Paths = new AppPaths(Path.Combine(Dir.FullName, "app"));
        Paths.EnsureCreated();
        Engine = Create();
    }

    // The real disk's free space is not the test's: a CI runner short of it (< the 1 GB reserve) stopped every download
    // of an unrelated test (0.4.5: I1SourcesTests, 0 pictures after a sync). Tests of the reserve set their own.
    public WallpaperEngine Create() => new(Paths, Wallpaper, Clock, new Random(7)) { FreeSpace = () => 64L << 30 };

    /// <summary>Simulates an app restart (same files on disk).</summary>
    public async Task RestartAsync()
    {
        await Engine.DisposeAsync();
        Engine = Create();
    }

    public async Task SyncAsync()
    {
        await Engine.WhenIdleAsync();
        await Engine.SyncNowAsync();
        await Engine.WhenIdleAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Engine.DisposeAsync();
        // A log line written just after the engine stopped can race the delete (CI, rc.13): try a few times.
        for (var attempt = 1; ; attempt++)
        {
            try { Dir.Delete(true); return; }
            catch (IOException) when (attempt < 5) { await Task.Delay(50 * attempt); }
        }
    }
}

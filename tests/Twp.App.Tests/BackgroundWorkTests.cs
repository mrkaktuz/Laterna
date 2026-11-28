using Twp.App;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Telegram;

namespace Twp.App.Tests;

[CollectionDefinition(nameof(BackgroundWorkCollection), DisableParallelization = true)]
public sealed class BackgroundWorkCollection;

/// <summary>
/// Stage 3 / I3 (review): a phone's background sync with and without the pages — it opens the saved session only before
/// the pages start, closes it after, and hands it over when the pages start meanwhile (one writer of the session file).
/// </summary>
[Collection(nameof(BackgroundWorkCollection))]
public sealed class BackgroundWorkTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("laterna-bg");
    private readonly AppHost _host;
    private readonly List<FakeSource> _made = [];
    private TaskCompletionSource? _hold;

    private static readonly TelegramOptions Keys = new() { ApiId = 1, ApiHash = "h", DeviceModel = "Laterna on Android", AppVersion = "0" };

    public BackgroundWorkTests()
    {
        BackgroundWork.ResetForTests();
        var paths = new AppPaths(Path.Combine(_dir.FullName, "app"));
        paths.EnsureCreated();
        _host = new AppHost
        {
            Paths = paths, Protector = new Plain(), Wallpaper = new NoWallpaper(), AutoStart = new NoAutoStart(),
            TelegramFor = _ => Keys, OpenFolder = _ => { },
        };
        BackgroundWork.CreateSource = (_, _) => { var s = new FakeSource(_hold); lock (_made) _made.Add(s); return s; };
    }

    private void SaveSession()
    {
        using var s = new SecureSessionStream(_host.Paths.SessionFile, _host.Protector);
        var bytes = "session"u8.ToArray();
        s.Write(bytes, 0, bytes.Length);
    }

    [Fact]
    public async Task BeforeThePagesTheJobOpensTheSessionSyncsAndClosesIt()
    {
        SaveSession();
        await BackgroundWork.SyncAsync(_host);
        var source = Assert.Single(_made);
        Assert.True(source.HistoryCalls > 0);          // synced (due: never synced before)
        Assert.True(source.Disposed);                  // closed after the run
        Assert.False(_host.Engine.HasSource);
    }

    [Fact]
    public async Task WithoutASavedSessionNothingIsOpened()
    {
        await BackgroundWork.SyncAsync(_host);
        Assert.Empty(_made);
    }

    [Fact]
    public async Task OnceThePagesStartedTheJobNeverOpensTheFile()
    {
        SaveSession();
        BackgroundWork.PagesStarted();
        await BackgroundWork.SyncAsync(_host);          // the pages have no client (signed out): nothing
        Assert.Empty(_made);
    }

    [Fact]
    public async Task ThePagesTakeOverASessionTheJobHasOpen()
    {
        SaveSession();
        _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = BackgroundWork.SyncAsync(_host);
        var source = await WaitForSourceAsync();
        await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);   // the sync runs with the job's client
        BackgroundWork.PagesStarted();
        Assert.Null(BackgroundWork.TakeOver(new TelegramOptions { ApiId = 2, ApiHash = "x", DeviceModel = "d", AppVersion = "0" }, realOnly: false));
        Assert.Null(BackgroundWork.TakeOver(Keys));                      // not a real client: the pages would not take it
        var taken = BackgroundWork.TakeOver(Keys, realOnly: false);
        Assert.NotNull(taken);
        Assert.Same(source, taken.Value.Source);
        Assert.Null(BackgroundWork.TakeOver(Keys, realOnly: false));     // once only
        _hold.SetResult();
        await job.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.False(source.Disposed);                                   // the pages own it now
        Assert.True(_host.Engine.SourceIs(source));
        await _host.Engine.DisposeAsync();
        taken.Value.Session.Dispose();
    }

    private async Task<FakeSource> WaitForSourceAsync()
    {
        for (var i = 0; i < 200; i++)
        {
            lock (_made) if (_made.Count > 0) return _made[0];
            await Task.Delay(25);
        }
        throw new TimeoutException("No client was made.");
    }

    public void Dispose()
    {
        BackgroundWork.ResetForTests();
        try { _host.Engine.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5)); } catch (Exception) { }
        try { _dir.Delete(true); } catch (IOException) { }
    }

    private sealed class FakeSource(TaskCompletionSource? hold) : ITelegramSource
    {
        public int HistoryCalls;
        public bool Disposed;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default) => Task.FromResult<AccountInfo?>(new(1, "t"));
        public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default) =>
            Task.FromResult(new ChannelRef(username, username.GetHashCode() & 0xFFFF, username, false));
        public async Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default)
        {
            Interlocked.Increment(ref HistoryCalls);
            Started.TrySetResult();
            if (hold is not null) await hold.Task.WaitAsync(ct);
            return new HistoryScan([], 0, 0, true);
        }
        public Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task LogOutAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void MarkConnectionStale() { }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }

    private sealed class Plain : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.ToArray();
    }

    private sealed class NoWallpaper : IWallpaperSetter
    {
        public bool Supports(WallpaperScreen screen) => true;
        public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class NoAutoStart : IAutoStart
    {
        public bool IsSupported => true;
        public bool IsEnabled { get; private set; }
        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }
}

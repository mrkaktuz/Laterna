using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Basics;
using Twp.Core.Tests.Engine;

namespace Twp.Core.Tests.Gallery;

/// <summary>gallery pages, thumbnails, ticks and the zoomed original (Core side).</summary>
public class GalleryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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

    private static string[] Thumbs(EngineFixture f) =>
        Directory.Exists(f.Paths.ThumbsDir) ? Directory.GetFiles(f.Paths.ThumbsDir).Select(p => Path.GetFileName(p)).ToArray() : [];

    [Fact]
    public async Task PagesGoDownFromTheNewestAndStopAtTheEnd()
    {
        // A channel not in the settings (not indexed): pages from the network (an indexed one comes from its index).
        var (f, t) = await Ready(new TwpSettings { Channels = ["b_pics"] }, t => { t.Post("b_pics", 1); t.Post("a_pics", Enumerable.Range(1, 250).ToArray()); });
        await using var _ = f;
        t.HistoryCalls.Clear();
        var first = await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);
        Assert.Equal(250, first.Images[0].MessageId);                  // newest first
        Assert.False(first.End);
        Assert.Single(t.HistoryCalls);                                  // one request gives ≥ 30 images
        Assert.Equal(0, t.HistoryCalls[0].Before);
        var next = await f.Engine.LoadGalleryPageAsync("a_pics", first.NextBefore, Ct);
        Assert.Equal(first.Images[^1].MessageId - 1, next.Images[0].MessageId);
        var last = await f.Engine.LoadGalleryPageAsync("a_pics", next.NextBefore, Ct);
        Assert.True(last.End);
        Assert.Equal(1, last.Images[^1].MessageId);
        Assert.Equal(250, first.Images.Count + next.Images.Count + last.Images.Count);
    }

    [Fact]
    public async Task APageOfTextPostsAsksAtMostThreeTimes()
    {
        // 1000 messages, images only every 200th: a page stops after 3 requests even with few images.
        var (f, t) = await Ready(new TwpSettings { Channels = ["b_pics"] }, t =>
        {
            t.Post("b_pics", 1);
            t.Post("a_pics", Enumerable.Range(1, 1000).Where(i => i % 200 == 0).ToArray());
            foreach (var i in Enumerable.Range(1, 1000).Where(i => i % 200 != 0)) t.Channels["a_pics"].Messages.Add(i);
        });
        await using var _ = f;
        t.HistoryCalls.Clear();
        var page = await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);
        Assert.Equal(WallpaperEngine.GalleryRequestsPerPage, t.HistoryCalls.Count);
        Assert.False(page.End);
        Assert.Equal(1000 - 3 * WallpaperEngine.GalleryPageMessages + 1, page.NextBefore);
    }

    [Fact]
    public async Task AThumbnailIsAskedOnceAndAtMostTwoAtATime()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", Enumerable.Range(1, 10).ToArray()));
        await using var _ = f;
        var page = await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);
        t.HoldThumbs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var all = page.Images.Select(i => f.Engine.GetThumbAsync(i, Ct)).ToList();
        await Task.Delay(100, Ct);
        Assert.True(t.MaxParallelThumbs <= WallpaperEngine.ThumbParallel);
        t.HoldThumbs.SetResult();
        var paths = await Task.WhenAll(all);
        Assert.All(paths, p => Assert.True(File.Exists(p)));
        Assert.Equal(10, t.Thumbs.Count);
        Assert.True(t.MaxParallelThumbs <= WallpaperEngine.ThumbParallel);
        await f.Engine.GetThumbAsync(page.Images[0], Ct);              // second time: from thumbs\
        Assert.Equal(10, t.Thumbs.Count);
    }

    [Fact] // 0.4.3: a screen of tiles with the rows ahead (27) reaches the source at once — their documents go as one request
    public async Task TwentySevenTilesReachTheSourceTogether()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", Enumerable.Range(1, 40).ToArray()));
        await using var _ = f;
        var page = await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);
        t.HoldThumbs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var all = page.Images.Take(27).Select(i => f.Engine.GetThumbAsync(i, Ct)).ToList();
        await Task.Delay(200, Ct);
        Assert.Equal(27, t.MaxParallelThumbs);
        t.HoldThumbs.SetResult();
        await Task.WhenAll(all);
    }

    [Fact]
    public async Task ACancelledThumbnailLeavesNoFile()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1));
        await using var _ = f;
        var page = await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);
        t.HoldThumbs = new TaskCompletionSource();
        using var cts = new CancellationTokenSource();
        var task = f.Engine.GetThumbAsync(page.Images[0], cts.Token);
        await Task.Delay(50, Ct);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Empty(Thumbs(f));                                        // neither the thumbnail nor a .part
    }

    [Fact]
    public async Task AFloodOnThumbnailsPausesTheGalleryAndTheSync()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1, 2));
        await using var _ = f;
        var page = await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);
        t.ThumbError = new FloodWaitException(300, new Exception());
        var ex = await Assert.ThrowsAsync<FloodWaitException>(() => f.Engine.GetThumbAsync(page.Images[0], Ct));
        Assert.Equal(300, ex.Seconds);
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);
        var asked = t.Thumbs.Count;
        var paused = await Assert.ThrowsAsync<FloodWaitException>(() => f.Engine.GetThumbAsync(page.Images[1], Ct));
        Assert.InRange(paused.Seconds, 1, 300);
        Assert.Equal(asked, t.Thumbs.Count);                            // no request during the wait
        t.HistoryCalls.Clear();
        await f.Engine.SyncNowAsync();
        await f.Engine.WhenIdleAsync();
        Assert.Empty(t.HistoryCalls);                                   // one account: the sync waits too
        await Assert.ThrowsAsync<FloodWaitException>(() => f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct));
    }

    [Fact]
    public async Task AProtectedChannelGivesNoPageAndNoFileRequest()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "locked_pics"] }, t =>
        {
            t.Post("a_pics", 1);
            t.Post("locked_pics", 1, 2);
            t.Channels["locked_pics"].Protected = true;
        });
        await using var _ = f;
        t.HistoryCalls.Clear();
        await Assert.ThrowsAsync<ContentProtectedException>(() => f.Engine.LoadGalleryPageAsync("locked_pics", 0, Ct));
        Assert.Empty(t.HistoryCalls);
        Assert.Empty(t.Thumbs);
    }

    [Fact]
    public async Task ThumbnailsStayWithinTheirOwnLimitOldestFirst()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", Enumerable.Range(1, 60).ToArray()));
        await using var _ = f;
        f.Engine.ThumbLimit = 20 * 2000;                                // room for 20 thumbnails of 2000 bytes
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        var cacheBefore = Directory.GetFiles(f.Paths.CacheDir).Length;
        foreach (var i in images.Take(45)) // fewer than 50: the automatic eviction (every 50) does not run here
        {
            var p = await f.Engine.GetThumbAsync(i, Ct);
            File.SetLastWriteTimeUtc(p!, DateTime.UtcNow.AddMinutes(-1000 + i.MessageId));
        }
        f.Engine.EvictThumbs();
        var left = Thumbs(f);
        Assert.Equal(20, left.Length);
        Assert.All(left, n => Assert.True(int.Parse(n.Split('_')[2]) > 30, n)); // the newest written stay
        Assert.Equal(cacheBefore, Directory.GetFiles(f.Paths.CacheDir).Length); // the wallpaper cache is not touched
    }

    [Fact]
    public async Task ABigOrMissingThumbnailIsNoThumbnail()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1, 2));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        t.ThumbBytes = (int)WallpaperEngine.MaxThumbBytes + 1;
        Assert.Null(await f.Engine.GetThumbAsync(images[0], Ct));
        t.ThumbBytes = 100;
        t.ThumbError = new ImageGoneException(images[1]);
        Assert.Null(await f.Engine.GetThumbAsync(images[1], Ct));
        Assert.Empty(Thumbs(f));
    }

    [Fact]
    public async Task TicksAreSavedAtOnceSurviveARestartAndStopAtTheLimit()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1, 2, 3));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        Assert.Equal(PickResult.Ok, f.Engine.SetPicked(images[0], true));
        await f.Engine.PickTask;
        Assert.True(File.Exists(f.Paths.SelectionFile));
        await f.RestartAsync();
        Assert.True(f.Engine.IsPicked(images[0]));
        Assert.Equal(1, f.Engine.PickedCount);

        for (var i = 0; i < PickedImages.Max - 1; i++)
            Assert.Equal(PickResult.Ok, f.Engine.SetPicked(MultiTelegram.Img("b_pics", 1000 + i), true));
        Assert.Equal(PickResult.Limit, f.Engine.SetPicked(images[1], true));
        await f.Engine.PickTask;
        Assert.False(f.Engine.IsPicked(images[1]));
        Assert.Equal(PickedImages.Max, f.Engine.PickedCount);
    }

    [Fact]
    public void ADamagedSelectionFileIsSetAside()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("selection.json"), "{ not json");
        var p = PickedImages.Load(t.File("selection.json"));
        Assert.Equal(0, p.Count);
        Assert.True(File.Exists(t.File("selection.json.corrupt")));
    }

    [Fact]
    public void ForeignEntriesInTheSelectionFileAreDropped()
    {
        using var t = new TempDir();
        var good = MultiTelegram.Img("a_pics", 5);
        File.WriteAllText(t.File("selection.json"), $$"""
            [ {{System.Text.Json.JsonSerializer.Serialize(good, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))}},
              { "channel": "../evil", "messageId": 1, "caption": "", "fileName": "", "mimeType": "image/png", "size": 1, "documentId": 1 },
              { "channel": "b_pics", "messageId": 1, "caption": "", "fileName": "", "mimeType": "text/html", "size": 1, "documentId": 2 },
              null ]
            """);
        var p = PickedImages.Load(t.File("selection.json"));
        Assert.Equal([good.Key], p.Snapshot().Select(i => i.Key));
    }

    [Fact]
    public async Task SelectedIsTheTicksOnly()
    {
        // No links and no album expansion.
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"], LatestCount = 10 }, t => t.Post("a_pics",
            MultiTelegram.Img("a_pics", 1), MultiTelegram.Img("a_pics", 2, group: 7), MultiTelegram.Img("a_pics", 3, group: 7),
            MultiTelegram.Img("a_pics", 4), MultiTelegram.Img("a_pics", 5)));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        Assert.Equal(PickResult.Ok, f.Engine.SetPicked(images.Single(i => i.MessageId == 2), true));
        await f.Engine.PickTask;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Mode = SourceMode.Posts }));
        await f.SyncAsync();
        Assert.Equal(1, f.Engine.Status.ImageCount);                    // a/2 without the rest of its album
        Assert.Equal(PickResult.Ok, f.Engine.SetPicked(images.Single(i => i.MessageId == 5), true));
        await f.Engine.PickTask;
        await f.Engine.WhenIdleAsync();
        Assert.Contains("a_pics/5", t.Downloads);                       // a new tick is downloaded by a sync
        Assert.Equal(2, f.Engine.Status.ImageCount);
    }

    [Fact]
    public async Task SelectedWithTicksOnlyIsValidAndTheLastUntickKeepsTheRotation()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1, 2, 3));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        // Without ticks "Selected" cannot be saved; with a tick it can.
        Assert.Contains(f.Engine.ApplySettings(f.Engine.Settings with { Mode = SourceMode.Posts }), p => p.Error == SettingsError.NothingPicked);
        f.Engine.SetPicked(images[0], true);
        f.Engine.SetPicked(images[1], true);
        await f.Engine.PickTask;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Mode = SourceMode.Posts }));
        await f.SyncAsync();
        Assert.Equal(2, f.Engine.Status.ImageCount);
        f.Engine.SetPicked(images[0], false);
        await f.Engine.PickTask;
        Assert.Equal(1, f.Engine.Status.ImageCount);
        Assert.False(f.Engine.Status.NothingFound);
        f.Engine.SetPicked(images[1], false);
        await f.Engine.PickTask;
        Assert.Equal(1, f.Engine.Status.ImageCount);                    // nothing selected: the previous rotation stays
        Assert.True(f.Engine.Status.NothingFound);                      // and the tray says so at once
        await f.RestartAsync();
        Assert.Equal(SourceMode.Posts, f.Engine.Settings.Mode);         // still "Selected" after a restart
    }

    [Fact] // ticks of a channel that is no longer in the list do not make "Selected" valid
    public async Task SelectedNeedsATickInTheSavedChannels()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "b_pics"] }, t => { t.Post("a_pics", 1, 2); t.Post("b_pics", 1); });
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        f.Engine.SetPicked(images[0], true);
        await f.Engine.PickTask;
        Assert.Contains(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["b_pics"], Mode = SourceMode.Posts }),
            p => p.Error == SettingsError.NothingPicked);
        Assert.Equal(SourceMode.Latest, f.Engine.Settings.Mode);       // nothing applied
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["@A_pics", "b_pics"], Mode = SourceMode.Posts }));
    }

    [Fact]
    public async Task TicksDoNotChangeLatestOrByWord()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"], LatestCount = 10 }, t => t.Post("a_pics", Enumerable.Range(1, 15).ToArray()));
        await using var _ = f;
        Assert.Equal(10, f.Engine.Status.ImageCount);
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        f.Engine.SetPicked(images.Single(i => i.MessageId == 1), true);
        await f.Engine.PickTask;
        await f.SyncAsync();
        Assert.Equal(10, f.Engine.Status.ImageCount);
        Assert.DoesNotContain("a_pics/1", t.Downloads);
    }

    [Fact]
    public async Task TickingAHiddenImageShowsItAgainAndHidingUnticks()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1, 2));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        foreach (var i in images) f.Engine.SetPicked(i, true);
        await f.Engine.PickTask;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Mode = SourceMode.Posts }));
        await f.SyncAsync();
        var current = f.Engine.Current!;
        Assert.True(await f.Engine.HideCurrentAsync());
        Assert.True(f.Engine.IsHidden(current));
        Assert.False(f.Engine.IsPicked(current));                       // "Don't show this" unticks it
        f.Engine.SetPicked(current, true);
        await f.Engine.PickTask;
        Assert.False(f.Engine.IsHidden(current));                       // the tick shows it again
        Assert.Equal(2, f.Engine.Status.ImageCount);
    }

    [Fact]
    public async Task TheOriginalComesFromTheCacheOrIsDownloadedOnce()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"], LatestCount = 10 }, t => t.Post("a_pics", Enumerable.Range(1, 12).ToArray()));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        var downloads = t.Downloads.Count;
        Assert.NotNull(await f.Engine.GetOriginalAsync(images[0], null, Ct)); // newest 10 are cached already
        Assert.Equal(downloads, t.Downloads.Count);
        var old = images.Single(i => i.MessageId == 1);
        Assert.Null(f.Engine.CachedOriginal(old));
        var path = await f.Engine.GetOriginalAsync(old, null, Ct);
        Assert.True(File.Exists(path));
        Assert.Equal(downloads + 1, t.Downloads.Count);
        f.Engine.SetPicked(old, true);                                  // ticking it later downloads nothing again
        await f.Engine.PickTask;
        Assert.Equal(path, await f.Engine.GetOriginalAsync(old, null, Ct));
        Assert.Equal(downloads + 1, t.Downloads.Count);
    }

    [Fact]
    public async Task AClosedZoomCancelsTheDownloadAndLeavesNoPart()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"], LatestCount = 10 }, t => t.Post("a_pics", Enumerable.Range(1, 12).ToArray()));
        await using var _ = f;
        var old = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images.Single(i => i.MessageId == 1);
        t.HoldDownloads = new TaskCompletionSource();
        using var cts = new CancellationTokenSource();
        var task = f.Engine.GetOriginalAsync(old, null, cts.Token);
        await Task.Delay(50, Ct);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Empty(Directory.GetFiles(f.Paths.CacheDir, "*.part"));
        Assert.Null(f.Engine.CachedOriginal(old));
    }

    [Fact]
    public async Task OfflineTheGalleryUsesOnlyWhatIsStored()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1, 2));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        var stored = await f.Engine.GetThumbAsync(images[0], Ct);
        f.Engine.OnNetworkChanged(false);
        Assert.Equal(stored, await f.Engine.GetThumbAsync(images[0], Ct));
        await Assert.ThrowsAsync<GalleryUnavailableException>(() => f.Engine.GetThumbAsync(images[1], Ct));
        await Assert.ThrowsAsync<GalleryUnavailableException>(() => f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct));
    }

    [Fact] // long Cyrillic captions must not push selection.json over its limit
    public async Task AThousandTicksWithLongCaptionsSurviveARestart()
    {
        await using var f = new EngineFixture();
        var caption = string.Concat(Enumerable.Repeat("Осінній ліс у тумані. ", 200)); // ≈ 4400 characters
        for (var i = 1; i <= PickedImages.Max; i++)
            Assert.Equal(PickResult.Ok, f.Engine.SetPicked(MultiTelegram.Img("a_pics", i, caption), true));
        await f.Engine.PickTask;
        await f.RestartAsync();
        Assert.Equal(PickedImages.Max, f.Engine.PickedCount);
        Assert.True(new FileInfo(f.Paths.SelectionFile).Length < PickedImages.MaxBytes);
        Assert.All(f.Engine.Picked, i => Assert.True(i.Caption.Length <= PickedImages.MaxCaption));
    }

    [Fact] // a selection.json that cannot be read now is not overwritten by the next tick
    public void AnUnreadableSelectionIsNotOverwritten()
    {
        if (OperatingSystem.IsWindows()) return; // read permission is taken away the Unix way here
        using var t = new TempDir();
        var path = t.File("selection.json");
        var first = PickedImages.Load(path);
        first.Add(MultiTelegram.Img("a_pics", 1));
        first.Add(MultiTelegram.Img("a_pics", 2));
        var before = File.ReadAllText(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
        try
        {
            var p = PickedImages.Load(path);
            Assert.Equal(0, p.Count);
            Assert.Throws<IOException>(() => p.Add(MultiTelegram.Img("a_pics", 3)));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.Equal(before, File.ReadAllText(path));                 // untouched
            Assert.True(p.Add(MultiTelegram.Img("a_pics", 3)));            // readable again: read first, then added
            Assert.Equal(3, PickedImages.Load(path).Count);
        }
        finally { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
    }

    [Fact] // a linked thumbs folder is never written to
    public async Task ALinkedThumbsFolderIsNotUsed()
    {
        var outside = Directory.CreateTempSubdirectory("laterna-outside");
        try
        {
            var f = new EngineFixture();
            await using var _ = f;
            await f.Engine.DisposeAsync();
            Directory.Delete(f.Paths.ThumbsDir, true);
            Directory.CreateSymbolicLink(f.Paths.ThumbsDir, outside.FullName);
            await f.RestartAsync();
            var t = new MultiTelegram();
            t.Post("a_pics", 1);
            f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics"] });
            f.Engine.SetSource(t);
            await f.SyncAsync();
            var image = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images[0];
            // A file with a thumbnail's own name behind the link: neither overwritten nor removed.
            var own = Path.Combine(outside.FullName, (image with { MimeType = "image/jpeg", MessageId = 77 }).CacheFileName);
            File.WriteAllText(own, "precious");
            Assert.Null(await f.Engine.GetThumbAsync(image, Ct));
            f.Engine.ThumbLimit = 0;
            f.Engine.EvictThumbs();
            Assert.Equal([own], outside.GetFiles().Select(x => x.FullName));
            Assert.Equal("precious", File.ReadAllText(own));
            Assert.Empty(t.Thumbs);
        }
        finally { outside.Delete(true); }
    }

    [Fact] // a link with a thumbnail's name is replaced, never written through or deleted beyond
    public async Task ALinkInsideThumbsIsReplacedNotFollowed()
    {
        var outside = Directory.CreateTempSubdirectory("laterna-outside");
        try
        {
            var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1, 2));
            await using var _ = f;
            var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
            var target = Path.Combine(outside.FullName, "keep.jpg");
            File.WriteAllText(target, "precious");
            var name = (images[0] with { MimeType = "image/jpeg" }).CacheFileName;
            Directory.CreateDirectory(f.Paths.ThumbsDir);
            File.CreateSymbolicLink(Path.Combine(f.Paths.ThumbsDir, name), target);
            var path = await f.Engine.GetThumbAsync(images[0], Ct);
            Assert.NotNull(path);
            Assert.Null(new FileInfo(path!).LinkTarget);                   // a real file now
            Assert.Equal("precious", File.ReadAllText(target));
            // Another link: eviction removes own files only, never what a link points to.
            File.CreateSymbolicLink(Path.Combine(f.Paths.ThumbsDir, (images[1] with { MimeType = "image/jpeg" }).CacheFileName), target);
            f.Engine.ThumbLimit = 0;
            f.Engine.EvictThumbs();
            Assert.Equal("precious", File.ReadAllText(target));
        }
        finally { outside.Delete(true); }
    }

    [Fact] // "Don't show this" works even when selection.json cannot be written
    public async Task HidingWorksWhenTheSelectionCannotBeWritten()
    {
        if (OperatingSystem.IsWindows()) return;
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1, 2));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        f.Engine.SetPicked(images[0], true);
        await f.Engine.PickTask;
        await f.RestartAsync();
        File.SetUnixFileMode(f.Paths.SelectionFile, UnixFileMode.None);
        try
        {
            await f.RestartAsync();                                       // selection.json cannot be read now
            var current = f.Engine.Current!;
            Assert.True(await f.Engine.HideCurrentAsync());
            Assert.True(f.Engine.IsHidden(current));
        }
        finally { File.SetUnixFileMode(f.Paths.SelectionFile, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
    }
}

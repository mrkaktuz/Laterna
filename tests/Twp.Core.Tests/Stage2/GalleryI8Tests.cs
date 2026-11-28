using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;

namespace Twp.Core.Tests.Stage2;

/// <summary>Stage 2 / I8г (Core side): channel avatars (Ф5), mass actions on ticks (Ф6), the gallery filter (Ф7).</summary>
public class GalleryI8Tests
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

    private static string[] Avatars(EngineFixture f) =>
        Directory.Exists(f.Paths.AvatarsDir) ? [.. Directory.GetFiles(f.Paths.AvatarsDir).Select(Path.GetFileName).Order()!] : [];

    // ---- Ф5: avatars --------------------------------------------------------------------------------------------------

    private static int Resolves(MultiTelegram t) { lock (t.Resolves) return t.Resolves.Values.Sum(); }

    [Fact] // criterion 2: once per photo version; reopening and a restart ask nothing (no file, no name lookup)
    public async Task AnAvatarIsDownloadedOncePerPhotoVersion()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => { t.Post("a_pics", 1); t.Photos["a_pics"] = 111; });
        await using var _ = f;
        var resolves = Resolves(t);                                             // the sync's own lookup taught the version
        var path = await f.Engine.GetAvatarAsync("a_pics", Ct);
        Assert.NotNull(path);
        Assert.Equal(["a_pics_0_111.jpg"], Avatars(f));
        Assert.Single(t.PhotoDownloads);
        Assert.Equal(path, await f.Engine.GetAvatarAsync("a_pics", Ct));     // the gallery opened again
        await f.RestartAsync();
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        var afterRestart = Resolves(t);                                         // (a restart syncs: its own lookups)
        Assert.Equal(path, f.Engine.StoredAvatar("a_pics"));
        Assert.Equal(path, await f.Engine.GetAvatarAsync("a_pics", Ct));
        Assert.Single(t.PhotoDownloads);                                        // still one file
        Assert.Equal(afterRestart, Resolves(t));                                // and no name lookup for the avatar
        Assert.True(afterRestart >= resolves);
        t.Photos["a_pics"] = 222;                                               // a new photo: seen by the next sync
        Assert.Equal(path, await f.Engine.GetAvatarAsync("a_pics", Ct));     // not yet: no request to find it out
        await f.SyncAsync();
        Assert.EndsWith("a_pics_0_222.jpg", await f.Engine.GetAvatarAsync("a_pics", Ct));
        Assert.Equal(2, t.PhotoDownloads.Count);
        Assert.Equal(["a_pics_0_222.jpg"], Avatars(f));                        // the old one is gone
        t.Photos.Remove("a_pics");                                              // the photo removed in Telegram
        await f.SyncAsync();
        Assert.Null(await f.Engine.GetAvatarAsync("a_pics", Ct));
        Assert.Empty(Avatars(f));
    }

    [Fact] // criterion 2: no photo, protected, unknown channel — the letter, no requests at all
    public async Task NoPhotoProtectedOrMissingChannelsAskForNothing()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "locked_pics", "gone_pics"] }, t =>
        {
            t.Post("a_pics", 1);
            t.Post("locked_pics", 1);
            t.Channels["locked_pics"].Protected = true;
            t.Photos["locked_pics"] = 5;
        });
        await using var _ = f;
        var resolves = Resolves(t);
        Assert.Null(await f.Engine.GetAvatarAsync("a_pics", Ct));             // no photo
        Assert.Null(await f.Engine.GetAvatarAsync("locked_pics", Ct));        // protected (has a photo, never asked)
        Assert.Null(await f.Engine.GetAvatarAsync("gone_pics", Ct));          // not found: version unknown
        Assert.Null(await f.Engine.GetAvatarAsync("never_synced", Ct));
        // A version not known yet keeps the file on disk (QA I8г round 2).
        Directory.CreateDirectory(f.Paths.AvatarsDir);
        File.WriteAllBytes(Path.Combine(f.Paths.AvatarsDir, "never_synced_0_5.jpg"), [1, 2, 3]);
        Assert.EndsWith("never_synced_0_5.jpg", await f.Engine.GetAvatarAsync("never_synced", Ct));
        Assert.Empty(t.PhotoDownloads);
        Assert.Equal(resolves, Resolves(t));
        Assert.Equal(["never_synced_0_5.jpg"], Avatars(f));
    }

    [Fact] // review I8г round 2: a version learned by a gallery page is replaced by the next sync's
    public async Task TheNextSyncReplacesAVersionLearnedByAPage()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => { t.Post("a_pics", 1); t.Photos["a_pics"] = 111; });
        await using var _ = f;
        await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);                  // the page learns 111
        Assert.EndsWith("a_pics_0_111.jpg", await f.Engine.GetAvatarAsync("a_pics", Ct));
        t.Photos["a_pics"] = 222;
        await f.SyncAsync();
        Assert.EndsWith("a_pics_0_222.jpg", await f.Engine.GetAvatarAsync("a_pics", Ct));
    }

    [Fact] // criterion 2: FLOOD_WAIT pauses everything; during the pause no request at all
    public async Task AFloodWaitOnAnAvatarPausesAndAsksNothingMore()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => { t.Post("a_pics", 1); t.Photos["a_pics"] = 1; });
        await using var _ = f;
        t.PhotoError = new FloodWaitException(120, new Exception("FLOOD_WAIT_120"));
        await Assert.ThrowsAsync<FloodWaitException>(() => f.Engine.GetAvatarAsync("a_pics", Ct));
        t.PhotoError = null;
        await Assert.ThrowsAsync<FloodWaitException>(() => f.Engine.GetAvatarAsync("a_pics", Ct)); // paused: not asked
        Assert.Single(t.PhotoDownloads);
        Assert.Empty(Avatars(f));                                               // no part file left
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);                  // the sync waits too
    }

    [Fact] // criterion 3: a photo bigger than the limit is not kept
    public async Task ATooBigPhotoIsRefused()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => { t.Post("a_pics", 1); t.Photos["a_pics"] = 1; });
        await using var _ = f;
        t.PhotoBytes = (int)WallpaperEngine.MaxAvatarBytes + 1;
        Assert.Null(await f.Engine.GetAvatarAsync("a_pics", Ct));
        Assert.Empty(Avatars(f));                                               // no part file left either
    }

    [Fact] // criterion 3: only own top-level files; avatars of removed channels go, foreign files stay
    public async Task PruneRemovesOnlyOwnFilesOfOtherChannels()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics", "b_pics"] }, t =>
        {
            t.Post("a_pics", 1); t.Post("b_pics", 1);
            t.Photos["a_pics"] = 1; t.Photos["b_pics"] = 2;
        });
        await using var _ = f;
        await f.Engine.GetAvatarAsync("a_pics", Ct);
        await f.Engine.GetAvatarAsync("b_pics", Ct);
        File.WriteAllText(Path.Combine(f.Paths.AvatarsDir, "notes.txt"), "mine");          // not ours
        Directory.CreateDirectory(Path.Combine(f.Paths.AvatarsDir, "sub"));
        File.WriteAllText(Path.Combine(f.Paths.AvatarsDir, "sub", "b_pics_0_2.jpg"), "x");  // not top level
        f.Engine.PruneAvatars(["a_pics"]);
        Assert.Equal(["a_pics_0_1.jpg", "notes.txt"], Avatars(f));
        Assert.True(File.Exists(Path.Combine(f.Paths.AvatarsDir, "sub", "b_pics_0_2.jpg")));
        // "a_pics" never takes the avatar of a channel whose name starts the same way.
        File.WriteAllText(Path.Combine(f.Paths.AvatarsDir, "a_pics_0_x_0_9.jpg"), "x");
        Assert.EndsWith("a_pics_0_1.jpg", f.Engine.StoredAvatar("a_pics"));
    }

    [Fact] // criterion 3: a linked avatars folder is never used
    public async Task ALinkedAvatarsFolderIsNotUsed()
    {
        if (OperatingSystem.IsWindows()) return; // symlinks need rights there; the cache's own tests cover junctions
        var f = new EngineFixture();
        await using var _ = f;
        var outside = Directory.CreateTempSubdirectory("laterna-outside");
        try
        {
            await f.Engine.DisposeAsync();
            if (Directory.Exists(f.Paths.AvatarsDir)) Directory.Delete(f.Paths.AvatarsDir, true);
            Directory.CreateSymbolicLink(f.Paths.AvatarsDir, outside.FullName);
            await f.RestartAsync();
            var t = new MultiTelegram();
            t.Post("a_pics", 1);
            t.Photos["a_pics"] = 1;
            Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics"] }));
            f.Engine.SetSource(t);
            await f.Engine.WhenIdleAsync();
            Assert.Null(await f.Engine.GetAvatarAsync("a_pics", Ct));
            Assert.Empty(t.PhotoDownloads);
            Assert.Empty(outside.GetFiles());
        }
        finally { outside.Delete(true); }
    }

    // ---- Ф6: mass actions ---------------------------------------------------------------------------------------------

    private static ChannelImage Img(string ch, int id) => MultiTelegram.Img(ch, id);

    [Fact] // criterion 5: 950 elsewhere + 100 visible → "Select all" ticks the 50 newest, one write
    public async Task SelectAllStopsAtTheLimitWithOneWrite()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1));
        await using var _ = f;
        Assert.Equal(PickResult.Ok, f.Engine.SetPickedMany([.. Enumerable.Range(1, 950).Select(i => Img("b_pics", i))], []).Result);
        var visible = Enumerable.Range(1, 100).Reverse().Select(i => Img("a_pics", i)).ToList(); // newest first
        var writes = f.Engine.SelectionWrites;
        var (result, added, removed) = f.Engine.SetPickedMany(visible, []);
        Assert.Equal((PickResult.Limit, 50, 0), (result, added, removed));
        Assert.Equal(writes + 1, f.Engine.SelectionWrites);
        Assert.Equal(1000, f.Engine.PickedCount);
        Assert.All(visible.Take(50), i => Assert.True(f.Engine.IsPicked(i)));   // the 50 newest
        Assert.All(visible.Skip(50), i => Assert.False(f.Engine.IsPicked(i)));
        await f.RestartAsync();
        Assert.Equal(1000, f.Engine.PickedCount);                               // it survives a restart
    }

    [Fact] // criterion 5: "Invert" twice (no limit) gives the start back; "Clear all" clears only what is given
    public async Task InvertTwiceRestoresAndClearTouchesOnlyTheGivenOnes()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", 1));
        await using var _ = f;
        var visible = Enumerable.Range(1, 20).Select(i => Img("a_pics", i)).ToList();
        var hiddenByFilter = Img("a_pics", 99);
        f.Engine.SetPickedMany([visible[0], visible[3], hiddenByFilter], []);
        var start = f.Engine.Picked.Select(i => i.Key).Order().ToList();
        for (var round = 0; round < 2; round++)
        {
            var remove = visible.Where(f.Engine.IsPicked).ToList();
            var add = visible.Where(i => !f.Engine.IsPicked(i)).ToList();
            var writes = f.Engine.SelectionWrites;
            f.Engine.SetPickedMany(add, remove);
            Assert.Equal(writes + 1, f.Engine.SelectionWrites);                 // one write per action
        }
        Assert.Equal(start, f.Engine.Picked.Select(i => i.Key).Order().ToList());
        f.Engine.SetPickedMany([], visible.Where(f.Engine.IsPicked).ToList());   // "Clear all" on the visible ones
        Assert.Equal([hiddenByFilter.Key], f.Engine.Picked.Select(i => i.Key)); // the filtered-out tick stays
    }

    [Fact] // criterion 6: one mass action = one rotation update, in "Selected" mode
    public async Task AMassActionUpdatesTheRotationOnce()
    {
        var (f, t) = await Ready(new TwpSettings { Channels = ["a_pics"] }, t => t.Post("a_pics", Enumerable.Range(1, 12).ToArray()));
        await using var _ = f;
        var images = (await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct)).Images;
        f.Engine.SetPicked(images[0], true);
        await f.Engine.PickTask;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Mode = SourceMode.Posts }));
        await f.SyncAsync();
        var rebuilds = f.Engine.PickRebuilds;
        f.Engine.SetPickedMany([.. images.Skip(1).Take(5)], []);
        await f.Engine.PickTask;
        Assert.Equal(rebuilds + 1, f.Engine.PickRebuilds);                      // one rebuild for five ticks
        // (status events are not counted: the download of the new ticks raises its own)
        await f.SyncAsync();
        Assert.Equal(6, f.Engine.Status.ImageCount);
    }

    // ---- Ф7: the filter ---------------------------------------------------------------------------------------------

    private static ChannelImage Sized(int id, int? w, int? h, string caption = "", bool exact = true) =>
        new("a_pics", id, null, DateTimeOffset.UnixEpoch, caption, $"IMG_{id}.PNG", "image/png", 1000, 10_000 + id, w, h, exact);

    [Theory] // criterion 7: the size bounds by the long and the short side; unknown or thumbnail-only sizes hidden
    [InlineData(1920, 1080, true, MinSize.FullHd, true)]
    [InlineData(1919, 1080, true, MinSize.FullHd, false)]
    [InlineData(1920, 1079, true, MinSize.FullHd, false)]
    [InlineData(1080, 1920, true, MinSize.FullHd, true)]   // portrait passes too
    [InlineData(3840, 2160, true, MinSize.Uhd4K, true)]
    [InlineData(3839, 2160, true, MinSize.Uhd4K, false)]
    [InlineData(2560, 1440, true, MinSize.Qhd, true)]
    [InlineData(3840, 2160, false, MinSize.FullHd, false)] // only the thumbnail's proportion is known
    [InlineData(null, null, true, MinSize.FullHd, false)]
    [InlineData(null, null, true, MinSize.Any, true)]
    public void TheSizeFilter(int? w, int? h, bool exact, MinSize size, bool passes) =>
        Assert.Equal(passes, new GalleryFilter(ImageOrientation.All, size).Passes(Sized(1, w, h, exact: exact)));

    [Fact] // criterion 6 of I8д / 7 of I8г: the gallery filter and the rotation take the same images for an orientation
    public void TheFilterAndTheRotationAgreeOnOrientation()
    {
        var set = new[]
        {
            Sized(1, 1920, 1080), Sized(2, 1080, 1920), Sized(3, 1500, 1500), Sized(4, 1500, 1430, "desktop"),
            Sized(5, 1500, 1430), Sized(6, null, null), Sized(7, 1200, 1000, exact: false), Sized(8, 1000, 1200, "", exact: false),
        };
        foreach (var o in new[] { ImageOrientation.All, ImageOrientation.Landscape, ImageOrientation.Portrait })
        {
            var settings = SettingsValidator.Validate(new TwpSettings { Channels = ["a_pics"], LatestCount = 10, LatestOrientation = o }).Valid!;
            var rotation = ImageSelector.Select(set, settings, new NoBlacklist()).Select(i => i.MessageId).Order();
            var gallery = set.Where(new GalleryFilter(o).Passes).Select(i => i.MessageId).Order();
            Assert.Equal(rotation, gallery);
        }
        Assert.False(GalleryFilter.None.IsActive);
    }

    private sealed class NoBlacklist : IBlacklist { public bool Contains(string k) => false; }
}

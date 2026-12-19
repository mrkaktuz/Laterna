using Twp.Core.Settings;
using Twp.Core.Engine;
using static Twp.Core.Tests.Engine.FakeTelegram;

namespace Twp.Core.Tests.Engine;

/// <summary>
/// 0.4.2: a channel's compressed photos — off unless the person turns them on, or Laterna, once, finds only photos in its
/// newest posts; with them off a channel gives what 0.4.1 gave; Laterna never changes the person's choice.
/// </summary>
public class PhotoChoiceTests
{
    private static ChannelImage Photo(int id, int w = 1280, int h = 1707) =>
        Img(id, w, h) with { DocumentId = -(10_000 + id), MimeType = "image/jpeg", FileName = "", SizeIsExact = true };

    [Fact]
    public async Task AChannelWithFilesKeepsItsPhotosOff()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Photo(3), Photo(4));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.False(f.Engine.TakesPhotos("vizualhub"));
        Assert.True(f.Engine.PhotosOf("vizualhub").Checked);
        Assert.Equal([2, 1], f.Engine.KnownImages("vizualhub").Select(i => i.MessageId));    // as 0.4.1: the files only
        f.Engine.ChoosePhotos("vizualhub", true);
        Assert.Equal(4, f.Engine.KnownImages("vizualhub").Count);                           // at once, from the index
    }

    [Fact]
    public async Task OnlyPhotosTurnThemOnOnceAndThePersonsChoiceStays()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Photo(1), Photo(2), Photo(3, 800, 600));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.True(f.Engine.TakesPhotos("vizualhub"));
        Assert.True(f.Engine.PhotosOf("vizualhub").Auto);
        Assert.Null(f.Engine.PhotosOf("vizualhub").Chosen);
        Assert.Equal(3, f.Engine.KnownImages("vizualhub").Count);
        Assert.Equal(ImageTarget.NotWallpaper, f.Engine.KnownImages("vizualhub").Single(i => i.MessageId == 3).Target); // 800×600: no
        f.Engine.ChoosePhotos("vizualhub", false);
        await f.RestartAsync();
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.False(f.Engine.TakesPhotos("vizualhub"));                                      // Laterna does not turn them on again
        Assert.Empty(f.Engine.KnownImages("vizualhub"));
    }

    [Fact] // a channel added before 0.4.2: one look of its own (newest page), once — not again after restarts
    public async Task AnOlderChannelIsLookedAtOnce()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        File.Delete(f.Paths.PhotosFile);                                                     // as after the update: not looked at
        await f.RestartAsync();
        f.Telegram.Post(Photo(3));
        f.Engine.SetSource(f.Telegram);
        var before = f.Telegram.HistoryCalls.Count;
        await f.SyncAsync();
        Assert.Contains(f.Telegram.HistoryCalls.Skip(before), c => c is { After: 0, Before: 0, Max: WallpaperEngine.CheckPosts }); // the look
        Assert.True(f.Engine.PhotosOf("vizualhub").Checked);
        Assert.False(f.Engine.TakesPhotos("vizualhub"));                                      // it has files
        await f.RestartAsync();
        f.Engine.SetSource(f.Telegram);
        before = f.Telegram.HistoryCalls.Count;
        await f.SyncAsync();
        Assert.DoesNotContain(f.Telegram.HistoryCalls.Skip(before), c => c is { After: 0, Before: 0, Max: WallpaperEngine.CheckPosts });
    }

    [Fact] // a channel removed from the list: its photo choice and its previews go with the sync; «Почати з нуля» clears the choices
    public async Task ARemovedChannelLeavesNothingBehind()
    {
        await using var f = new EngineFixture();
        var t = new Twp.Core.Tests.Gallery.MultiTelegram();
        t.Post("only_photos", Photo(1) with { Channel = "only_photos" }, Photo(2) with { Channel = "only_photos" });
        t.Post("a_pics", 5);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["only_photos", "a_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        Assert.True(f.Engine.TakesPhotos("only_photos"));
        var store = new PreviewStore(f.Paths.PreviewsDir);
        store.Add([("only_photos", "only_photos/-10001", new byte[] { 1, 2, 3 }), ("a_pics", "a_pics/5", new byte[] { 4 })]);
        store.Save();
        var stray = Path.Combine(f.Paths.PreviewsDir, "notes.txt");
        File.WriteAllText(stray, "x");                                                      // not a channel's file: left alone
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["a_pics"] }));
        await f.SyncAsync();
        Assert.False(f.Engine.PhotosOf("only_photos").Checked);                             // gone (looked at again if added back)
        Assert.False(File.Exists(Path.Combine(f.Paths.PreviewsDir, "only_photos.bin")));
        Assert.True(File.Exists(Path.Combine(f.Paths.PreviewsDir, "a_pics.bin")));
        Assert.True(File.Exists(stray));
        Assert.DoesNotContain("only_photos", File.ReadAllText(f.Paths.PhotosFile));
        f.Engine.ChoosePhotos("a_pics", true);
        var changed = new List<string>();
        f.Engine.PhotosChanged += changed.Add;
        f.Engine.ClearPhotoChoices();
        Assert.Null(f.Engine.PhotosOf("a_pics").Chosen);
        Assert.False(f.Engine.TakesPhotos("a_pics"));
        Assert.Contains("a_pics", changed);
    }

    /// <summary>0.4.3: the index as 0.4.1 left it — no photos (0.4.1 did not map them), no previews, no mark.</summary>
    private static void AsIn041(EngineFixture f)
    {
        var index = ImageIndex.Load(f.Paths.IndexFile);
        var c = index.For("vizualhub");
        c.Images.RemoveAll(i => i.IsPhoto);
        c.PhotosRead = false;
        c.RereadBefore = 0;
        index.Save();
        File.Delete(f.Paths.PhotosFile);                                                     // not looked at yet
        foreach (var p in Directory.Exists(f.Paths.PreviewsDir) ? Directory.GetFiles(f.Paths.PreviewsDir) : []) File.Delete(p);
    }

    [Theory] // 0.4.3: a channel indexed by 0.4.1 gets its photos after the update — on (taken) or off (the offer counts them)
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChannelIndexedBy041GetsItsPhotos(bool chosenOn)
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Telegram.Previews = true;
        f.Telegram.Post([.. Enumerable.Range(1, 250).Select(i => i % 10 == 0 ? Img(i) : Photo(i))]); // mostly photos, a file in ten
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        await f.RestartAsync();
        AsIn041(f);
        await f.RestartAsync();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Engine.ChoosePhotos("vizualhub", chosenOn);
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        var raw = ImageIndex.Load(f.Paths.IndexFile).For("vizualhub");
        Assert.True(raw.PhotosRead);
        Assert.True(raw.Images.Count(i => i.IsPhoto) >= 200);                                // read again: the photos are in
        if (chosenOn) Assert.Contains(f.Engine.KnownImages("vizualhub"), i => i.IsPhoto);
        else
        {
            Assert.DoesNotContain(f.Engine.KnownImages("vizualhub"), i => i.IsPhoto);
            var page = await f.Engine.LoadGalleryPageAsync("vizualhub", 0, TestContext.Current.CancellationToken);
            Assert.True(page.PhotosLeftOut > 0);                                             // the offer has something to offer
        }
        Assert.NotNull(f.Engine.PreviewOf(raw.Images.First(i => i.IsPhoto)));               // previews by the same pass
    }

    [Fact] // 0.4.3: reading again doubles nothing — the files' keys, «Не показувати» and the picked ones stay as they were
    public async Task TheReadingAgainKeepsWhatWasThere()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Telegram.Post([.. Enumerable.Range(1, 120).Select(i => i % 3 == 0 ? Img(i) : Photo(i))]);
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        var files = f.Engine.KnownImages("vizualhub").Where(i => !i.IsPhoto).ToList();
        var hidden = files[0];
        var picked = files[1];
        Assert.True(await f.Engine.HideAsync(hidden.Key));
        Assert.Equal(PickResult.Ok, f.Engine.SetPicked(picked, true));
        var keysBefore = files.Select(i => i.Key).ToHashSet();
        await f.RestartAsync();
        AsIn041(f);
        await f.RestartAsync();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        var raw = ImageIndex.Load(f.Paths.IndexFile).For("vizualhub");
        Assert.True(raw.PhotosRead);
        Assert.Equal(raw.Images.Count, raw.Images.Select(i => i.Key).Distinct().Count());     // nothing doubled
        Assert.Subset(raw.Images.Where(i => !i.IsPhoto).Select(i => i.Key).ToHashSet(), keysBefore);
        Assert.True(f.Engine.IsHidden(hidden));
        Assert.True(f.Engine.IsPicked(picked));
    }

    [Fact] // 0.4.3: what the photos' look finds goes into the index — its photos are shown before any reading again
    public async Task TheLookPutsItsPhotosInTheIndex()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Telegram.Post([.. Enumerable.Range(1, 150).Select(i => Photo(i))]);
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        await f.RestartAsync();
        AsIn041(f);
        var index = ImageIndex.Load(f.Paths.IndexFile);
        index.For("vizualhub").PhotosRead = true;                                             // no reading again: the look alone
        index.Save();
        await f.RestartAsync();
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var known = f.Engine.KnownImages("vizualhub");
        Assert.True(f.Engine.TakesPhotos("vizualhub"));
        Assert.Equal(WallpaperEngine.CheckPosts, known.Count(i => i.IsPhoto));                // its 100 newest
    }

    [Fact] // 0.4.3: what is read again goes first — the channel on screen, then those that take photos, then the rest
    public async Task TheReadingAgainGoesInOrder()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        var t = new Twp.Core.Tests.Gallery.MultiTelegram();
        foreach (var c in new[] { "a_pics", "b_pics", "c_pics", "d_pics" }) t.Post(c, [.. Enumerable.Range(1, 20)]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_pics", "c_pics", "d_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        await f.Engine.DeepTask;
        await f.RestartAsync();
        var index = ImageIndex.Load(f.Paths.IndexFile);
        foreach (var c in new[] { "a_pics", "b_pics", "c_pics" }) index.For(c).PhotosRead = false; // d_pics: done, nothing to read again
        index.Save();
        await f.RestartAsync();
        f.Engine.ChoosePhotos("c_pics", true);
        f.Engine.ChannelOnScreen("b_pics");
        Assert.Equal(["b_pics", "c_pics", "a_pics"], f.Engine.DeepPendingForTests().Take(3));
    }

    [Fact] // 0.4.3: the reading again goes once — at most 3000 posts, not again after two restarts; cut off, it goes on from its place
    public async Task TheReadingAgainGoesOnceAndResumes()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Telegram.Post([.. Enumerable.Range(1, 600).Select(i => i % 2 == 0 ? Img(i) : Photo(i))]);
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        await f.RestartAsync();
        AsIn041(f);
        // Cut off after its first page: the bookmark stays.
        var index = ImageIndex.Load(f.Paths.IndexFile);
        index.For("vizualhub").RereadBefore = 501;
        index.Save();
        await f.RestartAsync();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Engine.SetSource(f.Telegram);
        var before = f.Telegram.HistoryCalls.Count;
        await f.SyncAsync();
        await f.Engine.DeepTask;
        List<(int After, int Before, int Max)> calls;
        lock (f.Telegram.HistoryCalls) calls = [.. f.Telegram.HistoryCalls.Skip(before)];
        Assert.Single(calls, c => c is { After: 0, Before: 0, Max: WallpaperEngine.CheckPosts });        // the photos' look only, not the reading from the newest again
        Assert.Contains(calls, c => c.Before == 501);                                              // from its bookmark
        Assert.True(ImageIndex.Load(f.Paths.IndexFile).For("vizualhub").PhotosRead);
        for (var r = 0; r < 2; r++)
        {
            await f.RestartAsync();
            f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
            f.Engine.SetSource(f.Telegram);
            before = f.Telegram.HistoryCalls.Count;
            await f.SyncAsync();
            await f.Engine.DeepTask;
            lock (f.Telegram.HistoryCalls) Assert.DoesNotContain(f.Telegram.HistoryCalls.Skip(before), c => c.Before > 0 && c.After == 0 && c.Max == WallpaperEngine.DeepPage);
        }
    }

    [Fact] // 0.4.3: reading again goes to the newest 3000 posts at most (0.4.8: 6000) — an old index that reached the start does not take it further
    public async Task TheReadingAgainStopsAtThePostCeiling()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Telegram.Post([.. Enumerable.Range(1, 8000).Select(i => i % 50 == 0 ? Img(i) : Photo(i))]); // 0.4.8: the ceiling is 6000 posts (was 3000 of 5000)
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        await f.RestartAsync();
        AsIn041(f);
        var index = ImageIndex.Load(f.Paths.IndexFile);
        var c = index.For("vizualhub");
        c.OldestScannedId = 1;                                                               // as if it had read to the start
        c.ReachedStart = true;
        index.Save();
        await f.RestartAsync();
        f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };
        f.Engine.SetSource(f.Telegram);
        var before = f.Telegram.HistoryCalls.Count;
        await f.SyncAsync();
        await f.Engine.DeepTask;
        List<(int After, int Before, int Max)> calls;
        lock (f.Telegram.HistoryCalls) calls = [.. f.Telegram.HistoryCalls.Skip(before).Where(h => h.After == 0 && h.Before > 0)];
        Assert.NotEmpty(calls);
        Assert.True(calls.Min(h => h.Before) > 8000 - WallpaperEngine.DeepIndexPosts - WallpaperEngine.DeepPage, $"read down to {calls.Min(h => h.Before)}");
        Assert.True(ImageIndex.Load(f.Paths.IndexFile).For("vizualhub").PhotosRead);
    }

    [Fact] // 0.4.3: a channel turned off, or with a problem, is not "still reading" (its page never spins for ever)
    public async Task AnOffChannelIsNotStillReading()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Photo(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        await f.RestartAsync();
        AsIn041(f);
        await f.RestartAsync();
        Assert.True(f.Engine.StillReading("vizualhub"));                                     // read again: yes
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("vizualhub", new Twp.Core.Settings.ChannelSource { Off = true })));
        Assert.False(f.Engine.StillReading("vizualhub"));                                    // off: never read again, so no
        Assert.False(f.Engine.StillReading("not_in_the_list"));
    }

    [Fact] // the store: a damaged file is no choices (nothing taken), the person's choice wins over Laterna's
    public void TheChoicesFile()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-photos");
        try
        {
            var file = Path.Combine(dir.FullName, "photos.json");
            var c = new PhotoChoices(file);
            Assert.True(c.Decide("a", files: 0, photos: 3));
            Assert.False(c.Decide("b", files: 1, photos: 99));
            c.Choose("a", false);
            Assert.False(new PhotoChoices(file).Takes("a"));
            Assert.True(new PhotoChoices(file).Of("a").Auto);                                // remembered, but the person decided
            File.WriteAllText(file, "{ not json");
            var damaged = new PhotoChoices(file);
            Assert.False(damaged.Takes("a"));
            Assert.True(File.Exists(file + ".corrupt"));                                        // set aside
            Assert.False(damaged.Decide("c", files: 0, photos: 5));                              // nothing turned on by Laterna now
            Assert.False(new PhotoChoices(file).Decide("c", files: 0, photos: 5));               // nor after a restart
            Assert.True(damaged.Of("c").Checked);                                                 // looked at: not asked again
            damaged.Choose("c", true);                                                           // the person still can
            Assert.True(new PhotoChoices(file).Takes("c"));
            var restarted = new PhotoChoices(file);
            restarted.Clear();                                                                   // «Почати з нуля»: as a new install
            Assert.False(File.Exists(file + ".corrupt"));
            Assert.True(new PhotoChoices(file).Decide("d", files: 0, photos: 5));
        }
        finally { dir.Delete(true); }
    }
}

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

using Twp.Core.Mixes;
using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Engine;

/// <summary>0.4.4: originals in a post's comments.</summary>
public sealed class CommentsOriginalTests
{
    private static ChannelImage Photo(string ch, int id, int w = 1280, int h = 2560, int comments = 0, long? group = null) =>
        MultiTelegram.Img(ch, id, group: group) with { DocumentId = -(900_000 + id), MimeType = "image/jpeg", FileName = "", Width = w, Height = h, SizeIsExact = true, Comments = comments };

    private static CommentFile File(int msg, int w, int h, long id = 0) => new(id == 0 ? 7_000_000 + msg : id, 555, msg, "image/png", $"wallpaper_{msg}.png", 5_500_000, w, h);

    [Fact] // the proportion pairs them (± 2 %); an album's photos each their own; files without a pair are no pictures
    public void ProportionPairs()
    {
        var p = Photo("c", 1, 1280, 2560);
        var m = Assert.Single(WallpaperEngine.Match([p], [File(10, 1000, 1000), File(11, 1080, 2160)]));
        Assert.True(m.HasOriginal && !m.IsPhoto);
        Assert.Equal((7_000_011L, 11, "image/png", 1080, 2160), (m.OriginalId, m.OriginalMessage, m.MimeType, m.Width!.Value, m.Height!.Value));
        Assert.Equal(p.Key, m.Key);                                                       // the same picture: mixes keep it
        // a JPEG original never takes the cached photo's file for its own.
        var jpeg = Assert.Single(WallpaperEngine.Match([p], [File(12, 1080, 2160) with { MimeType = "image/jpeg" }]));
        Assert.NotEqual(p.CacheFileName, jpeg.CacheFileName);
        Assert.Empty(WallpaperEngine.Match([p], [File(10, 1080, 2000), File(11, 1000, 1000)])); // two files, 8 % off: no
        var album = new[] { Photo("c", 1, 1000, 2000), Photo("c", 2, 1000, 1000), Photo("c", 3, 2000, 1000) };
        var three = WallpaperEngine.Match(album, [File(20, 4000, 2000), File(21, 3000, 6000), File(22, 500, 500)]);
        Assert.Equal([21, 22, 20], three.Select(i => i.OriginalMessage));
        var two = WallpaperEngine.Match(album, [File(20, 4000, 2000), File(21, 3000, 6000)]);
        Assert.Equal(2, two.Count);
    }

    [Fact] // 0.4.6: one photo, exactly one file under it — its original whatever the proportion (a square preview of a
    // phone wallpaper); two files — by proportion; none fits — none; a thumbnail's size stays not exact
    public void OnePhotoOneFile()
    {
        var square = Photo("c", 1, 1280, 1280);
        var m = Assert.Single(WallpaperEngine.Match([square], [File(10, 1080, 2400)]));
        Assert.Equal((10, 1080, 2400, true), (m.OriginalMessage, m.Width!.Value, m.Height!.Value, m.SizeIsExact));
        Assert.Empty(WallpaperEngine.Match([square], [File(10, 1080, 2400), File(11, 1320, 2868)]));
        Assert.Equal(12, Assert.Single(WallpaperEngine.Match([square], [File(10, 1080, 2400), File(12, 2000, 2000)])).OriginalMessage);
        var thumb = Assert.Single(WallpaperEngine.Match([square], [File(13, 148, 320) with { SizeIsExact = false }]));
        Assert.False(thumb.SizeIsExact);
        Assert.Empty(WallpaperEngine.Match([square], [File(14, 0, 0) with { Width = null, Height = null }]));  // no size at all
        // an album of two: by proportion only
        Assert.Empty(WallpaperEngine.Match([square, Photo("c", 2, 1280, 1280)], [File(15, 1080, 2400)]));
    }

    [Fact] // a channel of photos whose originals are in the comments is not «photos only» — Laterna does not
    // turn its compressed photos on; a channel of photos without comments still gets them on (as 0.4.3)
    public async Task OriginalsInTheCommentsKeepThePhotosOff()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var t = new MultiTelegram();
        t.Post("oboi_pics", [.. Enumerable.Range(1, 30).Select(i => Photo("oboi_pics", i, comments: 2))]);
        t.Post("plain_pics", [.. Enumerable.Range(1, 30).Select(i => Photo("plain_pics", i))]);
        foreach (var c in new[] { "oboi_pics", "plain_pics" }) foreach (var i in Enumerable.Range(1, 30)) t.Channels[c].Messages.Add(i);
        t.CommentFiles = (c, post) => c == "oboi_pics" ? [File(100 + post, 1280, 2560)] : [];
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["oboi_pics", "plain_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        Assert.True(f.Engine.PhotosOf("oboi_pics").Checked);
        Assert.False(f.Engine.TakesPhotos("oboi_pics"));                                   // not «photos only»
        Assert.Contains(f.Engine.KnownImages("oboi_pics"), i => i.HasOriginal);
        Assert.True(f.Engine.TakesPhotos("plain_pics"));                                   // no comments: as 0.4.3
    }

    [Fact] // 0.4.6 (@oboi_iphone_ua): square previews 1280 × 1280, a PNG 1080 × 2400 under each — originals, no
    // «зменшене», the channel's photos stay off
    public async Task SquarePreviewsGetTheirOriginals()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var t = new MultiTelegram();
        t.Post("oboi_pics", [.. Enumerable.Range(1, 30).Select(i => Photo("oboi_pics", i, 1280, 1280, comments: 1))]);
        foreach (var i in Enumerable.Range(1, 30)) t.Channels["oboi_pics"].Messages.Add(i);
        t.CommentFiles = (_, post) => [File(100 + post, 1080, 2400)];
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["oboi_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        Assert.False(f.Engine.TakesPhotos("oboi_pics"));
        var known = f.Engine.KnownImages("oboi_pics");
        Assert.Contains(known, i => i.HasOriginal && i is { Width: 1080, Height: 2400, IsPhoto: false });
    }

    [Fact] // a post younger than an hour waits; a post with its own file is never asked, comments or not
    public async Task YoungPostsWaitAndFilePostsAreNeverAsked()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var t = new MultiTelegram();
        var young = Photo("mixed_pics", 5, comments: 2) with { Date = f.Clock.UtcNow.AddMinutes(-10) };
        var file = MultiTelegram.Img("mixed_pics", 6) with { Width = 1080, Height = 1920, Comments = 4 };
        t.Post("mixed_pics", young, file);
        foreach (var i in new[] { 5, 6 }) t.Channels["mixed_pics"].Messages.Add(i);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["mixed_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        lock (t.CommentsAsked) Assert.Empty(t.CommentsAsked);
    }

    [Fact] // a post's thread failing (MSG_ID_INVALID — deleted meanwhile) does not stop the deep run; a
    // discussion group closed to the account is asked once, then that channel no more
    public async Task FailuresStayWithTheirPostOrChannel()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var t = new MultiTelegram();
        t.Post("gone_posts", [.. Enumerable.Range(1, 3).Select(i => Photo("gone_posts", i, comments: 2))]);
        t.Post("closed_pics", [.. Enumerable.Range(1, 8).Select(i => Photo("closed_pics", i, comments: 2))]);
        t.Post("oboi_pics", Photo("oboi_pics", 10, comments: 3));
        foreach (var (c, n) in new[] { ("gone_posts", 3), ("closed_pics", 8), ("oboi_pics", 10) }) foreach (var i in Enumerable.Range(1, n)) t.Channels[c].Messages.Add(i);
        t.CommentFiles = (c, post) => c switch
        {
            "gone_posts" => throw new TelegramRequestException(400, "MSG_ID_INVALID"),
            "closed_pics" => throw new ChannelNotFoundException("closed group"),
            _ => post == 10 ? [File(30, 1080, 2160)] : [],
        };
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["gone_posts", "closed_pics", "oboi_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        Assert.True(f.Engine.KnownImages("oboi_pics").Single(i => i.MessageId == 10).HasOriginal); // the run went on
        lock (t.CommentsAsked)
        {
            Assert.Equal(1, t.CommentsAsked.Count(a => a.Channel == "closed_pics"));
            Assert.Equal(3, t.CommentsAsked.Count(a => a.Channel == "gone_posts"));      // each once, not again
        }
    }

    [Fact] // the engine asks only posts of photos with open comments and replies; the original replaces the photo
    // (no «зменшене», taken with photos off); a channel whose first 5 threads gave nothing is not asked again
    public async Task TheEngineFindsOriginalsAndAsksNoMore()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var t = new MultiTelegram();
        // oboi: post 10 a photo with 3 replies (its PNG there), 11 a photo without comments, 12 a file post.
        t.Post("oboi_pics", Photo("oboi_pics", 10, comments: 3), Photo("oboi_pics", 11), MultiTelegram.Img("oboi_pics", 12) with { Width = 1080, Height = 1920 });
        // quiet: 8 photos with replies and never a file from the channel.
        t.Post("quiet_pics", [.. Enumerable.Range(1, 8).Select(i => Photo("quiet_pics", i, comments: 2))]);
        foreach (var (c, n) in new[] { ("oboi_pics", 12), ("quiet_pics", 8) }) foreach (var i in Enumerable.Range(1, n)) t.Channels[c].Messages.Add(i);
        t.CommentFiles = (c, post) => c == "oboi_pics" && post == 10 ? [File(30, 1080, 2160)] : [];
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["oboi_pics", "quiet_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        lock (t.CommentsAsked)
        {
            Assert.Contains(("oboi_pics", 10), t.CommentsAsked);
            Assert.DoesNotContain(t.CommentsAsked, a => a is ("oboi_pics", 11) or ("oboi_pics", 12)); // no comments / a file: no request
            Assert.Equal(WallpaperEngine.CommentsProbe, t.CommentsAsked.Count(a => a.Channel == "quiet_pics"));      // 5, then no more
        }
        var known = f.Engine.KnownImages("oboi_pics");
        var original = Assert.Single(known, i => i.MessageId == 10);
        Assert.True(original.HasOriginal && !original.IsPhoto);                            // a file now — taken with photos off
        Assert.False(f.Engine.TakesPhotos("oboi_pics"));
        // A sync reading the post again keeps its original; and the thread is not asked again.
        var asked = t.CommentsAsked.Count;
        await f.Engine.SyncNowAsync();
        await f.Engine.DeepTask;
        Assert.True(f.Engine.KnownImages("oboi_pics").Single(i => i.MessageId == 10).HasOriginal);
        Assert.Equal(asked, t.CommentsAsked.Count);
    }

    [Fact] // 0.4.8: many threads to look at, nothing to download — the work shown never drops to «nothing» between two
    // rounds of the deep run (the status line said «Готово» between every 5 threads)
    public async Task TheCommentsStayShownBetweenRounds()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var t = new MultiTelegram();
        t.Post("oboi_pics", [.. Enumerable.Range(1, 30).Select(i => Photo("oboi_pics", i, comments: 2))]);
        foreach (var i in Enumerable.Range(1, 30)) t.Channels["oboi_pics"].Messages.Add(i);
        t.CommentFiles = (_, post) => [File(100 + post, 1080, 2160)];
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["oboi_pics"] }));
        var seen = new List<(ActivityKind Kind, FillState Fill, bool Deep)>();
        f.Engine.StatusChanged += _ => { lock (seen) seen.Add((f.Engine.Activity.Kind, f.Engine.Fill.State, f.Engine.DeepRunning)); };
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        List<(ActivityKind Kind, FillState Fill, bool Deep)> all;
        lock (seen) all = [.. seen];
        var first = all.FindIndex(s => s.Kind == ActivityKind.Comments);
        var last = all.FindLastIndex(s => s.Kind == ActivityKind.Comments);
        Assert.True(first >= 0 && last > first, "no comments looked at in rounds");
        lock (t.CommentsAsked) Assert.True(t.CommentsAsked.Count > 10, $"{t.CommentsAsked.Count} threads");
        var gaps = all.Skip(first).Take(last - first + 1).Where(s => s.Kind == ActivityKind.None && s.Fill != FillState.Running).ToList();
        Assert.True(gaps.Count == 0, $"{gaps.Count} moments of nothing between the rounds: {string.Join(", ", all.Skip(first).Take(last - first + 1).Select(s => $"{s.Kind}/{s.Fill}"))}");
    }

    [Fact] // 0.5.0: the downloads ahead go first — the comments' threads are asked only once nothing waits to be downloaded
    public async Task TheDownloadsGoBeforeTheComments()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var t = new MultiTelegram();
        t.Post("files_pics", [.. Enumerable.Range(1, 60).Select(i => MultiTelegram.Img("files_pics", i) with { Width = 1080, Height = 1920 })]);
        foreach (var i in Enumerable.Range(1, 60)) t.Channels["files_pics"].Messages.Add(i);
        t.Post("oboi_pics", [.. Enumerable.Range(1, 12).Select(i => Photo("oboi_pics", i, comments: 2))]);
        foreach (var i in Enumerable.Range(1, 12)) t.Channels["oboi_pics"].Messages.Add(i);
        var downloadsAtFirstThread = -1;
        t.CommentFiles = (_, post) =>
        {
            lock (t.Downloads) if (downloadsAtFirstThread < 0) downloadsAtFirstThread = t.Downloads.Count(d => d.StartsWith("files_pics/", StringComparison.Ordinal));
            return [File(100 + post, 1080, 2160)];
        };
        _ = new Screens(f.Engine, new MixStore(f.Paths.MixesFile), f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["files_pics", "oboi_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        Assert.Equal(60, downloadsAtFirstThread);                                              // all of them before any thread
        lock (t.CommentsAsked) Assert.NotEmpty(t.CommentsAsked);                              // and the threads after them
        Assert.Contains(f.Engine.KnownImages("oboi_pics"), i => i.HasOriginal);
    }
}

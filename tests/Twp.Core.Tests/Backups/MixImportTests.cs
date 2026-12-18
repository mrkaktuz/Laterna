using Twp.Core.Abstractions;
using Twp.Core.Settings;
using Twp.Core.Sharing;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Backups;

/// <summary>0.4.4: a shared mix looked up — the skipped channels named, the limit of 10, the requests counted.</summary>
public sealed class MixImportTests
{
    private sealed class Counting(MultiTelegram inner) : ITelegramSource
    {
        public int Resolves, PostRequests;
        public Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default) => inner.GetAccountAsync(ct);
        public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => inner.LoginWithQrAsync(ui, ct);
        public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default) { Resolves++; return inner.ResolveChannelAsync(username, ct); }
        public Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default) => inner.GetImagesAsync(channel, afterMessageId, maxMessages, beforeMessageId, ct);
        public Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default) => inner.DownloadAsync(image, destination, progress, ct);
        public Task LogOutAsync(CancellationToken ct = default) => inner.LogOutAsync(ct);
        public void MarkConnectionStale() => inner.MarkConnectionStale();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<IReadOnlyList<ChannelImage>> GetPostsAsync(ChannelRef channel, IReadOnlyList<int> ids, CancellationToken ct = default)
        {
            PostRequests += (ids.Count + 99) / 100;
            var known = inner.Channels.TryGetValue(channel.Username, out var c) ? c.Messages : [];
            return Task.FromResult<IReadOnlyList<ChannelImage>>([.. ids.Where(known.Contains).Select(i => MultiTelegram.Img(channel.Username, i))]);
        }
    }

    [Fact] // 35–37: 1000 pictures from 10 channels (one closed): skipped by name; within 10 channels; a resolve a channel and a request per 100 posts
    public async Task AMixIsLookedUpWithinItsLimits()
    {
        var t = new MultiTelegram();
        var pictures = new List<(string, int)>();
        for (var c = 0; c < 10; c++)
        {
            var name = $"chan{c:00}x";
            var ids = Enumerable.Range(1, 100).ToList();
            if (c != 9) { t.Post(name, [.. ids]); foreach (var i in ids) t.Channels[name].Messages.Add(i); }
            pictures.AddRange(ids.Select(i => (name, i)));
        }
        var source = new Counting(t);
        var mine = Enumerable.Range(0, 5).Select(i => $"mine{i}xx").ToList();                   // 5 of the person's own: room for 5
        var plan = await MixImport.PrepareAsync(new MixShare("M", WallpaperFit.Fill, pictures), source, mine, TestContext.Current.CancellationToken);
        Assert.Equal(["chan09x"], plan.Skipped.Select(s => s.Channel));                         // does not open: named
        Assert.Equal(100, plan.Skipped[0].Pictures);
        Assert.Equal(5, plan.ChannelsToAdd.Count);                                              // 10 in all
        Assert.Equal(4, plan.OverLimit.Count);
        Assert.Equal(900, plan.Pictures.Count);
        Assert.Equal(10, source.Resolves);
        Assert.Equal(9, source.PostRequests);                                                   // ≤ 100 posts a request
        var none = await MixImport.PrepareAsync(new MixShare("M", WallpaperFit.Fill, [("chan09x", 1)]), source, mine, TestContext.Current.CancellationToken);
        Assert.Empty(none.Pictures);                                                            // all skipped: no mix
    }
}

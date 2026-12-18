using Twp.Core.Backups;
using Twp.Core.Mixes;
using Twp.Core.Tests.Engine;

namespace Twp.Core.Tests.Backups;

/// <summary>0.4.4: backups in «Збережене» — when, how many requests, which are deleted.</summary>
public sealed class BackupServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("laterna-bk").FullName;
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeSaved _saved = new();
    private BackupData _state = new() { Channels = ["vizualhub", "esthetic_foryou"], Mixes = [new Mix { Id = "m1", Name = "Квіти" }] };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private BackupService Make(string file = "backups.json") => new(_saved, Path.Combine(_dir, file), () => Copy(_state), d => $"Копія Laterna: канали й добірки\n{BackupService.Tag}", _clock);

    private static BackupData Copy(BackupData d) => Backup.Unpack(Backup.Pack(d)).Data!;

    /// <summary>«Збережене»: what is in it, and the requests made.</summary>
    private sealed class FakeSaved : ISavedMessages
    {
        public readonly List<(SavedFile File, byte[] Bytes)> Messages = [];
        public int Requests;
        public Exception? Fail;
        private int _next = 100;

        public Task<SavedFile> SendFileAsync(byte[] content, string fileName, string caption, CancellationToken ct = default)
        {
            Requests++;
            if (Fail is { } f) throw f;
            var file = new SavedFile(++_next, DateTimeOffset.UtcNow.AddSeconds(_next), caption, fileName, content.Length, 9000 + _next);
            Messages.Add((file, content));
            return Task.FromResult(file);
        }

        public Task<IReadOnlyList<SavedFile>> FindAsync(string tag, int limit, CancellationToken ct = default)
        {
            Requests++;
            return Task.FromResult<IReadOnlyList<SavedFile>>([.. Messages.Select(m => m.File).Where(f => f.Caption.Contains(tag, StringComparison.Ordinal)).OrderByDescending(f => f.MessageId).Take(limit)]);
        }

        public Task<byte[]> DownloadAsync(SavedFile file, int maxBytes, CancellationToken ct = default) { Requests++; return Task.FromResult(Messages.First(m => m.File.MessageId == file.MessageId).Bytes); }

        public Task DeleteAsync(IReadOnlyList<int> messageIds, CancellationToken ct = default)
        {
            Requests++;
            Messages.RemoveAll(m => messageIds.Contains(m.File.MessageId));
            return Task.CompletedTask;
        }

        public void Put(SavedFile f) => Messages.Add((f, [1, 2, 3]));
    }

    [Fact] // 18, 24: off until agreed; unchanged — no request (10 checks); a change — one backup in ≤ 5 requests; at most once in 6 h
    public async Task AutomaticBackupsFollowTheRules()
    {
        var s = Make();
        Assert.Equal(BackupSkip.Off, (await s.MakeAsync(automatic: true, Ct)).Skip);       // not agreed
        Assert.NotNull((await s.MakeAsync(automatic: false, Ct)).Sent);                    // «Зробити копію зараз» works
        s.SetAuto(true);
        _saved.Requests = 0;
        for (var i = 0; i < 10; i++) { _clock.Advance(TimeSpan.FromHours(7)); Assert.Equal(BackupSkip.Unchanged, (await s.MakeAsync(true, Ct)).Skip); }
        Assert.Equal(0, _saved.Requests);
        _state.Channels.Add("wallpapers");
        _clock.Advance(TimeSpan.FromHours(7));
        Assert.NotNull((await s.MakeAsync(true, Ct)).Sent);
        Assert.True(_saved.Requests <= 5);
        _state.Channels.Add("androidwalls");
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(BackupSkip.TooSoon, (await s.MakeAsync(true, Ct)).Skip);               // changed an hour later: waits
        Assert.NotNull((await s.MakeAsync(false, Ct)).Sent);                               // by hand: always
        var fresh = new BackupService(_saved, Path.Combine(_dir, "b2.json"), () => new BackupData { Channels = [.. Twp.Core.Settings.TwpSettings.PlatformDefaultChannels] }, _ => BackupService.Tag, _clock);
        fresh.SetAuto(true);
        Assert.Equal(BackupSkip.Fresh, (await fresh.MakeAsync(true, Ct)).Skip);
    }

    [Fact] // 21: the 11th backup deletes exactly its own oldest; never another device's, the person's, a forwarded or a replaced one
    public async Task OnlyItsOwnOldestGoes()
    {
        var s = Make();
        // Other messages with the tag: another device's backup, the person's text, someone's file, a forwarded one.
        _saved.Put(new SavedFile(1, DateTimeOffset.UnixEpoch, $"Копія Laterna\n{BackupService.Tag}", "laterna-backup-20261201-000000-otherdev.ltrn", 100, 1));
        _saved.Put(new SavedFile(2, DateTimeOffset.UnixEpoch, $"нотатка {BackupService.Tag}", "", 0, 0));
        _saved.Put(new SavedFile(3, DateTimeOffset.UnixEpoch, $"{BackupService.Tag} фото", "photo.jpg", 5000, 3));
        var first = (await s.MakeAsync(false, Ct)).Sent!;
        // The person replaced the file of its second backup (the same message, another file).
        var second = (await s.MakeAsync(false, Ct)).Sent!;
        var i = _saved.Messages.FindIndex(m => m.File.MessageId == second.MessageId);
        _saved.Messages[i] = (second with { DocumentId = 777 }, [9]);
        for (var k = 0; k < 10; k++) { _clock.Advance(TimeSpan.FromMinutes(1)); await s.MakeAsync(false, Ct); } // 11 of its own (the replaced one is not)
        var ids = _saved.Messages.Select(m => m.File.MessageId).ToList();
        Assert.Contains(1, ids);
        Assert.Contains(2, ids);
        Assert.Contains(3, ids);
        Assert.Contains(second.MessageId, ids);                                           // replaced: never deleted
        Assert.DoesNotContain(first.MessageId, ids);                                      // its own oldest went
        Assert.Equal(10, s.State.Own.Count);
    }

    [Fact] // 22: the list — recognised backups only, every device's, the newest first, one request
    public async Task TheListShowsBackupsOnly()
    {
        var s = Make();
        await s.MakeAsync(false, Ct);
        _saved.Put(new SavedFile(1, DateTimeOffset.UnixEpoch.AddDays(1), $"Копія Laterna\n{BackupService.Tag}", "laterna-backup-20261201-000000-otherdev.ltrn", 100, 1));
        _saved.Put(new SavedFile(2, DateTimeOffset.UnixEpoch, $"нотатка {BackupService.Tag}", "", 0, 0));
        _saved.Put(new SavedFile(3, DateTimeOffset.UnixEpoch, $"{BackupService.Tag}", "notes.txt", 5000, 3));
        _saved.Requests = 0;
        var list = await s.ListAsync(Ct);
        Assert.Equal(1, _saved.Requests);
        Assert.Equal(2, list.Count);
        Assert.True(list[0].Date >= list[1].Date);
        var (data, problem) = await s.OpenAsync(list.First(f => f.MessageId > 100), Ct);
        Assert.Equal(BackupProblem.None, problem);
        Assert.True(s.Mine(data!));
    }

    [Fact] // 15: «Замінити все» backs the present state up first; without that backup nothing is replaced; «Додати» needs none
    public async Task ReplaceBacksUpFirst()
    {
        var s = Make();
        var other = new BackupData { Channels = ["wallpapers"], Mixes = [] };
        BackupData? applied = null;
        _saved.Fail = new IOException("no network");
        await Assert.ThrowsAsync<IOException>(() => s.RestoreAsync(other, replace: true, d => applied = d, Ct));
        Assert.Null(applied);                                                             // not replaced
        _saved.Fail = null;
        await s.RestoreAsync(other, replace: true, d => applied = d, Ct);
        Assert.Equal(["wallpapers"], applied!.Channels);
        Assert.Single(_saved.Messages);                                                   // the present state, backed up first
        _saved.Messages.Clear();
        var report = await s.RestoreAsync(other, replace: false, d => applied = d, Ct);
        Assert.Empty(_saved.Messages);
        Assert.Equal(["wallpapers"], report!.ChannelsAdded);
    }

    [Fact] // 23: no network / a wait — no backup recorded, the next try by the schedule; nothing half left
    public async Task AFailureLeavesNothing()
    {
        var s = Make();
        s.SetAuto(true);
        _saved.Fail = new IOException("no network");
        await Assert.ThrowsAsync<IOException>(() => s.MakeAsync(true, Ct));
        Assert.Empty(_saved.Messages);
        Assert.Null(s.State.LastAt);
        Assert.Empty(s.State.Own);
        _saved.Fail = null;
        Assert.NotNull((await s.MakeAsync(true, Ct)).Sent);                                // the next try goes
    }
}

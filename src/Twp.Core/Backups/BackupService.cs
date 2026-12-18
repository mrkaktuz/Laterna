using System.Text.Json;
using System.Text.Json.Serialization;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.Core.Backups;

/// <summary>A file in the person's «Збережене» (Saved Messages).</summary>
public sealed record SavedFile(int MessageId, DateTimeOffset Date, string Caption, string FileName, long Size, long DocumentId);

/// <summary>0.4.4: the person's «Збережене» — the only chat Laterna writes to (its backups).</summary>
public interface ISavedMessages
{
    /// <summary>Sends a file with its caption; the message as it was saved.</summary>
    Task<SavedFile> SendFileAsync(byte[] content, string fileName, string caption, CancellationToken ct = default);
    /// <summary>The files whose caption has <paramref name="tag"/>, the newest first (one request).</summary>
    Task<IReadOnlyList<SavedFile>> FindAsync(string tag, int limit, CancellationToken ct = default);
    Task<byte[]> DownloadAsync(SavedFile file, int maxBytes, CancellationToken ct = default);
    Task DeleteAsync(IReadOnlyList<int> messageIds, CancellationToken ct = default);
}

/// <summary>What this installation keeps about its backups (backups.json).</summary>
public sealed class BackupState
{
    public string Install { get; set; } = "";
    /// <summary>The person agreed to automatic backups.</summary>
    public bool Auto { get; set; }
    public string? LastFingerprint { get; set; }
    public DateTimeOffset? LastAt { get; set; }
    /// <summary>The backups this installation sent: the message and its file (only these are ever deleted).</summary>
    public List<OwnBackup> Own { get; set; } = [];
}

public sealed record OwnBackup(int MessageId, long DocumentId, DateTimeOffset At);

/// <summary>Why a backup was not made.</summary>
public enum BackupSkip { None, Off, Fresh, Unchanged, TooSoon }

/// <summary>
/// 0.4.4: the backups in «Збережене». An automatic one only with the person's agreement, only when the state changed
/// (its fingerprint — no request when not), at most once in <see cref="AutoEvery"/>, never «as just installed», in the
/// background's turn that gives way to the screen; «Зробити копію зараз» always. At most <see cref="Keep"/> of this
/// installation's: the oldest of its own goes — own = its message id and file recorded here, the tag in the caption,
/// the same file there now. Anything else with the tag (another device's, the person's, forwarded, a file replaced) is
/// never deleted.
/// </summary>
public sealed class BackupService(ISavedMessages saved, string stateFile, Func<BackupData> current, Func<BackupData, string> caption, IClock clock)
{
    public const string Tag = "#laterna_backup";
    public const int Keep = 10;
    public static readonly TimeSpan AutoEvery = TimeSpan.FromHours(6);
    private const string FilePrefix = "laterna-backup-";
    private const string FileExt = ".ltrn";

    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly Lock _stateGate = new();
    private BackupState? _state;

    public BackupState State { get { lock (_stateGate) return _state ??= Load(); } }

    public void SetAuto(bool on) { lock (_stateGate) { State.Auto = on; Save(); } }

    /// <summary>
    /// A backup now (<paramref name="automatic"/>: the schedule's — the rules above apply). Throws what Telegram or the
    /// network throws (nothing is recorded then; a message without its file is never left).
    /// </summary>
    public async Task<(SavedFile? Sent, BackupSkip Skip)> MakeAsync(bool automatic, CancellationToken ct = default)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var data = current();
            data.Install = State.Install;
            var fingerprint = Backup.Fingerprint(data);
            if (automatic)
            {
                if (!State.Auto) return (null, BackupSkip.Off);
                if (Backup.IsFresh(data)) return (null, BackupSkip.Fresh);
                if (fingerprint == State.LastFingerprint) return (null, BackupSkip.Unchanged);
                if (State.LastAt is { } last && clock.UtcNow - last < AutoEvery) return (null, BackupSkip.TooSoon);
            }
            var file = Backup.Pack(data);
            Sending = true;
            Changed?.Invoke();
            var name = $"{FilePrefix}{clock.UtcNow:yyyyMMdd-HHmmss}-{State.Install[..Math.Min(8, State.Install.Length)]}{FileExt}";
            SavedFile sent;
            using (RequestPace.As(automatic ? RequestKind.Backup : RequestKind.Wanted))
                sent = await saved.SendFileAsync(file, name, caption(data), ct).ConfigureAwait(false);
            lock (_stateGate)
            {
                State.Own.Add(new OwnBackup(sent.MessageId, sent.DocumentId, clock.UtcNow));
                State.LastFingerprint = fingerprint;
                State.LastAt = clock.UtcNow;
                Save();
            }
            await PruneAsync(automatic, ct).ConfigureAwait(false);
            return (sent, BackupSkip.None);
        }
        finally
        {
            var was = Sending;
            Sending = false;
            _one.Release();
            if (was) Changed?.Invoke();
        }
    }

    /// <summary>0.4.6: a backup is being sent now (the status line says so).</summary>
    public bool Sending { get; private set; }

    /// <summary>0.4.6: <see cref="Sending"/> changed.</summary>
    public event Action? Changed;

    /// <summary>More than <see cref="Keep"/> of its own: the oldest of them go — only those still there as it sent them.</summary>
    private async Task PruneAsync(bool automatic, CancellationToken ct)
    {
        List<OwnBackup> own;
        lock (_stateGate) own = [.. State.Own.OrderBy(o => o.At)];
        if (own.Count <= Keep) return;
        using var kind = RequestPace.As(automatic ? RequestKind.Backup : RequestKind.Wanted);
        var there = await saved.FindAsync(Tag, 100, ct).ConfigureAwait(false);
        var mine = own.Where(o => there.Any(f => f.MessageId == o.MessageId && f.DocumentId == o.DocumentId && f.Caption.Contains(Tag, StringComparison.Ordinal))).ToList();
        // Sent within the hour and not found yet (Telegram's search may not show it at once): still its own, counted, kept.
        var fresh = own.Where(o => !mine.Contains(o) && clock.UtcNow - o.At < TimeSpan.FromHours(1)).ToList();
        var gone = mine.Take(Math.Max(0, mine.Count + fresh.Count - Keep)).ToList();
        if (gone.Count > 0) await saved.DeleteAsync([.. gone.Select(o => o.MessageId)], ct).ConfigureAwait(false);
        lock (_stateGate)
        {
            // What is no longer there as sent (deleted by the person, replaced) is forgotten — never deleted.
            State.Own = [.. State.Own.Where(o => (mine.Contains(o) || fresh.Contains(o)) && !gone.Contains(o))];
            Save();
        }
    }

    /// <summary>The backups in «Збережене» (every device's), the newest first — those that look like Laterna's (one request).</summary>
    public async Task<IReadOnlyList<SavedFile>> ListAsync(CancellationToken ct = default)
    {
        using var kind = RequestPace.As(RequestKind.Wanted);
        var found = await saved.FindAsync(Tag, 100, ct).ConfigureAwait(false);
        return [.. found.Where(LooksLikeOne).OrderByDescending(f => f.Date)];
    }

    public static bool LooksLikeOne(SavedFile f) =>
        f.Caption.Contains(Tag, StringComparison.Ordinal) && f.FileName.StartsWith(FilePrefix, StringComparison.Ordinal)
        && f.FileName.EndsWith(FileExt, StringComparison.Ordinal) && f.Size is > 0 and <= Backup.MaxPacked;

    /// <summary>Opens a backup (downloads and reads it; nothing changes yet).</summary>
    public async Task<(BackupData? Data, BackupProblem Problem)> OpenAsync(SavedFile file, CancellationToken ct = default)
    {
        if (!LooksLikeOne(file)) return (null, BackupProblem.Broken);
        using var kind = RequestPace.As(RequestKind.Wanted);
        var bytes = await saved.DownloadAsync(file, Backup.MaxPacked, ct).ConfigureAwait(false);
        return Backup.Unpack(bytes);
    }

    /// <summary>
    /// The way back from a backup: «Замінити все» first backs the present state up (when it differs from the last
    /// backup and is not «as just installed») — no backup, no replacing (the error comes out); «Додати» joins.
    /// <paramref name="apply"/> writes the result to the stores.
    /// </summary>
    public async Task<MergeReport?> RestoreAsync(BackupData backup, bool replace, Action<BackupData> apply, CancellationToken ct = default)
    {
        var now = current();
        now.Install = State.Install;
        if (replace)
        {
            if (!Backup.IsFresh(now) && Backup.Fingerprint(now) != State.LastFingerprint) await MakeAsync(automatic: false, ct).ConfigureAwait(false);
            apply(BackupMerge.Replace(now, backup));
            return null;
        }
        var (result, report) = BackupMerge.Add(now, backup);
        apply(result);
        return report;
    }

    /// <summary>Whether the backup was made by this installation.</summary>
    public bool Mine(BackupData d) => d.Install.Length > 0 && d.Install == State.Install;

    private BackupState Load()
    {
        BackupState? s = null;
        try { if (File.Exists(stateFile)) s = JsonSerializer.Deserialize(File.ReadAllBytes(stateFile), CoreJsonContext.Default.BackupState); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { AppLog.Warn($"Backups' state not read ({ex.GetType().Name})."); }
        s ??= new BackupState();
        if (string.IsNullOrEmpty(s.Install)) { s.Install = Guid.NewGuid().ToString("N"); _state = s; Save(); }
        return s;
    }

    private void Save()
    {
        if (_state is null) return;
        try { JsonFile.WriteAtomic(stateFile, JsonSerializer.SerializeToUtf8Bytes(_state, CoreJsonContext.Default.BackupState)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Backups' state not saved ({ex.GetType().Name})."); }
    }
}

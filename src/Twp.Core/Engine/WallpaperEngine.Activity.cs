namespace Twp.Core.Engine;

/// <summary>0.4.6: what the engine itself is doing now (the downloads are <see cref="WallpaperEngine.Fill"/>).</summary>
public enum ActivityKind
{
    None,
    /// <summary>A sync started, no channel asked yet.</summary>
    Sync,
    /// <summary>A channel read — by a sync or the deep index.</summary>
    Read,
    /// <summary>A post's comments looked at for its original.</summary>
    Comments,
    /// <summary>A channel's newest posts looked at for its photos.</summary>
    Look,
}

public sealed record EngineActivity(ActivityKind Kind, string? Channel)
{
    public static readonly EngineActivity None = new(ActivityKind.None, null);
}

public sealed partial class WallpaperEngine
{
    private EngineActivity _deepActivity = EngineActivity.None;
    // The channel a sync asks now (each in turn): its step in `_progress` stays «Checking» until the downloads.
    private string? _syncAsking;
    // Channels removed «everywhere» while the cache was being moved (their files go when the move ends).
    private readonly List<string> _forgetAfterMove = [];

    /// <summary>
    /// 0.4.7: the cache move ended (moved, stopped or failed; or Laterna started after one) — the channels removed
    /// «everywhere» meanwhile lose their files now (only their files: the rest went at once), unless added back since.
    /// </summary>
    public void ForgetAfterMove()
    {
        List<string> later;
        IReadOnlyList<string> channels;
        lock (_gate) { later = [.. _forgetAfterMove]; channels = _settings.Settings.AllChannels; }
        if (later.Count == 0) return;
        ImageCache cache;
        lock (_gate) cache = _cache;
        // 0.4.8: the hold lasts until every file went (0.4.7: a probe released before — a new move could start between).
        using (var hold = cache.Hold())
        {
            if (hold is null) return; // the folder not there (or frozen again): kept for later
            lock (_gate) { _forgetAfterMove.Clear(); SaveForgetLater(); } // off the list only once the files can go now
            foreach (var name in later.Where(n => !channels.Contains(n, StringComparer.OrdinalIgnoreCase))) ForgetFiles(name);
        }
        Masters.Keep(cache.Files().Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        Masters.Flush();
        RebuildRotation();
        Raise();
    }

    private readonly AppPaths _paths;
    private bool _deepAgain; // 0.4.7: the cache was cleared while a pass ran

    private string ForgetLaterFile => Path.Combine(_paths.Root, "forget-after-move.txt");

    /// <summary>The list on disk too: a Laterna closed during the move removes the files at its next start (under _gate).</summary>
    private void SaveForgetLater()
    {
        try
        {
            if (_forgetAfterMove.Count == 0) { if (File.Exists(ForgetLaterFile)) File.Delete(ForgetLaterFile); }
            else File.WriteAllLines(ForgetLaterFile, _forgetAfterMove);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Channels to forget after the move not saved ({ex.GetType().Name})."); }
    }

    /// <summary>At start: what a move left to forget (only @names; anything else in the file is ignored).</summary>
    private void LoadForgetLater()
    {
        try
        {
            if (!File.Exists(ForgetLaterFile)) return;
            foreach (var line in File.ReadLines(ForgetLaterFile).Take(100))
                if (TelegramNames.TryParseChannel(line.Trim(), out var name) && !_forgetAfterMove.Contains(name, StringComparer.OrdinalIgnoreCase)) _forgetAfterMove.Add(name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Channels to forget after the move not read ({ex.GetType().Name})."); }
    }

    /// <summary>
    /// 0.4.6: what is being done now for the status line — a sync (the channel it asks), else the deep run's step (a
    /// channel's older posts, a post's comments, a channel's photos looked at), else nothing. No request of its own.
    /// </summary>
    public EngineActivity Activity
    {
        get
        {
            lock (_gate)
            {
                if (_syncing)
                {
                    if (_deepActivity.Kind == ActivityKind.Look) return _deepActivity; // a channel's photos looked at in the sync
                    return _syncAsking is { } asking ? new(ActivityKind.Read, asking) : new(ActivityKind.Sync, null);
                }
                return _deepRunning ? _deepActivity : EngineActivity.None;
            }
        }
    }

    /// <summary>The deep run's step now (<see cref="Activity"/>); the page hears of it with the next change.</summary>
    private void Doing(ActivityKind kind, string? channel)
    {
        bool changed;
        lock (_gate)
        {
            changed = _deepActivity.Kind != kind || !string.Equals(_deepActivity.Channel, channel, StringComparison.OrdinalIgnoreCase);
            if (changed) _deepActivity = new(kind, channel);
        }
        if (changed) Raise();
    }
}

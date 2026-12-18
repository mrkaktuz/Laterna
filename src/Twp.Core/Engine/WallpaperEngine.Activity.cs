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
                    var asking = _progress.FirstOrDefault(p => p.Value.Step == SyncStep.Checking).Key;
                    return asking is null ? new(ActivityKind.Sync, null) : new(ActivityKind.Read, asking);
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

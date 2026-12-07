namespace Twp.Core.Engine;

/// <summary>Result of checking a channel before saving settings.</summary>
public enum ChannelCheck
{
    Ok,
    NotFound,
    Protected,
    /// <summary>Windows 0.4.0: a public group, not a channel (not added, as <see cref="NotFound"/>).</summary>
    Group,
    /// <summary>Could not check (not signed in, offline, flood, timeout): save anyway, the sync will tell.</summary>
    Unknown,
}

/// <summary>What the tray icon and the status line show. Ordered by priority (highest first).</summary>
public enum EngineState
{
    /// <summary>Not signed in / session revoked: sign in to sync; the cache keeps rotating.</summary>
    Login,
    /// <summary>No network: rotation continues from the cache, no Telegram calls.</summary>
    Offline,
    /// <summary>Telegram asked to wait (FLOOD_WAIT); sync resumes by itself.</summary>
    Flood,
    /// <summary>Looking for new posts / downloading.</summary>
    Sync,
    /// <summary>Nothing to show: no matching images (yet).</summary>
    Empty,
    Ok,
}

/// <param name="FloodUntil">When <see cref="EngineState.Flood"/> ends.</param>
/// <param name="ImageCount">Images in the rotation (downloaded and selected).</param>
/// <param name="ProtectedChannel">The channel restricts saving content: nothing is downloaded from it.</param>
/// <param name="ChannelNotFound">The configured channel does not exist / is not a channel.</param>
/// <param name="NothingFound">The last completed sync found no image for the current settings (the previous rotation is kept).</param>
public sealed record EngineStatus(
    EngineState State,
    DateTimeOffset? LastSync,
    DateTimeOffset? FloodUntil,
    int ImageCount,
    string? CurrentKey,
    bool CanAdvance,
    bool ProtectedChannel,
    bool ChannelNotFound,
    bool NothingFound)
{
    /// <summary>How many channels are in the settings.</summary>
    public int ChannelCount { get; init; } = 1;

    /// <summary>Channels that are not found, restrict saving or failed unexpectedly; the others go on.</summary>
    public IReadOnlyDictionary<string, ChannelProblem> ChannelProblems { get; init; } = new Dictionary<string, ChannelProblem>();
}

/// <summary>Why a channel gives no images.</summary>
public enum ChannelProblem
{
    NotFound,
    Protected,
    /// <summary>An unexpected Telegram error for this channel only (logged); retried with the error backoff.</summary>
    Failed,
}

/// <summary>where a channel is in the running sync.</summary>
public enum SyncStep
{
    /// <summary>Its turn has not come yet.</summary>
    Soon,
    /// <summary>Looking for new posts (how many to download is not known yet).</summary>
    Checking,
    /// <summary>Downloading: <see cref="ChannelSync.Done"/> of <see cref="ChannelSync.Total"/>.</summary>
    Loading,
    Done,
}

/// <summary>A channel's progress in the running sync; Current = the part of the file now downloading.</summary>
public sealed record ChannelSync(SyncStep Step, int Done = 0, int Total = 0, double Current = 0);

/// <summary>The original being downloaded now, its bytes so far and its size (0 = not known).</summary>
public sealed record Downloading(string Key, string Channel, long Bytes, long Size);

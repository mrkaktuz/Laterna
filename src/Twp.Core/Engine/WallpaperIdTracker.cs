using System.Text.Json;
using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.Core.Engine;

public sealed class WallpaperIdsFile
{
    public string? Path { get; set; }
    public int? HomeId { get; set; }
    public int? LockId { get; set; }
    /// <summary>The lock screen showed the home screen's wallpaper (no id of its own) when Laterna set both.</summary>
    public bool LockMirrorsHome { get; set; }
    /// <summary>0.3.0: each screen's id as Laterna last left it there (the screens are set on their own).</summary>
    public int? OwnHomeId { get; set; }
    public int? OwnLockId { get; set; }
    public bool OwnLockMirrorsHome { get; set; }
}

/// <summary>
/// Stage 3 (Android) "is the wallpaper on screen ours?": the system gives every wallpaper it sets a new id per screen
/// (WallpaperManager.getWallpaperId) but not its file. After Laterna sets one, the ids of the screens it set are kept with
/// the path (wallpaper-ids.json, survives restarts); the wallpaper is Laterna's while those ids are unchanged. Another app
/// (or the user) setting one changes the id: then <see cref="CurrentPath"/> is <see cref="External"/> (HANDOFF 14g).
/// </summary>
public sealed class WallpaperIdTracker(string file, Func<WallpaperScreen, int?> currentId)
{
    /// <summary>What <see cref="IWallpaperSetter.CurrentPath"/> gives for a wallpaper Laterna did not set: never a cache file.</summary>
    public const string External = "external:wallpaper";

    private readonly Lock _gate = new();
    private WallpaperIdsFile? _state;

    /// <summary>Called after the wallpaper was set on <paramref name="screen"/> (the ids are read now, after the set).</summary>
    public void Remember(string path, WallpaperScreen screen)
    {
        var before = Load();
        var home = screen is WallpaperScreen.Home or WallpaperScreen.Both;
        var lockSet = screen is WallpaperScreen.Lock or WallpaperScreen.Both;
        var s = new WallpaperIdsFile
        {
            Path = path,
            HomeId = home ? currentId(WallpaperScreen.Home) : null,
            LockId = lockSet ? currentId(WallpaperScreen.Lock) : null,
        };
        // Android 14+ with "both": the lock screen mirrors the home screen and has no id (−1). Another app setting the
        // lock screen alone then gives it an id of its own: that is what is watched for.
        s.LockMirrorsHome = screen == WallpaperScreen.Both && s.LockId is null && s.HomeId is not null;
        // 0.3.0: per screen — the other screen's id stays as Laterna left it there.
        s.OwnHomeId = home ? s.HomeId : before?.OwnHomeId;
        s.OwnLockId = lockSet ? s.LockId : before?.OwnLockId;
        s.OwnLockMirrorsHome = lockSet ? s.LockMirrorsHome : before?.OwnLockMirrorsHome == true;
        // The home screen alone over a lock screen that mirrored it: the system gives the lock screen the old picture
        // (Laterna's) as its own now.
        if (screen == WallpaperScreen.Home && before?.OwnLockMirrorsHome == true)
        {
            s.OwnLockId = currentId(WallpaperScreen.Lock);
            s.OwnLockMirrorsHome = false;
        }
        lock (_gate) _state = s;
        try { JsonFile.WriteAtomic(file, JsonSerializer.SerializeToUtf8Bytes(s, CoreJsonContext.Default.WallpaperIdsFile)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Wallpaper ids not saved ({ex.GetType().Name})."); }
    }

    /// <summary>
    /// The path Laterna set last while every screen it set still has the id it got then; <see cref="External"/> when one of
    /// them changed (or Laterna has set nothing yet: the wallpaper on screen is someone else's); null when the system cannot
    /// tell (no id).
    /// </summary>
    public string? CurrentPath()
    {
        var s = Load();
        if (s?.Path is null) return External;                    // Laterna has set nothing: the wallpaper is someone else's
        if (s.HomeId is null && s.LockId is null) return null;   // the system gave no id when Laterna set it: cannot tell
        foreach (var (id, screen) in new[] { (s.HomeId, WallpaperScreen.Home), (s.LockId, WallpaperScreen.Lock) })
        {
            if (id is null) continue;
            var now = currentId(screen);
            if (now is null) return null;
            if (now != id) return External;
        }
        if (s.LockMirrorsHome && currentId(WallpaperScreen.Lock) is not null) return External; // the lock screen got its own
        return s.Path;
    }

    /// <summary>
    /// 0.3.0: is the wallpaper on this screen the one Laterna set there? False when the screen's id changed since (another
    /// app or the person set one) or Laterna has set nothing there; null when the system cannot tell.
    /// </summary>
    public bool? IsOurs(WallpaperScreen screen)
    {
        var s = Load();
        if (s is null) return false;
        if (screen == WallpaperScreen.Lock && s.OwnLockMirrorsHome)
        {
            if (currentId(WallpaperScreen.Lock) is not null) return false; // it got its own
            screen = WallpaperScreen.Home;
        }
        var kept = screen == WallpaperScreen.Lock ? s.OwnLockId : s.OwnHomeId;
        if (kept is null) return false;
        return currentId(screen) is { } now ? now == kept : null;
    }

    private WallpaperIdsFile? Load()
    {
        lock (_gate) if (_state is not null) return _state;
        WallpaperIdsFile? s = null;
        try
        {
            var bytes = JsonFile.ReadLimited(file, 16 * 1024, "Wallpaper ids");
            if (bytes is not null) s = JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.WallpaperIdsFile);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException) { JsonFile.SetAside(file, "Wallpaper ids", ex.GetType().Name); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Wallpaper ids cannot be read ({ex.GetType().Name})."); }
        lock (_gate) return _state ??= s;
    }
}

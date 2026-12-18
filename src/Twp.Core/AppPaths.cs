namespace Twp.Core;

/// <summary>Where the app keeps its data. The root is provided by the platform head.</summary>
public sealed class AppPaths(string root)
{
    public string Root { get; } = root;
    public string SessionFile => Path.Combine(Root, "session.dat");
    /// <summary>Session of a QR sign-in in progress; becomes <see cref="SessionFile"/> only when the sign-in succeeds.</summary>
    public string PendingSessionFile => Path.Combine(Root, "session.pending.dat");
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string ApiKeysFile => Path.Combine(Root, "keys.dat");
    public string HiddenFile => Path.Combine(Root, "hidden.json");
    /// <summary>0.3.0: the colour label of each downloaded picture (by its cache file name).</summary>
    public string ColorsFile => Path.Combine(Root, "colors.json");
    /// <summary>0.3.0: the mixes (built in and the person's own).</summary>
    public string MixesFile => Path.Combine(Root, "mixes.json");
    /// <summary>0.3.0: both screens' plans, queues and histories.</summary>
    public string ScreensFile => Path.Combine(Root, "screens.json");
    public string IndexFile => Path.Combine(Root, "index.json");
    /// <summary>0.3.1: which cache files are master copies (and for which screen).</summary>
    public string MastersFile => Path.Combine(Root, "masters.json");
    public string StateFile => Path.Combine(Root, "state.json");
    /// <summary>Android: present while a new installation waits for the person to choose the first wallpaper.</summary>
    public string FirstChoiceFile => Path.Combine(Root, "first-choice.pending");
    /// <summary>present while the automatic changes are paused (the pages and a background job's process see it).</summary>
    public string PausedFile => Path.Combine(Root, "paused");
    /// <summary>present once the first-run tour has been shown.</summary>
    public string TourFile => Path.Combine(Root, "tour.shown");
    /// <summary>0.4.4: this installation's backups (its id, the agreement, its own backups' messages).</summary>
    public string BackupsFile => Path.Combine(Root, "backups.json");
    /// <summary>Android: the ids of the wallpaper Laterna set last (<see cref="Engine.WallpaperIdTracker"/>).</summary>
    public string WallpaperIdsFile => Path.Combine(Root, "wallpaper-ids.json");
    /// <summary>Images ticked in the gallery.</summary>
    public string SelectionFile => Path.Combine(Root, "selection.json");
    /// <summary>Gallery thumbnails, with their own size limit.</summary>
    public string ThumbsDir => Path.Combine(Root, "thumbs");
    /// <summary>0.4.2: Telegram's tiny inline previews, one file a channel (a tile shows one blurred at once).</summary>
    public string PreviewsDir => Path.Combine(Root, "previews");
    /// <summary>0.4.2: per channel, whether its compressed photos are taken (the person's choice or Laterna's).</summary>
    public string PhotosFile => Path.Combine(Root, "photos.json");
    /// <summary>Small profile photos of the channels (gallery tabs), one per channel.</summary>
    public string AvatarsDir => Path.Combine(Root, "avatars");
    /// <summary>
    /// The downloaded pictures: the default folder, or (Windows 0.4.1) the one the person moved them to — its path in
    /// <see cref="CacheLocationFile"/>.
    /// </summary>
    public string CacheDir => _cacheDir ??= ReadCacheLocation() ?? DefaultCacheDir;
    private string? _cacheDir;

    public string DefaultCacheDir => Path.Combine(Root, "cache");

    /// <summary>Windows 0.4.1: the cache is in a folder the person chose (not <see cref="DefaultCacheDir"/>).</summary>
    public bool CacheMoved => !string.Equals(Path.GetFullPath(CacheDir), Path.GetFullPath(DefaultCacheDir), StringComparison.OrdinalIgnoreCase);

    /// <summary>Windows 0.4.1: one line — the full path of the cache folder the person chose.</summary>
    public string CacheLocationFile => Path.Combine(Root, "cache-location.txt");

    /// <summary>Windows 0.4.1: present while the cache is being moved (from / to); left by a process closed meanwhile.</summary>
    public string CacheMoveFile => Path.Combine(Root, "cache-move.json");

    /// <summary>Windows 0.4.1: the cache is now in <paramref name="dir"/> (null — the default folder again).</summary>
    public void SetCacheDir(string? dir)
    {
        var full = dir is null ? null : Path.GetFullPath(dir);
        if (full is null || string.Equals(full, Path.GetFullPath(DefaultCacheDir), StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(CacheLocationFile);
            _cacheDir = DefaultCacheDir;
            return;
        }
        var tmp = CacheLocationFile + ".tmp";
        File.WriteAllText(tmp, full);
        File.Move(tmp, CacheLocationFile, overwrite: true);
        _cacheDir = full;
    }

    private string? ReadCacheLocation()
    {
        try
        {
            if (!File.Exists(CacheLocationFile)) return null;
            var line = File.ReadAllText(CacheLocationFile).Trim();
            // Only a full local path (never relative, a device path or a network share); anything else — the default folder.
            return line.Length is > 3 and < 260 && Path.IsPathFullyQualified(line) && !line.StartsWith(@"\\", StringComparison.Ordinal) && !line.StartsWith("//", StringComparison.Ordinal)
                ? Path.GetFullPath(line) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
    public string LogDir => Path.Combine(Root, "logs");
    /// <summary>A downloaded new version waiting for the next start.</summary>
    public string UpdateDir => Path.Combine(Root, "update");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        if (!CacheMoved) Directory.CreateDirectory(CacheDir); // a chosen folder: made by the cache itself (its drive may be gone)
        Directory.CreateDirectory(LogDir);
    }
}

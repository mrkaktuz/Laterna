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
    /// <summary>I7 (Android): present while a new installation waits for the person to choose the first wallpaper.</summary>
    public string FirstChoiceFile => Path.Combine(Root, "first-choice.pending");
    /// <summary>Stage 4: present while the automatic changes are paused (the pages and a background job's process see it).</summary>
    public string PausedFile => Path.Combine(Root, "paused");
    /// <summary>Stage 4 (П8): present once the first-run tour has been shown.</summary>
    public string TourFile => Path.Combine(Root, "tour.shown");
    /// <summary>Android: the ids of the wallpaper Laterna set last (<see cref="Engine.WallpaperIdTracker"/>).</summary>
    public string WallpaperIdsFile => Path.Combine(Root, "wallpaper-ids.json");
    /// <summary>Images ticked in the gallery (stage 2).</summary>
    public string SelectionFile => Path.Combine(Root, "selection.json");
    /// <summary>Gallery thumbnails (stage 2), with their own size limit.</summary>
    public string ThumbsDir => Path.Combine(Root, "thumbs");
    /// <summary>Small profile photos of the channels (stage 2 gallery tabs), one per channel.</summary>
    public string AvatarsDir => Path.Combine(Root, "avatars");
    public string CacheDir => Path.Combine(Root, "cache");
    public string LogDir => Path.Combine(Root, "logs");
    /// <summary>Stage 2: a downloaded new version waiting for the next start.</summary>
    public string UpdateDir => Path.Combine(Root, "update");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(CacheDir);
        Directory.CreateDirectory(LogDir);
    }
}

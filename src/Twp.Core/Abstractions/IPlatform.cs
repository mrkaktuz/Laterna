namespace Twp.Core.Abstractions;

/// <summary>Encrypts small secrets at rest (Windows: DPAPI, Android: Keystore, iOS: Keychain).</summary>
public interface ISecretProtector
{
    byte[] Protect(ReadOnlySpan<byte> data);
    byte[] Unprotect(ReadOnlySpan<byte> data);
}

public enum WallpaperScreen
{
    /// <summary>Desktop / home screen.</summary>
    Home,
    /// <summary>Lock screen (Android; not available on Windows MVP).</summary>
    Lock,
    Both,
}

/// <summary>Sets the wallpaper. iOS has no implementation: there the app hands images to Shortcuts.</summary>
public interface IWallpaperSetter
{
    bool Supports(WallpaperScreen screen);
    Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default);

    /// <summary>Path of the current desktop wallpaper if the platform can tell (null otherwise).</summary>
    string? CurrentPath() => null;

    /// <summary>0.3.0: whether the wallpaper on this screen is the one Laterna set there; null when the platform cannot tell.</summary>
    bool? IsOurs(WallpaperScreen screen) => null;

    /// <summary>Position used by the next <see cref="SetAsync"/> (Windows; other platforms place images their own way).</summary>
    Settings.WallpaperFit Fit { get => Settings.WallpaperFit.Fill; set { } }

    /// <summary>True when <see cref="Fit"/> is honoured (a new position then re-lays the current wallpaper).</summary>
    bool SupportsFit => false;

    /// <summary>
    /// rc.13: makes ahead what <see cref="SetAsync"/> would make of the image for the screen and <see cref="Fit"/> (a
    /// phone: a ready JPEG), so that setting it later is quick. Nothing where setting is quick anyway.
    /// </summary>
    Task PrepareAsync(string imagePath, CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>
    /// Stage 5 (T2a): the frame ready files are made for now ("WxH"; a tablet's changes with its position) — a turn makes
    /// the pictures around ready again. Empty: one frame only (Windows).
    /// </summary>
    string FrameKey => "";

    /// <summary>
    /// rc.13 (review): the images around now — the current, the next, the previous; what was made ready for others may go.
    /// </summary>
    void KeepAround(IReadOnlyCollection<string> imagePaths) { }
}

/// <summary>Start the app with the OS (Windows: Run key; Android: not applicable).</summary>
public interface IAutoStart
{
    bool IsSupported { get; }
    bool IsEnabled { get; }
    void SetEnabled(bool enabled);
}

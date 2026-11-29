namespace Twp.Core.Settings;

/// <summary>I7 (Android): a new installation asks before its first wallpaper (<see cref="AppPaths.FirstChoiceFile"/>).</summary>
public static class FirstChoice
{
    /// <summary>
    /// Before the settings are loaded or created: no settings.json yet = a new installation, so the marker is written
    /// first (a crash right after creating the settings still asks). An existing or damaged file — an update — is not
    /// asked. True when the marker was written.
    /// </summary>
    public static bool MarkIfNewInstall(AppPaths paths)
    {
        if (File.Exists(paths.SettingsFile) || File.Exists(paths.FirstChoiceFile)) return false;
        try
        {
            Directory.CreateDirectory(paths.Root);
            File.WriteAllBytes(paths.FirstChoiceFile, []);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"First-choice marker not written ({ex.GetType().Name}).");
            return false;
        }
    }
}

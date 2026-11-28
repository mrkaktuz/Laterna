using System.Runtime.Versioning;
using Microsoft.Win32;
using Twp.App;

namespace Twp.Desktop.Platform;

[SupportedOSPlatform("windows")]
internal static class WindowsTheme
{
    /// <summary>
    /// The taskbar follows the *system* theme (SystemUsesLightTheme), not the apps theme. Read on every tick,
    /// so switching the taskbar theme changes the tray icon without a restart.
    /// </summary>
    public static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int v && v != 0;
    }

    /// <summary>
    /// tray-{state}-{light|dark}.ico: "light" = icon for a light taskbar (dark glyph); the sync state turns:
    /// tray-sync-{light|dark}-{frame}.ico (HANDOFF 8, Ф2).
    /// </summary>
    public static Stream TrayIcon(TrayIconKind kind, bool lightTaskbar, int frame)
    {
        var theme = lightTaskbar ? "light" : "dark";
        var name = kind == TrayIconKind.Sync
            ? $"tray/tray-sync-{theme}-{Math.Clamp(frame, 0, SyncIndicator.Frames - 1)}.ico"
            : $"tray/tray-{kind.ToString().ToLowerInvariant()}-{theme}.ico";
        return typeof(WindowsTheme).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing tray icon {name}.");
    }
}

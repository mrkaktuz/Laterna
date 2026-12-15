using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.1: what Windows' "Personalise your background" is set to — a picture, a solid colour, a slideshow or
/// Windows spotlight. Laterna changes the desktop as "Picture": when it sets a picture it puts that mode back (the person
/// asked Laterna to manage the background); a mode chosen by the person after Laterna's picture is shown on the card.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsDesktopMode
{
    internal enum Mode { Picture, SolidColor, Slideshow, Spotlight, Unknown }

    internal const string DefaultWallpapersKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
    internal const string DefaultSpotlightKey = @"Software\Microsoft\Windows\CurrentVersion\DesktopSpotlight\Settings";

    /// <summary>Tests: the keys under HKCU (a test key instead of the person's own).</summary>
    internal static string WallpapersKey = DefaultWallpapersKey, SpotlightKey = DefaultSpotlightKey;

    /// <summary>The mode now (Unknown when it cannot be read).</summary>
    public static Mode Read()
    {
        try
        {
            using (var spot = Registry.CurrentUser.OpenSubKey(SpotlightKey))
                if (spot?.GetValue("EnabledState") is int on && on == 1) return Mode.Spotlight;
            using var key = Registry.CurrentUser.OpenSubKey(WallpapersKey);
            return key?.GetValue("BackgroundType") switch
            {
                null or 0 => Mode.Picture,
                1 => Mode.SolidColor,
                2 => Mode.Slideshow,
                3 => Mode.Spotlight,
                _ => Mode.Unknown,
            };
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return Mode.Unknown; }
    }

    /// <summary>
    /// Puts "Picture" back before Laterna sets one (the picture set right after makes Windows read it). Only the user's
    /// own personalisation values; nothing of the policies. A refusal is logged and the picture still goes.
    /// </summary>
    public static void ToPicture()
    {
        var now = Read();
        if (now == Mode.Picture) return;
        try
        {
            if (now == Mode.Spotlight)
                using (var spot = Registry.CurrentUser.OpenSubKey(SpotlightKey, writable: true)) spot?.SetValue("EnabledState", 0, RegistryValueKind.DWord);
            using (var key = Registry.CurrentUser.CreateSubKey(WallpapersKey, writable: true)) key.SetValue("BackgroundType", 0, RegistryValueKind.DWord);
            Twp.Core.AppLog.Info($"Windows background: {now} → Picture.");
            if (NameOf(now) is { } name) Volatile.Write(ref _switchedFrom, name); // the card says so until "Got it"
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Twp.Core.AppLog.Warn($"Windows background mode not changed ({ex.GetType().Name}).");
        }
    }

    /// <summary>For the card: the mode's name when it is not "Picture" (null — Picture or unknown).</summary>
    public static string? OtherName() => NameOf(Read());

    private static string? NameOf(Mode m) => m switch
    {
        Mode.SolidColor => "solid",
        Mode.Slideshow => "slideshow",
        Mode.Spotlight => "spotlight",
        _ => null,
    };

    private static string? _switchedFrom;

    /// <summary>The mode Laterna last switched from to "Picture" (the card's block), null after "Got it".</summary>
    public static string? SwitchedFrom() => Volatile.Read(ref _switchedFrom);

    public static void AckSwitched() => Volatile.Write(ref _switchedFrom, null);
}

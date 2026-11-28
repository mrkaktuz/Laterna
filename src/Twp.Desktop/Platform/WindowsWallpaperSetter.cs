using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Twp.Core.Abstractions;

namespace Twp.Desktop.Platform;

/// <summary>
/// SystemParametersInfo with the chosen position (Fill by default), same image on every monitor.
/// Stage 1 may switch to IDesktopWallpaper for per-monitor control.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsWallpaperSetter : IWallpaperSetter
{
    private const uint SPI_SETDESKWALLPAPER = 0x0014;
    private const uint SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint param, string pvParam, uint winIni);

    private (string Path, DateTime Written, long Size)? _lastSet;
    private (string Style, string Tile)? _lastStyle;

    public Twp.Core.Settings.WallpaperFit Fit { get; set; } = Twp.Core.Settings.WallpaperFit.Fill;

    public bool SupportsFit => true;

    /// <summary>Registry values for a position (HKCU\Control Panel\Desktop: WallpaperStyle, TileWallpaper), as Windows 11 sets them.</summary>
    internal static (string Style, string Tile) StyleOf(Twp.Core.Settings.WallpaperFit fit) => fit switch
    {
        Twp.Core.Settings.WallpaperFit.Fit => ("6", "0"),
        Twp.Core.Settings.WallpaperFit.Stretch => ("2", "0"),
        Twp.Core.Settings.WallpaperFit.Tile => ("0", "1"),
        Twp.Core.Settings.WallpaperFit.Center => ("0", "0"),
        Twp.Core.Settings.WallpaperFit.Span => ("22", "0"),
        _ => ("10", "0"), // Fill
    };

    public bool Supports(WallpaperScreen screen) => screen == WallpaperScreen.Home;

    /// <summary>The wallpaper Windows shows now (HKCU\Control Panel\Desktop\WallPaper).</summary>
    public string? CurrentPath()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        return key?.GetValue("WallPaper") as string is { Length: > 0 } p ? p : null;
    }

    public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default)
    {
        if (screen != WallpaperScreen.Home) throw new NotSupportedException("Only the desktop wallpaper can be set on Windows.");
        var full = Path.GetFullPath(imagePath);
        if (!File.Exists(full)) throw new FileNotFoundException("Wallpaper file not found.", full);
        return Task.Run(() =>
        {
            var style = StyleOf(Fit);
            using (var key = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop", writable: true))
            {
                key.SetValue("WallpaperStyle", style.Style);
                key.SetValue("TileWallpaper", style.Tile);
            }
            // Windows skips re-reading the image when the path is the same as the current one (it keeps its cached
            // copy). If that file was deleted and written again (e.g. the cache was cleared), the desktop turns
            // black. Resetting the wallpaper first forces Windows to read the file.
            var stamp = (full, File.GetLastWriteTimeUtc(full), new FileInfo(full).Length);
            // The same goes for a new position of the same file: reset, so Windows lays it out again.
            if (string.Equals(CurrentPath(), full, StringComparison.OrdinalIgnoreCase) && (stamp != _lastSet || style != _lastStyle))
                SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, "", SPIF_SENDCHANGE);
            if (!SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, full, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            _lastSet = stamp;
            _lastStyle = style;
        }, ct);
    }
}

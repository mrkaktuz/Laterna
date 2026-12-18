using System.Text.Json;
using Twp.Core;

namespace Twp.App;

/// <summary>
/// Windows 0.4.4: where the window was and how big — its normal bounds (in physical pixels, as Windows places windows)
/// and whether it was maximized — kept in window.json when it goes to the tray, when the app quits and before an update,
/// and given back on the next start (0.4.3: always 1120×760 in the middle).
/// </summary>
public sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized)
{
    /// <summary>A screen's working area (physical pixels) and its scale.</summary>
    public readonly record struct Area(int X, int Y, int Width, int Height, double Scale, bool Primary);

    public static WindowPlacement? Load(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var p = JsonSerializer.Deserialize<WindowPlacement>(File.ReadAllText(file));
            return p is { Width: > 0, Height: > 0 } ? p : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            AppLog.Info($"The window's place not read ({ex.GetType().Name}); the default one.");
            return null;
        }
    }

    public void Save(string file)
    {
        try
        {
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this));
            File.Move(tmp, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Info($"The window's place not kept ({ex.GetType().Name}).");
        }
    }

    /// <summary>
    /// The place to open at: on the screen it was on when that screen is still there (most of its title bar on a working
    /// area), else in the middle of the primary one; never smaller than the minimum (DIP × the screen's scale) nor larger
    /// than the working area.
    /// </summary>
    public WindowPlacement Fit(IReadOnlyList<Area> screens, double minWidthDip, double minHeightDip)
    {
        if (screens.Count == 0) return this;
        Area? on = null;
        foreach (var a in screens) if (TitleOn(a)) { on = a; break; }
        var area = on ?? (screens.Any(a => a.Primary) ? screens.First(a => a.Primary) : screens[0]);
        var w = Math.Clamp(Width, (int)Math.Ceiling(minWidthDip * area.Scale), Math.Max(area.Width, (int)Math.Ceiling(minWidthDip * area.Scale)));
        var h = Math.Clamp(Height, (int)Math.Ceiling(minHeightDip * area.Scale), Math.Max(area.Height, (int)Math.Ceiling(minHeightDip * area.Scale)));
        int x, y;
        if (on is null) { x = area.X + (area.Width - w) / 2; y = area.Y + (area.Height - h) / 2; }
        else
        {
            x = Math.Clamp(X, area.X, Math.Max(area.X, area.X + area.Width - w));
            y = Math.Clamp(Y, area.Y, Math.Max(area.Y, area.Y + area.Height - h));
        }
        return this with { X = x, Y = y, Width = w, Height = h };
    }

    // The title bar's middle (where it is dragged) is on the area.
    private bool TitleOn(Area a)
    {
        var cx = X + Width / 2;
        var cy = Y + 16;
        return cx >= a.X && cx < a.X + a.Width && cy >= a.Y && cy < a.Y + a.Height;
    }
}

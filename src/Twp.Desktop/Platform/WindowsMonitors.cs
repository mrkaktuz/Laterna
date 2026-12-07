using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Twp.Core.Platform;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.0: the monitors' sizes in physical pixels (the process is per-monitor DPI aware, app.manifest), read
/// afresh at most every 10 s (a dock may add a larger one). The desktop frame covers every monitor in "Fill".
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsMonitors
{
    /// <summary>When nothing can be read (no monitor yet at logon, a remote session): Full HD, so nothing is made too small.</summary>
    internal static readonly (int W, int H) Fallback = (1920, 1080);

    private static readonly Lock Gate = new();
    private static long _readAt = long.MinValue;
    private static (int W, int H) _frame = Fallback;

    /// <summary>The desktop frame: <see cref="WallpaperLayout.DesktopFrame"/> of the connected monitors.</summary>
    public static (int W, int H) Frame()
    {
        lock (Gate)
        {
            if (Environment.TickCount64 - _readAt < 10_000) return _frame;
            _readAt = Environment.TickCount64;
            try { _frame = WallpaperLayout.DesktopFrame(Sizes()) ?? Fallback; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Warn($"Monitors not read ({ex.GetType().Name})."); }
            return _frame;
        }
    }

    /// <summary>
    /// The main monitor in physical pixels — the frame "Fit" / "Stretch" pictures are made for (on monitors of
    /// other proportions Windows' Fill cuts them; the main one shows them whole). Null when not read.
    /// </summary>
    public static (int W, int H) Primary()
    {
        int w = GetSystemMetrics(0 /* SM_CXSCREEN */), h = GetSystemMetrics(1 /* SM_CYSCREEN */);
        return w > 0 && h > 0 ? (w, h) : Fallback;
    }

    /// <summary>The main monitor's width / height (the cards' pictures in the window), 16:9 when not read.</summary>
    public static double PrimaryRatio()
    {
        int w = GetSystemMetrics(0 /* SM_CXSCREEN */), h = GetSystemMetrics(1 /* SM_CYSCREEN */);
        return w > 0 && h > 0 ? (double)w / h : 16.0 / 9;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [ThreadStatic] private static List<(int W, int H)>? _collect;

    private static unsafe List<(int W, int H)> Sizes()
    {
        _collect = [];
        try
        {
            EnumDisplayMonitors(0, 0, &OnMonitor, 0);
            return _collect;
        }
        finally { _collect = null; }
    }

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint hdc, nint rect, nint data)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (GetMonitorInfoW(monitor, ref info)) _collect?.Add((info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top));
        return 1; // go on
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor; public Rect Work; public uint Flags; }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool EnumDisplayMonitors(nint hdc, nint clip, delegate* unmanaged<nint, nint, nint, nint, int> callback, nint data);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
}

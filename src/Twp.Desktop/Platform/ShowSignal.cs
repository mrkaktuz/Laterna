using System.Runtime.Versioning;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.0: Laterna started again by hand while it runs — a named event (per Windows user, like the
/// single-instance lock; no "Telegram" in the name) tells the running one to bring its window up. Nothing else passes.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ShowSignal
{
    private const string Name = @"Local\Laterna-show-window";

    /// <summary>The second process: asks the running one to show its window.</summary>
    public static void Raise()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(Name, out var ev)) using (ev) ev.Set();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { }
    }

    /// <summary>The running process: <paramref name="show"/> on every request (a background thread waits; the call is the caller's to marshal).</summary>
    public static void Listen(Action show)
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, Name);
        var thread = new Thread(() =>
        {
            while (true)
            {
                ev.WaitOne();
                try { show(); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Warn($"Show window request: {ex.GetType().Name}."); }
            }
        }) { IsBackground = true, Name = "Laterna show signal" };
        thread.Start();
    }
}

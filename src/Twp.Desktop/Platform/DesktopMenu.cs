using System.Runtime.Versioning;
using Microsoft.Win32;
using Twp.Core.Abstractions;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.1: «Наступне зображення» in the desktop's context menu — a verb of the current user's desktop background
/// (HKCU\Software\Classes\DesktopBackground\Shell; nothing for other users, no admin rights). Windows 11 shows such a
/// verb in the full menu ("Show more options", Shift+F10); its short menu takes only packaged apps.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class DesktopMenu(string? keyPath = null, string? exePath = null) : IDesktopMenu
{
    internal const string DefaultKey = @"Software\Classes\DesktopBackground\Shell\Laterna.Next";
    /// <summary>The argument of the item's command: the running Laterna shows the next picture.</summary>
    internal const string NextArg = "--next";

    private readonly string _key = keyPath ?? DefaultKey;
    private readonly string _exe = exePath ?? Environment.ProcessPath ?? "";

    public bool IsEnabled
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(_key + @"\command"); return key?.GetValue(null) is string { Length: > 0 }; }
    }

    public void SetEnabled(bool enabled, string text)
    {
        if (!enabled) { Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false); return; }
        if (string.IsNullOrEmpty(_exe)) return;
        using (var key = Registry.CurrentUser.CreateSubKey(_key, writable: true))
        {
            key.SetValue("MUIVerb", text);
            key.SetValue("Icon", $"\"{_exe}\",0");
            key.DeleteValue("Position", throwOnMissingValue: false); // 0.4.2: with the other apps' items, not first
        }
        using var command = Registry.CurrentUser.CreateSubKey(_key + @"\command", writable: true);
        command.SetValue(null, $"\"{_exe}\" {NextArg}"); // always this exe (a moved folder is written again at the start)
    }
}

/// <summary>The item of the desktop menu reached the running Laterna: a named event (per Windows user), as the show signal.</summary>
[SupportedOSPlatform("windows")]
internal static class NextSignal
{
    private const string Name = @"Local\Laterna-next-picture";

    public static void Raise()
    {
        try { if (EventWaitHandle.TryOpenExisting(Name, out var ev)) using (ev) ev.Set(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { }
    }

    public static void Listen(Action next)
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, Name);
        var thread = new Thread(() =>
        {
            while (true)
            {
                ev.WaitOne();
                try { next(); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Warn($"Next picture request: {ex.GetType().Name}."); }
            }
        }) { IsBackground = true, Name = "Laterna next signal" };
        thread.Start();
    }
}

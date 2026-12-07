using System.Runtime.Versioning;
using Microsoft.Win32;
using Twp.Core.Abstractions;

namespace Twp.Desktop.Platform;

/// <summary>
/// HKCU\...\Run entry: per-user, no admin rights. Windows' own switch (Task Manager → Startup apps) lives in
/// Explorer\StartupApproved\Run; it is honoured when reading and cleared when Laterna enables autostart.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class RunKeyAutoStart(string? runKeyPath = null, string? exePath = null, string? approvedKeyPath = null) : IAutoStart
{
    internal const string DefaultRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string DefaultApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    internal const string ValueName = "Laterna";
    /// <summary>Windows 0.4.0: a start by Windows at sign-in keeps to the tray; a start by hand opens the window.</summary>
    internal const string AutostartArg = "--autostart";

    private readonly string _runKey = runKeyPath ?? DefaultRunKey;
    private readonly string _approvedKey = approvedKeyPath ?? DefaultApprovedKey;
    private readonly string _exe = exePath ?? Environment.ProcessPath ?? "";

    public bool IsSupported => !string.IsNullOrEmpty(_exe);

    /// <summary>Any Laterna entry (also one left by a moved/older exe) that Windows has not switched off.</summary>
    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(_runKey);
            if (key?.GetValue(ValueName) is not string { Length: > 0 }) return false;
            using var approved = Registry.CurrentUser.OpenSubKey(_approvedKey);
            // StartupApproved: first byte odd (0x03) = disabled by the user in Windows.
            return approved?.GetValue(ValueName) is not byte[] { Length: > 0 } flags || (flags[0] & 1) == 0;
        }
    }

    /// <summary>An entry of an older build (no <see cref="AutostartArg"/>) or of a moved exe: written again as this one.</summary>
    public void Refresh()
    {
        if (!IsEnabled) return;
        using var key = Registry.CurrentUser.OpenSubKey(_runKey);
        if (key?.GetValue(ValueName) is string current && current == $"\"{_exe}\" {AutostartArg}") return;
        SetEnabled(true);
    }

    public void SetEnabled(bool enabled)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(_runKey, writable: true))
        {
            if (enabled) key.SetValue(ValueName, $"\"{_exe}\" {AutostartArg}"); // always this exe (replaces an old path)
            else key.DeleteValue(ValueName, throwOnMissingValue: false); // whatever path it had
        }
        using var approved = Registry.CurrentUser.OpenSubKey(_approvedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);   // clear Windows' "disabled" flag either way
    }
}

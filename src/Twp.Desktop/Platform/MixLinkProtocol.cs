using System.Runtime.Versioning;
using Microsoft.Win32;
using Twp.Core;
using Twp.Core.Sharing;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.4: <c>laterna://</c> opens Laterna with the link (HKCU\Software\Classes\laterna — this Windows user only,
/// no admin rights; written again at every start, as the desktop menu's item, so a moved folder keeps working). The
/// running Laterna gets a link from a second start through a file in its own folder and a named event of this user; a
/// link only ever opens the import page (nothing is added before «Додати»).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class MixLinkProtocol
{
    internal const string LinkArg = "--link";
    private const string Key = @"Software\Classes\laterna";
    private const string Event = @"Local\Laterna-open-link";

    public static void Register(string? exe = null)
    {
        exe ??= Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return;
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key, writable: true))
            {
                key.SetValue(null, "URL:Laterna");
                key.SetValue("URL Protocol", "");
            }
            using (var icon = Registry.CurrentUser.CreateSubKey(Key + @"\DefaultIcon", writable: true)) icon.SetValue(null, $"\"{exe}\",0");
            using var command = Registry.CurrentUser.CreateSubKey(Key + @"\shell\open\command", writable: true);
            command.SetValue(null, $"\"{exe}\" {LinkArg} \"%1\"");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { AppLog.Warn($"laterna:// not registered ({ex.GetType().Name})."); }
    }

    /// <summary>The link after <see cref="LinkArg"/> (only a mix's link, within its length), or null.</summary>
    public static string? LinkOf(string[] args)
    {
        if (args is not [LinkArg, var link]) return null; // exactly «--link <link>»: nothing else on that command line
        return link.Length <= MixLink.MaxChars + MixLink.Prefix.Length && link.StartsWith("laterna://", StringComparison.OrdinalIgnoreCase)
            && !link.Contains('"') ? link : null;
    }

    /// <summary>The arguments the app goes on with: with <see cref="LinkArg"/> only «--link &lt;link&gt;», else none.</summary>
    public static string[] Sanitize(string[] args) =>
        Array.IndexOf(args, LinkArg) < 0 ? args : args is [LinkArg, _] ? args : [];

    /// <summary>A second start hands the link to the running Laterna (its folder's file, then the event).</summary>
    public static void HandOver(string root, string link)
    {
        try
        {
            var file = Path.Combine(root, "link.pending");
            File.WriteAllText(file + ".tmp", link);
            File.Move(file + ".tmp", file, overwrite: true);
            if (EventWaitHandle.TryOpenExisting(Event, out var ev)) using (ev) ev.Set();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { AppLog.Warn($"A link not handed over ({ex.GetType().Name})."); }
    }

    public static void Listen(string root, Action<string> open)
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, Event);
        var thread = new Thread(() =>
        {
            while (true)
            {
                ev.WaitOne();
                try
                {
                    var file = Path.Combine(root, "link.pending");
                    if (!File.Exists(file) || new FileInfo(file).Length > MixLink.MaxChars + 64) { File.Delete(file); continue; }
                    var link = File.ReadAllText(file);
                    File.Delete(file);
                    open(link);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"A link not taken ({ex.GetType().Name})."); }
            }
        }) { IsBackground = true, Name = "Laterna open link" };
        thread.Start();
    }
}

using System.Diagnostics;
using Twp.Core;
using Twp.Core.Update;

namespace Twp.Desktop.Platform;

/// <summary>
/// Puts a downloaded Laterna.exe in place of the running one (no installer). Windows lets a running exe be renamed.
/// The old file stays as Laterna.old.exe until the new version has run fine (manual way back: rename it to Laterna.exe). The
/// autostart entry keeps pointing to the same path.
/// </summary>
internal static class ExeSwap
{
    public const string OldName = "Laterna.old.exe";
    public const string NewName = "Laterna.new.exe";
    public const string AfterUpdateArg = "--after-update";
    /// <summary>Given to the downloaded exe started from update\: put yourself in place of this Laterna.exe, then start it.</summary>
    public const string FinishArg = "--finish-update";
    /// <summary>0.4.3: the window was open when the update was installed — the new version opens it too.</summary>
    public const string WindowArg = "--window";

    /// <summary>The finisher's arguments: put yourself in place of <paramref name="exePath"/>; the window's state passed on.</summary>
    internal static IReadOnlyList<string> FinisherArgs(string exePath, bool window) => window ? [FinishArg, exePath, WindowArg] : [FinishArg, exePath];

    /// <summary>The new version's arguments after an update.</summary>
    internal static IReadOnlyList<string> AfterUpdateArgs(bool window) => window ? [AfterUpdateArg, WindowArg] : [AfterUpdateArg];

    /// <summary>
    /// Starts the downloaded exe (in update\) to put itself in place of <paramref name="exePath"/> once this process has
    /// ended. The running exe is never renamed under itself: a single-file app still reads its own file while it runs.
    /// </summary>

    public static bool StartFinisher(ReadyUpdate update, string exePath, bool window = false)
    {
        try
        {
            var psi = new ProcessStartInfo(update.ExePath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(update.ExePath)! };
            foreach (var a in FinisherArgs(exePath, window)) psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppLog.Error("The downloaded version could not be started to install itself", ex);
            return false;
        }
    }

    /// <summary>
    /// Only the published single-file Laterna.exe replaces itself (not <c>dotnet Laterna.dll</c>, where the process is the
    /// dotnet host, nor a renamed copy).
    /// </summary>
    public static bool CanReplace(string exePath) => IsSingleFile && Path.GetFileName(exePath).Equals(Updater.ExeName, StringComparison.OrdinalIgnoreCase);

#pragma warning disable IL3000 // empty Location is exactly how a single-file app is recognized here
    private static bool IsSingleFile => string.IsNullOrEmpty(typeof(ExeSwap).Assembly.Location);
#pragma warning restore IL3000

    /// <summary>
    /// Removes the Laterna.old.exe left by our own update (recorded in <paramref name="marker"/>; a file of that name we did
    /// not make is never touched). Called once the new version runs fine. True when nothing is left to do.
    /// </summary>
    public static bool CleanOld(string exePath, string marker)
    {
        var old = Path.Combine(Path.GetDirectoryName(exePath)!, OldName);
        try
        {
            if (!File.Exists(marker)) return true;
            if (!string.Equals(File.ReadAllText(marker).Trim(), old, StringComparison.OrdinalIgnoreCase)) { File.Delete(marker); return true; }
            var fi = new FileInfo(old);
            if (fi.Exists)
            {
                fi.Delete(); // a link is removed as a link
                AppLog.Info("The previous version's file was removed after the update.");
            }
            File.Delete(marker);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Replaces <paramref name="exePath"/> with the staged update: the new file is first copied next to it as Laterna.new.exe
    /// and checked, then two renames in the same folder put it in place (Laterna.exe → Laterna.old.exe, Laterna.new.exe → Laterna.exe).
    /// So Laterna.exe is missing only between two renames, and a failure puts the old one back with one rename. The license
    /// and notices files of the new version follow (WARN only if they cannot). True when the new exe is in place.
    /// </summary>
    public static bool Replace(ReadyUpdate update, string exePath, string marker)
    {
        var dir = Path.GetDirectoryName(exePath)!;
        var old = Path.Combine(dir, OldName);
        var fresh = Path.Combine(dir, NewName);
        try
        {
            File.Copy(update.ExePath, fresh, overwrite: true);
            using (var s = new FileStream(fresh, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) s.Flush(flushToDisk: true);
            string hash;
            using (var s = File.OpenRead(fresh)) hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(s));
            if (hash != update.ExeSha256) throw new IOException("The copy differs from the downloaded file.");
            if (File.Exists(old)) File.Delete(old); // ours from an earlier update that was still in use
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(fresh);
            AppLog.Warn($"Update {update.Version} not installed: the app folder cannot be changed ({ex.GetType().Name}).");
            return false;
        }
        try
        {
            File.Move(exePath, old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(fresh);
            AppLog.Warn($"Update {update.Version} not installed: the running file cannot be renamed ({ex.GetType().Name}).");
            return false;
        }
        try
        {
            File.Move(fresh, exePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Update {update.Version} not installed ({ex.GetType().Name}); the current version stays.");
            try { File.Move(old, exePath); }
            catch (Exception back) when (back is IOException or UnauthorizedAccessException) { AppLog.Error("The current version could not be restored after a failed update", back); }
            TryDelete(fresh);
            return false;
        }
        try { Directory.CreateDirectory(Path.GetDirectoryName(marker)!); File.WriteAllText(marker, old); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Update marker not written ({ex.GetType().Name}); Laterna.old.exe stays."); }
        foreach (var (name, staged) in update.Files)
        {
            var target = Path.Combine(dir, name);
            try
            {
                // Only a file that is missing or recognizably ours (same first line as the new one): Laterna.exe may sit in a
                // shared folder such as Downloads, where a LICENSE.txt can belong to something else.
                if (File.Exists(target) && FirstLine(target) != FirstLine(staged))
                {
                    AppLog.Info($"{name} next to the app is not Laterna's; left as it is.");
                    continue;
                }
                File.Copy(staged, target + ".new", overwrite: true);
                File.Move(target + ".new", target, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(target + ".new");
                AppLog.Warn($"{name} of version {update.Version} not put next to the app ({ex.GetType().Name}).");
            }
        }
        return true;
    }

    private static string FirstLine(string path)
    {
        using var r = new StreamReader(path);
        return r.ReadLine()?.Trim() ?? "";
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>Starts the exe at <paramref name="exePath"/> after this process ends (it waits for the single-instance lock).</summary>
    public static bool StartAfterUpdate(string exePath, bool window = false)
    {
        try
        {
            var psi = new ProcessStartInfo(exePath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exePath)! };
            foreach (var a in AfterUpdateArgs(window)) psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppLog.Error("The updated app could not be started", ex);
            return false;
        }
    }
}

#if TWP_UPDATE_TEST_FEED
/// <summary>
/// Update tests only (CI, builds made with -p:TwpUpdateTestFeed=true; never in a release): releases from a local folder
/// with releases.json ([{ "tag": "v0.0.2", "prerelease": false, "assets": ["Laterna-0.0.2-win-x64.zip", "...sha256"] }]).
/// </summary>
internal sealed class FolderReleaseFeed(string dir) : IReleaseFeed
{
    public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct)
    {
        var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir, "releases.json")));
        var list = new List<ReleaseInfo>();
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var tag = r.GetProperty("tag").GetString();
            if (!SemVer.TryParse(tag, out var v)) continue;
            var assets = r.GetProperty("assets").EnumerateArray().Select(a => a.GetString()!)
                .Select(n => new ReleaseAsset(n, new Uri(Path.Combine(dir, n)), new FileInfo(Path.Combine(dir, n)).Length)).ToList();
            list.Add(new ReleaseInfo(tag!, v, r.TryGetProperty("prerelease", out var p) && p.GetBoolean(), assets));
        }
        return Task.FromResult<IReadOnlyList<ReleaseInfo>>(list);
    }

    public async Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct)
    {
        await using var s = File.OpenRead(asset.Url.LocalPath);
        if (s.Length > maxBytes) throw new UpdateFeedException("too large");
        await s.CopyToAsync(destination, ct);
    }
}
#endif

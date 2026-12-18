using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Twp.Core.Settings;

/// <summary>Source-generated JSON (works with trimming on Android/iOS, no reflection).</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(TwpSettings))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(Twp.Core.Engine.IndexFile))]
[JsonSerializable(typeof(List<ChannelImage>))]
[JsonSerializable(typeof(Dictionary<string, Twp.Core.Engine.MasterInfo>))]
[JsonSerializable(typeof(Twp.Core.Engine.EngineStateFile))]
[JsonSerializable(typeof(Twp.Core.Engine.WallpaperIdsFile))]
[JsonSerializable(typeof(Twp.Core.Mixes.MixesFile))]
[JsonSerializable(typeof(Twp.Core.Mixes.ScreensFile))]
[JsonSerializable(typeof(Twp.Core.Backups.BackupData))]
[JsonSerializable(typeof(Twp.Core.Backups.BackupState))]
internal sealed partial class CoreJsonContext : JsonSerializerContext;

/// <summary>Small JSON/binary files of the app: atomic writes, size limits, safe reads.</summary>
internal static class JsonFile
{
    private static readonly ConcurrentDictionary<string, object> Locks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One lock per file path: stores of the same file never write concurrently in this process.</summary>
    public static object LockFor(string path) => Locks.GetOrAdd(Path.GetFullPath(path), _ => new object());

    /// <summary>
    /// Writes via a unique temp file + rename. The rename is retried briefly because on Windows an antivirus
    /// or the indexer may hold the target for a moment.
    /// </summary>
    public static void WriteAtomic(string path, byte[] content)
    {
        lock (LockFor(path))
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    fs.Write(content);
                    fs.Flush(flushToDisk: true);
                }
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        File.Move(tmp, path, overwrite: true);
                        return;
                    }
                    catch (Exception ex) when (attempt < 3 && ex is IOException or UnauthorizedAccessException)
                    {
                        Thread.Sleep(100 * attempt);
                    }
                }
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
    }

    /// <summary>Reads a file if it exists and is not bigger than <paramref name="maxBytes"/>; null otherwise.</summary>
    public static byte[]? ReadLimited(string path, long maxBytes, string what)
    {
        lock (LockFor(path))
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            if (info.Length > maxBytes)
            {
                SetAside(path, what, "too large");
                return null;
            }
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    // Notepad / PowerShell 5 may add a UTF-8 BOM.
                    return bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? bytes[3..] : bytes;
                }
                catch (Exception ex) when (attempt < 3 && ex is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(100 * attempt); // briefly locked by an antivirus or the indexer
                }
            }
        }
    }

    /// <summary>Removes temp files left next to <paramref name="path"/> by a crash during a write.</summary>
    public static void CleanStaleTemps(string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (!Directory.Exists(dir)) return;
        foreach (var tmp in Directory.EnumerateFiles(dir, Path.GetFileName(path) + ".*.tmp"))
        {
            try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Keeps an unreadable file as "*.corrupt" (one copy, overwritten) so the next save does not destroy
    /// what the user had, and logs a warning.
    /// </summary>
    public static void SetAside(string path, string what, string reason)
    {
        lock (LockFor(path))
        {
            try
            {
                if (File.Exists(path)) File.Move(path, path + ".corrupt", overwrite: true);
                AppLog.Warn($"{what} is unreadable ({reason}); kept as {Path.GetFileName(path)}.corrupt, using defaults.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn($"{what} is unreadable ({reason}) and could not be set aside ({ex.GetType().Name}); using defaults.");
            }
        }
    }
}

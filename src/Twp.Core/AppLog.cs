using System.Text.RegularExpressions;

namespace Twp.Core;

/// <summary>Minimal file log. Never pass secrets here; phone-like numbers are masked as a safety net.</summary>
public static partial class AppLog
{
    private static readonly Lock Gate = new();
    private static string? _file;
    // 0.3.5 (owner): up to 50 MB in all — the current file and the previous one, 25 MB each (a dev build logs every tap).
    private const long MaxBytes = 25L * 1024 * 1024;

    public static void Init(string logDir)
    {
        Directory.CreateDirectory(logDir);
        _file = Path.Combine(logDir, "laterna.log");
    }

    /// <summary>
    /// 0.3.5 (owner, 02.12): how much the log keeps follows the build — a dev build everything (every tap, the library's
    /// connection events, the tour's cards), a beta / rc the app's events, a stable one only what is needed (the start
    /// line) and the warnings and errors.
    /// </summary>
    public static LogDetail Detail { get; set; } = LogDetail.Beta;

    /// <summary>The detail for a version: "-dev" → Dev, any other pre-release ("-beta", "-rc") → Beta, else Stable.</summary>
    public static LogDetail DetailFor(string version)
    {
        var v = version.Split('+')[0];
        return v.Contains("-dev", StringComparison.OrdinalIgnoreCase) ? LogDetail.Dev : v.Contains('-') ? LogDetail.Beta : LogDetail.Stable;
    }

    /// <summary>Dev builds: the detail (taps, the library's info lines) is wanted.</summary>
    public static bool Verbose => Detail == LogDetail.Dev;

    /// <summary>An app event (not in a stable build's log).</summary>
    public static void Info(string message) { if (Detail >= LogDetail.Beta) Write("INFO", message); }

    /// <summary>A line every build keeps (the start, the version).</summary>
    public static void Key(string message) => Write("INFO", message);

    /// <summary>Dev builds only: taps, the tour's cards, the library's info.</summary>
    public static void Debug(string message) { if (Detail == LogDetail.Dev) Write("DEBUG", message); }

    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    // Digit runs with phone separators; masked only when they hold 10+ digits (keeps versions like 10.0.19045.0).
    [GeneratedRegex(@"\+?\(?\d[\d \-().]{6,}\d")]
    private static partial Regex PhoneLike();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}(?:[ T]\d{2})?$")]
    private static partial Regex IsoDate();

    // QR login links (tg://login?token=...) and any token= parameter.
    [GeneratedRegex(@"(?<k>token=)[^\s&""']+", RegexOptions.IgnoreCase)]
    private static partial Regex LoginToken();

    // 32 hex chars: the shape of an api_hash.
    [GeneratedRegex(@"(?<![0-9A-Fa-f])[0-9A-Fa-f]{32}(?![0-9A-Fa-f])")]
    private static partial Regex HexKey();

    private static readonly string UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    internal static string Redact(string message)
    {
        var s = message;
        // Paths contain the Windows user name; logs may end up in public bug reports.
        if (UserProfile.Length > 3) s = s.Replace(UserProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        s = LoginToken().Replace(s, "${k}[***]");
        s = HexKey().Replace(s, "[***]");
        return PhoneLike().Replace(s, m =>
            m.Value.Count(char.IsAsciiDigit) >= 10 && !IsoDate().IsMatch(m.Value) ? "[***]" : m.Value);
    }

    /// <summary>
    /// rc.10 "Save log": the previous file then the current one, as one text (both already redacted when written). Empty
    /// when there is no log yet.
    /// </summary>
    public static string Snapshot()
    {
        var file = _file;
        if (file is null) return "";
        lock (Gate)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var f in new[] { file + ".1", file })
            {
                try { if (File.Exists(f)) sb.Append(File.ReadAllText(f)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// 0.3.5: "Save log" for files up to 50 MB — the previous file then the current one, streamed into
    /// <paramref name="target"/> (never one string in memory). The files are opened under the gate and read after it, up
    /// to their length then: logging goes on meanwhile, a rotation does not cut the copy.
    /// </summary>
    public static async Task CopyToAsync(Stream target, CancellationToken ct = default)
    {
        var file = _file;
        if (file is null) return;
        var open = new List<(FileStream Stream, long Length)>();
        try
        {
            lock (Gate)
                foreach (var f in new[] { file + ".1", file })
                {
                    try
                    {
                        if (!File.Exists(f)) continue;
                        var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        open.Add((fs, fs.Length));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            var buffer = new byte[81920];
            foreach (var (fs, length) in open)
            {
                var left = length;
                while (left > 0)
                {
                    var n = await fs.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), ct);
                    if (n <= 0) break;
                    await target.WriteAsync(buffer.AsMemory(0, n), ct);
                    left -= n;
                }
            }
        }
        finally
        {
            foreach (var (fs, _) in open) await fs.DisposeAsync();
        }
    }

    private static void Write(string level, string message)
    {
        var file = _file;
        if (file is null) return;
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {level} {Redact(message)}{Environment.NewLine}";
        lock (Gate)
        {
            try
            {
                var fi = new FileInfo(file);
                if (fi.Exists && fi.Length > MaxBytes) File.Move(file, file + ".1", overwrite: true);
                File.AppendAllText(file, line);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

/// <summary>0.3.5: how much the log keeps (<see cref="AppLog.Detail"/>).</summary>
public enum LogDetail { Stable, Beta, Dev }

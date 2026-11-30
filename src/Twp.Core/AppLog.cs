using System.Text.RegularExpressions;

namespace Twp.Core;

/// <summary>Minimal file log. Never pass secrets here; phone-like numbers are masked as a safety net.</summary>
public static partial class AppLog
{
    private static readonly Lock Gate = new();
    private static string? _file;
    private const long MaxBytes = 2 * 1024 * 1024;

    public static void Init(string logDir)
    {
        Directory.CreateDirectory(logDir);
        _file = Path.Combine(logDir, "laterna.log");
    }

    public static void Info(string message) => Write("INFO", message);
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

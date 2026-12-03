using System.Text;
using System.Text.Json;
using Twp.Core.Abstractions;

namespace Twp.Core.Settings;

/// <summary>
/// settings.json — plain JSON, no secrets. One instance per file in the app (the engine owns it);
/// writes are serialized per path anyway.
/// </summary>
public sealed class SettingsStore(string path)
{
    public const long MaxBytes = 64 * 1024;

    /// <summary>Never throws: a missing, damaged or out-of-range file gives (partly) default settings and a WARN.</summary>
    public TwpSettings Load()
    {
        JsonFile.CleanStaleTemps(path);
        try
        {
            var bytes = JsonFile.ReadLimited(path, MaxBytes, "Settings file");
            if (bytes is null) return new TwpSettings();
            var s = JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.TwpSettings);
            if (s is null)
            {
                JsonFile.SetAside(path, "Settings file", "empty");
                return new TwpSettings();
            }
            s = WithDefaultsForMissing(s, bytes);
            var repaired = s.Repair(out var fixedFields);
            if (fixedFields.Count > 0) AppLog.Warn($"Settings: invalid {string.Join(", ", fixedFields)} replaced with defaults.");
            return repaired;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            JsonFile.SetAside(path, "Settings file", ex.GetType().Name);
            return new TwpSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Settings file cannot be read ({ex.GetType().Name}); using defaults.");
            return new TwpSettings();
        }
    }

    /// <summary>
    /// The source-generated reader gives a field that is missing from the file the type's zero value (false, 0), not the
    /// default of <see cref="TwpSettings"/>: a file from an older version (or written by hand) would switch the update check
    /// off or read an orientation as Unknown. Every field the file does not name takes its default here.
    /// </summary>
    private static TwpSettings WithDefaultsForMissing(TwpSettings s, byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return s;
        var named = doc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal); // as the reader: names are case-sensitive
        var d = new TwpSettings();
        // Stage 4: no channel at all (neither "channel" nor "channels") = the channels of a new installation.
        if (!named.Contains("channel") && !named.Contains("channels"))
        {
            var fresh = TwpSettings.ForNewInstall();
            s = s with { Channel = fresh.Channel, Channels = fresh.Channels };
            named.Add("channel");
            named.Add("channels");
        }
        return s with
        {
            Channel = named.Contains("channel") ? s.Channel : d.Channel,
            // Missing in a 0.1.0 file: that file's own channel, not the defaults of a new installation.
            Channels = named.Contains("channels") ? s.Channels : null,
            Mode = named.Contains("mode") ? s.Mode : d.Mode,
            LatestCount = named.Contains("latestCount") ? s.LatestCount : d.LatestCount,
            Keywords = named.Contains("keywords") ? s.Keywords : d.Keywords,
            // "desktopOnly" (0.1.0 – rc.2) is not read: a file without orientations takes the platform default (I8 Ф11).
            LatestOrientation = named.Contains("latestOrientation") ? s.LatestOrientation : d.LatestOrientation,
            KeywordOrientation = named.Contains("keywordOrientation") ? s.KeywordOrientation : d.KeywordOrientation,
            IntervalMinutes = named.Contains("intervalMinutes") ? s.IntervalMinutes : d.IntervalMinutes,
            CacheLimitGb = named.Contains("cacheLimitGb") ? s.CacheLimitGb : d.CacheLimitGb,
            Language = named.Contains("language") ? s.Language : d.Language,
            Fit = named.Contains("fit") ? s.Fit : d.Fit,
            Target = named.Contains("target") ? s.Target : d.Target,
            Sources = named.Contains("sources") ? s.Sources : null,
            SyncNetwork = named.Contains("syncNetwork") ? s.SyncNetwork : d.SyncNetwork,
            SyncHours = named.Contains("syncHours") ? s.SyncHours : d.SyncHours,
            Theme = named.Contains("theme") ? s.Theme : d.Theme,
            AutoUpdate = named.Contains("autoUpdate") ? s.AutoUpdate : d.AutoUpdate,
            NotifyNew = named.Contains("notifyNew") ? s.NotifyNew : d.NotifyNew,
            NotifyUpdates = named.Contains("notifyUpdates") ? s.NotifyUpdates : d.NotifyUpdates,
            KeepAlive = named.Contains("keepAlive") && s.KeepAlive, // 0.3.6: missing — off
        };
    }

    /// <summary>
    /// The app's start: like <see cref="Load"/>, but with no file (a new installation, or a damaged one just set aside)
    /// the settings of a new installation (<see cref="TwpSettings.ForNewInstall"/>) are written and returned.
    /// </summary>
    public TwpSettings LoadOrCreate()
    {
        var settings = Load();
        if (File.Exists(path) || SettingsValidator.Validate(TwpSettings.ForNewInstall()).Valid is not { } fresh) return settings;
        try { Save(fresh.Settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Default settings not saved ({ex.GetType().Name})."); }
        return fresh.Settings;
    }

    public void Save(TwpSettings settings) =>
        JsonFile.WriteAtomic(path, JsonSerializer.SerializeToUtf8Bytes(settings, CoreJsonContext.Default.TwpSettings));
}

/// <summary>
/// keys.dat — custom API keys, encrypted like the session (DPAPI on Windows). The plaintext starts with a
/// marker, so another protected file (e.g. the session) put in its place is never taken for keys.
/// </summary>
public sealed class ApiKeyStore(string path, ISecretProtector protector)
{
    private const string Marker = "Laterna-KEYS-1";
    private const long MaxBytes = 4 * 1024;

    /// <summary>
    /// True after <see cref="Load"/> found a keys file it could not use (locked, other user, damaged). The caller
    /// must then not fall back to the built-in keys silently: a session made with own keys would be lost.
    /// </summary>
    public bool LastLoadFailed { get; private set; }

    public CustomApiKeys Load()
    {
        LastLoadFailed = false;
        try
        {
            var exists = File.Exists(path);
            var bytes = JsonFile.ReadLimited(path, MaxBytes, "Custom API keys");
            if (bytes is null)
            {
                LastLoadFailed = exists; // there was a file (too large, set aside): not "no own keys"
                return CustomApiKeys.None;
            }
            var parts = Encoding.UTF8.GetString(protector.Unprotect(bytes)).Split('\n');
            if (parts.Length == 3 && parts[0] == Marker)
            {
                var keys = new CustomApiKeys(parts[1], parts[2]);
                if (!keys.IsEmpty && SettingsValidator.ValidateApiKeys(keys).Count == 0) return keys;
            }
            AppLog.Warn("Custom API keys are invalid.");
            LastLoadFailed = true;
            return CustomApiKeys.None;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Custom API keys are unreadable ({ex.GetType().Name}).");
            LastLoadFailed = true;
            return CustomApiKeys.None;
        }
    }

    /// <summary>Saves keys; empty keys delete the file (back to built-in keys).</summary>
    public void Save(CustomApiKeys keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.ApiId is null || keys.ApiHash is null || SettingsValidator.ValidateApiKeys(keys).Count > 0)
            throw new ArgumentException("Invalid API keys; validate them before saving.", nameof(keys));
        if (keys.IsEmpty)
        {
            lock (JsonFile.LockFor(path))
                if (File.Exists(path)) File.Delete(path);
            return;
        }
        var plain = Encoding.UTF8.GetBytes($"{Marker}\n{keys.ApiId.Trim()}\n{keys.ApiHash.Trim()}");
        JsonFile.WriteAtomic(path, protector.Protect(plain));
    }
}

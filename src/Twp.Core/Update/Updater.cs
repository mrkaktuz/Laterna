using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.Core.Update;

public enum UpdateState
{
    /// <summary>"Update automatically" is off: no requests.</summary>
    Off,
    /// <summary>A test build (or one without the built-in keys): no requests.</summary>
    Test,
    /// <summary>Not checked yet (or the last result is unknown).</summary>
    Idle,
    Checking,
    Latest,
    Downloading,
    /// <summary>A newer version is downloaded and verified: it is installed on the next start.</summary>
    Ready,
    /// <summary>The check, the download or the installation failed. Tried again later.</summary>
    Error,
    /// <summary>A phone (stage 3, I5): a newer version is on the releases page; nothing is downloaded.</summary>
    Available,
}

public sealed record UpdateStatus(UpdateState State, string? Version = null);

/// <summary>A downloaded, verified new version waiting for the next start.</summary>
/// <param name="Files">Files shipped next to the exe (LICENSE.txt, THIRD-PARTY-NOTICES.txt): name → staged path.</param>
public sealed record ReadyUpdate(SemVer Version, string ExePath, string ExeSha256, IReadOnlyDictionary<string, string> Files);

public sealed class ReadyFile
{
    public string? Version { get; set; }
    public string? Sha256 { get; set; }
    /// <summary>The other files of the release zip that go next to the exe: name → SHA-256.</summary>
    public Dictionary<string, string>? Files { get; set; }
}

public sealed class UpdateStateFile
{
    /// <summary>The last check that got an answer.</summary>
    public DateTimeOffset? LastCheck { get; set; }
    /// <summary>"latest" when that check found nothing newer (About shows it after a restart).</summary>
    public string? LastResult { get; set; }
    /// <summary>The version being installed and how many starts tried it (a version that never comes up stops after two).</summary>
    public string? InstallVersion { get; set; }
    public int InstallAttempts { get; set; }
    /// <summary>A version that could not be installed: not downloaded or installed again (a newer release is).</summary>
    public string? FailedVersion { get; set; }
    /// <summary>A phone: the newer version the last check found ("available"; shown again after a restart).</summary>
    public string? AvailableVersion { get; set; }
    /// <summary>A phone: the version whose banner was hidden with × (until a newer one, HANDOFF 14j).</summary>
    public string? DismissedVersion { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReadyFile))]
[JsonSerializable(typeof(UpdateStateFile))]
internal sealed partial class UpdaterJsonContext : JsonSerializerContext;

/// <summary>
/// Stage 2 self-update (no installer): every 3 hours (stage 4; was once a day) asks the feed for a newer release of the same kind (a stable
/// build only stable ones, an rc also pre-releases), downloads <c>Laterna-&lt;version&gt;-&lt;platform&gt;.zip</c> and its
/// <c>.sha256</c> into <c>update\</c>, checks the hash, takes <c>Laterna.exe</c> (and the license and notices files) out of
/// it and marks it ready. The head project puts it in place on the next start. Never a lower or the same version;
/// nothing at all for test builds or when switched off. Failures are WARN (no dialogs): a failed check is tried again
/// after <see cref="RetryAfterError"/>, a successful one after <see cref="CheckInterval"/>.
/// </summary>
public sealed class Updater
{
    /// <summary>Stage 4: every 3 hours (was once a day).</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(3);
    public static readonly TimeSpan RetryAfterError = TimeSpan.FromHours(1);
    public const long MaxZipBytes = 250L * 1024 * 1024;
    public const long MaxExeBytes = 400L * 1024 * 1024;
    public const long MaxShaBytes = 1024;
    public const long MaxTextBytes = 4L * 1024 * 1024;
    public const string ExeName = "Laterna.exe";

    /// <summary>Files of the release zip besides the exe that are put next to it too (license terms of that build, LICENSE §13).</summary>
    public static readonly IReadOnlyList<string> ExtraFiles = ["LICENSE.txt", "THIRD-PARTY-NOTICES.txt"];

    private readonly bool _downloads;
    private readonly string _dir;
    private readonly SemVer _current;
    private readonly string _platform;
    private readonly IReleaseFeed _feed;
    private readonly IClock _clock;
    private readonly bool _testBuild;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _lock = new();
    private UpdateStatus _status;
    private bool _enabled;
    private CancellationTokenSource? _running;
    // Kept in memory too: a state file that cannot be written must not turn every tick into a request.
    private DateTimeOffset? _lastCheck, _lastAttempt;
    private (string Path, long Length, DateTime Written, ReadyUpdate Update)? _readyCache;

    /// <param name="testBuild">A test build: no requests ever (<see cref="IsTestBuild"/>).</param>
    /// <param name="downloads">
    /// False on a phone (stage 3, I5): a newer release is only reported (<see cref="UpdateState.Available"/>), never
    /// downloaded or installed; the person opens its page in the browser.
    /// </param>
    public Updater(string updateDir, SemVer current, string platform, IReleaseFeed feed, bool enabled, bool testBuild, IClock? clock = null,
        bool downloads = true)
    {
        _downloads = downloads;
        _dir = Path.GetFullPath(updateDir);
        _current = current;
        _platform = platform;
        _feed = feed;
        _clock = clock ?? SystemClock.Instance;
        _testBuild = testBuild;
        _enabled = enabled;
        var state = ReadState();
        _lastCheck = state.LastCheck;
        _dismissed = state.DismissedVersion;
        _status = testBuild ? new(UpdateState.Test) : !enabled ? new(UpdateState.Off)
            : !downloads ? PhoneStatus(state)
            : Ready() is { } r ? new(UpdateState.Ready, r.Version.ToString())
            : state.FailedVersion is not null && SemVer.TryParse(state.FailedVersion, out var failed) && failed > current ? new(UpdateState.Error)
            : state.LastResult == "latest" ? new(UpdateState.Latest) : new(UpdateState.Idle);
    }

    /// <summary>
    /// A build that must not look for updates: a CI test build (<c>-test.</c> in its version) or one without the built-in
    /// API keys (the "nokeys" artifact, local builds).
    /// </summary>
    public static bool IsTestBuild(string version, bool hasBuiltInKeys) =>
        !hasBuiltInKeys || version.Contains("-test.", StringComparison.OrdinalIgnoreCase) || !SemVer.TryParse(version, out _);

    public event Action<UpdateStatus>? Changed;

    public UpdateStatus Status { get { lock (_lock) return _status; } }

    /// <summary>
    /// "Update automatically". Switched off: a running check or download stops at once and a downloaded version is
    /// removed (nothing is installed while it is off).
    /// </summary>
    public bool Enabled
    {
        get { lock (_lock) return _enabled; }
        set
        {
            CancellationTokenSource? running;
            lock (_lock)
            {
                if (_enabled == value) return;
                _enabled = value;
                running = value ? null : _running;
            }
            if (_testBuild) return;
            if (!value)
            {
                try { running?.Cancel(); } catch (ObjectDisposedException) { }
                Set(new(UpdateState.Off));
                _ = Task.Run(Forget); // file work off the caller's thread
            }
            else Set(_downloads ? new(UpdateState.Idle) : PhoneStatus(ReadState())); // a phone: "available" again at once
        }
    }

    private string StateFile => Path.Combine(_dir, "update.json");
    private string ReadyMark => Path.Combine(_dir, "ready.json");
    private string StagedExe(SemVer v) => Path.Combine(_dir, $"Laterna-{v}.exe");
    private string StagedFile(SemVer v, string name) => Path.Combine(_dir, $"Laterna-{v}.{name}");

    private void Set(UpdateStatus status)
    {
        lock (_lock) _status = status;
        Changed?.Invoke(status);
    }

    /// <summary>The installation from the tray failed (logged by the head): the state says so instead of staying "ready".</summary>
    public void ReportInstallFailed() => Set(new(UpdateState.Error));

    /// <summary>
    /// Checks when <see cref="CheckInterval"/> has passed since the last check that got an answer (an hour after a failed one). Offline:
    /// nothing. A time in the future counts as due.
    /// </summary>
    public async Task CheckIfDueAsync(bool online, CancellationToken ct = default)
    {
        if (!online || _testBuild || !Enabled) return;
        var now = _clock.UtcNow;
        DateTimeOffset? last, attempt;
        lock (_lock) { last = _lastCheck; attempt = _lastAttempt; }
        if (last is { } l && l <= now && now - l < CheckInterval) return;
        if (attempt is { } a && a <= now && now - a < RetryAfterError) return;
        await CheckNowAsync(ct).ConfigureAwait(false);
    }

    /// <summary>One check (and download, when there is something newer). Never throws except on the caller's cancellation.</summary>
    public async Task CheckNowAsync(CancellationToken ct = default)
    {
        if (_testBuild || !Enabled) return;
        if (!await _gate.WaitAsync(0, ct).ConfigureAwait(false)) return; // one at a time
        using var run = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_lock)
        {
            if (!_enabled) { _gate.Release(); return; }
            _running = run;
            _lastAttempt = _clock.UtcNow;
        }
        try
        {
            // A phone keeps showing "available" while it checks again (the banner does not blink away every day).
            if (_downloads || Status.State != UpdateState.Available) Set(new(UpdateState.Checking));
            var releases = await _feed.GetReleasesAsync(run.Token).ConfigureAwait(false);
            var pick = Pick(_current, releases, _platform);
            if (!_downloads)
            {
                // A phone: only say so (nothing is downloaded, I5.2).
                Remember(pick is null ? "latest" : "available", pick?.Version.ToString());
                Set(pick is null ? new(UpdateState.Latest) : new(UpdateState.Available, pick.Version.ToString()));
                return;
            }
            if (pick is not null && ReadState().FailedVersion == pick.Version.ToString())
            {
                // It could not be installed here before: wait for a newer release instead of trying it every day.
                AppLog.Warn($"Update {pick.Version} failed to install earlier; waiting for a newer release.");
                Remember(null);
                Set(new(UpdateState.Error));
                return;
            }
            if (pick is null)
            {
                Remember("latest");
                CleanStale();
                Set(new(UpdateState.Latest));
                return;
            }
            if (Ready() is { } ready && ready.Version.CompareTo(pick.Version) >= 0)
            {
                Remember(null);
                Set(new(UpdateState.Ready, ready.Version.ToString()));
                return;
            }
            Set(new(UpdateState.Downloading, pick.Version.ToString()));
            await DownloadAsync(pick, run.Token).ConfigureAwait(false);
            Remember(null);
            if (!Enabled) { Forget(); return; } // switched off while it was downloading
            AppLog.Info($"Update {pick.Version} downloaded and verified; it is installed on the next start.");
            Set(new(UpdateState.Ready, pick.Version.ToString()));
        }
        catch (OperationCanceledException) when (run.IsCancellationRequested)
        {
            Set(!Enabled ? new(UpdateState.Off) : _downloads ? new(UpdateState.Idle) : PhoneStatus(ReadState()));
            if (ct.IsCancellationRequested) throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Network, GitHub, a file that failed its checks: WARN only, tried again after RetryAfterError.
            AppLog.Warn($"Update check failed ({ex.GetType().Name}: {ex.Message}).");
            // A phone: a failed check does not take back a version it already found (tried again in an hour).
            Set(!_downloads && PhoneStatus(ReadState()) is { State: UpdateState.Available } still ? still : new(UpdateState.Error));
        }
        finally
        {
            lock (_lock) _running = null;
            _gate.Release();
        }
    }

    /// <summary>A check that got an answer: the time (and "latest") in memory and, if it can be written, in update.json.</summary>
    private void Remember(string? result, string? available = null)
    {
        var now = _clock.UtcNow;
        lock (_lock) _lastCheck = now;
        lock (_stateGate)
        {
            var state = ReadState();
            state.LastCheck = now;
            state.LastResult = result;
            state.AvailableVersion = available;
            WriteState(state);
        }
    }

    /// <summary>A phone's status from update.json: the version a check found if it is newer than this one.</summary>
    private UpdateStatus PhoneStatus(UpdateStateFile state) =>
        state.LastResult == "available" && SemVer.TryParse(state.AvailableVersion ?? "", out var seen) && seen > _current
            ? new(UpdateState.Available, seen.ToString())
            : state.LastResult == "latest" ? new(UpdateState.Latest) : new(UpdateState.Idle);

    private readonly Lock _stateGate = new();
    private string? _dismissed;

    /// <summary>
    /// A phone: the banner of this version was hidden (× on 14j): not shown again until a newer version. Kept in memory
    /// at once (a full disk does not bring it back) and in update.json for the next start.
    /// </summary>
    public void Dismiss(string version)
    {
        lock (_lock) _dismissed = version;
        lock (_stateGate)
        {
            var state = ReadState();
            state.DismissedVersion = version;
            WriteState(state);
        }
        Changed?.Invoke(Status);
    }

    /// <summary>The banner is shown: a newer version is available and its banner was not hidden (no file read).</summary>
    public bool BannerWanted
    {
        get
        {
            lock (_lock) return _status is { State: UpdateState.Available, Version: { } v } && _dismissed != v;
        }
    }

    /// <summary>The release's page on GitHub (the browser opens it; the app downloads nothing on a phone).</summary>
    public static Uri ReleasePage(string version) => new($"https://github.com/{GitHubReleaseFeed.Repository}/releases/tag/v{version}");

    /// <summary>
    /// A start is about to install <paramref name="version"/>: counts it. More than <see cref="MaxInstallAttempts"/> for
    /// the same version means it never came up (it crashes, or cannot put itself in place): then it is given up.
    /// </summary>
    public bool BeginInstall(SemVer version)
    {
        var state = ReadState();
        state.InstallAttempts = state.InstallVersion == version.ToString() ? state.InstallAttempts + 1 : 1;
        state.InstallVersion = version.ToString();
        // Not counted = not limited: then no hand-over at all (better the current version than a possible loop).
        if (!WriteState(state)) return false;
        if (state.InstallAttempts <= MaxInstallAttempts) return true;
        InstallFailed(version);
        return false;
    }

    public const int MaxInstallAttempts = 2;

    /// <summary>The version could not be installed: forgotten, remembered as failed (a newer release is tried), "Error".</summary>
    public void InstallFailed(SemVer version)
    {
        AppLog.Warn($"Update {version} could not be installed; the current version stays. A newer release will be tried.");
        var state = ReadState();
        state.FailedVersion = version.ToString();
        state.InstallVersion = null;
        state.InstallAttempts = 0;
        WriteState(state);
        Forget();
        Set(new(UpdateState.Error));
    }

    /// <summary>The running version came up fine: an install of it (or of an older one) is done; leftovers go.</summary>
    public void InstallSucceeded()
    {
        // Not while a check or download runs (it may be unpacking a new staged exe right now).
        if (!_gate.Wait(0)) return;
        try { InstallSucceededLocked(); }
        finally { _gate.Release(); }
    }

    private void InstallSucceededLocked()
    {
        var state = ReadState();
        if (state.InstallVersion is { } v && SemVer.TryParse(v, out var installing) && installing > _current) return; // not this one
        if (state.InstallVersion is null && state.InstallAttempts == 0) { CleanStale(); return; }
        state.InstallVersion = null;
        state.InstallAttempts = 0;
        WriteState(state);
        CleanStale();
    }

    /// <summary>
    /// The newest release above <paramref name="current"/> of the same kind (stable sees stable only) that has this
    /// platform's zip and its checksum (a release still uploading, or one for another platform, is skipped).
    /// </summary>
    public static ReleaseInfo? Pick(SemVer current, IEnumerable<ReleaseInfo> releases, string platform) =>
        releases.Where(r => r.Version > current && (current.IsPrerelease || !r.Prerelease && !r.Version.IsPrerelease))
            .Where(r => r.Assets.Any(a => a.Name == AssetName(r.Version, platform)) && r.Assets.Any(a => a.Name == AssetName(r.Version, platform) + ".sha256"))
            .OrderByDescending(r => r.Version).FirstOrDefault();

    public static string ZipName(SemVer version, string platform) => $"Laterna-{version}-{platform}.zip";

    /// <summary>The release file of a platform: the zip on Windows, the APK on a phone ("android").</summary>
    public static string AssetName(SemVer version, string platform) =>
        platform == "android" ? $"Laterna-{version}-android.apk" : ZipName(version, platform);

    private async Task DownloadAsync(ReleaseInfo release, CancellationToken ct)
    {
        var zipName = ZipName(release.Version, _platform);
        var zip = release.Assets.First(a => a.Name == zipName);
        var sha = release.Assets.First(a => a.Name == zipName + ".sha256");
        Directory.CreateDirectory(_dir);
        CleanStale();

        // The expected hash: "<64 hex>  <file name>" (one line, as the release workflow writes it).
        using var shaBody = new MemoryStream();
        await _feed.DownloadAsync(sha, shaBody, MaxShaBytes, ct).ConfigureAwait(false);
        var expected = ParseSha256(System.Text.Encoding.ASCII.GetString(shaBody.ToArray()), zipName)
            ?? throw new UpdateFeedException($"{sha.Name} has an unexpected format.");

        var zipPart = Path.Combine(_dir, $"Laterna-{release.Version}.zip.{Guid.NewGuid():N}.part");
        var parts = new List<string> { zipPart };
        try
        {
            await using (var fs = new FileStream(zipPart, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await _feed.DownloadAsync(zip, fs, MaxZipBytes, ct).ConfigureAwait(false);
            var actual = await HashFileAsync(zipPart, ct).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(expected)))
                throw new UpdateFeedException($"{zipName} does not match its SHA-256; not installed.");

            // Only known names at the top of the archive (no paths); real sizes are limited while unpacking.
            var mark = new ReadyFile { Version = release.Version.ToString(), Files = [] };
            using (var archive = ZipFile.OpenRead(zipPart))
            {
                var exeEntry = archive.Entries.SingleOrDefault(e => e.FullName == ExeName) ?? throw new UpdateFeedException($"{zipName} has no {ExeName}.");
                var exePart = Path.Combine(_dir, $"Laterna-{release.Version}.exe.{Guid.NewGuid():N}.part");
                parts.Add(exePart);
                mark.Sha256 = await UnpackAsync(exeEntry, exePart, MaxExeBytes, ct).ConfigureAwait(false);
                var unpacked = new List<(string Part, string Name)> { (exePart, ExeName) };
                foreach (var name in ExtraFiles)
                {
                    if (archive.Entries.SingleOrDefault(e => e.FullName == name) is not { } entry) continue; // older zips: kept as they are
                    var part = Path.Combine(_dir, $"Laterna-{release.Version}.{name}.{Guid.NewGuid():N}.part");
                    parts.Add(part);
                    mark.Files[name] = await UnpackAsync(entry, part, MaxTextBytes, ct).ConfigureAwait(false);
                    unpacked.Add((part, name));
                }
                foreach (var (part, name) in unpacked)
                    File.Move(part, name == ExeName ? StagedExe(release.Version) : StagedFile(release.Version, name), overwrite: true);
            }
            JsonFile.WriteAtomic(ReadyMark, JsonSerializer.SerializeToUtf8Bytes(mark, UpdaterJsonContext.Default.ReadyFile));
        }
        finally
        {
            foreach (var p in parts) TryDelete(p);
        }
    }

    private static async Task<string> UnpackAsync(ZipArchiveEntry entry, string path, long max, CancellationToken ct)
    {
        if (entry.Length is <= 0 || entry.Length > max) throw new UpdateFeedException($"{entry.FullName} has an unexpected size.");
        await using var input = entry.Open();
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > max) throw new UpdateFeedException($"{entry.FullName} is larger than allowed.");
            sha.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
        await output.FlushAsync(ct).ConfigureAwait(false);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>The 64-hex hash of <paramref name="fileName"/> from a .sha256 file, or null.</summary>
    public static string? ParseSha256(string text, string fileName)
    {
        var line = text.Trim().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (line.Length != 1) return null;
        var parts = line[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || parts[1].TrimStart('*') != fileName) return null;
        var hash = parts[0].ToLowerInvariant();
        return hash.Length == 64 && hash.All(char.IsAsciiHexDigit) ? hash : null;
    }

    /// <summary>
    /// The verified new version, or null: ready.json names a version above the running one and the staged exe still
    /// has the hash recorded when it was unpacked (checked once per file state, then remembered). A staged extra file
    /// that changed is left out (WARN); the exe alone is still installed.
    /// </summary>
    public ReadyUpdate? Ready() => Staged(v => v > _current);

    /// <summary>
    /// The staged version when it is exactly <paramref name="version"/> (the downloaded exe, started from update\ to put
    /// itself in place, checks that it is the one ready.json describes).
    /// </summary>
    public ReadyUpdate? StagedAs(SemVer version) => Staged(v => v.CompareTo(version) == 0 && v.ToString() == version.ToString());

    private ReadyUpdate? Staged(Func<SemVer, bool> accept)
    {
        try
        {
            var bytes = JsonFile.ReadLimited(ReadyMark, 16 * 1024, "Update mark");
            if (bytes is null) return null;
            var mark = JsonSerializer.Deserialize(bytes, UpdaterJsonContext.Default.ReadyFile);
            if (mark is null || !SemVer.TryParse(mark.Version, out var version) || !accept(version) || mark.Sha256 is not { Length: 64 }) return null;
            var exe = StagedExe(version);
            var fi = new FileInfo(exe);
            if (!fi.Exists || IsLink(fi)) return null;
            lock (_lock)
                if (_readyCache is { } c && c.Path == exe && c.Length == fi.Length && c.Written == fi.LastWriteTimeUtc && c.Update.ExeSha256 == mark.Sha256)
                    return c.Update;
            if (Hash(exe) != mark.Sha256) { AppLog.Warn("The downloaded update changed on disk; it is not installed."); return null; }
            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (name, hash) in mark.Files ?? [])
            {
                if (!ExtraFiles.Contains(name)) continue;
                var path = StagedFile(version, name);
                var f = new FileInfo(path);
                if (f.Exists && !IsLink(f) && f.Length <= MaxTextBytes && Hash(path) == hash) files[name] = path;
                else AppLog.Warn($"The downloaded {name} changed on disk; it is not installed.");
            }
            var update = new ReadyUpdate(version, exe, mark.Sha256, files);
            lock (_lock) _readyCache = (exe, fi.Length, fi.LastWriteTimeUtc, update);
            return update;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException)
        {
            AppLog.Warn($"Update mark cannot be read ({ex.GetType().Name}).");
            return null;
        }
    }

    /// <summary>Removes part files and staged versions that are not the ready one. Only own top-level files.</summary>
    public void CleanStale()
    {
        if (!Directory.Exists(_dir)) return;
        var ready = Ready();
        var keep = ready is null ? [] : ready.Files.Values.Append(ready.ExePath).ToHashSet(StringComparer.Ordinal);
        foreach (var f in new DirectoryInfo(_dir).EnumerateFiles("Laterna-*", SearchOption.TopDirectoryOnly))
        {
            if (IsLink(f) || keep.Contains(f.FullName)) continue;
            TryDelete(f.FullName);
        }
        if (ready is null) TryDelete(ReadyMark);
    }

    /// <summary>After the new version was put in place, or when updates were switched off: forget the staged copy.</summary>
    public void Forget()
    {
        TryDelete(ReadyMark);
        lock (_lock) _readyCache = null;
        CleanStale();
    }

    private UpdateStateFile ReadState()
    {
        try
        {
            var bytes = JsonFile.ReadLimited(StateFile, 4096, "Update state");
            return bytes is null ? new() : JsonSerializer.Deserialize(bytes, UpdaterJsonContext.Default.UpdateStateFile) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException)
        {
            return new();
        }
    }

    private bool WriteState(UpdateStateFile state)
    {
        try
        {
            Directory.CreateDirectory(_dir);
            JsonFile.WriteAtomic(StateFile, JsonSerializer.SerializeToUtf8Bytes(state, UpdaterJsonContext.Default.UpdateStateFile));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Update state not saved ({ex.GetType().Name}).");
            return false;
        }
    }

    private static bool IsLink(FileInfo f) => f.LinkTarget is not null || f.Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static string Hash(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }

    private static async Task<string> HashFileAsync(string path, CancellationToken ct)
    {
        await using var s = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(s, ct).ConfigureAwait(false));
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

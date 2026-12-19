using System.Text.Json;
using Avalonia.Threading;
using Twp.Core;
using Twp.Core.Engine;

namespace Twp.App;

/// <summary>
/// Windows 0.4.1: the cache moved to another folder — one move at a time, it goes on with the window closed
/// (the tray says so); the settings page and the toasts follow <see cref="CacheMoveChanged"/>.
/// </summary>
public sealed partial class AppController
{
    private CancellationTokenSource? _cacheMoveStop;

    /// <summary>The move's stage now (null — none running).</summary>
    public CacheMoveStage? CacheMoving { get; private set; }

    public (long Done, long Total) CacheMoveDone { get; private set; }

    /// <summary>
    /// What is said under the folder's row after a move: "fail", "failSpace" (with the drive) or "oldLeft" (with the old
    /// folder); null — nothing.
    /// </summary>
    public (string Kind, string Arg)? CacheMoveProblem { get; private set; }

    /// <summary>The stage, the progress or the problem changed (on the UI thread).</summary>
    public event Action? CacheMoveChanged;

    /// <summary>A move ended: the result and the new drive ("D:").</summary>
    public event Action<CacheMoveResult, string>? CacheMoveEnded;

    /// <summary>The cache is in a chosen folder whose drive is not there now.</summary>
    public bool CacheGone => _host.Paths.CacheMoved && Engine.Cache.Gone;

    /// <summary>The drive of a folder as the person knows it ("D:").</summary>
    public static string DiskOf(string path)
    {
        try { return (Path.GetPathRoot(Path.GetFullPath(path)) ?? "").TrimEnd('\\', '/'); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return ""; }
    }

    /// <summary>Tests: the free space of a folder's drive.</summary>
    internal Func<string, long?>? FreeOfForTests { get; set; }

    /// <summary>Whether the folder the person picked can take the cache (its own subfolder there), and where it would go.</summary>
    public (CacheMoveRefusal Refusal, string Target, long Need, long Free) CheckCacheFolder(string picked)
    {
        var target = CacheMover.TargetIn(picked);
        var (refusal, need, free) = CacheMover.Check(Engine.Cache.Dir, target, Engine.CacheBytes(), FreeOfForTests);
        return (refusal, target, need, free);
    }

    public void StopCacheMove() => _cacheMoveStop?.Cancel();

    public async Task<CacheMoveResult> MoveCacheAsync(string target)
    {
        if (CacheMoving is not null) return CacheMoveResult.Failed;
        var from = Engine.Cache;
        var marker = _host.Paths.CacheMoveFile;
        CacheMoveProblem = null;
        _cacheMoveStop = new CancellationTokenSource();
        Set(CacheMoveStage.Copying, 0, Engine.CacheBytes());
        try
        {
            File.WriteAllText(marker + ".tmp", JsonSerializer.Serialize(new Marker(from.Dir, target)));
            File.Move(marker + ".tmp", marker, overwrite: true); // whole or not at all
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Cache move marker not written ({ex.GetType().Name})."); }
        await Task.Run(() => from.Frozen = true); // no downloads or deletions while copying (waits for a clearing's end, off the UI)
        Engine.CancelSync(); // a sync running now ends; the next one finishes it (in the new folder)
        AppLog.Info("Cache move started.");
        CacheMoveResult result;
        try
        {
            var progress = new Progress<CacheMoveProgress>(p => Set(p.Stage, p.Done, p.Total));
            result = await Task.Run(() => CacheMover.MoveAsync(from, target, async to =>
            {
                _host.Paths.SetCacheDir(to);
                Engine.UseCacheFolder(to, _host.Paths.CacheMoved);
                if (_host.Screens is { } screens) await screens.PutAgainAsync("cache moved"); // before the old files go
            }, progress, _cacheMoveStop.Token));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Error("Cache move failed", ex);
            result = CacheMoveResult.Failed;
        }
        if (result is CacheMoveResult.Stopped or CacheMoveResult.Failed or CacheMoveResult.FailedSpace)
        {
            from.Frozen = false; // the cache stayed there
            await Task.Run(Engine.ForgetAfterMove);
        }
        try { File.Delete(marker); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _cacheMoveStop.Dispose();
        _cacheMoveStop = null;
        CacheMoveProblem = result switch
        {
            CacheMoveResult.Failed => ("fail", ""),
            CacheMoveResult.FailedSpace => ("failSpace", DiskOf(target)),
            CacheMoveResult.MovedOldLeft => ("oldLeft", from.Dir),
            _ => null,
        };
        CacheMoving = null;
        RaiseCacheMove();
        CacheMoveEnded?.Invoke(result, DiskOf(target));
        SyncSoon(); // the downloads go on (in the new folder)
        return result;
    }

    /// <summary>The note under the row is hidden (×).</summary>
    public void DismissCacheMoveProblem() { CacheMoveProblem = null; RaiseCacheMove(); }

    /// <summary>
    /// «Повернути типову теку» (the chosen drive is gone): the default folder again, nothing deleted on the gone drive;
    /// the pictures come again.
    /// </summary>
    public void ResetCacheFolder()
    {
        try { _host.Paths.SetCacheDir(null); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Cache folder not reset ({ex.GetType().Name})."); return; }
        Engine.UseCacheFolder(_host.Paths.CacheDir, external: false);
        CacheMoveProblem = null;
        RaiseCacheMove();
        SyncSoon();
    }

    private Avalonia.Threading.DispatcherTimer? _goneWatch;
    private bool _goneShown;

    /// <summary>Windows: the chosen folder's drive is looked at every 5 s — gone or back, the pages and the tray say so.</summary>
    internal void WatchCacheFolder()
    {
        _goneWatch = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _goneWatch.Tick += (_, _) =>
        {
            var gone = CacheGone;
            if (gone == _goneShown) return;
            _goneShown = gone;
            RaiseCacheMove();
        };
        _goneWatch.Start();
    }

    private void SyncSoon() => _ = Task.Run(async () =>
    {
        try { await Engine.SyncIfDueAsync(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Sync after the cache move not started ({ex.GetType().Name})."); }
    });

    /// <summary>
    /// At start: a move the process's end interrupted — before the switch, what was copied goes and the row says it
    /// failed; after it, the old files left are deleted now.
    /// </summary>
    internal void FinishInterruptedCacheMove()
    {
        var marker = _host.Paths.CacheMoveFile;
        if (!File.Exists(marker)) return;
        try
        {
            var m = JsonSerializer.Deserialize<Marker>(File.ReadAllText(marker));
            if (m is { From: { Length: > 3 } from, To: { Length: > 3 } to })
            {
                if (string.Equals(Path.GetFullPath(_host.Paths.CacheDir), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase))
                {
                    var old = new ImageCache(from, external: true) { Frozen = true };
                    foreach (var f in old.Files().Concat(old.DerivedFiles())) try { f.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                    AppLog.Info("Cache move finished after a restart (old files removed).");
                }
                else
                {
                    CacheMover.CleanInterrupted(to, _host.Paths.CacheDir);
                    CacheMoveProblem = ("fail", "");
                    AppLog.Info("Cache move interrupted by the process's end: the cache stayed where it was.");
                }
            }
            File.Delete(marker);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            AppLog.Warn($"Cache move marker not read ({ex.GetType().Name}).");
            if (ex is JsonException) try { File.Delete(marker); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // not again at every start
        }
    }

    private void Set(CacheMoveStage stage, long done, long total)
    {
        CacheMoving = stage;
        CacheMoveDone = (done, total);
        RaiseCacheMove();
    }

    private void RaiseCacheMove()
    {
        if (Dispatcher.UIThread.CheckAccess()) { CacheMoveChanged?.Invoke(); _tray?.Update(Engine.Status); }
        else Dispatcher.UIThread.Post(() => { CacheMoveChanged?.Invoke(); _tray?.Update(Engine.Status); });
    }

    private sealed record Marker(string From, string To);
}

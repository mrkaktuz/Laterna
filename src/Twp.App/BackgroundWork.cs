using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Settings;
using Twp.Telegram;

namespace Twp.App;

/// <summary>
/// A phone's background work, run by the system's job scheduler with or without the app's pages: the
/// rotation from the cache (no network) and the sync (Wi-Fi only or any network, as set; the scheduler checks that). Both use the process's
/// one engine (<see cref="AppHost.Engine"/>), so nothing runs twice when the pages are open.
/// </summary>
public static class BackgroundWork
{
    /// <summary>whether the sync job waits for an unmetered network (Wi-Fi): yes unless "Any network" is set.</summary>
    public static bool SyncNeedsUnmetered(TwpSettings s) => s.SyncNetwork != SyncNetwork.Any;

    /// <summary>How early a periodic run may come and still change the wallpaper (the scheduler's flex window).</summary>
    public static TimeSpan Early(TwpSettings s) => TimeSpan.FromMinutes(Math.Min(5, s.IntervalMinutes / 3.0));

    /// <summary>
    /// 0.3.0: the settings the background work is planned by — on a phone the rotation job runs at the shortest interval
    /// of the screens that follow mixes (each screen still changes only when its own interval passed).
    /// </summary>
    public static TwpSettings SchedulingSettings(AppHost host)
    {
        var s = host.Engine.Settings;
        return host.Screens?.ShortestInterval is { } m ? s with { IntervalMinutes = m } : s;
    }

    /// <summary>The rotation job: one change if due, from the cache only.</summary>
    // 0.3.6: the job, the alarm's job and «Працювати постійно» may come at once — one change, not two.
    private static readonly SemaphoreSlim RotateGate = new(1, 1);

    /// <param name="quiet">0.3.6 (data minimisation): a check started by the screen (on, unlocked) is logged only
    /// when a wallpaper changes — the log does not note when the phone was used.</param>
    public static async Task<bool> RotateAsync(AppHost host, TimeSpan? early = null, bool quiet = false)
    {
        await RotateGate.WaitAsync();
        try { return await RotateOnceAsync(host, early, quiet); }
        finally { RotateGate.Release(); }
    }

    private static async Task<bool> RotateOnceAsync(AppHost host, TimeSpan? early, bool quiet)
    {
        var engine = host.Engine;
        if (host.Screens is { } screens)
        {
            // 0.3.0: each screen whose interval passed changes once.
            var due = await screens.ChangeIfDueAsync(early ?? Early(SchedulingSettings(host)));
            if (due || !quiet) AppLog.Info($"Background rotation: {(due ? "changed" : "not due")}.");
            return due;
        }
        var changed = await engine.RotateIfDueAsync(early ?? Early(engine.Settings));
        if (changed || !quiet) AppLog.Info($"Background rotation: {(changed ? "changed" : engine.IsPaused ? "paused" : "not due")}.");
        return changed;
    }

    private static readonly SemaphoreSlim SyncGate = new(1, 1);
    private static readonly object OwnerLock = new();
    private static bool _pagesStarted;
    private static OpenSession? _open;

    /// <summary>The session this process's background sync opened for itself (the pages may take it over).</summary>
    private sealed class OpenSession(ITelegramSource source, IDisposable session, TelegramOptions options)
    {
        public ITelegramSource Source { get; } = source;
        public IDisposable Session { get; } = session;
        public int ApiId { get; } = options.ApiId;
        public string ApiHash { get; } = options.ApiHash;
        public bool TakenOver { get; set; }
    }

    /// <summary>Tests: the client made for a session file (the real one connects to Telegram).</summary>
    internal static Func<TelegramOptions, SecureSessionStream, ITelegramSource> CreateSource { get; set; } =
        (options, session) => new WTelegramSource(options, session);

    /// <summary>
    /// The pages (the app controller) start in this process: from now on they own the session file and the background
    /// sync only uses their client (or does nothing when they have none: signed out, sign-in needed). One writer of the
    /// session file at a time (both write it via a temporary file of the same name).
    /// </summary>
    internal static void PagesStarted()
    {
        lock (OwnerLock) _pagesStarted = true;
    }

    /// <summary>
    /// The pages open the saved session while the background sync has it open: they take that client and session over
    /// (null when there is none, or it was made with other keys). The running sync goes on with it.
    /// </summary>
    internal static (ITelegramSource Source, IDisposable Session)? TakeOver(TelegramOptions options, bool realOnly = true)
    {
        lock (OwnerLock)
        {
            if (_open is not { TakenOver: false } open || open.ApiId != options.ApiId || open.ApiHash != options.ApiHash) return null;
            // The pages keep a real client and session file; anything else (tests) is not handed over.
            if (realOnly && open is not { Source: WTelegramSource, Session: SecureSessionStream }) return null;
            open.TakenOver = true;
            AppLog.Info("Background session taken over by the app.");
            return (open.Source, open.Session);
        }
    }

    /// <summary>
    /// The sync job: when the pages have a signed-in client it is used; before the pages start, the saved session is
    /// opened for this run only (and closed after, unless the pages took it over meanwhile). Nothing happens without a
    /// session, keys or a readable session file.
    /// </summary>
    public static async Task SyncAsync(AppHost host)
    {
        await SyncGate.WaitAsync();
        OpenSession? mine = null;
        try
        {
            var engine = host.Engine;
            engine.OnNetworkChanged(true); // the scheduler starts this job only with a network
            bool pages;
            lock (OwnerLock) pages = _pagesStarted;
            if (pages)
            {
                if (!engine.HasSource) { AppLog.Info("Background sync: the app has no session now."); return; }
            }
            else
            {
                // Opened outside the lock (the Keystore can be slow; the pages' start waits on the lock).
                var opened = Open(host);
                if (opened is null) return;
                bool lost;
                lock (OwnerLock)
                {
                    lost = _pagesStarted; // the pages started meanwhile: they open their own
                    if (!lost)
                    {
                        mine = _open = opened;
                        engine.SetSource(opened.Source, syncNow: false);
                    }
                }
                if (lost)
                {
                    await Close(opened);
                    if (!engine.HasSource) return;
                }
            }
            _ = host.Backups; // 0.4.4: the automatic backup rides on the sync (the same job and network rule)
            await engine.SyncIfDueAsync();
            // 0.4.4: the automatic backup within the job (its rules decide; the job must not end in the middle of it).
            try { await host.Backups.MakeAsync(automatic: true); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Automatic backup not made ({ex.GetType().Name}); again after the next check."); }
            AppLog.Info("Background sync done.");
            // The daily "is there a newer version" rides on the sync job (Wi-Fi; at most once a day, Updater decides).
            if (host.Updater is { } updater)
            {
                try { await updater.CheckIfDueAsync(true); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Update check: {ex.GetType().Name}."); }
            }
        }
        catch (IOException ex) { AppLog.Warn($"Background sync: the session is not readable now ({ex.GetType().Name})."); }
        finally
        {
            if (mine is not null)
            {
                bool takenOver;
                lock (OwnerLock)
                {
                    takenOver = mine.TakenOver;
                    if (ReferenceEquals(_open, mine)) _open = null;
                    if (!takenOver && host.Engine.SourceIs(mine.Source)) host.Engine.SetSource(null, syncNow: false);
                }
                if (!takenOver) await Close(mine);
            }
            SyncGate.Release();
        }
    }

    private static async Task Close(OpenSession open)
    {
        try { await open.Source.DisposeAsync(); }
        catch (Exception ex) { AppLog.Warn($"Background client dispose failed ({ex.GetType().Name})."); }
        open.Session.Dispose();
    }

    /// <summary>The saved session with the keys the pages would use (own keys when that build feature is on).</summary>
    private static OpenSession? Open(AppHost host)
    {
        var keys = CustomApiKeys.None;
        if (host.OwnKeysEnabled)
        {
            var store = new ApiKeyStore(host.Paths.ApiKeysFile, host.Protector);
            keys = store.Load();
            if (store.LastLoadFailed) { AppLog.Warn("Background sync: own API keys unreadable."); return null; }
        }
        var options = host.TelegramFor(keys);
        var file = host.Paths.SessionFile;
        if (options is null || !File.Exists(file) || new FileInfo(file).Length == 0) { AppLog.Info("Background sync: no session."); return null; }
        var session = new SecureSessionStream(file, host.Protector);
        if (session.LoadFailed) { session.Dispose(); AppLog.Warn("Background sync: the session cannot be opened."); return null; }
        try { return new OpenSession(CreateSource(options, session), session, options); }
        catch { session.Dispose(); throw; }
    }

    /// <summary>Tests: back to a process without pages.</summary>
    internal static void ResetForTests()
    {
        lock (OwnerLock) { _pagesStarted = false; _open = null; }
        CreateSource = (options, session) => new WTelegramSource(options, session);
    }
}

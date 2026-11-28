using Twp.Core.Abstractions;

namespace Twp.Core;

public enum SignOutResult
{
    /// <summary>Session ended on Telegram and deleted locally.</summary>
    Done,
    /// <summary>Deleted locally, but Telegram could not be reached: end it in Telegram → Settings → Devices.</summary>
    LocalOnly,
    /// <summary>The local session file could not be deleted (e.g. locked by antivirus).</summary>
    LocalDeleteFailed,
}

public static class SignOut
{
    public static readonly TimeSpan ServerTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Ends the session on Telegram if possible (at most <see cref="ServerTimeout"/>), then always closes
    /// the client and deletes the local session file — also when offline. Never throws.
    /// </summary>
    public static async Task<SignOutResult> RunAsync(ITelegramSource source, Stream sessionStore, string sessionFile, CancellationToken ct = default,
        string? pendingSessionFile = null)
    {
        var serverOk = true;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(ServerTimeout);
            var logOut = source.LogOutAsync(timeout.Token);
            logOut.ObserveLater();
            await logOut.WaitAsync(timeout.Token);
        }
        catch (Exception ex)
        {
            serverOk = false;
            AppLog.Warn($"Log out on server failed ({ex.GetType().Name}); deleting the local session anyway.");
        }

        try { await source.DisposeAsync(); }
        catch (Exception ex) { AppLog.Warn($"Client dispose failed: {ex.GetType().Name}"); }

        try
        {
            // Closing the store first stops any late session save from re-creating the file.
            await sessionStore.DisposeAsync();
            SecureSessionStream.Delete(sessionFile);
            // A session whose move from the "pending" file failed (WARN at sign-in) is the same session: delete it too.
            if (pendingSessionFile is not null) SecureSessionStream.Delete(pendingSessionFile);
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not delete the local session", ex);
            return SignOutResult.LocalDeleteFailed;
        }
        return serverOk ? SignOutResult.Done : SignOutResult.LocalOnly;
    }
}

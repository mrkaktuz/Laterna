using TL;
using Twp.Core;

namespace Twp.Telegram;

/// <summary>
/// 0.4.6: a discussion group's admins (user ids) — asked at most once an hour a group, kept in memory only (never saved
/// or logged) and forgotten after the hour (looked over on every ask and by a timer). Not given (not a member, a private
/// or protected group, Telegram refused) → none: only the channel's own and the anonymous admin's files count there (as
/// 0.4.5), one log line a group; Telegram's own trouble or a cut network — none too, asked again after a few minutes.
/// </summary>
internal sealed class GroupAdmins : IDisposable
{
    public static readonly TimeSpan Ttl = TimeSpan.FromHours(1);
    public static readonly TimeSpan FailedTtl = TimeSpan.FromMinutes(5);
    private readonly Func<Channel, CancellationToken, Task<IEnumerable<long>>> _fetch;
    private readonly Func<DateTime> _now;
    private readonly Dictionary<long, (HashSet<long> Ids, DateTime Until)> _known = [];
    private readonly Timer? _sweep;
    private int _requests;

    public GroupAdmins(Func<Channel, CancellationToken, Task<IEnumerable<long>>> fetch, Func<DateTime> now, bool sweep = true)
    {
        _fetch = fetch;
        _now = now;
        if (sweep) _sweep = new Timer(_ => Forget(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    /// <summary>Tests: the lists asked.</summary>
    internal int Requests => Volatile.Read(ref _requests);

    /// <summary>Tests: the groups whose lists are kept now.</summary>
    internal int Kept { get { lock (_known) return _known.Count; } }

    public async Task<HashSet<long>> OfAsync(Channel group, CancellationToken ct)
    {
        Forget();
        lock (_known)
            if (_known.TryGetValue(group.id, out var known)) return known.Ids;
        var ids = new HashSet<long>();
        var until = _now() + Ttl;
        try
        {
            Interlocked.Increment(ref _requests);
            foreach (var id in await _fetch(group, ct)) if (id != 0) ids.Add(id);
        }
        catch (Exception ex) when (ex is ChannelNotFoundException or ContentProtectedException or TelegramRequestException { Code: >= 400 and < 500 })
        {
            AppLog.Info($"A discussion group's admins are not given to this account ({(ex is TelegramRequestException t ? t.Code.ToString(System.Globalization.CultureInfo.InvariantCulture) : ex.GetType().Name)}); only the channel's own files count there.");
        }
        catch (Exception ex) when (ex is TelegramRequestException or TimeoutException || NetworkErrors.IsNetwork(ex))
        {
            until = _now() + FailedTtl;                                                    // Telegram's trouble: again soon
        }
        lock (_known) _known[group.id] = (ids, until);
        return ids;
    }

    /// <summary>The lists past their hour go.</summary>
    internal void Forget()
    {
        var now = _now();
        lock (_known)
            foreach (var id in _known.Where(e => e.Value.Until <= now).Select(e => e.Key).ToList()) _known.Remove(id);
    }

    public void Dispose() => _sweep?.Dispose();
}

namespace Twp.Core;

/// <summary>
/// Order of wallpapers: random, without repeats until every image was shown once (a "round"),
/// then a new round. Works with image keys; the caller maps keys to files.
/// </summary>
public sealed class RotationQueue(Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private readonly HashSet<string> _all = new(StringComparer.Ordinal);
    private readonly List<string> _remaining = []; // rest of the current round, in order
    private readonly Lock _gate = new();

    public string? Current { get; private set; }

    public int Count { get { lock (_gate) return _all.Count; } }

    /// <summary>"Next" needs at least two images to change anything.</summary>
    public bool CanAdvance { get { lock (_gate) return _all.Count >= 2; } }

    /// <summary>rc.10: the mix is empty on purpose (every channel gives nothing by its settings), not "nothing found".</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _all.Clear();
            _remaining.Clear();
            Current = null;
        }
    }

    /// <summary>
    /// Replaces the set of images. An empty set is ignored ("nothing found" keeps the previous rotation);
    /// returns false then. Images already shown in this round are not repeated; new ones join the round.
    /// </summary>
    public bool Update(IEnumerable<string> keys)
    {
        var set = keys.ToHashSet(StringComparer.Ordinal);
        if (set.Count == 0) return false;
        lock (_gate)
        {
            var added = set.Except(_all).ToList();
            _all.Clear();
            _all.UnionWith(set);
            _remaining.RemoveAll(k => !set.Contains(k));
            foreach (var k in added) _remaining.Insert(_random.Next(_remaining.Count + 1), k);
            if (Current is not null && !set.Contains(Current)) Current = null;
            return true;
        }
    }

    /// <summary>
    /// The key <see cref="Next"/> will return, without taking it (stage 2: preview of the next wallpaper). When the round
    /// is over the new round is shuffled now, so the peeked key and the one taken later are the same.
    /// </summary>
    public string? Peek()
    {
        lock (_gate)
        {
            if (_all.Count == 0) return null;
            if (_remaining.Count == 0) StartRound();
            return _remaining[0];
        }
    }

    /// <summary>Next image key, or null when there is nothing to show.</summary>
    public string? Next()
    {
        lock (_gate)
        {
            if (_all.Count == 0) return null;
            if (_remaining.Count == 0) StartRound();
            var next = _remaining[0];
            _remaining.RemoveAt(0);
            Current = next;
            return next;
        }
    }

    /// <summary>
    /// The image on screen after a restart (from the saved state): it counts as shown in this round, so neither the
    /// rest of the round nor a new one starts with it.
    /// </summary>
    public void SetCurrent(string? key)
    {
        lock (_gate)
        {
            Current = key;
            if (key is not null && _all.Count > 1) _remaining.Remove(key);
        }
    }

    /// <summary>The keys in the rotation now (stage 4: the counts per channel).</summary>
    public IReadOnlyList<string> Keys() { lock (_gate) return [.. _all]; }

    /// <summary>Removes an image for good (e.g. "Don't show this").</summary>
    public void Remove(string key)
    {
        lock (_gate)
        {
            _all.Remove(key);
            _remaining.Remove(key);
            if (Current == key) Current = null;
        }
    }

    private void StartRound()
    {
        var order = _all.ToList();
        // Fisher–Yates
        for (var i = order.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        // Do not start the new round with the image that is on screen now.
        if (order.Count > 1 && order[0] == Current) (order[0], order[^1]) = (order[^1], order[0]);
        _remaining.AddRange(order);
    }
}

using Twp.Core.Settings;

namespace Twp.Core.Engine;

/// <summary>A word or a #tag of a channel's captions, and in how many of its posts it is.</summary>
public sealed record WordHint(string Text, bool IsTag, int Posts);

/// <summary>
/// rc.10 (п. 17): the words and tags of a channel's captions, for the hints under "By word". Built from the captions the
/// index already keeps (no request to Telegram), in memory, again when the channel's index changes.
/// </summary>
public sealed partial class WallpaperEngine
{
    private readonly Dictionary<string, (int Version, IReadOnlyList<WordHint> Words)> _words = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _wordsGate = new();

    /// <summary>
    /// Up to <paramref name="max"/> words and tags of the channel starting with <paramref name="prefix"/> (as typed: the
    /// last word of the field; "#" asks for tags only), the most frequent first, tags before words of the same count;
    /// none already in <paramref name="taken"/>. Empty prefix: the most frequent ones.
    /// </summary>
    public IReadOnlyList<WordHint> WordHints(string channel, string? prefix, IReadOnlyCollection<string> taken, int max = 8) =>
        Hints(WordsOf(channel), prefix, taken, max);

    /// <summary>0.3.1 (RC031 1.4): a rule over several channels — their words together, the counts added up.</summary>
    public IReadOnlyList<WordHint> WordHints(IEnumerable<string> channels, string? prefix, IReadOnlyCollection<string> taken, int max = 8)
    {
        var names = channels.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 1) return WordHints(names[0], prefix, taken, max);
        var sum = new Dictionary<(string, bool), int>();
        foreach (var w in names.SelectMany(WordsOf)) sum[(w.Text, w.IsTag)] = sum.GetValueOrDefault((w.Text, w.IsTag)) + w.Posts;
        IReadOnlyList<WordHint> all = [.. sum.Select(kv => new WordHint(kv.Key.Item1, kv.Key.Item2, kv.Value))
            .OrderByDescending(w => w.IsTag).ThenByDescending(w => w.Posts).ThenBy(w => w.Text, StringComparer.Ordinal)];
        return Hints(all, prefix, taken, max);
    }

    /// <summary>0.3.1: none of the channels has a word in its captions (all read ones have posts).</summary>
    public bool HasNoCaptions(IEnumerable<string> channels)
    {
        var names = channels.ToList();
        return names.Count > 0 && names.Any(c => _index.Images(c).Count > 0) && names.All(c => WordsOf(c).Count == 0);
    }

    /// <summary>0.3.1 (RC031 1.4, «слова ще збираються»): no channel's index has a post yet.</summary>
    public bool WordsPending(IEnumerable<string> channels) => channels.All(c => _index.Images(c).Count == 0 && _index.Existing(c) is not { ReachedStart: true });

    private static IReadOnlyList<WordHint> Hints(IReadOnlyList<WordHint> all, string? prefix, IReadOnlyCollection<string> taken, int max)
    {
        var p = (prefix ?? "").Trim();
        var tagsOnly = p.StartsWith('#');
        var stem = KeywordMatcher.Tokens(p).FirstOrDefault() ?? "";
        var takenSet = taken.Select(t => string.Join(" ", KeywordMatcher.Tokens(t))).ToHashSet(StringComparer.Ordinal);
        return [.. all
            .Where(w => !tagsOnly || w.IsTag)
            .Where(w => stem.Length == 0 || Bare(w).StartsWith(stem, StringComparison.Ordinal) && Bare(w) != stem)
            .Where(w => !takenSet.Contains(Bare(w)))
            .DistinctBy(Bare)            // "#осінь" and "осінь" are one keyword: the tag stays (tags come first)
            .Take(max)];
    }

    /// <summary>rc.12 (Д9г): the channel's index is read and none of its posts has a word in its caption.</summary>
    public bool HasNoCaptions(string channel) => _index.Images(channel).Count > 0 && WordsOf(channel).Count == 0;

    private static string Bare(WordHint w) => w.IsTag ? w.Text[1..] : w.Text;

    /// <summary>The channel's words and tags (3+ letters, not numbers), by the number of posts with them.</summary>
    internal IReadOnlyList<WordHint> WordsOf(string channel)
    {
        // 0.3.2 (owner's note 0.3.1-dev п. 32б): two asks at once (the rule's rows) worked a channel out twice — one at a time.
        lock (_wordLocks.GetOrAdd(channel.ToLowerInvariant(), _ => new object())) return WordsOfCore(channel);
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, object> _wordLocks = new(StringComparer.Ordinal);

    private IReadOnlyList<WordHint> WordsOfCore(string channel)
    {
        var images = _index.Images(channel);
        var version = images.Count == 0 ? 0 : HashCode.Combine(images.Count, images[0].MessageId, images[^1].MessageId);
        lock (_wordsGate) if (_words.TryGetValue(channel, out var known) && known.Version == version) return known.Words;
        var words = new Dictionary<string, int>(StringComparer.Ordinal);
        var tags = new Dictionary<string, int>(StringComparer.Ordinal);
        int posts = 0, withCaption = 0;
        foreach (var post in images.DistinctBy(i => (i.GroupId ?? -i.MessageId)))
        {
            posts++;
            if (string.IsNullOrWhiteSpace(post.Caption)) continue;
            withCaption++;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tag in TagPattern().Matches(post.Caption).Select(m => KeywordMatcher.Tokens(m.Value).FirstOrDefault()))
                if (tag is { Length: >= 2 } && seen.Add("#" + tag)) tags[tag] = tags.GetValueOrDefault(tag) + 1;
            foreach (var word in KeywordMatcher.Tokens(post.Caption))
                if (word.Length >= 3 && !word.All(char.IsDigit) && seen.Add(word)) words[word] = words.GetValueOrDefault(word) + 1;
        }
        IReadOnlyList<WordHint> list = [.. tags.Select(t => new WordHint("#" + t.Key, true, t.Value))
            .Concat(words.Select(w => new WordHint(w.Key, false, w.Value)))
            .OrderByDescending(w => w.IsTag).ThenByDescending(w => w.Posts).ThenBy(w => w.Text, StringComparer.Ordinal)]; // Д8и: tags, then words
        lock (_wordsGate) _words[channel] = (version, list);
        // rc.12 (RC11 п.9, "no hints"): numbers only, to tell a channel without captions from a fault.
        if (images.Count > 0) AppLog.Info($"Words of a channel: {posts} posts, {withCaption} with a caption, {tags.Count} tags, {words.Count} words.");
        return list;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"#[\p{L}\p{N}_]+")]
    private static partial System.Text.RegularExpressions.Regex TagPattern();
}

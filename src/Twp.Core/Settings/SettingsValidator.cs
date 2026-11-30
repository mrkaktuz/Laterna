namespace Twp.Core.Settings;

public enum SettingsError
{
    ModeInvalid,
    ChannelInvalid,
    /// <summary>No channel in the list (stage 2).</summary>
    ChannelsEmpty,
    /// <summary>More than <see cref="TwpSettings.MaxChannels"/> channels.</summary>
    ChannelsTooMany,
    /// <summary>The same channel twice (also as @a and t.me/a); Detail = the duplicate.</summary>
    ChannelDuplicate,
    LatestCountOutOfRange,
    CacheLimitOutOfRange,
    IntervalInvalid,
    /// <summary>"Selected" with no image ticked in the gallery.</summary>
    NothingPicked,
    KeywordsEmpty,
    KeywordsTooMany,
    ApiIdInvalid,
    ApiHashInvalid,
    ApiKeysIncomplete,
    /// <summary>The settings file could not be written (disk, permissions); nothing was applied.</summary>
    SaveFailed,
}

/// <param name="Detail">The offending input (e.g. the channel name that could not be parsed), for the message.</param>
/// <param name="Channel">Stage 4: the channel whose own source has the problem (null: the common values or the list).</param>
public sealed record SettingsProblem(SettingsError Error, string? Detail = null, string? Channel = null);

/// <summary>Validated, normalized settings ready to use.</summary>
/// <param name="Keywords">The common words, parsed.</param>
public sealed record ValidSettings(TwpSettings Settings, IReadOnlyList<string> Keywords)
{
    // Built on first use for these very settings (a `with` copy carries the cache: it is checked by reference).
    // A reference, so threads (the sync, the UI) never see half of it.
    private sealed record Cache(TwpSettings For, IReadOnlyList<string> Words, Dictionary<string, (ChannelRule Rule, IReadOnlyList<string> Words)> Map);
    private Cache? _rules;

    /// <summary>Stage 4: what this channel takes, with its words parsed.</summary>
    public (ChannelRule Rule, IReadOnlyList<string> Words) RuleOf(string channel)
    {
        var cache = Volatile.Read(ref _rules);
        if (cache is null || !ReferenceEquals(cache.For, Settings) || !ReferenceEquals(cache.Words, Keywords))
            Volatile.Write(ref _rules, cache = new Cache(Settings, Keywords, Build()));
        if (cache.Map.TryGetValue(channel, out var r)) return r;
        var other = Settings.RuleOf(channel);
        return (other, other.Mode == SourceMode.Keywords ? KeywordMatcher.Parse(other.Keywords) : []);
    }

    private Dictionary<string, (ChannelRule Rule, IReadOnlyList<string> Words)> Build() =>
        Settings.AllChannels.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(c => c, c =>
        {
            var rule = Settings.RuleOf(c);
            IReadOnlyList<string> words = rule.Mode == SourceMode.Keywords
                ? (Settings.SourceOf(c)?.Keywords is null && Settings.Mode == SourceMode.Keywords ? Keywords : KeywordMatcher.Parse(rule.Keywords))
                : [];
            return (rule, words);
        }, StringComparer.OrdinalIgnoreCase);

    // The cache is not part of the value (a built one must not make two equal settings differ).
    public bool Equals(ValidSettings? other) =>
        other is not null && EqualityComparer<TwpSettings>.Default.Equals(Settings, other.Settings)
        && EqualityComparer<IReadOnlyList<string>>.Default.Equals(Keywords, other.Keywords);

    public override int GetHashCode() => HashCode.Combine(Settings, Keywords);
}

public static class SettingsValidator
{
    /// <summary>
    /// Normalizes (channel names, keywords) and validates. On any problem nothing is applied:
    /// the caller keeps the previous settings and shows the first problem.
    /// </summary>
    /// <param name="hasPicked">Images are ticked in the gallery: "Selected" needs at least one.</param>
    /// <param name="pickedIn">Stage 4: images ticked in this channel — a channel's own "Selected" needs one of its own
    /// (null: <paramref name="hasPicked"/> for every channel).</param>
    public static (ValidSettings? Valid, IReadOnlyList<SettingsProblem> Problems) Validate(TwpSettings s, bool hasPicked = false,
        Func<string, bool>? pickedIn = null)
    {
        var problems = new List<SettingsProblem>();
        s = s.Sanitize() with { Mode = s.Mode }; // nulls → defaults; an unknown mode is reported below
        if (!Enum.IsDefined(s.Mode)) problems.Add(new(SettingsError.ModeInvalid, ((int)s.Mode).ToString(System.Globalization.CultureInfo.InvariantCulture)));

        // Channels (stage 2): every name valid, no duplicates, 1–MaxChannels. A 0.1.0 file has only Channel.
        var channels = new List<string>();
        var raw = s.Channels is { } list ? list : [s.Channel];
        if (raw.Length == 0) problems.Add(new(SettingsError.ChannelsEmpty));
        if (raw.Length > TwpSettings.MaxChannels)
            problems.Add(new(SettingsError.ChannelsTooMany, TwpSettings.MaxChannels.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        foreach (var c in raw)
        {
            if (c is null || c.Trim().Any(char.IsWhiteSpace) || !TelegramNames.TryParseChannel(c, out var name))
                problems.Add(new(SettingsError.ChannelInvalid, c));
            else if (channels.Contains(name, StringComparer.OrdinalIgnoreCase))
                problems.Add(new(SettingsError.ChannelDuplicate, c));
            else
                channels.Add(name);
        }
        var channel = channels.FirstOrDefault() ?? "";

        if (s.LatestCount is < TwpSettings.MinLatestCount or > TwpSettings.MaxLatestCount)
            problems.Add(new(SettingsError.LatestCountOutOfRange, s.LatestCount.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (s.CacheLimitGb is < TwpSettings.MinCacheGb or > TwpSettings.MaxCacheGb)
            problems.Add(new(SettingsError.CacheLimitOutOfRange, s.CacheLimitGb.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (!TwpSettings.IsValidInterval(s.IntervalMinutes))
            problems.Add(new(SettingsError.IntervalInvalid, s.IntervalMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        IReadOnlyList<string> keywords = [];
        // Stage 4: the common mode's needs (ticks, words) only matter if a channel takes the common mode.
        var commonUsed = channels.Count == 0 || channels.Any(c => s.SourceOf(c)?.Mode is null);
        switch (commonUsed ? s.Mode : SourceMode.Latest)
        {
            case SourceMode.Posts:
                if (!hasPicked) problems.Add(new(SettingsError.NothingPicked));
                break;
            case SourceMode.Keywords:
                keywords = KeywordMatcher.Parse(s.Keywords);
                if (keywords.Count == 0) problems.Add(new(SettingsError.KeywordsEmpty));
                else if (KeywordMatcher.CountRaw(s.Keywords) > KeywordMatcher.MaxKeywords)
                    problems.Add(new(SettingsError.KeywordsTooMany, KeywordMatcher.MaxKeywords.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                break;
        }

        // Stage 4: a channel's own source — checked like the common values, for that channel; kept only for channels in
        // the list, under their normalized names.
        Dictionary<string, ChannelSource>? sources = null;
        foreach (var (rawName, own) in s.Sources ?? [])
        {
            if (own is null || own.IsEmpty || !TelegramNames.TryParseChannel(rawName, out var name)) continue;
            var listed = channels.FirstOrDefault(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));
            if (listed is null) continue;
            var source = own;
            if (own.Mode is { } m && !Enum.IsDefined(m))
                problems.Add(new(SettingsError.ModeInvalid, ((int)m).ToString(System.Globalization.CultureInfo.InvariantCulture), listed));
            if (own.LatestCount is { } n and (< TwpSettings.MinLatestCount or > TwpSettings.MaxLatestCount))
                problems.Add(new(SettingsError.LatestCountOutOfRange, n.ToString(System.Globalization.CultureInfo.InvariantCulture), listed));
            if (own.LatestOrientation is { } lo && !ImageClassifier.IsKnown(lo)) source = source with { LatestOrientation = null };
            if (own.KeywordOrientation is { } ko && !ImageClassifier.IsKnown(ko)) source = source with { KeywordOrientation = null };
            var mode = own.Mode ?? s.Mode;
            if (own.Mode == SourceMode.Posts && !(pickedIn?.Invoke(listed) ?? hasPicked))
                problems.Add(new(SettingsError.NothingPicked, null, listed));
            if (mode == SourceMode.Keywords && own.Keywords is { } ownWords)
            {
                var parsed = KeywordMatcher.Parse(ownWords);
                if (parsed.Count == 0) problems.Add(new(SettingsError.KeywordsEmpty, null, listed));
                else if (KeywordMatcher.CountRaw(ownWords) > KeywordMatcher.MaxKeywords)
                    problems.Add(new(SettingsError.KeywordsTooMany, KeywordMatcher.MaxKeywords.ToString(System.Globalization.CultureInfo.InvariantCulture), listed));
                else source = source with { Keywords = string.Join(", ", parsed) };
            }
            else if (mode == SourceMode.Keywords && !(commonUsed && s.Mode == SourceMode.Keywords) && KeywordMatcher.Parse(s.Keywords).Count == 0)
                problems.Add(new(SettingsError.KeywordsEmpty, null, listed)); // "By word" with no words of its own or common
            if (source.IsEmpty) continue;
            sources ??= new(StringComparer.OrdinalIgnoreCase);
            sources[listed] = source;
        }

        if (problems.Count > 0) return (null, problems);
        var normalized = s with
        {
            // Stage 4: "Check channels" is one of the presets (another value would act as 3 h but stay in the file).
            SyncHours = TwpSettings.SyncHourPresets.Contains(s.SyncHours) ? s.SyncHours : TwpSettings.DefaultSyncHours,
            Channel = channel,
            Channels = [.. channels],
            Keywords = string.Join(", ", keywords),
            Sources = sources,
        };
        // The words of another mode are kept as typed, so switching modes back does not lose them.
        if (s.Mode != SourceMode.Keywords || !commonUsed) normalized = normalized with { Keywords = s.Keywords };
        if (s.Mode == SourceMode.Keywords && !commonUsed) keywords = KeywordMatcher.Parse(s.Keywords);
        return (new ValidSettings(normalized, keywords), problems);
    }

    public static IReadOnlyList<SettingsProblem> ValidateApiKeys(CustomApiKeys keys)
    {
        if (keys.IsEmpty) return [];
        var problems = new List<SettingsProblem>();
        var id = keys.ApiId.Trim();
        var hash = keys.ApiHash.Trim();
        if (id.Length == 0 || hash.Length == 0) problems.Add(new(SettingsError.ApiKeysIncomplete));
        if (id.Length > 0 && (id.Length > 10 || !id.All(char.IsAsciiDigit) || !int.TryParse(id, out var n) || n <= 0))
            problems.Add(new(SettingsError.ApiIdInvalid, id));
        if (hash.Length > 0 && (hash.Length != 32 || !hash.All(char.IsAsciiHexDigit)))
            problems.Add(new(SettingsError.ApiHashInvalid));
        return problems;
    }
}

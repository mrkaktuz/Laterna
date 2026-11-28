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
public sealed record SettingsProblem(SettingsError Error, string? Detail = null);

/// <summary>Validated, normalized settings ready to use.</summary>
public sealed record ValidSettings(TwpSettings Settings, IReadOnlyList<string> Keywords);

public static class SettingsValidator
{
    /// <summary>
    /// Normalizes (channel names, keywords) and validates. On any problem nothing is applied:
    /// the caller keeps the previous settings and shows the first problem.
    /// </summary>
    /// <param name="hasPicked">Images are ticked in the gallery: "Selected" needs at least one.</param>
    public static (ValidSettings? Valid, IReadOnlyList<SettingsProblem> Problems) Validate(TwpSettings s, bool hasPicked = false)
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
        switch (s.Mode)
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

        if (problems.Count > 0) return (null, problems);
        var normalized = s with
        {
            Channel = channel,
            Channels = [.. channels],
            Keywords = string.Join(", ", keywords),
        };
        // The words of another mode are kept as typed, so switching modes back does not lose them.
        if (s.Mode != SourceMode.Keywords) normalized = normalized with { Keywords = s.Keywords };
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

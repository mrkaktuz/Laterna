using System.Text.Json.Serialization;
using Twp.Core.Abstractions;

namespace Twp.Core.Settings;

/// <summary>Where wallpapers come from.</summary>
public enum SourceMode
{
    /// <summary>The newest N images of the channel.</summary>
    Latest,
    /// <summary>The images ticked in the gallery (0.1.0 used links to posts, those are no longer read).</summary>
    Posts,
    /// <summary>Posts whose caption contains any of the keywords.</summary>
    Keywords,
}

/// <summary>How the image is placed on the desktop, as in Windows 11 (Settings → Personalization → Background).</summary>
public enum WallpaperFit
{
    Fill,
    Fit,
    Stretch,
    Tile,
    Center,
    Span,
}

/// <summary>Android: which network the automatic sync may use. A person's "Update" uses any.</summary>
public enum SyncNetwork
{
    /// <summary>Unmetered only (Wi-Fi); the default, and the reading of a missing or unknown value.</summary>
    WifiOnly,
    /// <summary>Any network, mobile data included.</summary>
    Any,
}

/// <summary>The app's colours — the system's, or always light / dark.</summary>
public enum UiTheme
{
    System,
    Light,
    Dark,
}

public enum UiLanguage
{
    System,
    En,
    Uk,
}

/// <summary>
/// User settings. Defaults are "level 0": works without touching anything.
/// Custom API keys are not here: they are stored encrypted (<see cref="ApiKeyStore"/>).
/// </summary>
public sealed record TwpSettings
{
    public const string DefaultChannel = "vizualhub";
    /// <summary>
    /// The channels of a new installation (no settings.json yet). Third-party public channels, not affiliated
    /// with Laterna (README). A file without "channels" (0.1.0) keeps its own one channel instead.
    /// </summary>
    /// 0.3.1: four; the tour has the person add <see cref="TourChannel"/> as the fifth.
    public static readonly IReadOnlyList<string> DefaultChannels = ["wallpapers", "androidwalls"];

    /// <summary>
    /// 0.3.3: the first load takes two channels; these are offered once the tour
    /// ends or is skipped (they were among the four of 0.3.1–0.3.2).
    /// </summary>
    public static readonly IReadOnlyList<string> SuggestedChannels = ["asichakdesign", "interfacexforge"];

    /// <summary>0.3.1: the channel the tour's first step adds.</summary>
    public const string TourChannel = "vizualhub";
    public const int MaxChannels = 10;
    public const int MinLatestCount = 10, MaxLatestCount = 1000;
    public const int MinCacheGb = 1, MaxCacheGb = 50;
    /// <summary>Interval presets of the UI; any whole number of minutes in [MinInterval, MaxInterval] is valid.</summary>
    public static readonly IReadOnlyList<int> IntervalPresets = [30, 60, 180, 1440];
    public const int MinInterval = 1;
    public const int MaxInterval = 1440;
    /// <summary>The shortest interval of this platform: 1 min on Windows, 15 min on a phone (its background work runs
    /// at most every 15 min; the phone head sets it before loading).</summary>
    public static int PlatformMinInterval { get; set; } = MinInterval;
    /// <summary>
    /// Windows 0.4.0: a screen's interval is 15 min – 24 h on both platforms (a phone's jobs; on Windows
    /// the same choice, 21.2 «Як часто»). The old rotation's own minimum (<see cref="PlatformMinInterval"/>, 1 min on
    /// Windows) stays for reading an older settings file.
    /// </summary>
    public static int ScreenMinInterval => Math.Max(PlatformMinInterval, 15);
    public static bool IsValidInterval(int minutes) => minutes >= Math.Max(MinInterval, PlatformMinInterval) && minutes <= MaxInterval;

    /// <summary>The first channel (0.1.0 had only this one; it is still written, so 0.1.0 can read a newer file).</summary>
    public string Channel { get; init; } = DefaultChannel;

    /// <summary>
    /// Channels, 1–<see cref="MaxChannels"/>; null in a 0.1.0 file → just <see cref="Channel"/>.
    /// Order does not matter; the first one is mirrored into <see cref="Channel"/>.
    /// </summary>
    [JsonConverter(typeof(TolerantStringArrayConverter))]
    public string[]? Channels { get; init; }

    /// <summary>
    /// Windows 0.4.0: the channels of a new installation on this platform — a phone's
    /// <see cref="DefaultChannels"/>; Windows sets its own before loading (landscape pictures: ≥ 10 of the 50 newest).
    /// </summary>
    public static IReadOnlyList<string> PlatformDefaultChannels { get; set; } = DefaultChannels;

    /// <summary>The settings of a new installation: the defaults with <see cref="PlatformDefaultChannels"/>.</summary>
    public static TwpSettings ForNewInstall() => new() { Channel = PlatformDefaultChannels[0], Channels = [.. PlatformDefaultChannels] };

    /// <summary>Windows 0.4.0: a new Windows installation's channels — the only one with ≥ 10 landscape pictures of its 50 newest.</summary>
    public static readonly IReadOnlyList<string> WindowsDefaultChannels = ["vizualhub"];

    /// <summary>The channels in use: <see cref="Channels"/> or, for a 0.1.0 file, the one <see cref="Channel"/>.</summary>
    [JsonIgnore] public IReadOnlyList<string> AllChannels => Channels is { Length: > 0 } c ? c : [Channel];
    [JsonConverter(typeof(TolerantEnumConverter<SourceMode>))]
    public SourceMode Mode { get; init; } = SourceMode.Latest;
    /// <summary>"Latest": the newest N of every channel. 10 by default (was 100).</summary>
    public int LatestCount { get; init; } = 10;

    /// <summary>
    /// The orientation of a new installation and of a file without one: landscape on Windows/macOS (= the former
    /// "Desktop only" on); a phone head sets <see cref="ImageOrientation.Portrait"/> before loading.
    /// </summary>
    public static ImageOrientation PlatformOrientation { get; set; } = ImageOrientation.Landscape;

    /// <summary>"Latest": which images (replaces <c>desktopOnly</c>, which is no longer read or written).</summary>
    [JsonConverter(typeof(TolerantEnumConverter<ImageOrientation>))]
    public ImageOrientation LatestOrientation { get; init; } = PlatformOrientation;
    /// <summary>Raw text of the "By word" box: words separated by commas.</summary>
    public string Keywords { get; init; } = "";

    /// <summary>"By word": which images. Independent of <see cref="LatestOrientation"/>.</summary>
    [JsonConverter(typeof(TolerantEnumConverter<ImageOrientation>))]
    public ImageOrientation KeywordOrientation { get; init; } = PlatformOrientation;
    public int IntervalMinutes { get; init; } = 30;
    public int CacheLimitGb { get; init; } = 10; // 0.3.2: the channels' pictures are downloaded ahead (was 2)
    [JsonConverter(typeof(TolerantEnumConverter<UiLanguage>))]
    public UiLanguage Language { get; init; } = UiLanguage.System;
    /// <summary>Wallpaper position. Missing in a 0.1.0 file → Fill, as before.</summary>
    [JsonConverter(typeof(TolerantEnumConverter<WallpaperFit>))]
    public WallpaperFit Fit { get; init; } = WallpaperFit.Fill;
    /// <summary>
    /// "Where to set" (Android): home screen, lock screen or both, one image. Missing → both. A platform that
    /// cannot set it (Windows: only the desktop) uses the home screen.
    /// </summary>
    [JsonConverter(typeof(TargetConverter))]
    public WallpaperScreen Target { get; init; } = WallpaperScreen.Both;
    /// <summary>Android: the network of the automatic sync. Missing or unknown → Wi-Fi only. Windows ignores it.</summary>
    [JsonConverter(typeof(TolerantEnumConverter<SyncNetwork>))]
    public SyncNetwork SyncNetwork { get; init; } = SyncNetwork.WifiOnly;
    /// <summary>The channels are checked every N hours (1, 3, 6 or 12; another value or none → 3).</summary>
    public int SyncHours { get; init; } = DefaultSyncHours;
    public const int DefaultSyncHours = 3;
    public static readonly IReadOnlyList<int> SyncHourPresets = [1, 3, 6, 12];
    [JsonIgnore] public TimeSpan SyncInterval => TimeSpan.FromHours(SyncHourPresets.Contains(SyncHours) ? SyncHours : DefaultSyncHours);
    /// <summary>light, dark or the system's (the default).</summary>
    [JsonConverter(typeof(TolerantEnumConverter<UiTheme>))]
    public UiTheme Theme { get; init; } = UiTheme.System;
    /// <summary>check GitHub Releases every 3 hours and install a new version on the next start. Missing → on.</summary>
    public bool AutoUpdate { get; init; } = true;

    /// <summary>0.3.1 (Android): the notification «Нові шпалери» (the system's permission decides too).</summary>
    public bool NotifyNew { get; init; } = true;

    /// <summary>0.3.1 (Android): the notification «Нова версія».</summary>
    public bool NotifyUpdates { get; init; } = true;

    /// <summary>
    /// 0.3.6 (03.12): «Працювати постійно» (Android) — a foreground service with a notification keeps the process,
    /// so the wallpapers change on time and at once after an unlock. Off by default (the notification annoys); the help
    /// says to turn it on when the wallpapers do not change in the background.
    /// </summary>
    public bool KeepAlive { get; init; }

    /// <summary>
    /// A channel's own source (mode and parameters), by channel name; a channel without one, or a field
    /// left null, takes the common values above. Windows edits only the common values and clears these (one setting
    /// for every channel); the phone's channel page writes them.
    /// </summary>
    /// <remarks>A dictionary: the record's <c>==</c> compares it by reference; use <see cref="SameSource"/>.</remarks>
    [JsonConverter(typeof(ChannelSourcesConverter))]
    public Dictionary<string, ChannelSource>? Sources { get; init; }

    /// <summary>The channel's own values, if any.</summary>
    public ChannelSource? SourceOf(string channel) =>
        Sources is { } map && map.TryGetValue(channel, out var s) ? s : Sources?.FirstOrDefault(p => string.Equals(p.Key, channel, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>What this channel takes: its own values over the common ones.</summary>
    public ChannelRule RuleOf(string channel)
    {
        var own = SourceOf(channel);
        return new ChannelRule(channel, own?.Mode ?? Mode, own?.LatestCount ?? LatestCount, own?.LatestOrientation ?? LatestOrientation,
            own?.Keywords ?? Keywords, own?.KeywordOrientation ?? KeywordOrientation, own?.Off is true);
    }

    /// <summary>The same channels taking the same images (the sync and the rotation need nothing new).</summary>
    public bool SameSource(TwpSettings other) =>
        AllChannels.SequenceEqual(other.AllChannels, StringComparer.OrdinalIgnoreCase)
        && AllChannels.All(c => RuleOf(c) == other.RuleOf(c) with { Channel = c });

    /// <summary>
    /// Windows' "What to take" edits one source for all channels: it shows the first channel's (its own values, if a
    /// phone set some, else the common ones); its "Save" writes the common values with no channel's own.
    /// </summary>
    public TwpSettings WithCommonFromFirst()
    {
        var r = RuleOf(AllChannels[0]);
        return this with
        {
            Mode = r.Mode, LatestCount = r.LatestCount, LatestOrientation = r.LatestOrientation,
            Keywords = r.Keywords, KeywordOrientation = r.KeywordOrientation,
        };
    }

    /// <summary>Every channel the same source: the common values, no channel's own (Windows' "What to take").</summary>
    public TwpSettings WithOneSourceForAll() => this with { Sources = null };

    /// <summary>Sets one channel's own values (null: back to the common ones).</summary>
    public TwpSettings WithSource(string channel, ChannelSource? source)
    {
        var map = new Dictionary<string, ChannelSource>(Sources ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var k in map.Keys.Where(k => string.Equals(k, channel, StringComparison.OrdinalIgnoreCase)).ToList()) map.Remove(k);
        if (source is { IsEmpty: false }) map[channel] = source;
        return this with { Sources = map.Count == 0 ? null : map };
    }

    [JsonIgnore] public long CacheLimitBytes => CacheLimitGb * 1024L * 1024 * 1024;

    /// <summary>
    /// For loading: replaces every invalid field (null, unknown enum value, out of range, bad channel)
    /// with its default and names the fields it fixed. Mode-specific content (words) is checked
    /// when applied, not here.
    /// </summary>
    public TwpSettings Repair(out List<string> fixedFields)
    {
        var d = new TwpSettings();
        var r = Sanitize();
        fixedFields = [];
        if (Channel is null || !Enum.IsDefined(Mode) || !Enum.IsDefined(Language) || !Enum.IsDefined(Fit) || !Enum.IsDefined(Target) || !Enum.IsDefined(SyncNetwork) || Keywords is null)
            fixedFields.Add("text/enum fields");
        if (!TelegramNames.TryParseChannel(r.Channel, out _)) { r = r with { Channel = d.Channel }; fixedFields.Add("channel"); }
        if (r.Channels is { } list)
        {
            // Bad names and duplicates dropped, at most MaxChannels kept; none left → the single Channel.
            var good = new List<string>();
            foreach (var c in list)
                if (TelegramNames.TryParseChannel(c, out var name) && !good.Contains(name, StringComparer.OrdinalIgnoreCase) && good.Count < MaxChannels)
                    good.Add(name);
            if (good.Count != list.Length) fixedFields.Add("channels");
            r = good.Count == 0 ? r with { Channels = null } : r with { Channels = [.. good], Channel = good[0] };
        }
        if (!ImageClassifier.IsKnown(LatestOrientation)) fixedFields.Add("latestOrientation");   // Sanitize replaced it
        if (!ImageClassifier.IsKnown(KeywordOrientation)) fixedFields.Add("keywordOrientation");
        if (r.LatestCount is < MinLatestCount or > MaxLatestCount) { r = r with { LatestCount = d.LatestCount }; fixedFields.Add("latestCount"); }
        if (!IsValidInterval(r.IntervalMinutes)) { r = r with { IntervalMinutes = d.IntervalMinutes }; fixedFields.Add("intervalMinutes"); }
        if (r.CacheLimitGb is < MinCacheGb or > MaxCacheGb) { r = r with { CacheLimitGb = d.CacheLimitGb }; fixedFields.Add("cacheLimitGb"); }
        if (!SyncHourPresets.Contains(r.SyncHours)) { r = r with { SyncHours = DefaultSyncHours }; fixedFields.Add("syncHours"); }
        // "By word" with no usable common words would fail the whole file (the engine would start with the defaults
        // and lose the channel list): the common mode goes back to the default instead.
        if (r.Mode == SourceMode.Keywords && (KeywordMatcher.Parse(r.Keywords).Count == 0 || KeywordMatcher.CountRaw(r.Keywords) > KeywordMatcher.MaxKeywords))
        {
            r = r with { Mode = d.Mode };
            fixedFields.Add("mode");
        }
        // A channel's own source that would not pass (N out of range, "By word" without words) falls back to the
        // common values — never the whole file (the engine would start with the defaults and lose the channel list).
        if (r.Sources is { Count: > 0 } sources)
        {
            var kept = new Dictionary<string, ChannelSource>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, source) in sources)
            {
                var alone = r with { Sources = new(StringComparer.OrdinalIgnoreCase) { [name] = source } }; // common problems: Channel null
                if (SettingsValidator.Validate(alone, hasPicked: true).Problems.Any(p => p.Channel is not null)) continue;
                kept[name] = source;
            }
            if (kept.Count != sources.Count) { r = r with { Sources = kept.Count == 0 ? null : kept }; fixedFields.Add("sources"); }
        }
        return r;
    }

    /// <summary>Null strings and unknown enum values → defaults.</summary>
    public TwpSettings Sanitize()
    {
        var d = new TwpSettings();
        return this with
        {
            Channel = Channel ?? d.Channel,
            Keywords = Keywords ?? d.Keywords,
            Mode = Enum.IsDefined(Mode) ? Mode : d.Mode,
            Language = Enum.IsDefined(Language) ? Language : d.Language,
            Fit = Enum.IsDefined(Fit) ? Fit : d.Fit,
            Target = Enum.IsDefined(Target) ? Target : d.Target,
            SyncNetwork = Enum.IsDefined(SyncNetwork) ? SyncNetwork : d.SyncNetwork,
            Theme = Enum.IsDefined(Theme) ? Theme : d.Theme,
            LatestOrientation = ImageClassifier.IsKnown(LatestOrientation) ? LatestOrientation : d.LatestOrientation,
            KeywordOrientation = ImageClassifier.IsKnown(KeywordOrientation) ? KeywordOrientation : d.KeywordOrientation,
        };
    }
    [JsonIgnore] public TimeSpan Interval => TimeSpan.FromMinutes(IntervalMinutes);
}

/// <summary>User-provided Telegram API keys. Both empty = use the keys built into the official release.</summary>
public sealed record CustomApiKeys(string ApiId, string ApiHash)
{
    public static readonly CustomApiKeys None = new("", "");
    public bool IsEmpty => string.IsNullOrWhiteSpace(ApiId) && string.IsNullOrWhiteSpace(ApiHash);
}

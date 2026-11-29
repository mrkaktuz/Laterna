using System.Text.Json.Serialization;
using Twp.Core.Abstractions;

namespace Twp.Core.Settings;

/// <summary>Where wallpapers come from.</summary>
public enum SourceMode
{
    /// <summary>The newest N images of the channel.</summary>
    Latest,
    /// <summary>The images ticked in the gallery (stage 2; 0.1.0 used links to posts, those are no longer read).</summary>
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

/// <summary>Stage 3 (Android, I7): which network the automatic sync may use. A person's "Update" uses any.</summary>
public enum SyncNetwork
{
    /// <summary>Unmetered only (Wi-Fi); the default, and the reading of a missing or unknown value.</summary>
    WifiOnly,
    /// <summary>Any network, mobile data included.</summary>
    Any,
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
    /// The channels of a new installation (no settings.json yet; I8 Ф3). Third-party public channels, not affiliated
    /// with Laterna (README). A file without "channels" (0.1.0) keeps its own one channel instead.
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultChannels = ["vizualhub", "asichakdesign", "interfacexforge", "wallpapers", "androidwalls"];
    public const int MaxChannels = 10;
    public const int MinLatestCount = 10, MaxLatestCount = 1000;
    public const int MinCacheGb = 1, MaxCacheGb = 50;
    /// <summary>Interval presets of the UI (stage 2); any whole number of minutes in [MinInterval, MaxInterval] is valid.</summary>
    public static readonly IReadOnlyList<int> IntervalPresets = [30, 60, 180, 1440];
    public const int MinInterval = 1;
    public const int MaxInterval = 1440;
    /// <summary>The shortest interval of this platform: 1 min on Windows, 15 min on a phone (its background work runs
    /// at most every 15 min; the phone head sets it before loading).</summary>
    public static int PlatformMinInterval { get; set; } = MinInterval;
    public static bool IsValidInterval(int minutes) => minutes >= Math.Max(MinInterval, PlatformMinInterval) && minutes <= MaxInterval;

    /// <summary>The first channel (0.1.0 had only this one; it is still written, so 0.1.0 can read a newer file).</summary>
    public string Channel { get; init; } = DefaultChannel;

    /// <summary>
    /// Channels (stage 2), 1–<see cref="MaxChannels"/>; null in a 0.1.0 file → just <see cref="Channel"/>.
    /// Order does not matter; the first one is mirrored into <see cref="Channel"/>.
    /// </summary>
    [JsonConverter(typeof(TolerantStringArrayConverter))]
    public string[]? Channels { get; init; }

    /// <summary>The settings of a new installation: the defaults with <see cref="DefaultChannels"/>.</summary>
    public static TwpSettings ForNewInstall() => new() { Channel = DefaultChannels[0], Channels = [.. DefaultChannels] };

    /// <summary>The channels in use: <see cref="Channels"/> or, for a 0.1.0 file, the one <see cref="Channel"/>.</summary>
    [JsonIgnore] public IReadOnlyList<string> AllChannels => Channels is { Length: > 0 } c ? c : [Channel];
    [JsonConverter(typeof(TolerantEnumConverter<SourceMode>))]
    public SourceMode Mode { get; init; } = SourceMode.Latest;
    public int LatestCount { get; init; } = 100;

    /// <summary>
    /// The orientation of a new installation and of a file without one: landscape on Windows/macOS (= the former
    /// "Desktop only" on); a phone head sets <see cref="ImageOrientation.Portrait"/> before loading (owner's decision 26.11.2026).
    /// </summary>
    public static ImageOrientation PlatformOrientation { get; set; } = ImageOrientation.Landscape;

    /// <summary>"Latest": which images (stage 2, I8 Ф11; replaces <c>desktopOnly</c>, which is no longer read or written).</summary>
    [JsonConverter(typeof(TolerantEnumConverter<ImageOrientation>))]
    public ImageOrientation LatestOrientation { get; init; } = PlatformOrientation;
    /// <summary>Raw text of the "By word" box: words separated by commas.</summary>
    public string Keywords { get; init; } = "";

    /// <summary>"By word": which images. Independent of <see cref="LatestOrientation"/>.</summary>
    [JsonConverter(typeof(TolerantEnumConverter<ImageOrientation>))]
    public ImageOrientation KeywordOrientation { get; init; } = PlatformOrientation;
    public int IntervalMinutes { get; init; } = 30;
    public int CacheLimitGb { get; init; } = 2;
    [JsonConverter(typeof(TolerantEnumConverter<UiLanguage>))]
    public UiLanguage Language { get; init; } = UiLanguage.System;
    /// <summary>Wallpaper position (stage 2). Missing in a 0.1.0 file → Fill, as before.</summary>
    [JsonConverter(typeof(TolerantEnumConverter<WallpaperFit>))]
    public WallpaperFit Fit { get; init; } = WallpaperFit.Fill;
    /// <summary>
    /// Stage 3, "Where to set" (Android): home screen, lock screen or both, one image. Missing → both. A platform that
    /// cannot set it (Windows: only the desktop) uses the home screen.
    /// </summary>
    [JsonConverter(typeof(TargetConverter))]
    public WallpaperScreen Target { get; init; } = WallpaperScreen.Both;
    /// <summary>Stage 3 (I7), Android: the network of the automatic sync. Missing or unknown → Wi-Fi only. Windows ignores it.</summary>
    [JsonConverter(typeof(TolerantEnumConverter<SyncNetwork>))]
    public SyncNetwork SyncNetwork { get; init; } = SyncNetwork.WifiOnly;
    /// <summary>Stage 2: check GitHub Releases once a day and install a new version on the next start. Missing → on.</summary>
    public bool AutoUpdate { get; init; } = true;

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

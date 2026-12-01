using Twp.Core.Settings;

namespace Twp.Core.Mixes;

/// <summary>The three mixes every install starts with; <see cref="Custom"/> for the person's own.</summary>
public enum MixKind
{
    Custom,
    /// <summary>"New from channels": automatic, every channel, the newest 10 of each, portrait. Cannot be removed.</summary>
    New,
    /// <summary>"Favourites": static, empty at first. Cannot be removed.</summary>
    Favorites,
    /// <summary>"Black and white": automatic, every channel, the newest 5 black-and-white of each, portrait. Can be removed.</summary>
    Mono,
}

/// <summary>What a rule takes from each of its channels.</summary>
public enum MixTake
{
    /// <summary>The newest N (with an orientation).</summary>
    Latest,
    /// <summary>The posts whose caption has a word (with an orientation), up to 1000 per channel.</summary>
    Keywords,
}

/// <summary>
/// 0.3.0: an automatic mix's rule — which channels (all of the list, also ones added later, or chosen ones), what to take
/// from each (the newest N / by word, an orientation), exceptions per channel (own values or "not this one") and colours
/// ("any of").
/// </summary>
public sealed class MixRule
{
    public bool AllChannels { get; set; } = true;
    public List<string> Channels { get; set; } = [];
    public MixTake Take { get; set; } = MixTake.Latest;
    public int Count { get; set; } = 10;
    public ImageOrientation Orientation { get; set; } = ImageOrientation.Portrait;
    public string Keywords { get; set; } = "";
    /// <summary>A channel's own values (each optional) or <c>off</c>: as the channel pages of rc.13 wrote them.</summary>
    public Dictionary<string, ChannelSource>? PerChannel { get; set; }
    /// <summary>Colour labels, any of; empty — no condition.</summary>
    public List<ColorTag> Colors { get; set; } = [];
}

/// <summary>
/// 0.3.0: a named set of pictures. Its pictures = the rule's (automatic mixes) ∪ the ones added by hand − the ones taken
/// out of this mix − the hidden ones ("Don't show again", everywhere). A static mix keeps what it had when made (its
/// pictures are the hand-added ones).
/// </summary>
public sealed class Mix
{
    public const int MaxName = 40;
    public const int MaxManual = 1000;
    /// <summary>The person's own mixes, besides the three built in.</summary>
    public const int MaxCustom = 20;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public MixKind Kind { get; set; } = MixKind.Custom;
    /// <summary>The person's name for it; a built-in one is named by the app (in the app's language).</summary>
    public string Name { get; set; } = "";
    /// <summary>Automatic: its rule is worked out again after every sync. Static: only what was put in.</summary>
    public bool Auto { get; set; }
    public MixRule? Rule { get; set; }
    public List<ChannelImage> Manual { get; set; } = [];
    public List<string> Excluded { get; set; } = [];
    /// <summary>How its pictures are placed on a screen (owner's decision: per mix, not one for all).</summary>
    public WallpaperFit Fit { get; set; } = WallpaperFit.Fill;

    public bool Removable => Kind is MixKind.Custom or MixKind.Mono;

    /// <summary>A copy for readers outside the store (the sync's thread, the pages): its lists are its own.</summary>
    public Mix Copy() => new()
    {
        Id = Id, Kind = Kind, Name = Name, Auto = Auto, Fit = Fit, Manual = [.. Manual], Excluded = [.. Excluded],
        Rule = Rule is { } r ? new MixRule
        {
            AllChannels = r.AllChannels, Channels = [.. r.Channels], Take = r.Take, Count = r.Count, Orientation = r.Orientation, Keywords = r.Keywords,
            PerChannel = r.PerChannel is null ? null : new Dictionary<string, ChannelSource>(r.PerChannel, StringComparer.OrdinalIgnoreCase), Colors = [.. r.Colors],
        } : null,
    };
    public bool Renamable => Kind == MixKind.Custom;

    /// <summary>The three every install starts with.</summary>
    public static List<Mix> Defaults() =>
    [
        new() { Id = "new", Kind = MixKind.New, Auto = true, Rule = new MixRule { Count = 10 } },
        new() { Id = "favorites", Kind = MixKind.Favorites },
        new() { Id = "mono", Kind = MixKind.Mono, Auto = true, Rule = new MixRule { Count = 5, Colors = [ColorTag.Mono] } },
    ];
}

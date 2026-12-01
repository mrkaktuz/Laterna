using System.Text.Json;
using System.Text.Json.Serialization;

namespace Twp.Core.Settings;

/// <summary>
/// Stage 4 (I1): what one channel gives — its own mode and parameters. A field left null takes the settings' common
/// value (<see cref="TwpSettings.Mode"/> and the rest), so a file without <c>sources</c> works as before and Windows,
/// which edits the common values, sets every channel at once.
/// </summary>
public sealed record ChannelSource
{
    public SourceMode? Mode { get; init; }
    public int? LatestCount { get; init; }
    public ImageOrientation? LatestOrientation { get; init; }
    public string? Keywords { get; init; }
    public ImageOrientation? KeywordOrientation { get; init; }

    /// <summary>
    /// rc.12 (RC11 п.5, "None"): the channel stays in the list but gives nothing and is not synced; its mode and its other
    /// values stay as they were, so turning it on again brings them back. Only true is written.
    /// </summary>
    public bool? Off { get; init; }

    /// <summary>Nothing of its own: the channel uses the common values.</summary>
    public bool IsEmpty => Mode is null && LatestCount is null && LatestOrientation is null && Keywords is null && KeywordOrientation is null && Off is not true;
}

/// <summary>One channel's source with the common values filled in (what the selection and the sync use).</summary>
public sealed record ChannelRule(string Channel, SourceMode Mode, int LatestCount, ImageOrientation LatestOrientation, string Keywords,
    ImageOrientation KeywordOrientation, bool Off = false)
{
    /// <summary>The orientation of the channel's mode ("Selected" has none: the ticked images are taken as they are).</summary>
    public ImageOrientation Orientation => Mode == SourceMode.Keywords ? KeywordOrientation : LatestOrientation;
}

/// <summary>
/// <c>sources</c>: channel name → its own values. Never fails reading: anything but an object reads as null, a bad entry
/// or field is dropped (the field then takes the common value), so a damaged entry resets only itself.
/// </summary>
public sealed class ChannelSourcesConverter : JsonConverter<Dictionary<string, ChannelSource>?>
{
    public override bool HandleNull => true;

    public override Dictionary<string, ChannelSource>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); return null; }
        var result = new Dictionary<string, ChannelSource>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString() ?? "";
            reader.Read();
            if (reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); continue; }
            var source = new ChannelSource();
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var field = reader.GetString();
                reader.Read();
                source = field switch
                {
                    "mode" => source with { Mode = Enum<SourceMode>(ref reader) },
                    "latestCount" => source with { LatestCount = reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var n) ? n : null },
                    "latestOrientation" => source with { LatestOrientation = Orientation(ref reader) },
                    "keywords" => source with { Keywords = reader.TokenType == JsonTokenType.String ? reader.GetString() : null },
                    "keywordOrientation" => source with { KeywordOrientation = Orientation(ref reader) },
                    "off" => source with { Off = reader.TokenType == JsonTokenType.True ? true : null },
                    _ => source,
                };
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) reader.Skip();
            }
            if (name.Length > 0 && !source.IsEmpty) result[name] = source;
        }
        return result;
    }

    private static T? Enum<T>(ref Utf8JsonReader reader) where T : struct, System.Enum =>
        reader.TokenType == JsonTokenType.String && reader.GetString() is { } s && !s.Contains(',')
            && System.Enum.TryParse<T>(s, ignoreCase: true, out var v) && System.Enum.IsDefined(v) ? v : null;

    private static ImageOrientation? Orientation(ref Utf8JsonReader reader) =>
        Enum<ImageOrientation>(ref reader) is { } o && ImageClassifier.IsKnown(o) ? o : null;

    public override void Write(Utf8JsonWriter writer, Dictionary<string, ChannelSource>? value, JsonSerializerOptions options)
    {
        if (value is null) { writer.WriteNullValue(); return; }
        writer.WriteStartObject();
        foreach (var (name, s) in value)
        {
            if (s.IsEmpty) continue;
            writer.WriteStartObject(name);
            if (s.Mode is { } m) writer.WriteString("mode", m.ToString());
            if (s.LatestCount is { } n) writer.WriteNumber("latestCount", n);
            if (s.LatestOrientation is { } lo) writer.WriteString("latestOrientation", lo.ToString());
            if (s.Keywords is { } k) writer.WriteString("keywords", k);
            if (s.KeywordOrientation is { } ko) writer.WriteString("keywordOrientation", ko.ToString());
            if (s.Off is true) writer.WriteBoolean("off", true);
            writer.WriteEndObject();
        }
        writer.WriteEndObject();
    }
}

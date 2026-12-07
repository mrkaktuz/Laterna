using System.Text.Json;
using System.Text.Json.Serialization;

namespace Twp.Core.Settings;

/// <summary>
/// Enum fields of settings.json: an unknown name, a null or an undefined number gives the first member (the default)
/// for that field only, instead of making the whole file unreadable (a newer version may add values). Written as names.
/// A field whose default is not the first member says so with <see cref="Fallback"/>.
/// </summary>
public class TolerantEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    /// <summary>The value for an unknown or missing one.</summary>
    protected virtual T Fallback => default;

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                var s = reader.GetString();
                return s is not null && !s.Contains(',') && Enum.TryParse<T>(s, ignoreCase: true, out var v) && Enum.IsDefined(v) ? v : Fallback;
            case JsonTokenType.Number:
                return reader.TryGetInt32(out var n) && Enum.IsDefined(typeof(T), n) ? (T)Enum.ToObject(typeof(T), n) : Fallback;
            default:
                reader.Skip(); // null, objects, arrays
                return Fallback;
        }
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

/// <summary>
/// A list of strings that never fails reading: a value that is not an array reads as null (the default), an item
/// that is not a string reads as null (dropped by the repair). So a damaged <c>channels</c> resets only that field.
/// </summary>
public sealed class TolerantStringArrayConverter : JsonConverter<string[]?>
{
    public override bool HandleNull => true;

    public override string[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray) { reader.Skip(); return null; }
        var items = new List<string?>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String) items.Add(reader.GetString());
            else { reader.Skip(); items.Add(null); }
        }
        return items.ToArray()!;
    }

    public override void Write(Utf8JsonWriter writer, string[]? value, JsonSerializerOptions options)
    {
        if (value is null) { writer.WriteNullValue(); return; }
        writer.WriteStartArray();
        foreach (var v in value) writer.WriteStringValue(v);
        writer.WriteEndArray();
    }
}

/// <summary>"target": an unknown value means both screens (the default), not the first member (home).</summary>
public sealed class TargetConverter : TolerantEnumConverter<Twp.Core.Abstractions.WallpaperScreen>
{
    protected override Twp.Core.Abstractions.WallpaperScreen Fallback => Twp.Core.Abstractions.WallpaperScreen.Both;
}

/// <summary>A whole number that never fails reading: anything else reads as 0 (an internal file stays usable).</summary>
public sealed class TolerantIntConverter : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var n)) return n;
        reader.Skip();
        return 0;
    }

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) => writer.WriteNumberValue(value);
}

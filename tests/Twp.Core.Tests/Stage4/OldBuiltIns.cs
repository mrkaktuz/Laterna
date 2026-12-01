using System.Text.Json;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Core.Tests.Stage4;

/// <summary>0.3.1: the three built-in mixes of 0.3.0-dev, as its mixes.json had them (a store reading it makes them own ones).</summary>
internal static class OldBuiltIns
{
    public static Mix New() => new() { Id = "new", Kind = MixKind.New, Auto = true, Rule = new MixRule { Count = 10 } };
    public static Mix Favorites() => new() { Id = "favorites", Kind = MixKind.Favorites };
    public static Mix Mono() => new() { Id = "mono", Kind = MixKind.Mono, Auto = true, Rule = new MixRule { Count = 5, Colors = [ColorTag.Mono] } };

    /// <summary>Writes a 0.3.0-dev mixes.json: the three built-in ones (or <paramref name="builtIns"/>) and <paramref name="own"/>.</summary>
    public static void Write(string path, IEnumerable<Mix>? own = null, IEnumerable<Mix>? builtIns = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new MixesFile { Mixes = [.. builtIns ?? [New(), Favorites(), Mono()], .. own ?? []] };
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(file, CoreJsonContext.Default.MixesFile));
    }
}

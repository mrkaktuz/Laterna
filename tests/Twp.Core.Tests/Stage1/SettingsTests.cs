using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.Core.Tests.Stage1;

public sealed class TempDir : IDisposable
{
    public DirectoryInfo Dir { get; } = Directory.CreateTempSubdirectory("laterna-s1");
    public string File(string name) => Path.Combine(Dir.FullName, name);
    public void Dispose() => Dir.Delete(true);
}

public class SettingsDefaultsAndStorageTests
{
    [Fact]
    public void NoFileGivesLevelZeroDefaults()
    {
        using var t = new TempDir();
        var s = new SettingsStore(t.File("settings.json")).Load();
        Assert.Equal("vizualhub", s.Channel);
        Assert.Equal(SourceMode.Latest, s.Mode);
        Assert.Equal(10, s.LatestCount);    // stage 4: 10 (was 100)
        Assert.Equal(ImageOrientation.Landscape, s.LatestOrientation); // = the former "Desktop only" on
        Assert.Equal(ImageOrientation.Landscape, s.KeywordOrientation);
        Assert.Equal(30, s.IntervalMinutes);
        Assert.Equal(10, s.CacheLimitGb); // 0.3.2 (was 2)
        Assert.Equal(UiLanguage.System, s.Language);
        Assert.True(new ApiKeyStore(t.File("keys.dat"), new Plain()).Load().IsEmpty);
    }

    [Fact]
    public void SaveLoadRoundTripsEveryField()
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.File("settings.json"));
        var s = new TwpSettings
        {
            Channel = "otherwalls", Mode = SourceMode.Keywords, LatestCount = 250,
            Keywords = "space, cats", LatestOrientation = ImageOrientation.Portrait, KeywordOrientation = ImageOrientation.All, IntervalMinutes = 180, CacheLimitGb = 7, Language = UiLanguage.Uk,
        };
        store.Save(s);
        Assert.Equal(s, store.Load());
        Assert.Contains("\"keywords\"", File.ReadAllText(t.File("settings.json"))); // readable JSON, enums as text
        Assert.Contains("\"Keywords\"", File.ReadAllText(t.File("settings.json"))); // enum value Mode = Keywords
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("{\"mode\": \"Teleport\"}")] // stage 2: an unknown enum name resets only that field
    public void CorruptFileGivesDefaultsWithoutException(string content)
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), content);
        var loaded = new SettingsStore(t.File("settings.json")).Load();
        // Stage 4 (I1.4): a readable file without any channel gets the channels of a new installation.
        var expected = content.StartsWith('{') && content.Contains("mode") ? TwpSettings.ForNewInstall() : new TwpSettings();
        Assert.Equal(expected.AllChannels, loaded.AllChannels);
        Assert.Equal(expected with { Channels = null }, loaded with { Channels = null });
    }

    [Fact]
    public void CustomKeysAreEncryptedAndEmptyDeletesTheFile()
    {
        using var t = new TempDir();
        var path = t.File("keys.dat");
        var store = new ApiKeyStore(path, new Xor());
        var keys = new CustomApiKeys("123456", new string('a', 32));
        store.Save(keys);
        Assert.DoesNotContain("123456", File.ReadAllText(path));
        Assert.Equal(keys, store.Load());
        store.Save(CustomApiKeys.None);
        Assert.False(File.Exists(path));
        Assert.True(store.Load().IsEmpty);
    }

    [Fact]
    public void UnreadableKeysFallBackToBuiltIn()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t.File("keys.dat"), [1, 2, 3]);
        Assert.True(new ApiKeyStore(t.File("keys.dat"), new Failing()).Load().IsEmpty);
    }

    internal sealed class Plain : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.ToArray();
    }

    private sealed class Xor : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => [.. d.ToArray().Select(b => (byte)(b ^ 0x5A))];
        public byte[] Unprotect(ReadOnlySpan<byte> d) => Protect(d);
    }

    private sealed class Failing : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => throw new InvalidOperationException();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => throw new System.Security.Cryptography.CryptographicException();
    }
}

public class SettingsValidationTests
{
    private static SettingsError[] Errors(TwpSettings s) => SettingsValidator.Validate(s).Problems.Select(p => p.Error).ToArray();

    [Theory]
    [InlineData("@vizualhub")]
    [InlineData("t.me/vizualhub")]
    [InlineData("https://t.me/vizualhub")]
    [InlineData("  vizualhub ")]
    public void ChannelIsNormalized(string input)
    {
        var (valid, problems) = SettingsValidator.Validate(new TwpSettings { Channel = input });
        Assert.Empty(problems);
        Assert.Equal("vizualhub", valid!.Settings.Channel);
    }

    [Theory]
    [InlineData("@ab")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("vizual hub")]
    public void BadChannelIsRejected(string input) =>
        Assert.Contains(SettingsError.ChannelInvalid, Errors(new TwpSettings { Channel = input }));

    [Theory]
    [InlineData(9, true)]
    [InlineData(10, false)]
    [InlineData(1000, false)]
    [InlineData(1001, true)]
    public void LatestCountRange(int n, bool bad) =>
        Assert.Equal(bad, Errors(new TwpSettings { LatestCount = n }).Contains(SettingsError.LatestCountOutOfRange));

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(50, false)]
    [InlineData(51, true)]
    public void CacheRange(int gb, bool bad) =>
        Assert.Equal(bad, Errors(new TwpSettings { CacheLimitGb = gb }).Contains(SettingsError.CacheLimitOutOfRange));

    // Stage 2: any whole number of minutes from 1 to 1440 (the presets of 0.1.0 stay valid).
    [Theory]
    [InlineData(1, false)] [InlineData(7, false)] [InlineData(59, false)]
    [InlineData(60, false)] [InlineData(120, false)] [InlineData(1440, false)]
    [InlineData(15, false)] [InlineData(30, false)] [InlineData(180, false)]
    [InlineData(0, true)] [InlineData(-5, true)] [InlineData(1441, true)]
    public void IntervalIsOneMinuteToADay(int m, bool bad) =>
        Assert.Equal(bad, Errors(new TwpSettings { IntervalMinutes = m }).Contains(SettingsError.IntervalInvalid));

    [Theory]
    [InlineData("", "", new SettingsError[0])]
    [InlineData("123456", "0123456789abcdef0123456789abcdef", new SettingsError[0])]
    [InlineData("12a456", "0123456789abcdef0123456789abcdef", new[] { SettingsError.ApiIdInvalid })]
    [InlineData("123456", "short", new[] { SettingsError.ApiHashInvalid })]
    [InlineData("123456", "", new[] { SettingsError.ApiKeysIncomplete })]
    [InlineData("123456", "zz23456789abcdef0123456789abcdef", new[] { SettingsError.ApiHashInvalid })]
    public void ApiKeys(string id, string hash, SettingsError[] expected) =>
        Assert.Equal(expected, SettingsValidator.ValidateApiKeys(new CustomApiKeys(id, hash)).Select(p => p.Error).ToArray());

    [Fact]
    public void SelectedNeedsATickedImage()
    {
        // I8 Ф4: "Selected" = ticks only; nothing ticked → the error under the mode, nothing applies.
        var (valid, problems) = SettingsValidator.Validate(new TwpSettings { Mode = SourceMode.Posts }, hasPicked: false);
        Assert.Null(valid);
        Assert.Equal(new SettingsProblem(SettingsError.NothingPicked), Assert.Single(problems));
        Assert.Empty(SettingsValidator.Validate(new TwpSettings { Mode = SourceMode.Posts }, hasPicked: true).Problems);
        // Not checked in other modes.
        Assert.Empty(SettingsValidator.Validate(new TwpSettings { Mode = SourceMode.Latest }, hasPicked: false).Problems);
    }

    [Fact]
    public void PostLinksOfAnOlderFileAreIgnoredAndNotWrittenAgain()
    {
        using var t = new TempDir();
        var path = t.File("settings.json");
        File.WriteAllText(path, """{ "channel": "vizualhub", "mode": "Posts", "postLinks": "https://t.me/vizualhub/5\nnot a link", "intervalMinutes": 60 }""");
        var store = new SettingsStore(path);
        var loaded = store.Load();
        Assert.Equal(SourceMode.Posts, loaded.Mode);  // the file was read, not set aside
        Assert.Equal(60, loaded.IntervalMinutes);
        Assert.Empty(Directory.GetFiles(t.Dir.FullName, "*.corrupt*"));
        loaded.Repair(out var fixedFields);
        Assert.Empty(fixedFields);                    // so Load wrote no WARN
        store.Save(loaded);
        Assert.DoesNotContain("postLinks", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EmptyKeywordsInTheirModeAreRejected()
    {
        Assert.Contains(SettingsError.KeywordsEmpty, Errors(new TwpSettings { Mode = SourceMode.Keywords, Keywords = " , ,# " }));
        // Not checked in other modes.
        Assert.Empty(Errors(new TwpSettings { Mode = SourceMode.Latest, Keywords = "" }));
    }

    [Fact]
    public void TextOfOtherModesIsKeptAsTyped()
    {
        var (valid, _) = SettingsValidator.Validate(new TwpSettings { Mode = SourceMode.Latest, Keywords = "Space , #Cats" });
        Assert.Equal("Space , #Cats", valid!.Settings.Keywords);
    }
}

public class ApiKeyResolverTests
{
    private const string H1 = "0123456789abcdef0123456789abcdef", H2 = "ffffffffffffffffffffffffffffffff", H3 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void OwnKeysWinThenEnvironmentThenBuiltIn()
    {
        Assert.Equal(ApiKeySource.Custom, ApiKeyResolver.Resolve(new("111", H1), "222", H2, "333", H3)!.Source);
        Assert.Equal(ApiKeySource.Environment, ApiKeyResolver.Resolve(CustomApiKeys.None, "222", H2, "333", H3)!.Source);
        Assert.Equal(ApiKeySource.BuiltIn, ApiKeyResolver.Resolve(CustomApiKeys.None, null, null, "333", H3)!.Source);
        Assert.Null(ApiKeyResolver.Resolve(CustomApiKeys.None, null, null, null, null));
    }

    [Fact]
    public void InvalidLevelsAreSkipped()
    {
        var r = ApiKeyResolver.Resolve(new("12a", H1), "222", "short", "333", H3)!;
        Assert.Equal((333, ApiKeySource.BuiltIn), (r.ApiId, r.Source));
    }
}

public class ApiKeyStoreLoadStateTests
{
    [Fact]
    public void NoFileIsNotAFailure()
    {
        using var t = new TempDir();
        var store = new ApiKeyStore(t.File("keys.dat"), new SettingsDefaultsAndStorageTests.Plain());
        Assert.True(store.Load().IsEmpty);
        Assert.False(store.LastLoadFailed);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("WRONG-MARKER\n123\n0123456789abcdef0123456789abcdef")]
    [InlineData("Laterna-KEYS-1\n12a\n0123456789abcdef0123456789abcdef")]
    public void UnusableFileIsAFailure(string content)
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("keys.dat"), content);
        var store = new ApiKeyStore(t.File("keys.dat"), new SettingsDefaultsAndStorageTests.Plain());
        Assert.True(store.Load().IsEmpty);
        Assert.True(store.LastLoadFailed);
    }

    [Fact]
    public void OversizedFileIsAFailure()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t.File("keys.dat"), new byte[5000]);
        var store = new ApiKeyStore(t.File("keys.dat"), new SettingsDefaultsAndStorageTests.Plain());
        store.Load();
        Assert.True(store.LastLoadFailed);
    }

    [Fact]
    public void ValidFileLoads()
    {
        using var t = new TempDir();
        var store = new ApiKeyStore(t.File("keys.dat"), new SettingsDefaultsAndStorageTests.Plain());
        store.Save(new CustomApiKeys("123", "0123456789abcdef0123456789abcdef"));
        Assert.Equal("123", store.Load().ApiId);
        Assert.False(store.LastLoadFailed);
    }
}

public class ResolvedApiKeysPrintTests
{
    [Fact]
    public void ToStringNeverShowsTheKeys()
    {
        var k = new ResolvedApiKeys(987654, "0123456789abcdef0123456789abcdef", ApiKeySource.BuiltIn);
        var s = k.ToString();
        Assert.DoesNotContain("987654", s);
        Assert.DoesNotContain("0123456789abcdef", s);
        Assert.Contains("BuiltIn", s);
    }
}

public class IntervalStorageTests
{
    [Theory]
    [InlineData(1)] [InlineData(7)] [InlineData(59)] [InlineData(60)] [InlineData(120)] [InlineData(1440)]
    [InlineData(15)] [InlineData(30)] [InlineData(180)]
    public void SavedIntervalReadsBackUnchanged(int minutes)
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.File("settings.json"));
        store.Save(new TwpSettings { IntervalMinutes = minutes });
        Assert.Equal(minutes, store.Load().IntervalMinutes);
    }

    [Theory]
    [InlineData(0)] [InlineData(1441)] [InlineData(-3)]
    public void OutOfRangeIntervalIsRepaired(int minutes)
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), $$"""{"intervalMinutes": {{minutes}}}""");
        Assert.Equal(new TwpSettings().IntervalMinutes, new SettingsStore(t.File("settings.json")).Load().IntervalMinutes);
    }
}

public class RotationPeekTests
{
    [Fact]
    public void PeekIsWhatNextTakesAcrossRounds()
    {
        var q = new RotationQueue(new Random(3));
        q.Update(["a", "b", "c"]);
        for (var i = 0; i < 20; i++)
        {
            var peeked = q.Peek();
            Assert.Equal(peeked, q.Next());          // also at the end of a round: the new round is shuffled on Peek
        }
    }

    [Fact]
    public void NewRoundNeverStartsWithTheCurrentImage()
    {
        var q = new RotationQueue(new Random(1));
        q.Update(["a", "b"]);
        for (var i = 0; i < 20; i++)
        {
            var current = q.Next();
            Assert.NotEqual(current, q.Peek());
        }
    }
}

public class TolerantEnumTests
{
    [Theory]
    [InlineData("{\"channel\":\"pics\",\"intervalMinutes\":7,\"fit\":\"zoom\"}", WallpaperFit.Fill)]
    [InlineData("{\"channel\":\"pics\",\"intervalMinutes\":7,\"fit\":null}", WallpaperFit.Fill)]
    [InlineData("{\"channel\":\"pics\",\"intervalMinutes\":7,\"fit\":\"tile\"}", WallpaperFit.Tile)]
    [InlineData("{\"channel\":\"pics\",\"intervalMinutes\":7,\"fit\":\"Tile, Center\"}", WallpaperFit.Fill)]
    [InlineData("{\"channel\":\"pics\",\"intervalMinutes\":7,\"fit\":4}", WallpaperFit.Center)]
    [InlineData("{\"channel\":\"pics\",\"intervalMinutes\":7,\"fit\":99}", WallpaperFit.Fill)]
    [InlineData("{\"channel\":\"pics\",\"intervalMinutes\":7,\"language\":\"Klingon\",\"mode\":\"Gallery\"}", WallpaperFit.Fill)]
    public void AnUnknownValueResetsOnlyItsField(string json, WallpaperFit fit)
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), json);
        var s = new SettingsStore(t.File("settings.json")).Load();
        Assert.Equal(fit, s.Fit);
        Assert.Equal("pics", s.Channel);         // the rest of the file is kept
        Assert.Equal(7, s.IntervalMinutes);
        Assert.False(File.Exists(t.File("settings.json.corrupt")));
    }
}

public class MissingFieldsTests
{
    [Fact]
    public void FieldsMissingFromTheFileTakeTheirDefaults()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), "{\"channel\":\"pics\"}");
        var s = new SettingsStore(t.File("settings.json")).Load();
        Assert.Equal(new TwpSettings() with { Channel = "pics" }, s); // e.g. the orientations stay Landscape, not Unknown
    }

    [Fact]
    public void EveryPropertyOfTheSettingsIsCoveredByTheMissingFieldsRule()
    {
        // A new field must be added to SettingsStore.WithDefaultsForMissing: a file without it would read 0/false.
        var names = typeof(TwpSettings).GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .Where(p => p.CanWrite && !p.IsDefined(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), false))
            .Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..]);
        var src = File.ReadAllText(Path.Combine(Root(), "src", "Twp.Core", "Settings", "SettingsStore.cs"));
        foreach (var n in names) Assert.Contains($"named.Contains(\"{n}\")", src);
    }

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
}

/// <summary>Tests that change process-wide defaults run alone, never next to another test class.</summary>
[CollectionDefinition("Process-wide defaults", DisableParallelization = true)]
public sealed class ProcessWideDefaults;

/// <summary>Stage 2 / I8д (Ф11): two orientations instead of "Desktop only", no migration.</summary>
public class OrientationSettingsTests
{
    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public void OlderFilesWithDesktopOnlyReadAsLandscapeWithoutAWarning(string desktopOnly)
    {
        using var t = new TempDir();
        var path = t.File("settings.json");
        File.WriteAllText(path, $$"""{ "channel": "vizualhub", "mode": "Keywords", "keywords": "sea", "desktopOnly": {{desktopOnly}}, "intervalMinutes": 60 }""");
        var store = new SettingsStore(path);
        var s = store.Load();
        Assert.Equal(ImageOrientation.Landscape, s.LatestOrientation);
        Assert.Equal(ImageOrientation.Landscape, s.KeywordOrientation);
        Assert.Equal((SourceMode.Keywords, "sea", 60), (s.Mode, s.Keywords, s.IntervalMinutes)); // the rest as it was
        Assert.Empty(Directory.GetFiles(t.Dir.FullName, "*.corrupt*"));
        s.Repair(out var fixedFields);
        Assert.Empty(fixedFields);                                                // no WARN about it
        store.Save(s);
        var json = File.ReadAllText(path);
        Assert.DoesNotContain("desktopOnly", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"latestOrientation\": \"Landscape\"", json);
        Assert.Contains("\"keywordOrientation\": \"Landscape\"", json);
    }

    [Theory]
    [InlineData("\"Sideways\"")]
    [InlineData("7")]
    [InlineData("null")]
    [InlineData("\"Unknown\"")]
    public void AnUnknownOrientationIsLandscapeAndNamed(string value)
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), $$"""{ "latestOrientation": {{value}}, "keywordOrientation": "Portrait" }""");
        var raw = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllBytes(t.File("settings.json")), CoreJsonContext.Default.TwpSettings)!;
        raw.Repair(out var fixedFields);
        Assert.Contains("latestOrientation", fixedFields);
        var s = new SettingsStore(t.File("settings.json")).Load();
        Assert.Equal(ImageOrientation.Landscape, s.LatestOrientation);
        Assert.Equal(ImageOrientation.Portrait, s.KeywordOrientation);       // the other one is kept
    }
}

/// <summary>Changes <see cref="TwpSettings.PlatformOrientation"/>: alone (review I8д).</summary>
[Collection("Process-wide defaults")]
public class PlatformOrientationTests
{
    [Fact]
    public void ThePlatformDefaultIsUsedForANewInstallation()
    {
        var before = TwpSettings.PlatformOrientation;
        try
        {
            TwpSettings.PlatformOrientation = ImageOrientation.Portrait;      // a phone head (later stages)
            var s = TwpSettings.ForNewInstall();
            Assert.Equal((ImageOrientation.Portrait, ImageOrientation.Portrait), (s.LatestOrientation, s.KeywordOrientation));
        }
        finally { TwpSettings.PlatformOrientation = before; }
    }
}

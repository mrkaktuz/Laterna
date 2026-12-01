using Twp.Core.Settings;

namespace Twp.Core.Tests.Stage1;

// Regression tests for the QA findings of increment I1.
public class I1FindingsTests
{
    private sealed class NoBlacklist : IBlacklist { public bool Contains(string k) => false; }

    private static ChannelImage Img(int id, int w, int h, string caption = "", long? group = null, long? doc = null) =>
        new("vizualhub", id, group, DateTimeOffset.UnixEpoch, caption, $"IMG_{id}.PNG", "image/png", 1000, doc ?? 10_000 + id, w, h, true);

    private static ValidSettings Valid(TwpSettings s) => SettingsValidator.Validate(s).Valid ?? throw new InvalidOperationException();

    private static ValidSettings Selected() =>
        SettingsValidator.Validate(new TwpSettings { Mode = SourceMode.Posts }, hasPicked: true).Valid!;

    [Fact] // P2-1 (since I8 Ф4: ticks instead of links)
    public void TickedPostIsKeptWhenTheSameFileWasPostedElsewhere()
    {
        foreach (var known in new[] { new[] { Img(5, 1920, 1080, doc: 777), Img(11, 1920, 1080, doc: 777) },
                                      new[] { Img(11, 1920, 1080, doc: 777), Img(5, 1920, 1080, doc: 777) } })
            Assert.Equal([11], ImageSelector.Select(known, Selected(), new NoBlacklist(), picked: [known.Single(i => i.MessageId == 11)]).Select(i => i.MessageId));
    }

    [Theory] // P2-2, P3-4
    [InlineData("#sci_fi", "sci_fi")]
    [InlineData("#sci_fi", "#sci_fi")]
    [InlineData("sci-fi art", "sci-fi")]
    [InlineData("Sci Fi", "sci_fi")]
    [InlineData("deep, space", "deep space")]
    [InlineData("йога", "йога")]                     // NFC vs NFD
    [InlineData("café", "café")]
    [InlineData("Шпалери на комп'ютер", "компʼютер")]
    public void KeywordsMatchAcrossSeparatorsAndNormalization(string caption, string keyword) =>
        Assert.True(KeywordMatcher.Matches(caption.Replace("йога", "йога".Normalize(System.Text.NormalizationForm.FormD)), KeywordMatcher.Parse(keyword)));

    [Theory]
    [InlineData("space", "spa ce")]
    [InlineData("fi sci", "sci fi")]
    public void KeywordTokensMustBeConsecutiveAndInOrder(string caption, string keyword) =>
        Assert.False(KeywordMatcher.Matches(caption, KeywordMatcher.Parse(keyword)));

    [Fact] // P3-4
    public void MoreThanTwentyKeywordsIsAValidationError()
    {
        var words = string.Join(", ", Enumerable.Range(1, 21).Select(i => $"w{i}"));
        var (_, problems) = SettingsValidator.Validate(new TwpSettings { Mode = SourceMode.Keywords, Keywords = words });
        Assert.Equal(SettingsError.KeywordsTooMany, Assert.Single(problems).Error);
    }

    [Theory] // P2-3
    [InlineData("{\"channel\":null}")]
    [InlineData("{\"mode\":\"Posts\",\"postLinks\":null,\"keywords\":null}")]
    [InlineData("{\"mode\":7,\"language\":42}")]
    public void NullsAndUnknownEnumsInTheFileFallBackToDefaults(string json)
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), json);
        var loaded = new SettingsStore(t.File("settings.json")).Load();
        var ex = Record.Exception(() => SettingsValidator.Validate(loaded));
        Assert.Null(ex);
        // A file of its own (not a new install): a missing channel is the 0.1.0 default, not the new install's list.
        Assert.Equal(json.Contains("channel") ? TwpSettings.DefaultChannel : TwpSettings.DefaultChannels[0], loaded.Channel);
        Assert.True(Enum.IsDefined(loaded.Mode));
        Assert.True(Enum.IsDefined(loaded.Language));
    }

    [Fact] // P3-2
    public void UnknownModeIsRejectedByValidation()
    {
        var (valid, problems) = SettingsValidator.Validate(new TwpSettings { Mode = (SourceMode)7 });
        Assert.Null(valid);
        Assert.Contains(problems, p => p.Error == SettingsError.ModeInvalid);
        var nullChannel = new TwpSettings { Channel = null! };
        Assert.Null(Record.Exception(() => SettingsValidator.Validate(nullChannel)));
    }

    [Fact] // P3-1 (decision: selected images have no orientation, the default Landscape does not apply)
    public void SelectedImagesIgnoreTheOrientation()
    {
        var known = new[] { Img(10, 1080, 2400), Img(11, 1080, 2400) };
        Assert.Equal([10, 11], ImageSelector.Select(known, Selected(), new NoBlacklist(), picked: known).Select(i => i.MessageId));
    }

    [Fact] // P3-3
    public void FailedSaveDoesNotLeaveAHiddenKeyOnlyInMemory()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("blocker"), "x");
        var bl = Blacklist.Load(Path.Combine(t.File("blocker"), "hidden.json")); // parent is a file → write fails
        Assert.ThrowsAny<IOException>(() => bl.Add("vizualhub/1"));
        Assert.False(bl.Contains("vizualhub/1"));
        Assert.ThrowsAny<IOException>(() => bl.Add("vizualhub/1")); // retried, not silently ignored
    }

    [Theory] // P3-5
    [InlineData("@@abcd")]
    [InlineData("abcd_")]
    [InlineData("ab__cd")]
    [InlineData("https://t.me/abcd_")]
    public void ImpossibleUsernamesAreRejected(string input) => Assert.False(TelegramNames.TryParseChannel(input, out _));

    [Theory]
    [InlineData("abcd/", "abcd")]
    [InlineData("@sci_fi_walls", "sci_fi_walls")]
    public void ValidUsernamesStillWork(string input, string expected)
    {
        Assert.True(TelegramNames.TryParseChannel(input, out var ch));
        Assert.Equal(expected, ch);
    }
}

// Regression tests for the code review of increment I1.
public class I1ReviewTests
{
    private sealed class NoBlacklist : IBlacklist { public bool Contains(string k) => false; }
    private sealed class SetBlacklist(params string[] keys) : IBlacklist { public bool Contains(string k) => keys.Contains(k); }

    private static ChannelImage Img(int id, int w, int h, long? group = null, long? doc = null) =>
        new("vizualhub", id, group, DateTimeOffset.UnixEpoch, "", $"IMG_{id}.PNG", "image/png", 1000, doc ?? 10_000 + id, w, h, true);

    private static ValidSettings Valid(TwpSettings s) => SettingsValidator.Validate(s).Valid ?? throw new InvalidOperationException();

    [Fact]
    public void OutOfRangeValuesInTheFileAreRepaired()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"),
            "{\"channel\":\"@@\",\"latestCount\":-5,\"intervalMinutes\":0,\"cacheLimitGb\":-3,\"latestOrientation\":\"All\"}");
        var s = new SettingsStore(t.File("settings.json")).Load();
        Assert.Equal(new TwpSettings { LatestOrientation = ImageOrientation.All }, s); // valid field kept, the rest repaired
        Assert.NotNull(SettingsValidator.Validate(s).Valid);
        Assert.True(s.CacheLimitBytes > 0);
    }

    [Theory]
    [InlineData("{\"mode\":\"Posts, Keywords\"}")]
    [InlineData("{\"mode\":7}")]
    public void FlagLikeOrNumericModesAreRepaired(string json)
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), json);
        Assert.Equal(SourceMode.Latest, new SettingsStore(t.File("settings.json")).Load().Mode);
    }

    [Fact]
    public void UnreadableFilesAreSetAsideNotOverwritten()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), "{ broken");
        File.WriteAllText(t.File("hidden.json"), "[[[");
        new SettingsStore(t.File("settings.json")).Load();
        Blacklist.Load(t.File("hidden.json"));
        Assert.Equal("{ broken", File.ReadAllText(t.File("settings.json.corrupt")));
        Assert.Equal("[[[", File.ReadAllText(t.File("hidden.json.corrupt")));
    }

    [Fact]
    public void OversizedFilesAreTreatedAsDamaged()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t.File("settings.json"), new byte[SettingsStore.MaxBytes + 1]);
        Assert.Equal(new TwpSettings(), new SettingsStore(t.File("settings.json")).Load());
        Assert.True(File.Exists(t.File("settings.json.corrupt")));
    }

    [Fact]
    public void ParallelSavesDoNotFail()
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.File("settings.json"));
        Parallel.For(0, 200, i => store.Save(new TwpSettings { LatestCount = 10 + i }));
        Assert.InRange(store.Load().LatestCount, 10, 209);
        Assert.Empty(Directory.GetFiles(t.Dir.FullName, "*.tmp"));
    }

    [Fact]
    public void SessionFileInPlaceOfKeysIsNotTakenForKeys()
    {
        using var t = new TempDir();
        var protector = new SettingsDefaultsAndStorageTests.Plain();
        File.WriteAllBytes(t.File("keys.dat"), protector.Protect("12345\n0123456789abcdef0123456789abcdef"u8));
        Assert.True(new ApiKeyStore(t.File("keys.dat"), protector).Load().IsEmpty);
    }

    [Fact]
    public void AHiddenTickedImageIsNotInTheRotation()
    {
        var known = new[] { Img(10, 1920, 1080, group: 4), Img(11, 1920, 1080, group: 4) };
        var s = SettingsValidator.Validate(new TwpSettings { Mode = SourceMode.Posts }, hasPicked: true).Valid!;
        var r = ImageSelector.Select(known, s, new SetBlacklist(known[0].Key), picked: known);
        Assert.Equal([11], r.Select(i => i.MessageId));
    }
}

public class I1FileFormatTests
{
    [Fact]
    public void ComputedPropertiesAreNotWritten()
    {
        using var t = new TempDir();
        new SettingsStore(t.File("settings.json")).Save(new TwpSettings());
        var json = File.ReadAllText(t.File("settings.json"));
        Assert.DoesNotContain("cacheLimitBytes", json);
        Assert.DoesNotContain("\"interval\"", json);
    }
}

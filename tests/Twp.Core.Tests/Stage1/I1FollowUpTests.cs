using Twp.Core.Settings;

namespace Twp.Core.Tests.Stage1;

// Follow-ups from the second review of increment I1.
public class I1FollowUpTests
{
    [Fact]
    public void SettingsWithBomAreRead()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t.File("settings.json"), [0xEF, 0xBB, 0xBF, .. "{\"latestOrientation\":\"All\",\"intervalMinutes\":60}"u8]);
        var s = new SettingsStore(t.File("settings.json")).Load();
        Assert.Equal(ImageOrientation.All, s.LatestOrientation);
        Assert.Equal(60, s.IntervalMinutes);
    }

    [Fact]
    public void InvalidKeysAreNotSaved()
    {
        using var t = new TempDir();
        var store = new ApiKeyStore(t.File("keys.dat"), new SettingsDefaultsAndStorageTests.Plain());
        Assert.Throws<ArgumentException>(() => store.Save(new CustomApiKeys("abc\nLaterna-KEYS-1", new string('a', 32))));
        Assert.Throws<ArgumentException>(() => store.Save(new CustomApiKeys("123", null!)));
        Assert.False(File.Exists(t.File("keys.dat")));
    }

    [Fact]
    public void StaleTempFilesAreRemovedOnLoad()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json.0123abcd.tmp"), "half");
        File.WriteAllText(t.File("hidden.json.0123abcd.tmp"), "half");
        new SettingsStore(t.File("settings.json")).Load();
        Blacklist.Load(t.File("hidden.json"));
        Assert.Empty(Directory.GetFiles(t.Dir.FullName, "*.tmp"));
    }

    [Theory]
    [InlineData("\U0001D412\U0001D429\U0001D41A\U0001D41C\U0001D41E wallpapers", "space")]  // styled letters
    [InlineData("\uFB01re", "fire")]                                                            // ligature
    [InlineData("ко\u0301т", "кот")]                                                             // stress mark
    [InlineData("Їжак і йога", "їжак")]
    public void StyledTextMatches(string caption, string keyword) =>
        Assert.True(KeywordMatcher.Matches(caption, KeywordMatcher.Parse(keyword)));
}

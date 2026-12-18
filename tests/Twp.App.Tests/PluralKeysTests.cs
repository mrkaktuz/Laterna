using System.Text.RegularExpressions;

namespace Twp.App.Tests;

/// <summary>0.4.4: every key the app counts with (T.Plural) has its forms in both languages — never a raw key on screen.</summary>
public class PluralKeysTests
{
    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void EveryCountedKeyHasItsForms()
    {
        var keys = Directory.EnumerateFiles(Path.Combine(Root(), "src", "Twp.App"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"T\.Plural\(""([a-zA-Z0-9.]+)""").Select(m => m.Groups[1].Value))
            .Distinct().ToList();
        Assert.NotEmpty(keys);
        var uk = File.ReadAllText(Path.Combine(Root(), "src", "Twp.App", "Resources", "Ui.uk.resx"));
        var en = File.ReadAllText(Path.Combine(Root(), "src", "Twp.App", "Resources", "Ui.resx"));
        var missing = keys.Where(k =>
        {
            var n = k.Replace('.', '_');
            return !(uk.Contains($"\"{n}_one\"") && uk.Contains($"\"{n}_few\"") && uk.Contains($"\"{n}_many\"") && en.Contains($"\"{n}_one\"") && en.Contains($"\"{n}_other\""));
        }).ToList();
        Assert.True(missing.Count == 0, "no plural forms: " + string.Join(", ", missing));
    }
}

/// <summary>0.4.6: «2 канали» in the import's header — the nominative forms of bk.nCh in both languages.</summary>
[Collection("UI language")]
public class ChannelCountTests
{
    [Theory]
    [InlineData("uk-UA", 1, "1 канал")]
    [InlineData("uk-UA", 2, "2 канали")]
    [InlineData("uk-UA", 5, "5 каналів")]
    [InlineData("uk-UA", 11, "11 каналів")]
    [InlineData("uk-UA", 21, "21 канал")]
    [InlineData("en-US", 1, "1 channel")]
    [InlineData("en-US", 2, "2 channels")]
    [InlineData("en-US", 21, "21 channels")]
    public void TheNominative(string culture, int n, string expected)
    {
        var before = T.Culture;
        try
        {
            T.Culture = new System.Globalization.CultureInfo(culture);
            Assert.Equal(expected, T.Plural("bk.nCh", n));
        }
        finally { T.Culture = before; }
    }
}

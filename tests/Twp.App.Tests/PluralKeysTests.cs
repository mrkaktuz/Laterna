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

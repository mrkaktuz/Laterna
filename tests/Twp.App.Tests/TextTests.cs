using System.Globalization;
using System.Xml.Linq;
using Twp.Core.Engine;

namespace Twp.App.Tests;

[Collection("UI language")]
public class PluralTests
{
    [Theory]
    [InlineData(1, "шпалера")]
    [InlineData(2, "шпалери")] [InlineData(3, "шпалери")] [InlineData(4, "шпалери")]
    [InlineData(5, "шпалер")] [InlineData(11, "шпалер")] [InlineData(12, "шпалер")] [InlineData(14, "шпалер")] [InlineData(20, "шпалер")]
    [InlineData(21, "шпалера")]
    [InlineData(22, "шпалери")]
    [InlineData(25, "шпалер")] [InlineData(111, "шпалер")]
    [InlineData(0, "шпалер")]
    public void Ukrainian(long n, string word)
    {
        var uk = CultureInfo.GetCultureInfo("uk");
        Assert.EndsWith($"{n} {word}", Render("tray.st.ok", n, uk));
        Assert.StartsWith($"{n} {word}", Render("set.statusCount", n, uk));
    }

    [Theory]
    [InlineData(1, "1 wallpaper in rotation")]
    [InlineData(2, "2 wallpapers in rotation")]
    [InlineData(21, "21 wallpapers in rotation")]
    public void English(long n, string expected) =>
        Assert.Equal(expected, Render("set.statusCount", n, CultureInfo.GetCultureInfo("en")));

    private static string Render(string key, long n, CultureInfo culture)
    {
        lock (typeof(T))
        {
            var old = T.Culture;
            T.Culture = culture;
            try { return T.Plural(key, n, ("time", "14:20")); }
            finally { T.Culture = old; }
        }
    }
}

[Collection("UI language")]
public class ResourceTests
{
    private static string ResourcesDir([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "Twp.App", "Resources"));

    private static Dictionary<string, string> Load(string file) =>
        XDocument.Load(Path.Combine(ResourcesDir(), file)).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!);

    [Fact]
    public void EnglishAndUkrainianHaveTheSameKeysAndPlaceholders()
    {
        var en = Load("Ui.resx");
        var uk = Load("Ui.uk.resx");
        Assert.Equal(en.Keys.Order(), uk.Keys.Order());
        foreach (var key in en.Keys)
        {
            // {app} may be used in one language only ("About Laterna" / "Про застосунок"): it is filled automatically.
            var pe = System.Text.RegularExpressions.Regex.Matches(en[key], @"\{\w+\}").Select(m => m.Value).Where(p => p != "{app}").Order();
            var pu = System.Text.RegularExpressions.Regex.Matches(uk[key], @"\{\w+\}").Select(m => m.Value).Where(p => p != "{app}").Order();
            Assert.True(pe.SequenceEqual(pu), $"{key}: placeholders differ");
            Assert.False(string.IsNullOrWhiteSpace(uk[key]), $"{key}: empty uk");
        }
    }

    [Fact]
    public void NameIsTwpAndTelegramOnlyAsUnofficial()
    {
        foreach (var file in new[] { "Ui.resx", "Ui.uk.resx" })
        {
            var r = Load(file);
            Assert.Equal("Laterna", r["app_name"]);
            Assert.Equal("Laterna on Windows", r["app_device"]);
            Assert.Contains("Laterna", r["app_full"]);
            Assert.Matches("(unofficial|неофіційн)", r["app_full"]);
            Assert.Matches("(Unofficial|Неофіційний)", r["app_unofficial"]);
        }
    }

    [Fact]
    public void EveryKeyUsedInCodeExists()
    {
        var en = Load("Ui.resx");
        var src = Path.GetFullPath(Path.Combine(ResourcesDir(), ".."));
        var used = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "T\\.(?:Get|Raw)\\(\"([a-zA-Z0-9_.]+)\"").Select(m => m.Groups[1].Value))
            .Distinct();
        foreach (var key in used) Assert.True(en.ContainsKey(key.Replace('.', '_')), $"missing resource {key}");
        foreach (var key in new[] { "tray.st.ok", "set.statusCount", "tray.st.sync" })
            foreach (var form in new[] { "one", "few", "many", "other" })
                Assert.True(en.ContainsKey($"{key.Replace('.', '_')}_{form}"));
    }

    [Fact]
    public void FillReplacesAppAndDevice()
    {
        Assert.Equal("Laterna x 5", T.Fill("{app} x {n}", ("n", 5)));
        Assert.Contains("Laterna on Windows", T.Fill("{device}"));
    }
}

[Collection("UI language")]
public class TrayTipTests
{
    private static EngineStatus Ok(bool nothing = false, bool prot = false, bool notFound = false) =>
        new(EngineState.Ok, DateTimeOffset.Now, null, 10, "k", true, prot, notFound, nothing);

    [Fact]
    public void ProblemsAreShownInTheTipNotUpdatedAt()
    {
        lock (typeof(T))
        {
            var old = T.Culture;
            T.Culture = CultureInfo.GetCultureInfo("en");
            try
            {
                var settings = new Twp.Core.Settings.TwpSettings { Mode = Twp.Core.Settings.SourceMode.Keywords, Keywords = "zzzzqq" };
                Assert.Contains("updated at", TrayController.TipText(Ok(), TrayController.StatusText(Ok(), settings)));
                foreach (var st in new[] { Ok(nothing: true), Ok(prot: true), Ok(notFound: true) })
                {
                    var tip = TrayController.TipText(st, TrayController.StatusText(st, settings));
                    Assert.DoesNotContain("updated at", tip);
                    Assert.StartsWith("Laterna — ", tip);
                }
                Assert.Contains("zzzzqq", TrayController.TipText(Ok(nothing: true), TrayController.StatusText(Ok(nothing: true), settings)));
                Assert.True(TrayController.TipText(Ok(nothing: true), new string('x', 300)).Length <= 127);
            }
            finally { T.Culture = old; }
        }
    }
}

/// <summary>THIRD-PARTY-NOTICES.txt (tools/notices.py) lists every package the Windows app is built from.</summary>
public class NoticesTests
{
    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void EveryLockedPackageIsListed()
    {
        var notices = File.ReadAllText(Path.Combine(Root(), "THIRD-PARTY-NOTICES.txt"));
        var missing = new List<string>();
        // Both heads: Laterna.exe and the APK carry the same file.
        foreach (var head in new[] { "Twp.Desktop", "Twp.Android" })
        {
            using var lockJson = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "src", head, "packages.lock.json")));
            foreach (var fw in lockJson.RootElement.GetProperty("dependencies").EnumerateObject())
                foreach (var pkg in fw.Value.EnumerateObject())
                {
                    if (pkg.Value.GetProperty("type").GetString() == "Project") continue;
                    var line = $"\n{pkg.Name} {pkg.Value.GetProperty("resolved").GetString()}\n";
                    if (!notices.Replace("\r\n", "\n").Contains(line)) missing.Add(line.Trim());
                }
        }
        Assert.True(missing.Count == 0, "Run tools/notices.py: not listed: " + string.Join(", ", missing.Distinct()));
        Assert.Contains("Lucide icons", notices);
        Assert.Contains("Inter font", notices);
        Assert.Contains(".NET runtime", notices);
        Assert.Contains(".NET for Android", notices);
    }
}

public class NoticesReflowTests
{
    [Fact]
    public void ProseIsJoinedStructureIsKept()
    {
        var mit = "Permission is hereby granted, free of charge, to any person obtaining a copy\n" +
                  "of this software and associated documentation files (the \"Software\"), to deal\n" +
                  "in the Software without restriction.\n\nTHE SOFTWARE IS PROVIDED \"AS IS\".";
        Assert.Equal("Permission is hereby granted, free of charge, to any person obtaining a copy of this software and " +
                     "associated documentation files (the \"Software\"), to deal in the Software without restriction.\n\n" +
                     "THE SOFTWARE IS PROVIDED \"AS IS\".", NoticesReflow.Apply(mit));

        var structured = "========================================\nAvalonia 12.1.6\nLicense: MIT\n" +
                         "Redistribution and use in source and binary forms, with or without modification, are\n" +
                         "permitted provided that the following conditions are met:\n" +
                         "1. Redistributions of source code must retain the above copyright notice, this list\n" +
                         "   of conditions and the following disclaimer.\n" +
                         "    int main(void) { return 0; } // an indented code line of the runtime notices....";
        var r = NoticesReflow.Apply(structured);
        Assert.Contains("========================================\nAvalonia 12.1.6\nLicense: MIT\n", r);   // short lines kept
        Assert.Contains("modification, are permitted provided that the following conditions are met:\n1. Redistributions", r);
        Assert.Contains("this list\n   of conditions", r);                                                  // indented kept
        Assert.Contains("\n    int main(void)", r);

        var lettered = "a. No trademark or patent rights held by Affirmer are waived, abandoned, surrendered, licensed.\n" +
                       "b. Affirmer offers the Work as-is and makes no representations or warranties of any kind.";
        Assert.Equal(lettered, NoticesReflow.Apply(lettered));
        var comments = "// Redistribution and use in source and binary forms, with or without\n// modification, are permitted.";
        Assert.Equal(comments, NoticesReflow.Apply(comments));
    }
}

public class TrayShortTests
{
    [Fact]
    public void LongNamesAreShortenedOnTextElementBoundaries()
    {
        var a24 = new string('a', 24);
        Assert.Equal(a24, TrayController.Short(a24));
        Assert.Equal(new string('a', 23) + "…", TrayController.Short(new string('a', 25)));
        var emoji = new string('a', 22) + "😀😀😀";          // a surrogate pair right at the cut
        var cut = TrayController.Short(emoji);
        Assert.EndsWith("…", cut);
        Assert.False(char.IsHighSurrogate(cut[^2]));          // never half an emoji
    }
}

public class ChannelsTrayTests
{
    [Fact]
    public void SomeChannelsUnavailableIsSaidInTheMenuAndTip()
    {
        lock (typeof(T))
        {
            var old = T.Culture;
            T.Culture = CultureInfo.GetCultureInfo("en");
            try
            {
                var st = new EngineStatus(EngineState.Ok, DateTimeOffset.Now, null, 10, "k", true, false, false, false)
                {
                    ChannelCount = 3,
                    ChannelProblems = new Dictionary<string, ChannelProblem> { ["a"] = ChannelProblem.NotFound, ["b"] = ChannelProblem.Protected },
                };
                var settings = new Twp.Core.Settings.TwpSettings { Channels = ["a", "b", "c"] };
                var text = TrayController.StatusText(st, settings);
                Assert.Equal("Some channels are unavailable (2)", text);
                Assert.DoesNotContain("updated at", TrayController.TipText(st, text));
            }
            finally { T.Culture = old; }
        }
    }

    [Fact]
    public void AllChannelsBrokenForDifferentReasonsSayUnavailableAndOneFailedChannelAloneSaysNothingNew()
    {
        lock (typeof(T))
        {
            var old = T.Culture;
            T.Culture = CultureInfo.GetCultureInfo("en");
            try
            {
                var all = new EngineStatus(EngineState.Ok, DateTimeOffset.Now, null, 0, null, true, false, false, false)
                {
                    ChannelCount = 2,
                    ChannelProblems = new Dictionary<string, ChannelProblem> { ["a"] = ChannelProblem.Protected, ["b"] = ChannelProblem.NotFound },
                };
                Assert.Equal("Some channels are unavailable (2)", TrayController.StatusText(all, new Twp.Core.Settings.TwpSettings { Channels = ["a", "b"] }));
                // One channel only: as in 0.1.0 (its errors are retried; the tray has no "some channels" line).
                var one = new EngineStatus(EngineState.Ok, DateTimeOffset.Now, null, 3, "k", false, false, false, false)
                {
                    ChannelCount = 1,
                    ChannelProblems = new Dictionary<string, ChannelProblem> { ["a"] = ChannelProblem.Failed },
                };
                Assert.DoesNotContain("unavailable", TrayController.StatusText(one, new Twp.Core.Settings.TwpSettings { Channel = "a" }));
            }
            finally { T.Culture = old; }
        }
    }
}

/// <summary>Rename (Laterna): the device name in code and in the texts, in both languages, is one and the same.</summary>
public class AppNameTests
{
    [Fact]
    public void TheDeviceNamesInCodeAndTextsAgree()
    {
        foreach (var lang in new[] { "en", "uk" })
        {
            var doc = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Twp.App", "Resources",
                lang == "en" ? "Ui.resx" : "Ui.uk.resx"));
            string Value(string key) => doc.Root!.Elements("data").First(d => (string?)d.Attribute("name") == key).Element("value")!.Value;
            Assert.Equal(Twp.Core.AppNames.DeviceWindows, Value("app_device"));
            Assert.Equal(Twp.Core.AppNames.DeviceAndroid, Value("app_deviceAndroid"));
            Assert.Equal(Twp.Core.AppNames.Product, Value("app_name"));
        }
    }
}

[CollectionDefinition("UI language", DisableParallelization = true)]
public class UiLanguageCollection;

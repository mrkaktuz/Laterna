using System.Globalization;
using System.Resources;
using System.Text;

namespace Twp.App;

/// <summary>
/// UI strings from Resources/Ui*.resx (generated from docs/design/strings.js by tools/strings_resx.py).
/// Keys are the designer's keys with '.' → '_'. Placeholders are named: {app}, {n}, {time}, …;
/// {app} and {device} are filled automatically.
/// </summary>
public static class T
{
    private static readonly ResourceManager Resources = new("Twp.App.Resources.Ui", typeof(T).Assembly);

    public static CultureInfo Culture { get; set; } = CultureInfo.CurrentUICulture;

    /// <summary>Raw string (placeholders not filled). Missing keys return the key itself (visible in tests and UI).</summary>
    public static string Raw(string key) => Resources.GetString(key.Replace('.', '_'), Culture) ?? key;

    /// <summary>String with placeholders filled.</summary>
    public static string Get(string key, params (string Name, object? Value)[] args) => Fill(Raw(key), args);

    /// <summary>String with number agreement: uses key_one / key_few / key_many / key_other and fills {n}.</summary>
    public static string Plural(string key, long n, params (string Name, object? Value)[] args) =>
        Fill(Raw($"{key}_{Twp.App.Plural.Form(Culture, n)}"), [("n", n), .. args]);

    /// <summary>The key of the device name in "{device}" (the session's name in Telegram → Devices): a phone sets its own.</summary>
    public static string DeviceKey { get; set; } = "app.device";

    public static string Fill(string template, params (string Name, object? Value)[] args)
    {
        var sb = new StringBuilder(template);
        sb.Replace("{app}", Raw("app.name"));
        sb.Replace("{device}", Raw(DeviceKey));
        foreach (var (name, value) in args)
            sb.Replace("{" + name + "}", Convert.ToString(value, Culture));
        return sb.ToString();
    }

    /// <summary>
    /// "every 7 min" / "щогодини" for an interval in minutes (HANDOFF 5, Interval): 1, 60 and 1440 have their own words,
    /// the presets of 0.1.0 (15, 30, 180) keep theirs, other whole hours are "every n hours", the rest "every n min".
    /// </summary>
    public static string Every(int minutes) => minutes switch
    {
        1 or 15 or 30 or 60 or 180 or 1440 => Raw($"every.{minutes}"),
        _ when minutes % 60 == 0 => Plural("every.hour", minutes / 60),
        _ => Plural("every.min", minutes),
    };

    /// <summary>Local time as HH:mm (24-hour in both languages).</summary>
    public static string Time(DateTimeOffset t) => t.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>CLDR plural categories for the supported languages.</summary>
public static class Plural
{
    public static string Form(CultureInfo culture, long n)
    {
        n = Math.Abs(n);
        if (culture.TwoLetterISOLanguageName == "uk")
        {
            long mod10 = n % 10, mod100 = n % 100;
            if (mod10 == 1 && mod100 != 11) return "one";
            if (mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14) return "few";
            return "many";
        }
        return n == 1 ? "one" : "other";
    }
}

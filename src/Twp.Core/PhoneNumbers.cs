namespace Twp.Core;

/// <summary>
/// The phone number field of the phone sign-in (HANDOFF 15a–15d), without a phone-number library: the country calling
/// code of the SIM (or the system region) is put in front, a pasted number is cleaned, Ukraine is grouped
/// "+380 67 123 45 67", other countries get a space after their calling code. Telegram gets "+" and the digits only.
/// </summary>
public static class PhoneNumbers
{
    public const int MinDigits = 8, MaxDigits = 15;

    /// <summary>ITU-T E.164 calling codes by ISO 3166-1 alpha-2 (shared codes such as +1 and +7 appear once per country).</summary>
    private static readonly Dictionary<string, string> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UA"] = "380", ["PL"] = "48", ["DE"] = "49", ["GB"] = "44", ["US"] = "1", ["CA"] = "1", ["FR"] = "33", ["IT"] = "39",
        ["ES"] = "34", ["PT"] = "351", ["NL"] = "31", ["BE"] = "32", ["LU"] = "352", ["IE"] = "353", ["IS"] = "354",
        ["AL"] = "355", ["MT"] = "356", ["CY"] = "357", ["FI"] = "358", ["BG"] = "359", ["HU"] = "36", ["LT"] = "370",
        ["LV"] = "371", ["EE"] = "372", ["MD"] = "373", ["AM"] = "374", ["BY"] = "375", ["AD"] = "376", ["MC"] = "377",
        ["SM"] = "378", ["RS"] = "381", ["ME"] = "382", ["XK"] = "383", ["HR"] = "385", ["SI"] = "386", ["BA"] = "387",
        ["MK"] = "389", ["CZ"] = "420", ["SK"] = "421", ["LI"] = "423", ["AT"] = "43", ["CH"] = "41", ["DK"] = "45",
        ["SE"] = "46", ["NO"] = "47", ["RO"] = "40", ["GR"] = "30", ["TR"] = "90", ["GE"] = "995", ["AZ"] = "994",
        ["KZ"] = "7", ["RU"] = "7", ["UZ"] = "998", ["KG"] = "996", ["TJ"] = "992", ["TM"] = "993", ["IL"] = "972",
        ["PS"] = "970", ["JO"] = "962", ["LB"] = "961", ["SY"] = "963", ["IQ"] = "964", ["KW"] = "965", ["SA"] = "966",
        ["YE"] = "967", ["OM"] = "968", ["AE"] = "971", ["QA"] = "974", ["BH"] = "973", ["IR"] = "98", ["EG"] = "20",
        ["MA"] = "212", ["DZ"] = "213", ["TN"] = "216", ["LY"] = "218", ["NG"] = "234", ["GH"] = "233", ["KE"] = "254",
        ["ET"] = "251", ["TZ"] = "255", ["UG"] = "256", ["ZA"] = "27", ["IN"] = "91", ["PK"] = "92", ["BD"] = "880",
        ["LK"] = "94", ["NP"] = "977", ["CN"] = "86", ["HK"] = "852", ["MO"] = "853", ["TW"] = "886", ["JP"] = "81",
        ["KR"] = "82", ["MN"] = "976", ["VN"] = "84", ["TH"] = "66", ["MY"] = "60", ["SG"] = "65", ["ID"] = "62",
        ["PH"] = "63", ["AU"] = "61", ["NZ"] = "64", ["MX"] = "52", ["BR"] = "55", ["AR"] = "54", ["CL"] = "56",
        ["CO"] = "57", ["PE"] = "51", ["VE"] = "58", ["EC"] = "593", ["BO"] = "591", ["PY"] = "595", ["UY"] = "598",
        ["CU"] = "53", ["DO"] = "1", ["PR"] = "1", ["JM"] = "1", ["CR"] = "506", ["PA"] = "507", ["GT"] = "502",
    };

    /// <summary>
    /// Countries whose numbers are dialled at home with a leading "0" (the trunk prefix) that is not part of the
    /// international number: "+380 067…" / "+44 07911…" lose that "0" (review I2).
    /// </summary>
    private static readonly HashSet<string> TrunkZero =
    [
        "380", "44", "49", "33", "31", "32", "43", "41", "46", "358", "90", "61", "64", "81", "82", "86", "91", "92",
        "880", "20", "27", "234", "254", "972", "966", "971", "375", "373", "374", "995", "994", "62", "63", "66", "84", "60",
    ];

    /// <summary>"+" and the calling code of a country (empty: just "+").</summary>
    public static string PrefixFor(string? countryIso) =>
        countryIso is { Length: 2 } iso && Codes.TryGetValue(iso, out var code) ? "+" + code : "+";

    /// <summary>The digits of a text (everything else dropped).</summary>
    public static string Digits(string? text) => new((text ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>
    /// A pasted text into the field that holds <paramref name="current"/>: starting with "+" or "00", or with the calling
    /// code already in the field, it replaces the field; a local "0…" number after +380 loses its "0"; anything else is
    /// added after the field's calling code.
    /// </summary>
    public static string Paste(string current, string pasted)
    {
        var text = (pasted ?? "").Trim();
        var digits = Digits(text);
        if (digits.Length == 0) return current;
        if (text.StartsWith('+')) return Format(digits);
        if (text.StartsWith("00", StringComparison.Ordinal)) return Format(digits[2..]);
        var prefix = Digits(current);
        if (prefix.Length > 0 && digits.StartsWith(prefix, StringComparison.Ordinal) && digits.Length >= MinDigits) return Format(digits);
        if (prefix == "380" && digits.StartsWith('0')) digits = digits[1..]; // 067 123 45 67 → +380 67 123 45 67
        return Format(prefix + digits);
    }

    /// <summary>"+380 67 123 45 67"; other countries: "+48 123456789" (a space after the calling code).</summary>
    public static string Format(string digitsOrText)
    {
        var d = Digits(digitsOrText);
        if (CallingCodeOf(d) is { } cc && TrunkZero.Contains(cc) && d.Length > cc.Length && d[cc.Length] == '0')
            d = d[..cc.Length] + d[(cc.Length + 1)..]; // "+380 067…" → "+380 67…"
        if (d.Length > MaxDigits) d = d[..MaxDigits];
        if (d.Length == 0) return "+";
        if (d.StartsWith("380", StringComparison.Ordinal))
        {
            var rest = d[3..];
            var parts = new List<string> { "+380" };
            foreach (var size in new[] { 2, 3, 2, 2 })
            {
                if (rest.Length == 0) break;
                var take = Math.Min(size, rest.Length);
                parts.Add(rest[..take]);
                rest = rest[take..];
            }
            if (rest.Length > 0) parts[^1] += rest;
            return string.Join(' ', parts);
        }
        var code = CallingCodeOf(d);
        return code is null || code.Length == d.Length ? "+" + d : $"+{code} {d[code.Length..]}";
    }

    /// <summary>What Telegram gets: "+" and the digits.</summary>
    public static string ForTelegram(string field) => "+" + Digits(field);

    /// <summary>8–15 digits with the calling code (checked before the request, 15c).</summary>
    public static bool IsPlausible(string field) => Digits(field).Length is >= MinDigits and <= MaxDigits;

    /// <summary>The country calling code a number starts with (codes are prefix-free), null when unknown.</summary>
    public static string? CallingCodeOf(string digits)
    {
        for (var n = 3; n >= 1; n--)
            if (digits.Length >= n && Codes.ContainsValue(digits[..n])) return digits[..n];
        return null;
    }
}

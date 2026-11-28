using System.Globalization;
using System.Text.RegularExpressions;

namespace Twp.Core.Update;

/// <summary>
/// A version as Laterna tags it: <c>X.Y.Z</c> or <c>X.Y.Z-pre</c> (e.g. <c>0.2.0-rc.1</c>, <c>0.1.0-test.29</c>); build
/// metadata after "+" is ignored. Ordered by Semantic Versioning 2.0 (a pre-release is lower than its release).
/// </summary>
public sealed partial record SemVer(int Major, int Minor, int Patch, string Pre) : IComparable<SemVer>
{
    // ASCII digits only ([0-9], not \d: that also matches other scripts' digits, which int.Parse rejects).
    [GeneratedRegex(@"^v?([0-9]{1,9})\.([0-9]{1,9})\.([0-9]{1,9})(?:-([0-9A-Za-z]+(?:\.[0-9A-Za-z]+)*))?(?:\+[0-9A-Za-z.-]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public bool IsPrerelease => Pre.Length > 0;

    public static bool TryParse(string? text, out SemVer version)
    {
        version = new SemVer(0, 0, 0, "");
        var m = text is null ? null : Pattern().Match(text.Trim()); // one leading "v" at most (in the pattern)
        if (m is not { Success: true }) return false;
        version = new SemVer(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
            int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), m.Groups[4].Value);
        return true;
    }

    public int CompareTo(SemVer? other)
    {
        if (other is null) return 1;
        var c = Major.CompareTo(other.Major);
        if (c == 0) c = Minor.CompareTo(other.Minor);
        if (c == 0) c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;
        if (Pre.Length == 0 && other.Pre.Length == 0) return 0;
        if (Pre.Length == 0) return 1;        // 0.2.0 > 0.2.0-rc.1
        if (other.Pre.Length == 0) return -1;
        var a = Pre.Split('.');
        var b = other.Pre.Split('.');
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            var an = int.TryParse(a[i], NumberStyles.None, CultureInfo.InvariantCulture, out var ai);
            var bn = int.TryParse(b[i], NumberStyles.None, CultureInfo.InvariantCulture, out var bi);
            c = (an, bn) switch
            {
                (true, true) => ai.CompareTo(bi),
                (true, false) => -1, // numeric identifiers are lower than alphanumeric ones
                (false, true) => 1,
                _ => string.CompareOrdinal(a[i], b[i]),
            };
            if (c != 0) return Math.Sign(c);
        }
        return a.Length.CompareTo(b.Length);
    }

    public static bool operator >(SemVer a, SemVer b) => a.CompareTo(b) > 0;
    public static bool operator <(SemVer a, SemVer b) => a.CompareTo(b) < 0;

    public override string ToString() => Pre.Length == 0 ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Pre}";
}

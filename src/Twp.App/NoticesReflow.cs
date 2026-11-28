using System.Text;
using System.Text.RegularExpressions;

namespace Twp.App;

/// <summary>
/// For display only (About → Third-party libraries): joins hard-wrapped prose lines of the notices into paragraphs, so
/// the narrow box does not wrap every ~80-column line twice. The file itself stays verbatim. Lists, indented blocks,
/// separators and short lines (copyright lines, headings) are left as they are.
/// </summary>
public static partial class NoticesReflow
{
    private const int WrappedLineMin = 60; // a shorter line ends where its author ended it

    // Indented, bullets, separators, "//" or "#" comment blocks (BSD texts in source form), "1." / "a." / "(a)" items.
    [GeneratedRegex(@"^(\s|[-*•#=+|/]|\d+[.)]\s|[a-zA-Z][.)]\s|\(?[a-z0-9]{1,3}\)\s)", RegexOptions.CultureInvariant)]
    private static partial Regex Structured();

    public static string Apply(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var sb = new StringBuilder(text.Length);
        string? prev = null;
        foreach (var line in lines)
        {
            var join = prev is not null
                && prev.Length >= WrappedLineMin
                && !Structured().IsMatch(prev)
                && !prev.TrimEnd().EndsWith(':')
                && line.Length > 0
                && !Structured().IsMatch(line);
            if (prev is not null) sb.Append(join ? ' ' : '\n');
            sb.Append(join ? line.TrimStart() : line);
            prev = line;
        }
        return sb.ToString();
    }
}

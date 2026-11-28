using System.Globalization;
using System.Text;

namespace Twp.Core.Engine;

/// <summary>A channel title from Telegram (or from index.json, which is not trusted), made safe to show.</summary>
public static class ChannelTitle
{
    /// <summary>Telegram allows 128 characters; anything longer is cut.</summary>
    public const int MaxLength = 128;

    /// <summary>
    /// Without control and format characters (bidi overrides, zero-width), whitespace collapsed, at most
    /// <see cref="MaxLength"/> characters (never inside an emoji). Null when nothing is left.
    /// </summary>
    public static string? Clean(string? title) => Clean(title, MaxLength);

    /// <summary>The same for other text from Telegram shown on one or two lines (a post caption in the gallery).</summary>
    public static string? Clean(string? title, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        var sb = new StringBuilder(Math.Min(title.Length, maxLength * 2));
        var space = false;
        var e = StringInfo.GetTextElementEnumerator(title);
        while (e.MoveNext())
        {
            var el = (string)e.Current;
            var cat = CharUnicodeInfo.GetUnicodeCategory(el, 0);
            if (char.IsWhiteSpace(el[0]) || cat is UnicodeCategory.Control) { space = sb.Length > 0; continue; }
            if (cat is UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse) continue;
            if (space) { sb.Append(' '); space = false; }
            if (sb.Length + el.Length > maxLength) break;
            sb.Append(el);
        }
        return sb.Length == 0 ? null : sb.ToString();
    }
}

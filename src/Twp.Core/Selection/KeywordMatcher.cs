using System.Text;

namespace Twp.Core;

/// <summary>
/// "By word" mode: comma-separated words or phrases, case-insensitive, '#' optional.
/// Captions and keywords are split into word tokens the same way (letters and digits; '_', '-', '#', spaces
/// and punctuation separate tokens), so "#sci_fi", "sci-fi" and "sci fi" all mean the tokens [sci, fi].
/// A keyword matches when its tokens appear consecutively in the caption; the last token may be the
/// beginning of a caption word, so Ukrainian word forms match ("кіт" finds "кітик"; trade-off: "кот" also
/// finds "котлета").
/// </summary>
public static class KeywordMatcher
{
    public const int MaxKeywords = 20;

    /// <summary>
    /// 0.4.8: a list's length a field takes (UTF-8 bytes): the biggest rule allowed — its 11 lists at this — still fits a
    /// shared mix's link in any script (≈ 270 Cyrillic letters, 512 Latin, 180 CJK; mixed scripts too). Rules saved before stay.
    /// </summary>
    public const int MaxKeywordBytes = 540; // 0.4.8: 600 let a mixed Cyrillic / Latin list past the link (8294 > 8192)

    /// <summary>0.4.8: the words as typed are longer than a field takes.</summary>
    public static bool TooLong(string? text) =>
        (text ?? "").Trim() is var t && (Encoding.UTF8.GetByteCount(t) > MaxKeywordBytes || t.Length > Sharing.MixLink.MaxKeywordChars);

    /// <summary>0.4.8: the field's message for words it does not take (null: they are fine); keys of the UI's strings.</summary>
    public static string? FieldProblem(string? text) =>
        CountRaw(text) > MaxKeywords ? "set.src.wordTooMany" : TooLong(text) ? "set.src.wordTooLong" : null;

    /// <summary>Normalized keywords (each a space-joined token list), no duplicates, at most <see cref="MaxKeywords"/>.</summary>
    public static IReadOnlyList<string> Parse(string? text) =>
        SplitRaw(text).Select(k => string.Join(' ', Tokens(k))).Where(k => k.Length > 0).Distinct().Take(MaxKeywords).ToList();

    /// <summary>How many non-empty keywords the user typed (for the "too many" check).</summary>
    public static int CountRaw(string? text) =>
        SplitRaw(text).Select(k => string.Join(' ', Tokens(k))).Where(k => k.Length > 0).Distinct().Count();

    public static bool Matches(string? caption, IReadOnlyList<string> keywords)
    {
        if (string.IsNullOrWhiteSpace(caption) || keywords.Count == 0) return false;
        var words = Tokens(caption);
        foreach (var keyword in keywords)
        {
            var k = keyword.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (k.Length > 0 && ContainsSequence(words, k)) return true;
        }
        return false;
    }

    private static bool ContainsSequence(List<string> words, string[] k)
    {
        for (var start = 0; start + k.Length <= words.Count; start++)
        {
            var ok = true;
            for (var j = 0; j < k.Length && ok; j++)
            {
                var w = words[start + j];
                ok = j == k.Length - 1 ? w.StartsWith(k[j], StringComparison.Ordinal) : w == k[j];
            }
            if (ok) return true;
        }
        return false;
    }

    private static IEnumerable<string> SplitRaw(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : text.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Lowercase NFC word tokens; apostrophes inside words are dropped ("комп'ютер" → "компютер").</summary>
    public static List<string> Tokens(string text)
    {
        // NFKC folds styled letters (𝐒𝐩𝐚𝐜𝐞) and ligatures (ﬁ); the stress mark U+0301 is dropped (ко́т = кот),
        // other combining marks stay (й, ї are single letters after composition).
        var s = text.Normalize(NormalizationForm.FormKC).Replace("\u0301", "", StringComparison.Ordinal)
            .Normalize(NormalizationForm.FormC).ToLowerInvariant();
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var c in s)
        {
            if (c is '\'' or '\u2019' or '\u02BC' or '`') continue; // U+02BC counts as a letter in Unicode
            if (char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark) current.Append(c);
            else if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); }
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        return tokens;
    }
}

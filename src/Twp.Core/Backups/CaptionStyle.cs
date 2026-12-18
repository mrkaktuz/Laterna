namespace Twp.Core.Backups;

/// <summary>
/// 0.4.6: how a backup's caption looks in Telegram — the first line bold, each label with its colon bold (a label: the
/// text before «: » at the start of a line or after « · »), the backup's tag a hashtag. Offsets and lengths in UTF-16
/// units of the text as sent (what Telegram counts). The words come from the app's strings in either language.
/// </summary>
public static class CaptionStyle
{
    public enum Kind { Bold, Hashtag }

    public sealed record Span(Kind Kind, int Offset, int Length);

    public static IReadOnlyList<Span> Of(string caption)
    {
        var spans = new List<Span>();
        var lineStart = 0;
        var first = true;
        while (lineStart <= caption.Length)
        {
            var end = caption.IndexOf('\n', lineStart);
            if (end < 0) end = caption.Length;
            var line = caption[lineStart..end];
            if (line.Trim() == BackupService.Tag) spans.Add(new(Kind.Hashtag, lineStart + line.IndexOf('#'), BackupService.Tag.Length));
            else if (first && line.Length > 0) spans.Add(new(Kind.Bold, lineStart, line.Length));
            else
            {
                var at = 0;
                while (at < line.Length)
                {
                    var next = line.IndexOf(" · ", at, StringComparison.Ordinal);
                    var segEnd = next < 0 ? line.Length : next;
                    var colon = line.IndexOf(": ", at, segEnd - at, StringComparison.Ordinal);
                    if (colon > at) spans.Add(new(Kind.Bold, lineStart + at, colon + 1 - at));
                    if (next < 0) break;
                    at = next + 3;
                }
            }
            if (line.Length > 0) first = false;
            lineStart = end + 1;
        }
        return spans;
    }
}

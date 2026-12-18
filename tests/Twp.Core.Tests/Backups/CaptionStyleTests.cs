using Twp.Core.Backups;

namespace Twp.Core.Tests.Backups;

/// <summary>0.4.6: the backup caption's look — bold first line and labels, the tag a hashtag, UTF-16 offsets.</summary>
public sealed class CaptionStyleTests
{
    private static string Cut(string s, CaptionStyle.Span x) => s.Substring(x.Offset, x.Length);

    [Theory]
    [InlineData("Копія Laterna\nПристрій: {0}\nЗроблено: 18.12.2026, 18:30 · Laterna 0.4.6-dev\nКанали: 7 · Добірки: 3 · Картинки в добірках: 120 · Сховані: 4\nВідновити: Laterna → Налаштування → «Копії»\n#laterna_backup",
        new[] { "Копія Laterna", "Пристрій:", "Зроблено:", "Канали:", "Добірки:", "Картинки в добірках:", "Сховані:", "Відновити:" })]
    [InlineData("Laterna backup\nDevice: {0}\nMade: 18 Dec 2026, 6:30 PM · Laterna 0.4.6-dev\nChannels: 7 · Mixes: 3 · Pictures in mixes: 120 · Hidden: 4\nTo restore: Laterna → Settings → Backups\n#laterna_backup",
        new[] { "Laterna backup", "Device:", "Made:", "Channels:", "Mixes:", "Pictures in mixes:", "Hidden:", "To restore:" })]
    public void BoldLabelsAndTheTag(string template, string[] bold)
    {
        // a model with an emoji (two UTF-16 units) and a colon of its own: the offsets after it still cover the words
        var caption = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, "Pixel 😀 9: Pro");
        var spans = CaptionStyle.Of(caption);
        Assert.Equal(bold, spans.Where(s => s.Kind == CaptionStyle.Kind.Bold).Select(s => Cut(caption, s)));
        var tag = Assert.Single(spans, s => s.Kind == CaptionStyle.Kind.Hashtag);
        Assert.Equal(BackupService.Tag, Cut(caption, tag));
        Assert.DoesNotContain(spans, s => Cut(caption, s).Contains("😀", StringComparison.Ordinal));
    }
}

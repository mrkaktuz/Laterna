using System.Globalization;
using Twp.Core.Backups;

namespace Twp.App.Tests;

/// <summary>0.4.6: the backup caption — the device's maker and model, the lines chosen, in both languages.</summary>
[Collection("UI language")]
public sealed class BackupCaptionTests
{
    [Theory]
    [InlineData("motorola", "motorola edge 60 pro", "motorola edge 60 pro")]
    [InlineData("Google", "Pixel 9", "Google Pixel 9")]
    [InlineData("samsung", "SM-S921B", "samsung SM-S921B")]
    [InlineData("", "Pixel 9", "Pixel 9")]
    [InlineData("Xiaomi", "", "Xiaomi")]
    public void TheDeviceIsTheMakerAndTheModel(string maker, string model, string expected) =>
        Assert.Equal(expected, AppHost.DeviceName(maker, model));

    [Theory]
    [InlineData("uk", "Копія Laterna\nПристрій: motorola edge 60 pro\nЗроблено: 18.12.2026, 18:30 · Laterna 0.4.6-dev\nКанали: 2 · Добірки: 1 · Картинки в добірках: 3 · Сховані: 1\nВідновити: Laterna → Налаштування → «Копії»\n#laterna_backup")]
    [InlineData("en", "Laterna backup\nDevice: motorola edge 60 pro\nMade: 12/18/2026, 6:30 PM · Laterna 0.4.6-dev\nChannels: 2 · Mixes: 1 · Pictures in mixes: 3 · Hidden: 1\nTo restore: Laterna → Settings → Backups\n#laterna_backup")]
    public void TheCaptionIsTheChosenLines(string language, string expected)
    {
        var before = T.Culture;
        try
        {
            T.Culture = new CultureInfo(language == "en" ? "en-US" : "uk-UA");
            var d = new BackupData
            {
                Channels = ["vizualhub", "wallpapers"],
                Mixes = [new Twp.Core.Mixes.Mix { Name = "M", Manual = [.. Enumerable.Range(1, 3).Select(i => new Twp.Core.ChannelImage("vizualhub", i, null, DateTimeOffset.UnixEpoch, "", "a.png", "image/png", 1, i, 1, 1, true))] }],
                Hidden = ["a_1_1"],
            };
            var caption = AppHost.BackupCaptionOf(d, "motorola edge 60 pro", new DateTimeOffset(2026, 12, 18, 18, 30, 0, TimeSpan.Zero), "0.4.6-dev");
            Assert.Equal(expected, caption.Replace("\u202F", " ", StringComparison.Ordinal));          // en-US time has a narrow no-break space
            Assert.DoesNotContain("Laterna on", caption, StringComparison.Ordinal);
        }
        finally { T.Culture = before; }
    }
}

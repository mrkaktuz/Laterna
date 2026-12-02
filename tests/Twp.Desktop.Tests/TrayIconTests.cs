using Twp.App;
using Twp.Desktop.Platform;

namespace Twp.Desktop.Tests;

public class TrayIconTests
{
    private static int[] Sizes(Stream s)
    {
        var head = new byte[6];
        s.ReadExactly(head);
        Assert.Equal(new byte[] { 0, 0, 1, 0 }, head[..4]); // ICO header
        var count = BitConverter.ToUInt16(head, 4);
        var sizes = new int[count];
        var entry = new byte[16];
        for (var i = 0; i < count; i++) { s.ReadExactly(entry); sizes[i] = entry[0] == 0 ? 256 : entry[0]; }
        return [.. sizes.Order()];
    }

    [Theory]
    [InlineData(TrayIconKind.Normal)]
    [InlineData(TrayIconKind.Sync)]
    [InlineData(TrayIconKind.Offline)]
    [InlineData(TrayIconKind.Error)]
    public void EveryStateHasIconsForBothTaskbarThemes(TrayIconKind kind)
    {
        foreach (var light in new[] { true, false })
        {
            using var s = WindowsTheme.TrayIcon(kind, light, 0);
            Assert.NotEmpty(Sizes(s));
        }
    }

    [Fact] // I8в, Ф2: 8 frames of the turning arrows, each in every size (100–300 %; 0.3.1: 40 for 125 % of 32)
    public void TheSyncIconHasEightFramesInEverySize()
    {
        foreach (var light in new[] { true, false })
            for (var frame = 0; frame < SyncIndicator.Frames; frame++)
            {
                using var s = WindowsTheme.TrayIcon(TrayIconKind.Sync, light, frame);
                Assert.Equal([16, 20, 24, 32, 40, 48], Sizes(s));
            }
    }
}

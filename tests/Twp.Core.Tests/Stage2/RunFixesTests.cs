using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1;
using Twp.Core.Tests.Stage1Engine;

namespace Twp.Core.Tests.Stage2;

/// <summary>Stage 2 / I8: findings of the manual run on rc.2.</summary>
public class RunFixesTests
{
    [Fact] // Ф3, 0.3.1 (Е4.4): a new installation gets the four default channels (no @vizualhub: the tour adds it)
    public void ANewInstallationGetsTheDefaultChannels()
    {
        var (valid, problems) = SettingsValidator.Validate(TwpSettings.ForNewInstall());
        Assert.Empty(problems);
        Assert.Equal(["wallpapers", "androidwalls"], valid!.Settings.AllChannels); // 0.3.3: two (the others are offered after the tour)
        Assert.Equal("wallpapers", valid.Settings.Channel);
        Assert.DoesNotContain(TwpSettings.TourChannel, valid.Settings.AllChannels);
    }

    [Theory] // Ф3 (I8а.4): no file, or a damaged one set aside: the defaults of a new installation are written
    [InlineData(null)]
    [InlineData("{ not json")]
    public void WithoutAUsableFileTheDefaultsAreWritten(string? content)
    {
        using var t = new TempDir();
        if (content is not null) File.WriteAllText(t.File("settings.json"), content);
        var s = new SettingsStore(t.File("settings.json")).LoadOrCreate();
        Assert.Equal(TwpSettings.DefaultChannels, s.AllChannels);
        Assert.Equal(TwpSettings.DefaultChannels[0], s.Channel);
        Assert.Equal(TwpSettings.DefaultChannels, new SettingsStore(t.File("settings.json")).Load().AllChannels); // saved
    }

    [Fact] // Ф3: a 0.1.0 file without "channels" keeps its own channel, not the new defaults
    public void An010FileKeepsItsOwnChannel()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("settings.json"), """{"channel":"my_pics","intervalMinutes":60}""");
        Assert.Equal(["my_pics"], new SettingsStore(t.File("settings.json")).LoadOrCreate().AllChannels);
    }

    [Fact] // Ф9: the head can wake up exactly when the next change is due
    public async Task TheNextChangeTimeIsTheLastChangePlusTheInterval()
    {
        await using var f = new EngineFixture();
        Assert.Null(f.Engine.NextChangeAt);                              // nothing shown yet
        f.Telegram.Post(FakeTelegram.Img(1), FakeTelegram.Img(2));
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { IntervalMinutes = 1 }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var shownAt = f.Clock.UtcNow;
        Assert.Equal(shownAt + TimeSpan.FromMinutes(1), f.Engine.NextChangeAt);
    }

    [Theory] // Ф9 (I8а.1): changes exactly one interval apart when the head wakes up at NextChangeAt
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(30)]
    public async Task TenChangesInARowAreOneIntervalApart(int minutes)
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(FakeTelegram.Img(1), FakeTelegram.Img(2), FakeTelegram.Img(3));
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { IntervalMinutes = minutes }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var changes = f.Wallpaper.Set.Count;
        for (var i = 0; i < 10; i++)
        {
            var at = f.Engine.NextChangeAt!.Value;
            f.Clock.UtcNow = at.AddMilliseconds(50);                     // the head's one-shot timer
            await f.Engine.TickAsync();
            Assert.Equal(changes + i + 1, f.Wallpaper.Set.Count);
            Assert.Equal(at.AddMilliseconds(50) + TimeSpan.FromMinutes(minutes), f.Engine.NextChangeAt);
        }
    }

    [Fact] // Ф3 (I8а.7): a channel with portrait images only, under "Landscape", is not a problem channel
    public async Task APortraitOnlyChannelIsNotAProblem()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("desk_pics", 1, 2);
        t.Post("phone_pics", MultiTelegram.Img("phone_pics", 1) with { Width = 1080, Height = 2400 });
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["desk_pics", "phone_pics"], LatestOrientation = ImageOrientation.Landscape }));
        f.Engine.SetSource(t);
        await f.SyncAsync();
        Assert.Empty(f.Engine.Status.ChannelProblems);
        Assert.Equal(2, f.Engine.Status.ImageCount);
    }
}

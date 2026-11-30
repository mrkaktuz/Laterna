using Twp.Core.Settings;

namespace Twp.Core.Tests.Stage4;

/// <summary>Stage 4 / I3: "Check channels" (1/3/6/12 h, 3 by default) and the theme in settings.json.</summary>
public class I3SettingsTests
{
    private static TwpSettings Read(string json)
    {
        var file = Path.Combine(Path.GetTempPath(), $"laterna-i3-{Guid.NewGuid():N}.json");
        try { File.WriteAllText(file, json); return new SettingsStore(file).Load(); }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData("""{"channel":"vizualhub"}""", 3)]
    [InlineData("""{"channel":"vizualhub","syncHours":1}""", 1)]
    [InlineData("""{"channel":"vizualhub","syncHours":12}""", 12)]
    [InlineData("""{"channel":"vizualhub","syncHours":7}""", 3)]
    [InlineData("""{"channel":"vizualhub","syncHours":0}""", 3)]
    [InlineData("""{"channel":"vizualhub","syncHours":-6}""", 3)]
    public void CheckHoursReadAsAPresetElseThree(string json, int hours)
    {
        var s = Read(json);
        Assert.Equal(hours, s.SyncHours);
        Assert.Equal(TimeSpan.FromHours(hours), s.SyncInterval);
    }

    [Theory]
    [InlineData("""{"channel":"vizualhub"}""", UiTheme.System)]
    [InlineData("""{"channel":"vizualhub","theme":"Dark"}""", UiTheme.Dark)]
    [InlineData("""{"channel":"vizualhub","theme":"light"}""", UiTheme.Light)]
    [InlineData("""{"channel":"vizualhub","theme":"Purple"}""", UiTheme.System)]
    [InlineData("""{"channel":"vizualhub","theme":7}""", UiTheme.System)]
    public void TheThemeReadsAsItsValueElseSystem(string json, UiTheme theme) => Assert.Equal(theme, Read(json).Theme);

    [Fact]
    public void BothAreSavedAndReadBack()
    {
        var file = Path.Combine(Path.GetTempPath(), $"laterna-i3-{Guid.NewGuid():N}.json");
        try
        {
            new SettingsStore(file).Save(new TwpSettings { SyncHours = 6, Theme = UiTheme.Dark });
            var s = new SettingsStore(file).Load();
            Assert.Equal((6, UiTheme.Dark), (s.SyncHours, s.Theme));
        }
        finally { File.Delete(file); }
    }

    private static async Task<Twp.Core.Tests.Stage1Engine.EngineFixture> Synced(int hours)
    {
        var f = new Twp.Core.Tests.Stage1Engine.EngineFixture();
        f.Telegram.Post(Twp.Core.Tests.Stage1Engine.FakeTelegram.Img(1), Twp.Core.Tests.Stage1Engine.FakeTelegram.Img(2));
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { SyncHours = hours }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        return f;
    }

    [Theory] // the automatic sync follows the chosen period: not before it, at it
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(12)]
    public async Task TheAutomaticSyncFollowsThePeriod(int hours)
    {
        await using var f = await Synced(hours);
        var calls = f.Telegram.HistoryCalls.Count;
        f.Clock.Advance(TimeSpan.FromHours(hours) - TimeSpan.FromMinutes(1));
        await f.Engine.TickAsync(); await f.Engine.WhenIdleAsync();
        Assert.Equal(calls, f.Telegram.HistoryCalls.Count);
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        await f.Engine.TickAsync(); await f.Engine.WhenIdleAsync();
        Assert.True(f.Telegram.HistoryCalls.Count > calls);
    }

    [Fact] // a new period applies at once (3 → 12); the Wi-Fi note waits the same period
    public async Task ANewPeriodAppliesAtOnce()
    {
        await using var f = await Synced(3);
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { SyncHours = 12 }));
        f.Engine.AutoSyncAllowedProbe = () => false;                        // metered
        f.Clock.Advance(TimeSpan.FromHours(4));
        Assert.False(f.Engine.WaitingForUnmetered);                         // 4 h < 12 h
        var calls = f.Telegram.HistoryCalls.Count;
        f.Engine.AutoSyncAllowedProbe = null;
        await f.Engine.TickAsync(); await f.Engine.WhenIdleAsync();
        Assert.Equal(calls, f.Telegram.HistoryCalls.Count);                 // not after 3 h any more
        f.Engine.AutoSyncAllowedProbe = () => false;
        f.Clock.Advance(TimeSpan.FromHours(9));
        Assert.True(f.Engine.WaitingForUnmetered);                          // past 12 h
    }

    [Fact] // a value off the presets is not kept by Save
    public void AnOffPresetValueIsSavedAsThree() =>
        Assert.Equal(3, SettingsValidator.Validate(new TwpSettings { SyncHours = 5 }).Valid!.Settings.SyncHours);
}

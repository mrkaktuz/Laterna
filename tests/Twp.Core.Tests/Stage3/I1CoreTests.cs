using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage3;

/// <summary>Stage 3 / I1 (I1.2, I1.3, I1.8): "Where to set", the phone's interval, "is the wallpaper ours".</summary>
public class I1TargetTests
{
    private static async Task<EngineFixture> Ready(bool phone)
    {
        var f = new EngineFixture();
        if (phone)
        {
            f.Wallpaper.FitSupported = false;
            f.Wallpaper.Screens.Add(WallpaperScreen.Lock);
            f.Wallpaper.Screens.Add(WallpaperScreen.Both);
        }
        f.Telegram.Post(Enumerable.Range(1, 5).Select(i => Img(i)).ToArray());
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        return f;
    }

    [Fact]
    public async Task APhoneSetsTheChosenScreensAndWindowsTheDesktop()
    {
        await using (var phone = await Ready(phone: true))
        {
            Assert.Equal(WallpaperScreen.Both, phone.Engine.Settings.Target);           // the default
            Assert.Equal(WallpaperScreen.Both, phone.Wallpaper.SetScreens[^1]);
            phone.Engine.ApplySettings(phone.Engine.Settings with { Target = WallpaperScreen.Lock });
            await phone.Engine.ReapplyTask;
            await phone.Engine.NextAsync();
            Assert.Equal(WallpaperScreen.Lock, phone.Wallpaper.SetScreens[^1]);
        }
        await using var windows = await Ready(phone: false);
        Assert.Equal(WallpaperScreen.Both, windows.Engine.Settings.Target);              // saved, but not settable there
        Assert.All(windows.Wallpaper.SetScreens, s => Assert.Equal(WallpaperScreen.Home, s));
    }

    [Fact]
    public async Task ANewTargetSetsTheCurrentImageAgainWithoutAStep()
    {
        await using var f = await Ready(phone: true);
        var current = f.Wallpaper.Set[^1];
        var count = f.Wallpaper.Set.Count;
        var changed = f.Engine.NextChangeAt;
        f.Engine.ApplySettings(f.Engine.Settings with { Target = WallpaperScreen.Home });
        await f.Engine.ReapplyTask;
        Assert.Equal(count + 1, f.Wallpaper.Set.Count);
        Assert.Equal(current, f.Wallpaper.Set[^1]);                                       // the same image
        Assert.Equal(WallpaperScreen.Home, f.Wallpaper.SetScreens[^1]);
        Assert.Equal(changed, f.Engine.NextChangeAt);                                     // the interval goes on
        // The same target again, or another position on a phone: nothing is set again.
        f.Engine.ApplySettings(f.Engine.Settings with { Fit = WallpaperFit.Center });
        await f.Engine.ReapplyTask;
        Assert.Equal(count + 1, f.Wallpaper.Set.Count);
    }

    [Fact]
    public async Task OnWindowsATargetChangeSetsNothingAgain()
    {
        await using var f = await Ready(phone: false);
        var count = f.Wallpaper.Set.Count;
        f.Engine.ApplySettings(f.Engine.Settings with { Target = WallpaperScreen.Lock }); // Home either way there
        await f.Engine.ReapplyTask;
        Assert.Equal(count, f.Wallpaper.Set.Count);
    }

    [Fact]
    public void TheTargetIsReadWrittenAndRepaired()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-target");
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            var store = new SettingsStore(file);
            store.Save(TwpSettings.ForNewInstall() with { Target = WallpaperScreen.Lock });
            Assert.Contains("\"target\"", File.ReadAllText(file));
            Assert.Equal(WallpaperScreen.Lock, store.Load().Target);
            File.WriteAllText(file, """{"channel":"vizualhub","intervalMinutes":60}""");      // an older file
            Assert.Equal(WallpaperScreen.Both, store.Load().Target);
            File.WriteAllText(file, """{"channel":"vizualhub","target":"sideways"}""");       // unknown value
            Assert.Equal(WallpaperScreen.Both, store.Load().Target);
        }
        finally { dir.Delete(recursive: true); }
    }
}

/// <summary>Changes <see cref="TwpSettings.PlatformMinInterval"/>: alone (process-wide).</summary>
[Collection("Process-wide defaults")]
public class I1IntervalTests
{
    [Fact]
    public void APhoneTakes15MinutesTo24HoursAndWindows1Minute()
    {
        Assert.True(TwpSettings.IsValidInterval(1));                     // Windows (I2.5 of stage 2)
        Assert.True(TwpSettings.IsValidInterval(1440));
        var before = TwpSettings.PlatformMinInterval;
        try
        {
            TwpSettings.PlatformMinInterval = 15;
            Assert.True(TwpSettings.IsValidInterval(15));
            Assert.True(TwpSettings.IsValidInterval(1440));
            Assert.False(TwpSettings.IsValidInterval(14));
            Assert.False(TwpSettings.IsValidInterval(1441));
            var (valid, problems) = SettingsValidator.Validate(TwpSettings.ForNewInstall() with { IntervalMinutes = 14 });
            Assert.Null(valid);
            Assert.Contains(problems, p => p.Error == SettingsError.IntervalInvalid);
            // A file with 5 min (copied from Windows by hand) is repaired to the default, not kept below the minimum.
            var repaired = (TwpSettings.ForNewInstall() with { IntervalMinutes = 5 }).Repair(out var fixedFields);
            Assert.Equal(30, repaired.IntervalMinutes);
            Assert.Contains("intervalMinutes", fixedFields);
            Assert.True(SettingsValidator.Validate(TwpSettings.ForNewInstall() with { IntervalMinutes = 15 }).Valid is not null);
        }
        finally { TwpSettings.PlatformMinInterval = before; }
        Assert.True(TwpSettings.IsValidInterval(1));
    }
}

public class I1WallpaperIdTests
{
    private sealed class Ids
    {
        public int? Home = 10, Lock = 20;
        public int? Get(WallpaperScreen s) => s == WallpaperScreen.Lock ? Lock : Home;
    }

    [Fact]
    public void TheWallpaperIsOursWhileItsIdsStay()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ids");
        try
        {
            var file = Path.Combine(dir.FullName, "wallpaper-ids.json");
            var ids = new Ids();
            var t = new WallpaperIdTracker(file, ids.Get);
            Assert.Equal(WallpaperIdTracker.External, t.CurrentPath());            // Laterna has set nothing yet
            ids.Home = 11; ids.Lock = 21;                                           // Laterna sets both
            t.Remember("/cache/a.png", WallpaperScreen.Both);
            Assert.Equal("/cache/a.png", t.CurrentPath());
            // After a restart: read from the file.
            Assert.Equal("/cache/a.png", new WallpaperIdTracker(file, ids.Get).CurrentPath());
            ids.Lock = 22;                                                          // another app sets the lock screen
            Assert.Equal(WallpaperIdTracker.External, t.CurrentPath());
            ids.Home = 12;
            t.Remember("/cache/b.png", WallpaperScreen.Home);                       // Laterna: home only now
            ids.Lock = 23;                                                          // the lock screen is not Laterna's business
            Assert.Equal("/cache/b.png", t.CurrentPath());
            ids.Home = null;                                                        // the system cannot tell
            Assert.Null(t.CurrentPath());
            Assert.Null(t.IsOurs(WallpaperScreen.Home));
            // 0.3.0: per screen — the lock screen's own id (21) is not the one now (another app set 22, then 23).
            Assert.False(t.IsOurs(WallpaperScreen.Lock));
            ids.Home = 12;
            Assert.True(t.IsOurs(WallpaperScreen.Home));
            ids.Lock = 30;
            t.Remember("/cache/c.png", WallpaperScreen.Lock);                       // Laterna sets the lock screen alone
            Assert.True(t.IsOurs(WallpaperScreen.Lock));
            Assert.True(t.IsOurs(WallpaperScreen.Home));                            // the home screen's id is kept
            ids.Home = 13;
            Assert.False(t.IsOurs(WallpaperScreen.Home));
            Assert.True(new WallpaperIdTracker(file, ids.Get).IsOurs(WallpaperScreen.Lock)); // kept in the file
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public void ADamagedFileMeansNotOurs()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ids");
        try
        {
            var file = Path.Combine(dir.FullName, "wallpaper-ids.json");
            File.WriteAllText(file, "{ not json");
            Assert.Equal(WallpaperIdTracker.External, new WallpaperIdTracker(file, _ => 1).CurrentPath());
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public async Task ChangedElsewhereMeansHideIsOffAndTheRotationGoesOn()
    {
        await using var f = new EngineFixture();
        var ids = new Ids();
        var tracker = new WallpaperIdTracker(f.Paths.WallpaperIdsFile, ids.Get);
        f.Telegram.Post(Enumerable.Range(1, 5).Select(i => Img(i)).ToArray());
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        // The phone's setter: CurrentPath from the tracker (what Laterna set last, while its id stays).
        tracker.Remember(f.Engine.CurrentFilePath()!, WallpaperScreen.Home);
        f.Wallpaper.OnScreen = tracker.CurrentPath();
        Assert.True(f.Engine.CurrentIsOnScreen());
        ids.Home = 99;                                                              // set by another app
        f.Wallpaper.OnScreen = tracker.CurrentPath();
        Assert.False(f.Engine.CurrentIsOnScreen());                                 // "Hide" inactive (14g)
        var before = f.Wallpaper.Set.Count;
        f.Clock.Advance(f.Engine.Settings.Interval);
        await f.Engine.TickAsync();
        Assert.Equal(before + 1, f.Wallpaper.Set.Count);                            // the schedule goes on
    }
}

/// <summary>Review I1 (code review): the lock screen mirroring "both"; a key store failing now keeps the session.</summary>
public class I1ReviewTests
{
    [Fact]
    public void ALockScreenSetElsewhereIsSeenWhenItMirroredBoth()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ids");
        try
        {
            int? home = 5, lockId = null; // Android 14+: "both" leaves the lock screen without an id of its own
            var t = new WallpaperIdTracker(Path.Combine(dir.FullName, "ids.json"), s => s == WallpaperScreen.Lock ? lockId : home);
            t.Remember("/cache/a.png", WallpaperScreen.Both);
            Assert.Equal("/cache/a.png", t.CurrentPath());
            lockId = 9;                                       // another app sets the lock screen alone
            Assert.Equal(WallpaperIdTracker.External, t.CurrentPath());
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public void NoIdsWhenTwpSetItMeansCannotTell()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ids");
        try
        {
            var t = new WallpaperIdTracker(Path.Combine(dir.FullName, "ids.json"), _ => null);
            t.Remember("/cache/a.png", WallpaperScreen.Both);
            Assert.Null(t.CurrentPath());                     // not "someone else's" for ever ("Hide" stays usable)
        }
        finally { dir.Delete(recursive: true); }
    }

    private sealed class Unreachable : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> data) => data.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> data) => throw new IOException("key store busy");
    }

    private sealed class Foreign : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> data) => data.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> data) => throw new System.Security.Cryptography.CryptographicException("other key");
    }

    [Fact]
    public void AKeyStoreFailingNowKeepsTheSessionAndAForeignKeyDropsIt()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-session");
        try
        {
            var file = Path.Combine(dir.FullName, "session.dat");
            File.WriteAllBytes(file, [1, 2, 3, 4]);
            Assert.Throws<IOException>(() => new SecureSessionStream(file, new Unreachable()));
            Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(file));     // the session is kept, tried again later
            using var s = new SecureSessionStream(file, new Foreign());
            Assert.True(s.LoadFailed);                                // another phone's key: a new sign-in
        }
        finally { dir.Delete(recursive: true); }
    }
}

using Twp.Shared;
using System.Text;
using Microsoft.Win32;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Desktop.Platform;

namespace Twp.Desktop.Tests;

public class DpapiProtectorTests
{
    [Fact]
    public void RoundTripsAndDoesNotStorePlaintext()
    {
        var p = new DpapiProtector();
        var secret = Encoding.UTF8.GetBytes("auth-key-material");
        var enc = p.Protect(secret);
        Assert.DoesNotContain("auth-key", Encoding.UTF8.GetString(enc));
        Assert.Equal(secret, p.Unprotect(enc));
    }

    [Fact]
    public void SessionFileEncryptedWithDpapiRoundTrips()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-dpapi");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            using (var s = new SecureSessionStream(path, new DpapiProtector())) s.Write([1, 2, 3, 4], 0, 4);
            using var r = new SecureSessionStream(path, new DpapiProtector());
            Assert.False(r.LoadFailed);
            Assert.Equal(4, r.Length);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void TamperedFileIsRejectedAsEmptySession()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-dpapi");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            using (var s = new SecureSessionStream(path, new DpapiProtector())) s.Write([1, 2, 3, 4], 0, 4);
            var bytes = File.ReadAllBytes(path);
            bytes[^5] ^= 0xFF;
            File.WriteAllBytes(path, bytes);
            using var r = new SecureSessionStream(path, new DpapiProtector());
            Assert.True(r.LoadFailed);
            Assert.Equal(0, r.Length);
        }
        finally { dir.Delete(true); }
    }
}

public class RunKeyAutoStartTests
{
    [Fact]
    public void EnableDisableUsesGivenKeysOnly()
    {
        var run = $@"Software\Laterna-Tests\Run-{Guid.NewGuid():N}";
        var approved = $@"Software\Laterna-Tests\Approved-{Guid.NewGuid():N}";
        try
        {
            var a = new RunKeyAutoStart(run, @"C:\Apps\Laterna\Laterna.exe", approved);
            Assert.False(a.IsEnabled);
            a.SetEnabled(true);
            Assert.True(a.IsEnabled);
            using (var k = Registry.CurrentUser.OpenSubKey(run))
                Assert.Equal("\"C:\\Apps\\Laterna\\Laterna.exe\" --autostart", k!.GetValue(RunKeyAutoStart.ValueName)); // A start at sign-in stays in the tray
            // An entry of a moved/older exe still counts and is replaced/removed by this one.
            var moved = new RunKeyAutoStart(run, @"D:\Other\Laterna.exe", approved);
            Assert.True(moved.IsEnabled);
            moved.SetEnabled(false);
            Assert.False(a.IsEnabled);
            a.SetEnabled(false); // idempotent
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Laterna-Tests", throwOnMissingSubKey: false); }
    }

    [Fact] // Windows 0.4.0: an entry of rc.x (no --autostart) is written again as this exe's, with it; off stays off
    public void AnOlderEntryGetsTheAutostartArgument()
    {
        var run = $@"Software\Laterna-Tests\Run-{Guid.NewGuid():N}";
        var approved = $@"Software\Laterna-Tests\Approved-{Guid.NewGuid():N}";
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(run)) k.SetValue(RunKeyAutoStart.ValueName, "\"C:\\Old\\Laterna.exe\"");
            var a = new RunKeyAutoStart(run, @"C:\Apps\Laterna.exe", approved);
            a.Refresh();
            using (var k = Registry.CurrentUser.OpenSubKey(run))
                Assert.Equal("\"C:\\Apps\\Laterna.exe\" --autostart", k!.GetValue(RunKeyAutoStart.ValueName));
            a.SetEnabled(false);
            a.Refresh();                                                     // off: nothing written
            using (var k = Registry.CurrentUser.OpenSubKey(run)) Assert.Null(k!.GetValue(RunKeyAutoStart.ValueName));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Laterna-Tests", throwOnMissingSubKey: false); }
    }

    [Fact]
    public void DisabledInTaskManagerIsReportedAndClearedOnEnable()
    {
        var run = $@"Software\Laterna-Tests\Run-{Guid.NewGuid():N}";
        var approved = $@"Software\Laterna-Tests\Approved-{Guid.NewGuid():N}";
        try
        {
            var a = new RunKeyAutoStart(run, @"C:\Apps\Laterna\Laterna.exe", approved);
            a.SetEnabled(true);
            using (var k = Registry.CurrentUser.CreateSubKey(approved))
                k.SetValue(RunKeyAutoStart.ValueName, new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
            Assert.False(a.IsEnabled);
            a.SetEnabled(true);
            Assert.True(a.IsEnabled);
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Laterna-Tests", throwOnMissingSubKey: false); }
    }
}

public class WallpaperSetterTests
{
    [Fact]
    public void OnlyDesktopIsSupported()
    {
        var s = new WindowsWallpaperSetter();
        Assert.True(s.Supports(WallpaperScreen.Home));
        Assert.False(s.Supports(WallpaperScreen.Lock));
    }

    [Fact]
    public async Task MissingFileThrowsWithoutTouchingRegistry()
    {
        var s = new WindowsWallpaperSetter();
        await Assert.ThrowsAsync<FileNotFoundException>(() => s.SetAsync(@"C:\nope\missing.png", WallpaperScreen.Home, TestContext.Current.CancellationToken));
    }
}

public class ApiKeysTests
{
    [Fact]
    public void EnvironmentOverridesAndValidates()
    {
        var oldId = Environment.GetEnvironmentVariable("TWP_API_ID");
        var oldHash = Environment.GetEnvironmentVariable("TWP_API_HASH");
        try
        {
            Environment.SetEnvironmentVariable("TWP_API_ID", "12345");
            Environment.SetEnvironmentVariable("TWP_API_HASH", new string('a', 32));
            var o = ApiKeys.Load("1.2.3");
            Assert.NotNull(o);
            Assert.Equal(12345, o.ApiId);
            Assert.Equal("Laterna on Windows", o.DeviceModel);

            Environment.SetEnvironmentVariable("TWP_API_HASH", "short");
            Assert.Null(ApiKeys.Load("1.2.3"));
            Environment.SetEnvironmentVariable("TWP_API_HASH", new string('z', 32)); // not hex
            Assert.Null(ApiKeys.Load("1.2.3"));
            Environment.SetEnvironmentVariable("TWP_API_ID", "-1");
            Environment.SetEnvironmentVariable("TWP_API_HASH", new string('a', 32));
            Assert.Null(ApiKeys.Load("1.2.3"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("TWP_API_ID", oldId);
            Environment.SetEnvironmentVariable("TWP_API_HASH", oldHash);
        }
    }
}

public class BuiltInKeysTests
{
    [Fact]
    public void UnmaskReversesTheBuildMasking()
    {
        var plain = System.Text.Encoding.ASCII.GetBytes("12345:0123456789abcdef0123456789abcdef");
        var pad = System.Security.Cryptography.RandomNumberGenerator.GetBytes(plain.Length);
        var masked = plain.Select((b, i) => (byte)(b ^ pad[i])).Reverse().ToArray(); // as TwpKeys.targets does
        Assert.Equal(("12345", "0123456789abcdef0123456789abcdef"), BuiltInKeys.Unmask(pad, masked));
        Assert.Equal((null, null), BuiltInKeys.Unmask(pad, masked[1..]));   // length mismatch
        Assert.Equal((null, null), BuiltInKeys.Unmask([], []));
    }
}

public class WallpaperFitTests
{
    [Theory]
    [InlineData(Twp.Core.Settings.WallpaperFit.Fill, "10", "0")]
    [InlineData(Twp.Core.Settings.WallpaperFit.Fit, "6", "0")]
    [InlineData(Twp.Core.Settings.WallpaperFit.Stretch, "2", "0")]
    [InlineData(Twp.Core.Settings.WallpaperFit.Tile, "0", "1")]
    [InlineData(Twp.Core.Settings.WallpaperFit.Center, "0", "0")]
    [InlineData(Twp.Core.Settings.WallpaperFit.Span, "22", "0")]
    public void RegistryValuesAsWindows11(Twp.Core.Settings.WallpaperFit fit, string style, string tile) =>
        Assert.Equal((style, tile), WindowsWallpaperSetter.StyleOf(fit));
}

/// <summary>Rename (Laterna): the Windows names people and Windows see.</summary>
public class WindowsNameTests
{
    [Fact]
    public void TheWindowsNamesAreLaterna()
    {
        Assert.Equal("Laterna", RunKeyAutoStart.ValueName);
        Assert.Equal("Laterna", Program.DataFolder);
        Assert.DoesNotContain("Telegram", Program.SingleInstance, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TWP", Program.SingleInstance, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Laterna.exe", Twp.Core.Update.Updater.ExeName);
    }
}


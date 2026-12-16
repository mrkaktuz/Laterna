using Microsoft.Win32;
using Twp.Desktop.Platform;

namespace Twp.Desktop.Tests;

/// <summary>
/// Windows 0.4.1: the desktop background's mode and the desktop menu's item — on test keys of the current user (the
/// person's own personalisation is never touched by these tests).
/// </summary>
[Collection("Desktop mode")]
public class W041DesktopTests : IDisposable
{
    private const string Root = TestKeys.Root; // the whole assembly uses these keys (TestKeys)

    public W041DesktopTests() => WindowsDesktopMode.AckSwitched();

    public void Dispose()
    {
        WindowsDesktopMode.AckSwitched();
        Registry.CurrentUser.DeleteSubKeyTree(Root, throwOnMissingSubKey: false);
    }

    private static void Set(string key, string name, int value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Root + "\\" + key);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }

    private static object? Get(string key, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Root + "\\" + key);
        return k?.GetValue(name);
    }

    [Theory] // a slideshow, a solid colour, spotlight → "Picture"; the card is told from what; only these two values
    [InlineData(2, 0, "slideshow")]
    [InlineData(1, 0, "solid")]
    [InlineData(0, 1, "spotlight")]
    public void AnotherModeBecomesPicture(int backgroundType, int spotlight, string from)
    {
        Set("Wallpapers", "BackgroundType", backgroundType);
        Set("Spotlight", "EnabledState", spotlight);
        Assert.Equal(from, WindowsDesktopMode.OtherName());
        WindowsDesktopMode.ToPicture();
        Assert.Equal(0, Get("Wallpapers", "BackgroundType"));
        Assert.Equal(0, Get("Spotlight", "EnabledState"));
        Assert.Null(WindowsDesktopMode.OtherName());
        Assert.Equal(from, WindowsDesktopMode.SwitchedFrom());
        using (var k = Registry.CurrentUser.OpenSubKey(Root + @"\Wallpapers")) Assert.Equal(["BackgroundType"], k!.GetValueNames());
        using (var k = Registry.CurrentUser.OpenSubKey(Root + @"\Spotlight")) Assert.Equal(["EnabledState"], k!.GetValueNames());
        WindowsDesktopMode.AckSwitched();
        Assert.Null(WindowsDesktopMode.SwitchedFrom());
    }

    [Fact] // "Picture" already, or nothing written yet: nothing is changed
    public void PictureStaysAsItIs()
    {
        Assert.Null(WindowsDesktopMode.OtherName());                                    // no values: "Picture"
        WindowsDesktopMode.ToPicture();
        Assert.Null(Registry.CurrentUser.OpenSubKey(Root + @"\Wallpapers"));             // not even made
        Assert.Null(WindowsDesktopMode.SwitchedFrom());
    }

    [Fact] // the item: text, icon and command of this exe with --next; off removes the whole key; nothing in HKLM
    public void TheMenuItemIsWrittenAndRemoved()
    {
        var key = Root + @"\Shell\Laterna.Next";
        var menu = new DesktopMenu(key, @"C:\Apps\Laterna\Laterna.exe");
        Assert.False(menu.IsEnabled);
        menu.SetEnabled(true, "Laterna: next wallpaper");
        Assert.True(menu.IsEnabled);
        using (var k = Registry.CurrentUser.OpenSubKey(key))
        {
            Assert.Equal("Laterna: next wallpaper", k!.GetValue("MUIVerb"));
            Assert.Equal("\"C:\\Apps\\Laterna\\Laterna.exe\",0", k.GetValue("Icon"));
            Assert.Null(k.GetValue("Position"));                                        // 0.4.2: not first, with the other apps' items
        }
        using (var c = Registry.CurrentUser.OpenSubKey(key + @"\command"))
            Assert.Equal("\"C:\\Apps\\Laterna\\Laterna.exe\" --next", c!.GetValue(null));
        new DesktopMenu(key, @"D:\Moved\Laterna.exe").SetEnabled(true, "Laterna: наступна шпалера"); // a start after a move / a new language
        using (var c = Registry.CurrentUser.OpenSubKey(key + @"\command"))
            Assert.Equal("\"D:\\Moved\\Laterna.exe\" --next", c!.GetValue(null));
        menu.SetEnabled(false, "");
        Assert.Null(Registry.CurrentUser.OpenSubKey(key));
        Assert.False(menu.IsEnabled);
        Assert.Null(Registry.LocalMachine.OpenSubKey(@"Software\Classes\DesktopBackground\Shell\Laterna.Next"));
    }

    [Fact] // a second Laterna with --next reaches the running one within 2 s; with none running, nothing breaks
    public void TheNextSignalReachesTheRunningLaterna()
    {
        using var got = new ManualResetEventSlim();
        NextSignal.Listen(got.Set);
        NextSignal.Raise();
        Assert.True(got.Wait(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken));
    }
}

public class TelegramLinkTests
{
    [Theory] // 0.4.2: a channel's link straight in Telegram when it takes tg:, else the browser; nothing else is turned
    [InlineData("https://t.me/vizualhub", true, "tg://resolve?domain=vizualhub")]
    [InlineData("https://t.me/vizualhub", false, "https://t.me/vizualhub")]
    [InlineData("https://t.me/abc", true, "https://t.me/abc")]                      // too short for a username
    [InlineData("https://t.me/bad__name", true, "https://t.me/bad__name")]          // not a username by Telegram's rule
    [InlineData("https://t.me/vizualhub?start=x", true, "https://t.me/vizualhub?start=x")]
    [InlineData("https://t.me/s/vizualhub", true, "https://t.me/s/vizualhub")]
    [InlineData("https://github.com/mrkaktuz", true, "https://github.com/mrkaktuz")]
    public void ChannelLinks(string url, bool installed, string expected) =>
        Assert.Equal(expected, TelegramLink.Target(new Uri(url), installed).OriginalString);
}

[CollectionDefinition("Desktop mode", DisableParallelization = true)]
public class DesktopModeCollection;

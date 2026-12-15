using System.Runtime.CompilerServices;
using Twp.Desktop.Platform;

namespace Twp.Desktop.Tests;

/// <summary>
/// Every test of this assembly sees test keys for the desktop background's mode: a test that sets a wallpaper (and so
/// puts "Picture" back) never changes the background mode of the computer it runs on.
/// </summary>
internal static class TestKeys
{
    internal const string Root = @"Software\Laterna-Tests\Desktop041";

    [ModuleInitializer]
    internal static void Redirect()
    {
        WindowsDesktopMode.WallpapersKey = Root + @"\Wallpapers";
        WindowsDesktopMode.SpotlightKey = Root + @"\Spotlight";
    }
}

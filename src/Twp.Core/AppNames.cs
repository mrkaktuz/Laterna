namespace Twp.Core;

/// <summary>
/// The app's name where code (not the translated texts) needs it: the device name Telegram shows in Settings → Devices.
/// The texts (app.device, app.deviceAndroid) say the same; a test keeps them equal. The C# prefix "Twp" is historical
/// (DEVELOPMENT, "Old name").
/// </summary>
public static class AppNames
{
    public const string Product = "Laterna";
    public const string DeviceWindows = Product + " on Windows";
    public const string DeviceAndroid = Product + " on Android";
}

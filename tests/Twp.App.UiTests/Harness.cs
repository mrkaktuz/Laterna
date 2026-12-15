using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.App.UiTests;

/// <summary>Headless Avalonia with real Skia drawing and the Inter font, as on Windows.</summary>
public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    public static void OnUi(Action action) =>
        Session.Dispatch(action, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
}

/// <summary>A controller with fake platform services (no Telegram, no wallpaper, no registry).</summary>
internal static class Fakes
{
    private sealed class Plain : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.ToArray();
    }

    private sealed class NoWallpaper : IWallpaperSetter
    {
        public bool Supports(WallpaperScreen s) => true;
        public Task SetAsync(string p, WallpaperScreen s, CancellationToken ct = default) { lock (SetPaths) SetPaths.Add((p, s)); return Task.CompletedTask; }
    }

    /// <summary>What the fake setter was given (tests that care clear it first).</summary>
    public static readonly List<(string Path, WallpaperScreen Screen)> SetPaths = [];

    private sealed class NoAutoStart : IAutoStart
    {
        public bool IsSupported => true;
        public bool IsEnabled { get; private set; }
        public void SetEnabled(bool e) => IsEnabled = e;
    }

    public static AppController Controller(string dir, bool ownKeys = false, ISecretProtector? protector = null,
        Func<Twp.Core.Settings.CustomApiKeys, Twp.Telegram.TelegramOptions?>? telegram = null, Action<bool>? secure = null,
        Action<Uri>? openUrl = null, Twp.Core.Update.Updater? updater = null, bool screens = false,
        Func<bool>? batteryFree = null, Action? askBattery = null, Func<bool>? notificationsAllowed = null, Action? askNotifications = null,
        bool windowLayout = false, Func<bool>? lockBlocked = null, Func<string?>? lockOther = null, Action? openLockSettings = null, Func<string, string, string, Task<bool?>>? saveAs = null, IAutoStart? autoStart = null, IDesktopMenu? desktopMenu = null)
    {
        var paths = new AppPaths(dir);
        paths.EnsureCreated();
        // 0.3.1: no built-in mixes — the tests of 0.3.0 start from its three («Нове з каналів», «Вибране», «Чорно-білі»)
        // as a 0.3.0-dev mixes.json, which the store makes own ones with the same ids.
        if (screens && !File.Exists(paths.MixesFile))
            File.WriteAllText(paths.MixesFile, """
                {"version":1,"mixes":[
                  {"id":"new","kind":"New","auto":true,"rule":{"allChannels":true,"take":"Latest","count":10,"orientation":"Portrait"},"fit":"Fill"},
                  {"id":"favorites","kind":"Favorites","fit":"Fill"},
                  {"id":"mono","kind":"Mono","auto":true,"rule":{"allChannels":true,"take":"Latest","count":5,"orientation":"Portrait","colors":["Mono"]},"fit":"Fill"}]}
                """);
        var host = new AppHost
        {
            Paths = paths, Protector = protector ?? new Plain(), Wallpaper = new NoWallpaper(), AutoStart = autoStart ?? new NoAutoStart(),
            TelegramFor = telegram ?? (_ => null), OpenFolder = _ => { }, Version = "0.1.0", OwnKeysEnabled = ownKeys,
            ThirdPartyNotices = () => NoticesText, CountryIso = () => "UA", SecureScreen = secure ?? (_ => { }),
            OpenUrl = openUrl ?? (_ => { }),
            Updater = updater,
            UsesScreens = screens,
            WindowLayout = windowLayout,
            LockScreenBlocked = lockBlocked,
            LockScreenOtherMode = lockOther,
            OpenLockScreenSettings = openLockSettings,
            SaveAs = saveAs,
            DesktopMenu = desktopMenu,
            BatteryUnrestricted = batteryFree, AskBatteryUnrestricted = askBattery,
            NotificationsAllowed = notificationsAllowed, AskNotifications = askNotifications,
        };
        return new AppController(host, () => { });
    }

    private static string NoticesText
    {
        get
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            {
                var f = Path.Combine(d.FullName, "THIRD-PARTY-NOTICES.txt");
                if (File.Exists(f)) return File.ReadAllText(f);
            }
            return "THIRD-PARTY SOFTWARE NOTICES AND INFORMATION";
        }
    }
}

internal static class Ui
{
    public static void Pump()
    {
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }
    }

    public static void Call(object o, string method, params object?[] args)
    {
        // "What to show": the logic lives in the view (shared with the phone page).
        if (o is Twp.App.Views.SettingsWindow w && o.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public) is null) o = w.View;
        // The gallery too.
        if (o is Twp.App.Views.GalleryWindow g && o.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public) is null) o = g.View;
        o.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public)!.Invoke(o, args);
    }

    public static void Theme(string theme) =>
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;

    /// <summary>Saves the frame when TWP_UI_RENDERS is set (CI artifact ui-renders).</summary>
    public static void Save(Window w, string name)
    {
        var dir = Environment.GetEnvironmentVariable("TWP_UI_RENDERS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
#pragma warning disable CS0618 // Bitmap.Save(string): fine for test images
        // Disposed at once: every frame is a native Skia bitmap, and hundreds of them crashed the process (exit 139).
        using var frame = w.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }
}

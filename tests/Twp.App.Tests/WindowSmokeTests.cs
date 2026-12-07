using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Threading;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.App.Tests;

/// <summary>Opens the real windows with a real controller (no Telegram keys) on the headless platform.</summary>
public class WindowSmokeTests
{
    private sealed class Plain : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.ToArray();
    }

    private sealed class NoWallpaper : IWallpaperSetter
    {
        public bool Supports(WallpaperScreen screen) => true;
        public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class NoAutoStart(bool fail = false) : IAutoStart
    {
        public bool IsSupported => true;
        public bool IsEnabled { get; private set; }
        public void SetEnabled(bool enabled) => IsEnabled = fail ? throw new UnauthorizedAccessException() : enabled;
    }

    /// <summary>Real-looking options (no network is used unless a sign-in starts).</summary>
    private static readonly Twp.Telegram.TelegramOptions FakeOptions = new()
    {
        ApiId = 1, ApiHash = "0123456789abcdef0123456789abcdef", DeviceModel = "Laterna test", AppVersion = "0",
    };

    private static AppController NewController(string dir, bool failAutostart = false, bool withKeys = false, bool ownKeys = true)
    {
        var paths = new AppPaths(dir);
        paths.EnsureCreated();
        var host = new AppHost
        {
            Paths = paths, Protector = new Plain(), Wallpaper = new NoWallpaper(), AutoStart = new NoAutoStart(failAutostart),
            TelegramFor = _ => withKeys ? FakeOptions : null, OpenFolder = _ => { }, OwnKeysEnabled = ownKeys,
        };
        return new AppController(host, () => { });
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(5);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void SettingsWindowOpensValidatesAndSaves()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName);
                var w = new SettingsWindow(app);
                w.Show();
                Pump();
                // "Selected" with nothing ticked must show the error under the mode and keep the old settings.
                Assert.Null(w.FindControl<TextBox>("PostsBox"));      // no links field any more
                w.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 1;
                w.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pump();
                Assert.True(w.FindControl<Grid>("SourceErrRow")!.IsVisible);
                Assert.Equal(T.Get("set.src.postsEmpty"), w.FindControl<TextBlock>("SourceErr")!.Text);
                Assert.True(w.FindControl<Button>("ConfigureButton")!.IsFocused); // no field to frame: the focus goes to "Set up"
                Assert.Equal(Twp.Core.Settings.SourceMode.Latest, app.Engine.Settings.Mode);
                // A valid interval change is applied and the window closes.
                w.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 0;
                w.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Intervals")!.Children.OfType<RadioButton>().First(b => (int)b.Tag! == 60).IsChecked = true;
                w.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pump();
                Assert.Equal(60, app.Engine.Settings.IntervalMinutes);
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllErrorsAreShownAtOnce(bool badChannel)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName);
                var w = new SettingsWindow(app);
                w.Show();
                Pump();
                if (badChannel) w.FindControl<TextBox>("ChannelBox")!.Text = "bad channel!";
                w.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 1; // nothing ticked
                w.FindControl<TextBox>("ApiId")!.Text = "12a";
                w.FindControl<TextBox>("ApiHash")!.Text = "short";
                w.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pump();
                Assert.Equal(badChannel, w.FindControl<Grid>("ChannelErrRow")!.IsVisible);
                Assert.True(w.FindControl<Grid>("SourceErrRow")!.IsVisible);
                Assert.True(w.FindControl<Grid>("KeysErrRow")!.IsVisible);
                Assert.Equal(Twp.Core.Settings.SourceMode.Latest, app.Engine.Settings.Mode); // nothing applied
                w.Close();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void WriteFailuresKeepTheWindowOpenWithAnError(bool failAutostart, bool failKeys)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName, failAutostart);
                if (failKeys) Directory.CreateDirectory(Path.Combine(dir.FullName, "keys.dat")); // keys.dat cannot be written
                var w = new SettingsWindow(app);
                w.Show();
                Pump();
                if (failAutostart) w.FindControl<ToggleSwitch>("Autostart")!.IsChecked = true;
                if (failKeys)
                {
                    w.FindControl<TextBox>("ApiId")!.Text = "123456";
                    w.FindControl<TextBox>("ApiHash")!.Text = "0123456789abcdef0123456789abcdef";
                }
                w.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pump();
                Assert.True(w.IsVisible);
                Assert.True(w.FindControl<TextBlock>("FooterErr")!.IsVisible);
                w.Close();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void UnreadableOwnKeysNeverDeleteTheSession()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                File.WriteAllBytes(Path.Combine(dir.FullName, "keys.dat"), [1, 2, 3]);      // own keys, unreadable
                File.WriteAllBytes(Path.Combine(dir.FullName, "session.dat"), [4, 5, 6, 7]); // session made with them
                var app = NewController(dir.FullName, withKeys: true); // keys available: a careless start would try the session
                Assert.True(app.KeysUnreadable);
                app.StartAsync().GetAwaiter().GetResult();
                Pump();
                Assert.True(File.Exists(Path.Combine(dir.FullName, "session.dat"))); // not deleted at start (no automatic QR)
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
                Assert.True(File.Exists(Path.Combine(dir.FullName, "session.dat")));
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void LoginWindowWithoutKeysShowsTheMessage()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName);
                var w = new LoginWindow(app, LoginBanner.None);
                w.Show();
                Pump();
                Assert.True(w.FindControl<StackPanel>("ErrorPanel")!.IsVisible);
                Assert.Equal(T.Get("app.noKeys"), w.FindControl<TextBlock>("ErrorBody")!.Text);
                w.Close();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void OwnKeysOffIgnoresKeysFileAndHidesTheFields()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var keysFile = Path.Combine(dir.FullName, "keys.dat");
                File.WriteAllBytes(keysFile, [1, 2, 3]); // a damaged file from an older build
                var app = NewController(dir.FullName, ownKeys: false);
                Assert.False(app.KeysUnreadable);           // never read, so never "unreadable"
                Assert.True(app.CurrentKeys.IsEmpty);
                var w = new SettingsWindow(app);
                w.Show();
                Pump();
                Assert.False(w.FindControl<StackPanel>("KeysSection")!.IsVisible);
                // Whatever is in the hidden fields is neither validated nor saved.
                w.FindControl<TextBox>("ApiId")!.Text = "12a";
                w.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Intervals")!.Children.OfType<RadioButton>().First(b => (int)b.Tag! == 60).IsChecked = true;
                w.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pump();
                Assert.Equal(60, app.Engine.Settings.IntervalMinutes); // saved despite "12a" in the hidden field
                Assert.Equal([1, 2, 3], File.ReadAllBytes(keysFile)); // untouched
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void EnterOnASegmentSaves()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName);
                var w = new SettingsWindow(app);
                w.Show();
                Pump();
                var seg = w.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Intervals")!.Children.OfType<RadioButton>().First(b => (int)b.Tag! == 180);
                seg.IsChecked = true;
                seg.Focus();
                seg.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
                Pump();
                Assert.Equal(180, app.Engine.Settings.IntervalMinutes);
                Assert.False(w.IsVisible); // saved and closed
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void TrayClickKeepsTheSignedOutBanner()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName);
                app.ShowLogin(LoginBanner.SignedOut); // after "Sign out"
                Pump();
                app.ShowSignIn();                     // left click on the tray icon while signed out
                Pump();
                var login = typeof(AppController).GetField("_login", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(app) as LoginWindow;
                Assert.NotNull(login);
                Assert.Equal(LoginBanner.SignedOut, login!.CurrentBanner);
                login.Close();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData("Avalonia 12.1.6\nMIT License")]
    [InlineData(null)]
    public void AboutWindowShowsLinksAndNotices(string? notices)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var paths = new AppPaths(dir.FullName);
                paths.EnsureCreated();
                var opened = new List<Uri>();
                var host = new AppHost
                {
                    Paths = paths, Protector = new Plain(), Wallpaper = new NoWallpaper(), AutoStart = new NoAutoStart(false),
                    TelegramFor = _ => null, OpenFolder = _ => { }, Version = "1.2.3-test.4",
                    OpenUrl = opened.Add, ThirdPartyNotices = () => notices,
                };
                var app = new AppController(host, () => { });
                app.ShowAbout();
                Pump();
                var w = (AboutWindow)typeof(AppController).GetField("_about", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(app)!;
                Assert.Contains("1.2.3-test.4", w.FindControl<TextBlock>("VersionText")!.Text);
                foreach (var row in new[] { "GithubRow", "DiscussionsRow", "PrivacyRow", "LicenseRow" })
                    w.FindControl<Button>(row)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                var privacy = T.Culture.TwoLetterISOLanguageName == "uk" ? AboutWindow.PrivacyUk : AboutWindow.Privacy;
                Assert.Equal([AboutWindow.Repo, AboutWindow.Discussions, privacy, AboutWindow.License], opened);
                Assert.All(opened, u => Assert.Equal("https", u.Scheme));

                w.FindControl<Button>("NoticesRow")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pump();
                Assert.True(w.ShowingNotices);
                Assert.Equal(notices ?? T.Get("about.noticesMissing"), w.FindControl<TextBox>("NoticesBox")!.Text);
                w.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Escape });
                Assert.False(w.ShowingNotices);              // Esc on the libraries list goes back to About
                app.ShowAbout();                              // second open: same window
                Assert.Same(w, typeof(AppController).GetField("_about", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(app));
                w.Close();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void UnfinishedSignInIsThrownAwayAtStart()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var pending = Path.Combine(dir.FullName, "session.pending.dat");
                File.WriteAllBytes(pending, [1, 2, 3]); // the app was quit while the QR was shown
                var app = NewController(dir.FullName);
                app.StartAsync().GetAwaiter().GetResult();
                Pump();
                Assert.False(File.Exists(pending));
                Assert.False(File.Exists(Path.Combine(dir.FullName, "session.dat"))); // never taken for a session
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void FinishedSignInMovesTheSessionToSessionDat()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName, withKeys: true);
                app.Engine.OnNetworkChanged(false); // no sync attempt against Telegram after the sign-in
                var source = app.PrepareLoginSourceAsync().GetAwaiter().GetResult()!;
                var session = (SecureSessionStream)typeof(AppController).GetField("_session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(app)!;
                session.Write([1, 2, 3], 0, 3);       // the client saved its keys during the QR sign-in
                var pending = Path.Combine(dir.FullName, "session.pending.dat");
                var real = Path.Combine(dir.FullName, "session.dat");
                Assert.True(File.Exists(pending));
                Assert.False(File.Exists(real));      // not a session yet
                app.OnSignedIn(source);
                Assert.True(File.Exists(real));
                Assert.False(File.Exists(pending));
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void SettingsWindowFitsTheScreen()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName);
                var w = new SettingsWindow(app) { Height = 5000 };
                w.Show();
                Pump();
                var screen = w.Screens.ScreenFromWindow(w) ?? w.Screens.Primary;
                Assert.NotNull(screen);
                var area = screen!.WorkingArea;
                Assert.True(w.Height <= area.Height / screen.Scaling * 0.9 + 1, $"height {w.Height}, area {area.Height}");
                Assert.True(w.Position.Y >= area.Y);
                Assert.True(w.Position.Y + w.Height * screen.Scaling <= area.Bottom, "bottom edge below the working area");
                w.Close();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void NextShowsASpinnerWhileBusy()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName);
                var w = new SettingsWindow(app);
                w.Show();
                Pump();
                var busy = typeof(SettingsView).GetMethod("ShowNextBusy", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                busy.Invoke(w.View, [true]);
                Assert.False(w.FindControl<Button>("NextButton")!.IsEnabled);
                Assert.True(w.FindControl<Twp.App.Controls.LineIcon>("NextSpinner")!.IsVisible);
                Assert.False(w.FindControl<Twp.App.Controls.LineIcon>("NextIcon")!.IsVisible);
                w.UpdateStatus();                     // a status update while busy keeps the spinner
                Assert.True(w.FindControl<Twp.App.Controls.LineIcon>("NextSpinner")!.IsVisible);
                busy.Invoke(w.View, [false]);
                Assert.False(w.FindControl<Twp.App.Controls.LineIcon>("NextSpinner")!.IsVisible);
                Assert.True(w.FindControl<Twp.App.Controls.LineIcon>("NextIcon")!.IsVisible);
                w.Close();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
    }
}

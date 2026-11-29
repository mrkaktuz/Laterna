using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>A scripted Telegram for the phone sign-in pages.</summary>
internal sealed class ScriptedLogin : IPhoneLogin
{
    public Func<SentCode> Send = () => new SentCode(CodeChannel.App, 5, TimeSpan.FromSeconds(42), CodeChannel.Sms);
    public Func<CodeResult> Code = () => new CodeResult.SignedIn(new AccountInfo(1, "Me"));
    public Func<AccountInfo> Password = () => new AccountInfo(1, "Me");
    public Task<SentCode> SendCodeAsync(string phone, CancellationToken ct = default) => Task.FromResult(Send());
    public Task<SentCode> ResendCodeAsync(CancellationToken ct = default) => Task.FromResult(Send());
    public Task<CodeResult> SubmitCodeAsync(string code, CancellationToken ct = default) => Task.FromResult(Code());
    public Task<AccountInfo> SubmitPasswordAsync(string password, CancellationToken ct = default) => Task.FromResult(Password());
    public Task CancelAsync() => Task.CompletedTask;
}

/// <summary>
/// Stage 3 / I2.5: the sign-in states (HANDOFF 15a–15r, 15s, 15t) at 360×800 and 412×915, uk/en × light/dark, with the
/// system bars: rendered ("phone-*-15…") and checked by <see cref="LayoutChecks"/>; "unofficial" is on the first screen.
/// </summary>
public class PhoneLoginStateTests
{
    /// <summary>A vertical picture for the previews (540×1200, a sky-to-sand gradient).</summary>
    internal static void Portrait(string file)
    {
        using var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(540, 1200));
        var art = new Border { Width = 540, Height = 1200, Background = new Avalonia.Media.LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new(Avalonia.Media.Color.Parse("#2E5E8C"), 0), new(Avalonia.Media.Color.Parse("#E9A36B"), 0.7), new(Avalonia.Media.Color.Parse("#3B2A22"), 1) },
        } };
        art.Measure(new Size(540, 1200));
        art.Arrange(new Rect(0, 0, 540, 1200));
        rtb.Render(art);
#pragma warning disable CS0618 // Bitmap.Save(string): fine for a test image
        rtb.Save(file);
#pragma warning restore CS0618
    }

    [Theory]
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheSignInPagesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-phone-login");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Ui.Theme(theme);
                Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                T.DeviceKey = "app.deviceAndroid";
                try
                {
                    var tg = new ScriptedLogin();
                    var now = DateTimeOffset.UtcNow;
                    var (app, ui, win) = PhoneStateTests.Phone(dir.FullName, width, height);
                    PhoneLoginFlow? flow = null;
                    ui.FlowForTests = () => flow = new PhoneLoginFlow(() => Task.FromResult<IPhoneLogin?>(tg), _ => Task.CompletedTask, _ => Task.CompletedTask);
                    var prefix = $"phone-{lang}-{theme}-{width}-";
                    void Check(string id, double keyboard = 0)
                    {
                        Ui.Pump();
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars, keyboard))
                            .Select(i => $"[{prefix}{id}] {i}"));
                    }
                    void Run(Func<Task> step) { step().GetAwaiter().GetResult(); Ui.Pump(); }
                    TextBox Box(string name) => ui.Login!.FindControl<TextBox>(name)!;

                    ui.ShowLogin(LoginBanner.None); Check("15a");
                    Assert.Contains(T.Get("app.unofficial"), ui.Login!.FindControl<TextBlock>("Unofficial")!.Text); // LEGAL: on the first screen
                    Assert.Equal("+380", Box("PhoneBox").Text);                     // the SIM's calling code
                    Box("PhoneBox").Text = "+380 67 123 45 67";
                    ui.Shell.SetInsetsForTests(PhoneStateTests.Bars, keyboard: 300);
                    Box("PhoneBox").Focus(); Check("15b", keyboard: 300);
                    ui.Shell.SetInsetsForTests(PhoneStateTests.Bars);
                    Run(() => flow!.SendAsync("+380 67 1")); Check("15c");          // invalid
                    tg.Send = () => throw new FloodWaitException(720, new Exception());
                    Run(() => flow!.SendAsync("+380 67 123 45 67")); Check("15i");  // FLOOD: 12 min
                    tg.Send = () => throw new PhoneLoginException(PhoneLoginError.EmailSetupRequired);
                    // a new flow: the flood above would block the next requests
                    ui.ShowLogin(LoginBanner.None);
                    Run(() => flow!.SendAsync("+380 67 123 45 67")); Check("15k");
                    tg.Send = () => new SentCode(CodeChannel.App, 5, TimeSpan.FromSeconds(42), CodeChannel.Sms);
                    Run(() => flow!.OtherNumberAsync());
                    Run(() => flow!.SendAsync("+380 67 123 45 67")); Check("15e");  // the code, from the app
                    Box("CodeBox").Text = "123"; Check("15f");
                    tg.Code = () => throw new PhoneLoginException(PhoneLoginError.CodeInvalid);
                    Run(() => flow!.SubmitCodeAsync("12345")); Check("15g");
                    tg.Code = () => throw new PhoneLoginException(PhoneLoginError.CodeExpired);
                    Run(() => flow!.SubmitCodeAsync("12345")); Check("15h");
                    tg.Code = () => throw new PhoneLoginException(PhoneLoginError.NoAccount);
                    Run(() => flow!.SubmitCodeAsync("12345")); Check("15j");
                    Run(() => flow!.OtherNumberAsync());
                    tg.Send = () => new SentCode(CodeChannel.Sms, 6, TimeSpan.FromSeconds(30), null);
                    Run(() => flow!.SendAsync("+380 67 123 45 67")); Check("15e-sms");
                    tg.Code = () => new CodeResult.PasswordNeeded(lang == "uk" ? "кіт і рік народження" : "cat and birth year");
                    Run(() => flow!.SubmitCodeAsync("123456")); Check("15l");
                    tg.Password = () => throw new PhoneLoginException(PhoneLoginError.PasswordInvalid);
                    Box("PwdBox").Text = "secret12";
                    Run(() => flow!.SubmitPasswordAsync("secret12")); Check("15m");
                    Run(() => flow!.OtherNumberAsync());
                    tg.Send = () => throw new TelegramConnectionException("down");
                    Run(() => flow!.SendAsync("+380 67 123 45 67")); Check("15r");
                    ui.ShowLogin(LoginBanner.Revoked); Check("15s");
                    ui.ShowLogin(LoginBanner.SignedOut); Check("15t");
                    ui.ShowLogin(LoginBanner.SessionKept); Check("15-kept");
                    // 15o–15q: the first wallpaper after the sign-in (over the home page)
                    ui.ShowHome();
                    Ui.Call(ui, "ShowFirstWallpaper");
                    var first = (PhoneFirstView)ui.Shell.Top!.Content;
                    var pic = Path.Combine(dir.FullName, "portrait.png");
                    Portrait(pic);
                    foreach (var (id, state) in new[] { ("15o", 0), ("15p", 1), ("15q", 2), ("15u", 3), ("15v", 4), ("15w", 5) })   // I7: the question, setting, not set
                    {
                        first.ForTests = (state, state is 1 or >= 3 ? pic : null);
                        first.Update();
                        for (var i = 0; i < 10; i++) { Ui.Pump(); Thread.Sleep(10); } // the preview decodes off the UI thread
                        Check(id);
                    }
                    win.Close();
                    app.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
                finally { T.DeviceKey = "app.device"; }
            });
        }
        finally { dir.Delete(true); }
        Assert.True(issues.Count == 0, $"{issues.Count} layout issue(s):\n" + string.Join("\n", issues));
    }
}

/// <summary>Stage 3 / I2: the sign-in pages with the app around them.</summary>
public class PhoneLoginBehaviourTests
{
    private static void Click(Control root, string name) =>
        root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public void TheNumberPageWorksAndBackGoesToTheNumber()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-phone-login");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var secure = new List<bool>();
                var app = Fakes.Controller(dir.FullName, secure: secure.Add);
                var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, 360, 800, controller: app);
                var tg = new ScriptedLogin();
                ui.FlowForTests = () => new PhoneLoginFlow(() => Task.FromResult<IPhoneLogin?>(tg), _ => Task.CompletedTask, _ => Task.CompletedTask);
                ui.ShowLogin(LoginBanner.None);
                Ui.Pump();
                var view = ui.Login!;
                Assert.Equal("ok", view.SelfCheck());                     // I2.6: empty → Next off; paste cleaned → on
                var box = view.FindControl<TextBox>("PhoneBox")!;
                Assert.Equal("+380", box.Text);
                Assert.False(view.FindControl<Button>("Primary")!.IsEnabled);
                Assert.False(secure.LastOrDefault());                     // nothing to hide yet
                box.Text = "671234567";                                   // typed: grouped, "+" kept
                Ui.Pump();
                Assert.StartsWith("+", box.Text);
                box.Text = "+380671234567"; Ui.Pump();
                Assert.Equal("+380 67 123 45 67", box.Text);
                Assert.True(secure.Last());                                // a number on screen: FLAG_SECURE (В1)
                Click(view, "Primary"); Ui.Pump(); Ui.Pump();
                Assert.True(view.FindControl<Control>("CodePanel")!.IsVisible);
                Assert.True(ui.Shell.GoBack()); Ui.Pump();                 // Back from the code: the number, kept
                Assert.True(view.FindControl<Control>("NumberPanel")!.IsVisible);
                Assert.Equal("+380 67 123 45 67", box.Text);
                Assert.False(ui.Shell.GoBack());                           // the root: the app closes
                win.Close();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ASignInGoesHomeWithTheFirstWallpaperPage()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-phone-login");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var (app, ui, win) = PhoneStateTests.Phone(dir.FullName, 360, 800);
                ui.ShowLogin(LoginBanner.None);
                // As the real sign-in callback does: the home page is the root, the first-wallpaper page over it.
                ui.ShowHome();
                Ui.Call(ui, "ShowFirstWallpaper");
                Ui.Pump();
                Assert.Equal(2, ui.Shell.Depth);
                Assert.IsType<PhoneFirstView>(ui.Shell.Top!.Content);
                Click(ui.Shell, "FirstOk"); Ui.Pump();
                Assert.Equal(1, ui.Shell.Depth);
                Assert.NotNull(ui.Home);
                win.Close();
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact] // I2.3: after a whole sign-in through the page, no file of the app's folder (log included) holds the number,
           // the code or the password
    public void NothingOfTheSignInIsWrittenAnywhere()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-phone-login");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                AppLog.Init(Path.Combine(dir.FullName, "logs"));
                try
                {
                    var (app, ui, win) = PhoneStateTests.Phone(dir.FullName, 360, 800);
                    var tg = new ScriptedLogin { Code = () => new CodeResult.PasswordNeeded(null) };
                    ui.FlowForTests = () => new PhoneLoginFlow(() => Task.FromResult<IPhoneLogin?>(tg), _ => Task.CompletedTask, _ => Task.CompletedTask);
                    ui.ShowLogin(LoginBanner.None); Ui.Pump();
                    var view = ui.Login!;
                    view.FindControl<TextBox>("PhoneBox")!.Text = "+380 99 765 43 21"; Ui.Pump();
                    Click(ui.Shell, "Primary"); Ui.Pump(); Ui.Pump();
                    view.FindControl<TextBox>("CodeBox")!.Text = "73519"; Ui.Pump(); Ui.Pump();   // sends itself
                    view.FindControl<TextBox>("PwdBox")!.Text = "Marker-Pass-9157"; Ui.Pump();
                    Click(ui.Shell, "Primary"); Ui.Pump(); Ui.Pump();
                    Assert.True(view.FindControl<Control>("CodePanel")!.IsVisible == false
                                && view.FindControl<Control>("PasswordPanel")!.IsVisible == false); // past the password: signed in
                    app.Engine.ApplySettings(app.Engine.Settings); // settings.json written as after a sign-in
                    win.Close();
                    app.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
                finally { AppLog.Init(Path.Combine(Path.GetTempPath(), "laterna-test-log-off")); }
            });
            var files = Directory.GetFiles(dir.FullName, "*", SearchOption.AllDirectories);
            Assert.NotEmpty(files);
            foreach (var f in files)
            {
                var text = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f));
                foreach (var secret in new[] { "380997654321", "99 765 43 21", "7654321", "73519", "Marker-Pass-9157" })
                    Assert.False(text.Contains(secret), $"{Path.GetFileName(f)} holds a sign-in value");
            }
        }
        finally { dir.Delete(true); }
    }

    [Fact] // I2.4 (K18): "Sign out" on the phone ends on the sign-in page with its banner
    public void SignOutEndsOnTheSignInPage()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-phone-login");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                var (app, ui, win) = PhoneStateTests.Phone(dir.FullName, 360, 800);
                ui.ShowHome();
                ui.ShowSettings(); Ui.Pump();
                app.ShowSignOut(); Ui.Pump();
                Assert.True(ui.Shell.ModalOpen);
                Click(ui.Shell, "Primary"); Ui.Pump(); Ui.Pump(); Ui.Pump();   // "Sign out" in the card
                Assert.False(ui.Shell.ModalOpen);
                Assert.NotNull(ui.Login);
                Assert.Equal(1, ui.Shell.Depth);
                Assert.True(ui.Login!.FindControl<Border>("Banner")!.IsVisible);
                Assert.Equal(T.Get("logout.done"), ui.Login.FindControl<TextBlock>("BannerText")!.Text);
                win.Close();
            });
        }
        finally { dir.Delete(true); }
    }

    private sealed class Unreachable : ISecretProtector
    {
        public int Reads;
        public byte[] Protect(ReadOnlySpan<byte> data) => data.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> data) { Reads++; throw new IOException("key store busy"); }
    }

    [Fact] // review I1 + the QA test for I2: a key store failing for good shows the banner with "Try again", no wait
    public void ASavedSignInThatCannotBeOpenedSaysSoAndKeepsTheSession()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-phone-login");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Localization.Apply(UiLanguage.En);
                File.WriteAllBytes(Path.Combine(dir.FullName, "session.dat"), [1, 2, 3, 4]);
                var protector = new Unreachable();
                var app = Fakes.Controller(dir.FullName, protector: protector,
                    telegram: _ => new Twp.Telegram.TelegramOptions { ApiId = 1, ApiHash = new string('a', 32), DeviceModel = "t", AppVersion = "0", LangCode = "en" });
                var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, 360, 800, controller: app);
                app.StartAsync().GetAwaiter().GetResult();
                Ui.Pump();
                Assert.NotNull(ui.Login);
                Assert.Equal(T.Get("login.sessionKept"), ui.Login!.FindControl<TextBlock>("BannerText")!.Text);
                var reads = protector.Reads;
                Click(ui.Shell, "BannerRetry");
                for (var i = 0; i < 20 && protector.Reads == reads; i++) { Thread.Sleep(20); Ui.Pump(); }
                Assert.True(protector.Reads > reads);                     // tried again
                Assert.True(ui.Login!.FindControl<Border>("Banner")!.IsVisible); // still not readable: the banner stays
                for (var i = 0; i < 20 && ui.Login.FindControl<TextBlock>("BannerText")!.Text != T.Get("login.sessionKeptFailed"); i++) { Thread.Sleep(20); Ui.Pump(); }
                Assert.Equal(T.Get("login.sessionKeptFailed"), ui.Login.FindControl<TextBlock>("BannerText")!.Text); // and says so
                Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Path.Combine(dir.FullName, "session.dat"))); // kept
                // A new sign-in: the first "Next" says the old one stays in Telegram → Devices; nothing is sent yet.
                var box = ui.Login.FindControl<TextBox>("PhoneBox")!;
                box.Text = "+380671234567"; Ui.Pump();
                Click(ui.Shell, "Primary"); Ui.Pump();
                Assert.Equal(T.Get("login.sessionKeptNew"), ui.Login.FindControl<TextBlock>("BannerText")!.Text);
                Assert.True(ui.Login.FindControl<Control>("NumberPanel")!.IsVisible);
                Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Path.Combine(dir.FullName, "session.dat")));
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
                win.Close();
            });
        }
        finally { dir.Delete(true); }
    }
}

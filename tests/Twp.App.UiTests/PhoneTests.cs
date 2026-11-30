using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>
/// Stage 3 / I1: the phone pages (HANDOFF 9: 14a–14k, 16a–16k, 18a–18c) at 360×800 and 412×915 dp, uk/en × light/dark,
/// with the system bars (status 32, gestures 24) and the keyboard: rendered (TWP_UI_RENDERS, "phone-*") and checked by
/// <see cref="LayoutChecks"/>; nothing a finger can press lies under a system bar or the keyboard (I1.7).
/// </summary>
public class PhoneStateTests
{
    public static TheoryData<string, string, int, int> Variants()
    {
        var data = new TheoryData<string, string, int, int>();
        foreach (var lang in new[] { "uk", "en" })
        foreach (var theme in new[] { "light", "dark" })
        foreach (var (w, h) in new[] { (360, 800), (412, 915) })
            data.Add(lang, theme, w, h);
        return data;
    }

    internal static readonly Thickness Bars = new(0, 32, 0, 24);

    /// <summary>The phone's pages in a window of the phone's size (1 px = 1 dp), the platform defaults of a phone.</summary>
    internal static (AppController App, PhoneUi Ui, Window Win) Phone(string dir, int width, int height, bool ownKeys = false, AppController? controller = null)
    {
        var app = controller ?? Fakes.Controller(dir, ownKeys);
        var ui = new PhoneUi(app);
        app.Phone = ui;
        var win = new Window { Width = width, Height = height, Content = ui.Shell };
        win.Show();
        ui.Shell.SetInsetsForTests(Bars);
        return (app, ui, win);
    }

    /// <summary>Buttons, fields and switches stay out of the system bars and the keyboard (18a–18c).</summary>
    internal static IEnumerable<string> UnderSystemBars(Window w, Thickness bars, double keyboard = 0)
    {
        var bottom = w.Bounds.Height - Math.Max(bars.Bottom, keyboard);
        foreach (var c in LayoutChecks.Shown(w).OfType<Control>().Where(c => c is Button or TextBox or ToggleSwitch or ComboBox or NumericUpDown))
        {
            if (c.FindAncestorOfType<ScrollViewer>() is { } sv && !sv.IsArrangeValid) continue;
            var r = c.TransformToVisual(w) is { } m ? new Rect(c.Bounds.Size).TransformToAABB(m) : default;
            if (r.Height <= 0) continue;
            // Clipped by a scroller (content scrolled under the bar) does not count: only what can be touched.
            var clip = c.GetVisualAncestors().OfType<ScrollViewer>().Select(sv => sv.TransformToVisual(w) is { } sm ? new Rect(sv.Bounds.Size).TransformToAABB(sm) : r)
                .Aggregate(r, (a, b) => a.Intersect(b));
            if (clip.Height <= 1) continue;
            if (clip.Top < bars.Top - 0.5 || clip.Bottom > bottom + 0.5)
                yield return $"{c.GetType().Name} '{c.Name}' at {clip.Top:0}–{clip.Bottom:0} is under a system bar or the keyboard (free {bars.Top:0}–{bottom:0})";
        }
    }

    private static EngineStatus Ok(int count = 128, DateTimeOffset? sync = null) =>
        new(EngineState.Ok, sync ?? DateTimeOffset.UtcNow.AddMinutes(-12), null, count, "vizualhub/1", true, false, false, false) { ChannelCount = 5 };

    [Theory]
    [MemberData(nameof(Variants))]
    public void ThePhonePagesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-phone");
        var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    T.DeviceKey = "app.deviceAndroid";
                    new SettingsStore(Path.Combine(dir.FullName, "settings.json")).Save(TwpSettings.ForNewInstall());
                    var (app, ui, win) = Phone(dir.FullName, width, height);
                    var prefix = $"phone-{lang}-{theme}-{width}-";
                    void Check(string id, double keyboard = 0)
                    {
                        Ui.Pump();
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(UnderSystemBars(win, Bars, keyboard)).Select(i => $"[{prefix}{id}] {i}"));
                    }

                    // ---- Sign-in (root before sign-in; the fields come with I2) ----
                    ui.ShowLogin(LoginBanner.None); Check("15a-i1");
                    ui.ShowLogin(LoginBanner.SignedOut); Check("15t-i1");

                    // ---- Home (stage 4: the player, 19a–19q) ----
                    ui.ShowHome();
                    var home = ui.Home!;
                    void State(string id, EngineStatus st, bool ours = true, bool sync = false)
                    {
                        home.StatusForTests = st;
                        home.OursForTests = ours;
                        home.SyncForTests = sync; // the indicator itself stays ≥ 1 s (Ф1): states are rendered as given
                        home.Update();
                        for (var i = 0; i < 15; i++) { Ui.Pump(); Thread.Sleep(15); } // thumbnails decode off the UI thread
                        Check(id);
                    }
                    // A real portrait picture for the thumbnails.
                    var pic = Path.Combine(dir.FullName, "portrait.png");
                    using (var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(540, 1200)))
                    {
                        var art = new Border { Width = 540, Height = 1200, Background = new Avalonia.Media.LinearGradientBrush
                        {
                            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                            GradientStops = { new(Avalonia.Media.Color.Parse("#2E5E8C"), 0), new(Avalonia.Media.Color.Parse("#E9A36B"), 0.7), new(Avalonia.Media.Color.Parse("#3B2A22"), 1) },
                        } };
                        art.Measure(new Size(540, 1200)); art.Arrange(new Rect(0, 0, 540, 1200));
                        rtb.Render(art);
#pragma warning disable CS0618 // Bitmap.Save(string): fine for a test image (as Ui.Save)
                        rtb.Save(pic);
#pragma warning restore CS0618
                    }
                    // Stage 4 (HANDOFF 11, П1): the player's states 19a–19q with real pictures.
                    var pic2 = Path.Combine(dir.FullName, "portrait2.png");
                    var pic3 = Path.Combine(dir.FullName, "portrait3.png");
                    File.Copy(pic, pic2); File.Copy(pic, pic3);
                    void Wait() { for (var i = 0; i < 20; i++) { Ui.Pump(); Thread.Sleep(20); } } // decoded off the UI thread
                    home.ThumbsForTests = (pic2, pic, pic3);
                    home.NextAtForTests = DateTimeOffset.Now.Date.AddHours(14).AddMinutes(50);
                    // The channels' counts add up to the total (П3).
                    home.CountsForTests = new Dictionary<string, int> { ["vizualhub"] = 40, ["asichakdesign"] = 30, ["interfacexforge"] = 28, ["wallpapers"] = 20, ["androidwalls"] = 10 };
                    State("19a", Ok());
                    home.Scroller.Offset = new Vector(0, 260); Ui.Pump(); Check("19o");                // scrolled
                    home.Scroller.Offset = default; Ui.Pump();
                    home.PausedForTests = true; State("19b", Ok()); home.PausedForTests = null;
                    home.ThumbsForTests = (null, pic, pic3); State("19c", Ok());
                    home.CountsForTests = new Dictionary<string, int> { ["vizualhub"] = 1 };
                    home.ThumbsForTests = (pic2, pic, null); State("19d", Ok(1));
                    home.CountsForTests = new Dictionary<string, int> { ["vizualhub"] = 40, ["asichakdesign"] = 30, ["interfacexforge"] = 28, ["wallpapers"] = 20, ["androidwalls"] = 10 };
                    home.ThumbsForTests = (null, null, null);
                    // 19e: the first sync — "3 of 10" on the player, every channel's step in its row; the counts are 0.
                    home.CountsForTests = new Dictionary<string, int>();
                    home.ProgressForTests = new Dictionary<string, ChannelSync>
                    {
                        ["vizualhub"] = new(SyncStep.Done, 10, 10), ["asichakdesign"] = new(SyncStep.Loading, 3, 10, 0.4),
                        ["interfacexforge"] = new(SyncStep.Checking), ["wallpapers"] = new(SyncStep.Soon), ["androidwalls"] = new(SyncStep.Soon),
                    };
                    State("19e", new EngineStatus(EngineState.Sync, null, null, 0, null, false, false, false, false), ours: false, sync: true);
                    home.CountsForTests = new Dictionary<string, int> { ["vizualhub"] = 40, ["asichakdesign"] = 30, ["interfacexforge"] = 28, ["wallpapers"] = 20, ["androidwalls"] = 10 };
                    home.NotSetForTests = true;
                    home.ThumbsForTests = (null, null, pic3);
                    home.CountsForTests = new Dictionary<string, int> { ["vizualhub"] = 12 };
                    State("19f", new EngineStatus(EngineState.Ok, DateTimeOffset.UtcNow, null, 12, null, true, false, false, false), ours: false);
                    home.CountsForTests = new Dictionary<string, int> { ["vizualhub"] = 40, ["asichakdesign"] = 30, ["interfacexforge"] = 28, ["wallpapers"] = 20, ["androidwalls"] = 10 };
                    home.NotSetForTests = null;
                    home.ThumbsForTests = (pic2, null, pic3); State("19g", Ok(), ours: false);
                    home.ThumbsForTests = (pic2, pic, pic3);
                    State("19h", Ok() with { State = EngineState.Sync }, sync: true);
                    home.Scroller.Offset = new Vector(0, 420); Ui.Pump(); Check("19h-rows");
                    home.Scroller.Offset = default; home.ProgressForTests = null;
                    State("19i", Ok() with { State = EngineState.Offline });
                    State("19j", Ok() with { State = EngineState.Flood, FloodUntil = DateTimeOffset.UtcNow.AddMinutes(12) });
                    State("19k", Ok() with { State = EngineState.Login });
                    State("19l", Ok() with { ChannelProblems = new Dictionary<string, ChannelProblem> { ["wallpapers"] = ChannelProblem.NotFound } });
                    // 19o / 19p: scrolled — the channels, a channel with a problem.
                    State("19p", Ok() with { ChannelProblems = new Dictionary<string, ChannelProblem> { ["asichakdesign"] = ChannelProblem.NotFound } });
                    home.Scroller.Offset = new Vector(0, 420); Ui.Pump(); Check("19p");
                    home.Scroller.Offset = default;
                    home.WaitWifiForTests = true; State("19m", Ok()); home.WaitWifiForTests = null;
                    home.BannerForTests = "0.2.1"; State("19n", Ok());
                    home.BannerForTests = "0.10.0-rc.12"; State("19n-long", Ok()); home.BannerForTests = null;
                    home.ThumbsForTests = (null, null, null);
                    home.CountsForTests = new Dictionary<string, int>();
                    State("19q", new EngineStatus(EngineState.Empty, DateTimeOffset.UtcNow, null, 0, null, false, false, false, true));
                    home.CountsForTests = null;
                    // 24b–24d: the first-run tour over the home page.
                    home.ThumbsForTests = (pic2, pic, pic3); home.StatusForTests = Ok(); home.Update(); Wait();
                    for (var step = 0; step < 3; step++) { ui.ShowTour(step); Wait(); Check($"24{(char)('b' + step)}"); }
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null; home.ThumbsForTests = null; home.StatusForTests = null;
                    // 24a / 24e: "Why sign in?" closed and open.
                    // Without the animations: the renders show their ends (24e: open, the toggle focused by the keyboard).
                    Motion.Scale = 0; // set back in "finally"
                    ui.ShowLogin(LoginBanner.None); Ui.Pump(); Check("24a");
                    var why = ui.Login!.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(t => t.Name == "WhyToggle");
                    why.IsChecked = true;
                    why.Focus(NavigationMethod.Tab);
                    Ui.Pump(); Check("24e");
                    Motion.Scale = 1;
                    ui.ShowHome(); Ui.Pump();
                    // 21a–21c: a channel's page; 20b add, 20f remove.
                    ui.ShowChannel("vizualhub"); Wait(); Check("21a-nocache");
                    ui.Channel!.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true;
                    Wait(); Check("21b-nocache");
                    ui.Channel!.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(2).IsChecked = true;
                    Wait(); Check("21d-nocache");
                    ui.Shell.GoBack(); Ui.Pump(); Check("21f-nocache");                                  // "Back" with changes asks
                    ui.Shell.GoBack(); Ui.Pump();                                                // = keep editing
                    ui.Shell.Close(ui.Shell.Top!); Ui.Pump();
                    ui.ShowAddChannel(); Ui.Pump(); Check("20b");
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null; Ui.Pump();
                    // 20a: a picture on the whole screen.
                    ui.ShowViewer(pic, T.Get("player.viewFrom", ("channel", "vizualhub"), ("post", 50123))); Wait(); Check("20a");
                    ui.Shell.GoBack(); Ui.Pump();
                    home.ThumbsForTests = null; home.NextAtForTests = null;
                    home.StatusForTests = null; home.OursForTests = null; home.SyncForTests = null;

                    // ---- What to show (16a–16j) ----
                    ui.ShowSettings();
                    var s = ui.Settings!;
                    Check("16a");
                    var scroll = s.FindControl<ScrollViewer>("Scroll")!;
                    void Show(string name) { Ui.Pump(); s.FindControl<Control>(name)!.BringIntoView(); Ui.Pump(); }
                    Show("Intervals"); Check("16b");
                    var segs = s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Intervals")!.Children.OfType<RadioButton>().ToList();
                    segs[^1].IsChecked = true; Ui.Pump();
                    s.FindControl<NumericUpDown>("CustomValue")!.Value = 10;
                    s.FindControl<Button>("SaveButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Show("IntervalErrRow"); Check("16c");                                   // under 15 min
                    segs[0].IsChecked = true; Ui.Pump();
                    s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Targets")!.Children.OfType<RadioButton>().First().IsChecked = true;
                    Show("TargetSection"); Check("16d");                                     // "Home screen" and its text
                    s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Networks")!.Children.OfType<RadioButton>().Last().IsChecked = true;
                    Show("NetworkSection"); Check("16m");                                    // I7: "Any network" and its text
                    s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Networks")!.Children.OfType<RadioButton>().First().IsChecked = true;
                    Show("NetworkSection"); Check("16l");
                    s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Targets")!.Children.OfType<RadioButton>().Last().IsChecked = true;
                    var modes = s.FindControl<ComboBox>("ModeBox")!;
                    Show("ModeBox"); modes.IsDropDownOpen = true; Check("16j");             // "Selected" with I4
                    modes.IsDropDownOpen = false;
                    s.FindControl<Button>("ConfigureButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Check("16f");
                    ui.Shell.GoBack(); Ui.Pump();                                            // = Cancel
                    modes.SelectedIndex = 2; Ui.Pump();
                    s.FindControl<Button>("ConfigureButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Check("16g");
                    ui.Shell.SetInsetsForTests(Bars, keyboard: 300);
                    s.FindControl<TextBox>("CfgWords")!.Focus(); Check("18c", keyboard: 300);
                    ui.Shell.SetInsetsForTests(Bars);
                    ui.Shell.GoBack(); Ui.Pump();
                    modes.SelectedIndex = 0; Ui.Pump();
                    s.FindControl<Expander>("More")!.IsExpanded = true;
                    s.FindControl<Button>("LogoutButton")!.IsVisible = true;                // as signed in
                    s.FindControl<Border>("LogoutSeparator")!.IsVisible = true;
                    Ui.Pump(); scroll.ScrollToEnd(); Check("16e");
                    scroll.Offset = default;
                    s.FindControl<TextBox>("ChannelBox")!.Text = "seaside";                  // a change
                    ui.Shell.GoBack(); Check("16h");                                          // asks
                    ui.Shell.GoBack(); Ui.Pump();                                             // = Keep editing
                    s.FindControl<TextBox>("ChannelBox")!.Text = "";
                    app.ShowSignOut(); Check("16i");
                    ui.Shell.GoBack(); Ui.Pump();

                    // ---- About (16k) ----
                    app.ShowAbout(); Check("16k");
                    // 16k (I5): "Version X is available" and the release page link.
                    ((AboutView)ui.Shell.Top!.Content).ShowUpdate(new Twp.Core.Update.UpdateStatus(Twp.Core.Update.UpdateState.Available, "0.2.1"));
                    Check("16k-available");
                    ((AboutView)ui.Shell.Top!.Content).ShowUpdate(new Twp.Core.Update.UpdateStatus(Twp.Core.Update.UpdateState.Available, "0.10.0-rc.12"));
                    Check("16k-available-long");
                    ((AboutView)ui.Shell.Top!.Content).ShowUpdate(new Twp.Core.Update.UpdateStatus(Twp.Core.Update.UpdateState.Off));
                    Check("16k-off");
                    ui.Shell.Top!.Content.FindControl<Button>("NoticesRow")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check("16k-notices");
                    win.Close();
                    app.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
                finally
                {
                    TwpSettings.PlatformOrientation = orient;
                    TwpSettings.PlatformMinInterval = min;
                    T.DeviceKey = "app.device";
                    Motion.Scale = 1; // a failed check must not leave the other tests without animations
                }
            });
        }
        finally { dir.Delete(true); }
        Assert.True(issues.Count == 0, $"{issues.Count} layout issue(s):\n" + string.Join("\n", issues));
    }
}

/// <summary>Stage 3 / I1 behaviour of the phone pages (I1.2–I1.6, I1.8, I1.9).</summary>
public class PhoneBehaviourTests
{
    private static void Click(Control root, string name) =>
        root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Runs <paramref name="body"/> on the UI thread with a phone's platform defaults (restored after).</summary>
    private static void OnPhone(Action<string> body, bool ownKeys = false)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-phone");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                try { Localization.Apply(UiLanguage.En); body(dir.FullName); }
                finally { TwpSettings.PlatformOrientation = orient; TwpSettings.PlatformMinInterval = min; }
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact] // I1.2: a new installation on the phone takes portrait images for both modes and both screens
    public void ANewPhoneInstallationIsPortraitOnBothScreens()
    {
        OnPhone(dir =>
        {
            var s = new SettingsStore(Path.Combine(dir, "settings.json")).LoadOrCreate();
            Assert.Equal((ImageOrientation.Portrait, ImageOrientation.Portrait, WallpaperScreen.Both), (s.LatestOrientation, s.KeywordOrientation, s.Target));
            var (app, ui, win) = PhoneStateTests.Phone(dir, 360, 800);
            ui.ShowHome(); ui.ShowSettings(); Ui.Pump();
            var v = ui.Settings!;
            Assert.StartsWith(T.Get("gal.f.port"), v.FindControl<TextBlock>("SourceSummary")!.Text);
            var both = v.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Targets")!.Children.OfType<RadioButton>().Single(r => r.IsChecked == true);
            Assert.Equal(WallpaperScreen.Both, both.Tag);
            win.Close();
        });
    }

    [Fact] // I1.3 and I1.6: 15 min and 24 h are saved; 14 min is an error under the field and nothing is written
    public void TheIntervalIs15MinutesTo24Hours()
    {
        OnPhone(dir =>
        {
            var file = Path.Combine(dir, "settings.json");
            new SettingsStore(file).Save(TwpSettings.ForNewInstall());
            var (app, ui, win) = PhoneStateTests.Phone(dir, 360, 800);
            int Saved() => new SettingsStore(file).Load().IntervalMinutes;
            void Custom(int value, int unit)
            {
                ui.ShowSettings(); Ui.Pump();
                var v = ui.Settings!;
                v.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Intervals")!.Children.OfType<RadioButton>().Last().IsChecked = true;
                Ui.Pump();
                v.FindControl<NumericUpDown>("CustomValue")!.Value = value;
                v.FindControl<ComboBox>("CustomUnit")!.SelectedIndex = unit;
                Click(v, "SaveButton");
                Ui.Pump();
            }
            ui.ShowHome();
            var before = File.ReadAllBytes(file);
            Custom(14, 0);
            Assert.True(ui.Settings!.FindControl<Control>("IntervalErrRow")!.IsVisible);
            Assert.Equal(T.Get("set.int.errMinPhone"), ui.Settings!.FindControl<TextBlock>("IntervalErr")!.Text);
            Assert.Equal(before, File.ReadAllBytes(file));
            Assert.NotNull(ui.Settings);                                  // the page stays
            ui.Shell.GoBack(); Ui.Pump();                                  // back: asks; "Discard" from the card
            Assert.True(ui.Shell.ModalOpen && ui.Settings!.DiscardOpen);
            Click(ui.Shell, "DiscardOk"); Ui.Pump();
            Custom(15, 0);
            Assert.Equal(15, Saved());
            Assert.Null(ui.Settings);                                     // saved: back on the home page
            Custom(24, 1);
            Assert.Equal(1440, Saved());
            win.Close();
        });
    }

    [Fact] // I1.4: what a phone does not have is not shown; "Where to set" is; own keys follow the build flag
    public void ThePhonePageHasNoWindowsRows()
    {
        foreach (var ownKeys in new[] { false, true })
            OnPhone(dir =>
            {
                var (app, ui, win) = PhoneStateTests.Phone(dir, 360, 800, ownKeys);
                ui.ShowHome(); ui.ShowSettings(); Ui.Pump();
                var v = ui.Settings!;
                foreach (var gone in new[] { "StatusCard", "SwitchesCard", "OpenFolder", "CancelButton" })
                    Assert.False(v.FindControl<Control>(gone)!.IsVisible, gone);
                Assert.False(v.FindControl<ToggleSwitch>("Autostart")!.IsEffectivelyVisible);
                Assert.False(v.FindControl<ComboBox>("FitBox")!.IsEffectivelyVisible);
                Assert.True(v.FindControl<Control>("TargetSection")!.IsVisible);
                Assert.True(v.FindControl<Control>("NetworkSection")!.IsVisible);   // I7: right after "Where to set"
                // Stage 4 (П6): three groups; "Check channels" right before the network; no channels or "What to take" here.
                var groups = v.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Name?.StartsWith("Group_") == true).Select(p => p.Name).ToList();
                Assert.Equal(["Group_gs.wall", "Group_gs.dl", "Group_gs.app"], groups);
                var dl = v.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "Group_gs.dl").Children;
                var sync = dl.First(c => c.Name == "SyncSection");
                Assert.Equal(dl.IndexOf(sync) + 1, dl.IndexOf(v.FindControl<Control>("NetworkSection")!));
                Assert.DoesNotContain(v.FindControl<Control>("ChannelLabel")!, v.GetVisualDescendants());
                Assert.DoesNotContain(v.FindControl<Control>("SourceLabel")!, v.GetVisualDescendants());
                Assert.Contains(v.GetVisualDescendants(), c => c is StackPanel { Name: "ThemeSection" });
                Assert.True(v.FindControl<Control>("IntervalNote")!.IsVisible);
                Assert.Equal(ownKeys, v.FindControl<Control>("KeysSection")!.IsVisible);
                Assert.Null(app.Host.TrayIcon);                           // no tray on a phone
                win.Close();
            }, ownKeys);
    }

    [Fact] // I1.6: "Back" = Cancel; with changes it asks; settings.json is the same in both branches
    public void BackCancelsAndAsksBeforeChangesAreLost()
    {
        OnPhone(dir =>
        {
            var file = Path.Combine(dir, "settings.json");
            new SettingsStore(file).Save(TwpSettings.ForNewInstall());
            var before = File.ReadAllBytes(file);
            var (app, ui, win) = PhoneStateTests.Phone(dir, 360, 800);
            ui.ShowHome();
            ui.ShowSettings(); Ui.Pump();
            Assert.True(ui.Shell.GoBack()); Ui.Pump();                    // no changes: straight back home
            Assert.Null(ui.Settings);
            Assert.Equal(1, ui.Shell.Depth);
            Assert.False(ui.Shell.GoBack());                              // the root: the system closes the app

            ui.ShowSettings(); Ui.Pump();
            var v = ui.Settings!;
            v.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Targets")!.Children.OfType<RadioButton>().First().IsChecked = true;
            ui.Shell.GoBack(); Ui.Pump();
            Assert.True(ui.Shell.ModalOpen && v.DiscardOpen);              // 16h, over the page bar too
            ui.Shell.GoBack(); Ui.Pump();                                  // "Back" in the card = Keep editing
            Assert.False(ui.Shell.ModalOpen || v.DiscardOpen);
            Assert.Same(v, ui.Settings);
            ui.Shell.GoBack(); Ui.Pump();
            Click(ui.Shell, "DiscardOk"); Ui.Pump();
            Assert.Null(ui.Settings);
            Assert.Equal(before, File.ReadAllBytes(file));
            // A theme change while a page is open does not break anything.
            ui.ShowSettings(); Ui.Pump();
            Ui.Theme("dark"); Ui.Pump(); Ui.Theme("light"); Ui.Pump();
            Assert.Equal(before, File.ReadAllBytes(file));
            win.Close();
        });
    }

    [Fact] // I1.8 (UI): the wallpaper set by another app: the note, no thumbnail, "Hide" off; "Next" stays
    public void AWallpaperFromAnotherAppTurnsHideOff()
    {
        OnPhone(dir =>
        {
            var (app, ui, win) = PhoneStateTests.Phone(dir, 360, 800);
            ui.ShowHome(); Ui.Pump();
            var home = ui.Home!;
            home.StatusForTests = new EngineStatus(EngineState.Ok, DateTimeOffset.UtcNow, null, 10, "vizualhub/1", true, false, false, false);
            var pic = Path.Combine(dir, "p.png");
            File.WriteAllBytes(pic, [0]);
            home.ThumbsForTests = (pic, pic, pic);
            home.OursForTests = true; home.Update();
            Assert.True(home.FindControl<Button>("HideButton")!.IsEnabled);
            // 19g: someone else's wallpaper — the placeholder says so, "Don't show this" is off, "Next" still works.
            home.ThumbsForTests = (pic, null, pic);
            home.OursForTests = false; home.Update();
            Assert.False(home.FindControl<Button>("HideButton")!.IsEnabled);
            Assert.True(home.FindControl<Control>("NextColumn")!.IsEnabled);
            Assert.Contains(home.FindControl<Control>("CurrentThumb")!.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("home.external"));
            win.Close();
        });
    }

    [Fact] // I5 (HANDOFF 14j): "Open" opens the release page of the shown version; × hides the banner
    public void TheUpdateBannerOpensTheReleasePageAndHides()
    {
        OnPhone(dir =>
        {
            var opened = new List<Uri>();
            var app = Fakes.Controller(dir, openUrl: opened.Add);
            var (_, ui, win) = PhoneStateTests.Phone(dir, 360, 800, controller: app);
            ui.ShowHome(); Ui.Pump();
            var home = ui.Home!;
            home.BannerForTests = "0.2.1"; home.Update();
            var banner = home.FindControl<Border>("UpdateBanner")!;
            Assert.True(banner.IsVisible);
            home.FindControl<Button>("UpdateOpen")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal([new Uri("https://github.com/mrkaktuz/Laterna/releases/tag/v0.2.1")], opened);
            home.FindControl<Button>("UpdateDismiss")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(banner.IsVisible);
            win.Close();
        });
    }

    [Fact] // I3 (HANDOFF 14k): metered network, sync older than 6 h — the Wi-Fi note; 14g wins; not offline or signed out
    public void TheWaitForWifiNoteFollowsItsRules()
    {
        OnPhone(dir =>
        {
            var (app, ui, win) = PhoneStateTests.Phone(dir, 360, 800);
            ui.ShowHome(); Ui.Pump();
            var home = ui.Home!;
            var ok = new EngineStatus(EngineState.Ok, DateTimeOffset.UtcNow.AddHours(-7), null, 10, "vizualhub/1", true, false, false, false);
            var banner = home.FindControl<Border>("StatusBanner")!;
            var text = home.FindControl<TextBlock>("BannerText")!;
            home.StatusForTests = ok; home.OursForTests = true; home.WaitWifiForTests = true; home.SyncForTests = false; home.Update();
            Assert.True(banner.IsVisible);                                          // 19m
            Assert.Equal(T.Get("home.waitWifi"), text.Text);
            home.StatusForTests = ok with { State = EngineState.Offline }; home.Update();
            Assert.Equal(T.Get("tray.st.offline"), text.Text);                      // offline wins
            home.StatusForTests = ok with { State = EngineState.Login }; home.Update();
            Assert.Equal(T.Get("tray.st.login"), text.Text);                        // login wins
            Assert.True(home.FindControl<Button>("SignInButton")!.IsVisible);
            home.StatusForTests = ok; home.SyncForTests = true; home.Update();
            Assert.False(banner.IsVisible);                                         // "Update" on mobile data: the spinner only
            home.SyncForTests = false; home.WaitWifiForTests = false; home.Update();
            Assert.False(banner.IsVisible);
            win.Close();
        });
    }

    [Fact] // I1.9: About on the phone shows the notices; Back goes from them to About, then to the page before
    public void AboutShowsTheNoticesAndBackReturns()
    {
        OnPhone(dir =>
        {
            var (app, ui, win) = PhoneStateTests.Phone(dir, 360, 800);
            ui.ShowLogin(LoginBanner.None); Ui.Pump();
            Click(ui.Shell, "LoginAbout"); Ui.Pump();
            var about = ui.Shell.Top!.Content;
            Assert.False(about.FindControl<Control>("CloseButton")!.IsEffectivelyVisible);
            Click(about, "NoticesRow"); Ui.Pump();
            Assert.Contains("Xamarin.AndroidX", about.FindControl<TextBox>("NoticesBox")!.Text);
            Assert.True(ui.Shell.GoBack()); Ui.Pump();
            Assert.Same(about, ui.Shell.Top!.Content);
            Assert.True(ui.Shell.GoBack()); Ui.Pump();
            Assert.Equal(1, ui.Shell.Depth);
            win.Close();
        });
    }
}

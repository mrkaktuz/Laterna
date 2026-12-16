using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.App.Tests;

/// <summary>"What to take" as a list, "Set up" with its dialog card, a draft until Save.</summary>
[Collection("UI language")] // the UI language is one for the process: tests that set it never run side by side
public class SourceBlockTests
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

    private sealed class NoAutoStart : IAutoStart
    {
        public bool IsSupported => true;
        public bool IsEnabled { get; private set; }
        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    private static AppController NewController(string dir)
    {
        var paths = new AppPaths(dir);
        paths.EnsureCreated();
        return new AppController(new AppHost
        {
            Paths = paths, Protector = new Plain(), Wallpaper = new NoWallpaper(), AutoStart = new NoAutoStart(),
            TelegramFor = _ => null, OpenFolder = _ => { },
        }, () => { });
    }

    /// <summary>A focus moves on the next turns of the UI thread: pumped until it is there (at most 1 s).</summary>
    private static void Settle(Func<bool> done) { for (var n = 0; n < 100 && !done(); n++) { Pump(); Thread.Sleep(10); } }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(5);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(SettingsWindow w, string button)
    {
        w.FindControl<Button>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();
    }

    private static void Run(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-src");
        try { HeadlessApp.OnUi(() => { Localization.Apply(UiLanguage.En); body(dir.FullName); }); }
        finally { dir.Delete(true); }
    }

    private static (AppController App, SettingsWindow W) Open(string dir)
    {
        var app = NewController(dir);
        var w = new SettingsWindow(app);
        w.Show();
        Pump();
        return (app, w);
    }

    private static string Summary(SettingsWindow w) => w.FindControl<TextBlock>("SourceSummary")!.Text ?? "";
    private static bool DialogOpen(SettingsWindow w) => w.FindControl<Border>("CfgOverlay")!.IsVisible;

    [Fact] // criteria 1, 2
    public void TheBlockIsAListSetUpAndASummary()
    {
        Run(dir =>
        {
            var (app, w) = Open(dir);
            var modes = w.FindControl<ComboBox>("ModeBox")!;
            Assert.Equal([T.Get("set.src.new"), T.Get("set.src.selected"), T.Get("set.src.word")], modes.ItemsSource!.Cast<string>());
            foreach (var gone in new[] { "ModeNew", "ModePosts", "ModeWord", "PcOnly", "NewCount", "WordBox", "GalleryButton" })
                Assert.Null(w.FindControl<Control>(gone));
            Assert.Equal(T.Get("set.src.sumNewOne", ("orient", T.Get("gal.f.land")), ("n", 10)), Summary(w)); // 10 by default (was 100)

            Press(w, "ConfigureButton");                                   // "Latest": the number and the orientation
            Assert.True(DialogOpen(w));
            Assert.True(w.FindControl<Control>("CfgCountPanel")!.IsVisible);
            Assert.False(w.FindControl<Control>("CfgWordPanel")!.IsVisible);
            w.FindControl<NumericUpDown>("CfgCount")!.Value = 250;
            w.FindControl<RadioButton>("CfgPort")!.IsChecked = true;
            Press(w, "CfgDone");
            Assert.False(DialogOpen(w));
            Assert.Equal(T.Get("set.src.sumNewOne", ("orient", T.Get("gal.f.port")), ("n", 250)), Summary(w));

            modes.SelectedIndex = 2; Pump();                               // "By word": the words and the orientation
            Assert.Equal(T.Get("set.src.sumWordNone", ("orient", T.Get("gal.f.land"))), Summary(w));
            Press(w, "ConfigureButton");
            Assert.True(w.FindControl<Control>("CfgWordPanel")!.IsVisible);
            w.FindControl<TextBox>("CfgWords")!.Text = "Sea , #Hills";
            w.FindControl<RadioButton>("CfgAll")!.IsChecked = true;
            Press(w, "CfgDone");
            Assert.Equal(T.Get("set.src.sumWord", ("orient", T.Get("set.src.sumAll")), ("word", "sea, hills")), Summary(w)); // as saved: normalized

            modes.SelectedIndex = 1; Pump();                               // "Selected": the gallery, no dialog
            Assert.Equal(T.Get("set.src.pickedNone"), Summary(w));
            Press(w, "ConfigureButton");
            Assert.False(DialogOpen(w));
            Assert.NotNull(app.OpenGallery);
            app.OpenGallery!.Close();
            w.Close();
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        });
    }

    [Fact] // criterion 3
    public void CancelEscAndAClickOutsideKeepTheValuesAndDoneChecksThem()
    {
        Run(dir =>
        {
            var (app, w) = Open(dir);
            var before = Summary(w);
            var count = w.FindControl<NumericUpDown>("CfgCount")!;
            foreach (var close in new Action[]
                     {
                         () => Press(w, "CfgCancel"),
                         () => { w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Pump(); },
                         () => { var o = w.FindControl<Border>("CfgOverlay")!; o.RaiseEvent(new PointerPressedEventArgs(o, new Pointer(1, PointerType.Mouse, true), w, default, 0, new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None)); Pump(); },
                     })
            {
                Press(w, "ConfigureButton");
                count.Value = 700;
                w.FindControl<RadioButton>("CfgAll")!.IsChecked = true;
                close();
                Assert.False(DialogOpen(w));
                Assert.True(w.IsVisible);                                   // Esc closed the card, not the window
                Assert.Equal(before, Summary(w));
            }
            foreach (var bad in new decimal?[] { 5, 1001, null, 10.5m })
            {
                Press(w, "ConfigureButton");
                count.Value = bad;
                Press(w, "CfgDone");
                Assert.True(DialogOpen(w));                                  // not closed, not cut to 10 / 1000
                Assert.True(w.FindControl<Control>("CfgCountErrRow")!.IsVisible);
                Press(w, "CfgCancel");
            }
            w.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 2; Pump();
            Press(w, "ConfigureButton");
            w.FindControl<TextBox>("CfgWords")!.Text = " , #";
            Press(w, "CfgDone");
            Assert.True(DialogOpen(w));
            Assert.Equal(T.Get("set.src.wordNone"), w.FindControl<TextBlock>("CfgWordErr")!.Text);
            Press(w, "CfgCancel");

            // A changed draft and the window closed without Save: settings.json is the same file.
            var file = app.Host.Paths.SettingsFile;
            var saved = File.Exists(file) ? File.ReadAllBytes(file) : null;
            w.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 0; Pump();
            Press(w, "ConfigureButton");
            count.Value = 300;
            Press(w, "CfgDone");
            w.Close();
            Pump();
            Assert.Equal(saved, File.Exists(file) ? File.ReadAllBytes(file) : null);
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        });
    }

    [Fact] // criteria 4, 8
    public void SwitchingModesKeepsEveryDraftAndSaveKeepsThemAfterARestart()
    {
        Run(dir =>
        {
            var (app, w) = Open(dir);
            var modes = w.FindControl<ComboBox>("ModeBox")!;
            Press(w, "ConfigureButton");
            w.FindControl<NumericUpDown>("CfgCount")!.Value = 40;
            w.FindControl<RadioButton>("CfgPort")!.IsChecked = true;
            Press(w, "CfgDone");
            modes.SelectedIndex = 2; Pump();
            Press(w, "ConfigureButton");
            w.FindControl<TextBox>("CfgWords")!.Text = "sea";
            w.FindControl<RadioButton>("CfgAll")!.IsChecked = true;
            Press(w, "CfgDone");
            modes.SelectedIndex = 1; Pump();
            modes.SelectedIndex = 0; Pump();                               // and back: nothing lost
            Assert.Equal(T.Get("set.src.sumNewOne", ("orient", T.Get("gal.f.port")), ("n", 40)), Summary(w));
            Press(w, "SaveButton");
            Assert.False(w.IsVisible);
            var s = app.Engine.Settings;
            Assert.Equal((SourceMode.Latest, 40, ImageOrientation.Portrait, "sea", ImageOrientation.All),
                (s.Mode, s.LatestCount, s.LatestOrientation, s.Keywords, s.KeywordOrientation));
            var json = File.ReadAllText(app.Host.Paths.SettingsFile);
            Assert.DoesNotContain("desktopOnly", json, StringComparison.OrdinalIgnoreCase);
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();

            var (app2, w2) = Open(dir);                                    // after a restart
            Assert.Equal(T.Get("set.src.sumNewOne", ("orient", T.Get("gal.f.port")), ("n", 40)), Summary(w2));
            w2.FindControl<ComboBox>("ModeBox")!.SelectedIndex = 2; Pump();
            Assert.Equal(T.Get("set.src.sumWord", ("orient", T.Get("set.src.sumAll")), ("word", "sea")), Summary(w2));
            w2.Close();
            app2.DisposeAsync().AsTask().GetAwaiter().GetResult();
        });
    }

    [Fact] // criterion 7
    public void SaveChecksTheChosenMode()
    {
        Run(dir =>
        {
            var (app, w) = Open(dir);
            var modes = w.FindControl<ComboBox>("ModeBox")!;
            modes.SelectedIndex = 2; Pump();                               // "By word" without words
            Press(w, "SaveButton");
            Assert.True(w.IsVisible);
            Assert.Equal(T.Get("set.src.wordNone"), w.FindControl<TextBlock>("SourceErr")!.Text);
            Assert.True(w.FindControl<Button>("ConfigureButton")!.IsFocused);
            modes.SelectedIndex = 1; Pump();                               // the error goes with the mode change
            Assert.False(w.FindControl<Control>("SourceErrRow")!.IsVisible);
            Press(w, "SaveButton");                                        // "Selected" without ticks
            Assert.Equal(T.Get("set.src.postsEmpty"), w.FindControl<TextBlock>("SourceErr")!.Text);
            Assert.Equal(SourceMode.Latest, app.Engine.Settings.Mode);     // nothing saved
            w.Close();
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        });
    }

    [Fact] // criterion 9
    public void TheKeyboardWorksInTheDialog()
    {
        Run(dir =>
        {
            var (app, w) = Open(dir);
            var configure = w.FindControl<Button>("ConfigureButton")!;
            w.FindControl<ComboBox>("ModeBox")!.Focus();
            w.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null); Pump();
            Settle(() => configure.IsFocused);
            Assert.True(configure.IsFocused);                               // list, then "Set up"
            Assert.Equal(T.Get("set.src.configureName", ("mode", T.Get("set.src.new"))), Avalonia.Automation.AutomationProperties.GetName(configure));
            configure.Focus();
            Press(w, "ConfigureButton");
            Pump();
            var count = w.FindControl<NumericUpDown>("CfgCount")!;
            Settle(() => count.IsKeyboardFocusWithin);
            Assert.True(count.IsKeyboardFocusWithin);                       // the first field
            count.Value = 60;
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); Pump(); // Enter = Done (not Save)
            Assert.False(DialogOpen(w));
            Assert.True(w.IsVisible);
            Settle(() => configure.IsFocused);
            Assert.True(configure.IsFocused);                               // back on "Set up"
            Assert.Contains("60", Summary(w));

            // Enter on a focused "Cancel" cancels: the values stay as before the dialog.
            var before = Summary(w);
            Press(w, "ConfigureButton");
            count.Value = 777;
            w.FindControl<Button>("CfgCancel")!.Focus();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); Pump();
            Assert.False(DialogOpen(w));
            Assert.True(w.IsVisible);                                       // not Save either
            Assert.Equal(before, Summary(w));
            // Enter on a focused "Done" applies.
            Press(w, "ConfigureButton");
            count.Value = 70;
            w.FindControl<Button>("CfgDone")!.Focus();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); Pump();
            Assert.False(DialogOpen(w));
            Assert.True(w.IsVisible);
            Assert.Contains("70", Summary(w));
            // Enter on a focused orientation radio = Done too, not the window's Save.
            var file = app.Host.Paths.SettingsFile;
            var saved = File.Exists(file) ? File.ReadAllBytes(file) : null;
            Press(w, "ConfigureButton");
            count.Value = 300;
            var port = w.FindControl<RadioButton>("CfgPort")!;
            port.IsChecked = true;
            port.Focus();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); Pump();
            Assert.False(DialogOpen(w));
            Assert.True(w.IsVisible);                                       // the window is not saved and closed
            Assert.Equal(T.Get("set.src.sumNewOne", ("orient", T.Get("gal.f.port")), ("n", 300)), Summary(w));
            Assert.Equal(saved, File.Exists(file) ? File.ReadAllBytes(file) : null);
            w.Close();
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        });
    }
}

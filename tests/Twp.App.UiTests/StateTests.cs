using System.Reflection;
using Avalonia.Controls;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.App.Views;
using Twp.Core.Abstractions;

namespace Twp.App.UiTests;

/// <summary>
/// Every window state of the HANDOFF (1a…8b, except the phone layouts) in uk/en × light/dark × default and minimum
/// size: rendered (TWP_UI_RENDERS) and checked by <see cref="LayoutChecks"/>. Adding a state: add a step below with
/// its HANDOFF id; it is then rendered and checked in every variant.
/// </summary>
public class StateTests
{
    public static TheoryData<string, string, string> Variants()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var lang in new[] { "uk", "en" })
        foreach (var theme in new[] { "light", "dark" })
        foreach (var size in new[] { "default", "min" })
            data.Add(lang, theme, size);
        return data;
    }

    private static void ScrollToEnd(SettingsWindow s)
    {
        Ui.Pump();
        s.FindControl<ScrollViewer>("Scroll")!.ScrollToEnd();
        Ui.Pump();
    }

    /// <summary>I8в, Ф2: the 8 frames of the turning tray icon on both taskbars, at 16 and 32 px (ui-renders "6h-strip-*").</summary>
    [Fact]
    public void TraySyncFramesStrip()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Laterna.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var assets = Path.Combine(root.FullName, "src", "Twp.Desktop", "Assets");
        HeadlessApp.OnUi(() =>
        {
            foreach (var (theme, back) in new[] { ("light", "#F3F3F3"), ("dark", "#202020") })
            {
                var rows = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(8) };
                foreach (var size in new[] { 16, 32 })
                {
                    var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
                    for (var n = 0; n < Twp.App.SyncIndicator.Frames; n++)
                    {
                        var file = Path.Combine(assets, $"tray-sync-{theme}-{n}.ico");
                        Assert.True(File.Exists(file), file);
                        row.Children.Add(new Image { Source = new Avalonia.Media.Imaging.Bitmap(file), Width = size, Height = size });
                    }
                    rows.Children.Add(row);
                }
                var w = new Window { Width = 360, Height = 80, Background = Avalonia.Media.Brush.Parse(back), Content = rows };
                w.Show();
                Ui.Pump();
                Ui.Save(w, $"6h-strip-{theme}");
                w.Close();
            }
        });
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void AllStatesPassTheLayoutChecks(string lang, string theme, string size)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                Ui.Theme(theme);
                Localization.Apply(lang == "uk" ? Twp.Core.Settings.UiLanguage.Uk : Twp.Core.Settings.UiLanguage.En);
                var app = Fakes.Controller(dir.FullName);
                var prefix = $"{lang}-{theme}-{size}-";
                void Check(Window w, string id)
                {
                    Ui.Pump();
                    Ui.Save(w, prefix + id);
                    issues.AddRange(LayoutChecks.Run(w).Select(i => $"[{prefix}{id}] {i}"));
                }

                // ---- Sign-in (fixed size) ----
                var l = new LoginWindow(app, LoginBanner.None);
                l.Show();
                Check(l, "1e");
                Ui.Call(l, "ShowQrLoading"); Check(l, "1a");
                ((ILoginUi)l).ShowQr("tg://login?token=AQID" + new string('x', 40), DateTime.Now.AddSeconds(30));
                Ui.Pump(); Ui.Call(l, "OnClock"); Check(l, "1b");                       // the expiry bar drawn
                Ui.Call(l, "ShowOffline"); Check(l, "1c");
                ((ILoginUi)l).ShowQr("tg://login?token=AQID" + new string('x', 40), DateTime.Now.AddSeconds(30));
                l.SetBanner(LoginBanner.Revoked); Check(l, "1d");
                l.SetBanner(LoginBanner.SignedOut); Check(l, "1f");
                l.SetBanner(LoginBanner.SignedOutLocalOnly); Check(l, "1g");
                l.SetBanner(LoginBanner.None);
                Ui.Call(l, "ShowPassword", new object?[] { null });
                l.FindControl<TextBox>("PwdBox")!.Text = "secret12"; Check(l, "2a");
                Ui.Call(l, "SetPasswordBusy", true); Check(l, "2b");
                Ui.Call(l, "ShowPassword", T.Get("pwd.wrong")); Check(l, "2c");
                Ui.Call(l, "ShowPasswordFlood", 90); Check(l, "2d");
                var screen = typeof(LoginWindow).GetNestedType("Screen", BindingFlags.NonPublic)!;
                Ui.Call(l, "ShowScreen", Enum.Parse(screen, "First"));
                l.FindControl<Grid>("First3a")!.IsVisible = true; Check(l, "3a");
                l.FindControl<Grid>("First3a")!.IsVisible = false;
                l.FindControl<Grid>("First3b")!.IsVisible = true;
                l.FindControl<TextBlock>("DoneBody")!.Text = T.Get("first.doneBody", ("interval", T.Raw("every.60"))); Check(l, "3b");
                l.FindControl<Grid>("First3b")!.IsVisible = false;
                l.FindControl<Grid>("First3c")!.IsVisible = true;
                l.FindControl<TextBlock>("EmptyText")!.Text = T.Get("first.empty", ("channel", "vizualhub")); Check(l, "3c");
                l.Close();

                // ---- "What to show" (resizable: default and minimum size) ----
                var s = new SettingsWindow(app);
                if (size == "min") { s.Width = s.MinWidth; s.Height = s.MinHeight; }
                s.Show();
                Check(s, "4a");
                // 9u: the first sync, no wallpaper yet ("Updating…" without the count, the mark in place of the picture).
                app.Sync.Update(Twp.Core.Engine.EngineState.Sync); s.UpdateStatus(); Check(s, "9u-first");
                app.Sync.Update(Twp.Core.Engine.EngineState.Offline); s.UpdateStatus();
                // 13a–13m (I8 Ф11): the mode list, "Set up", its summary and the dialog cards ("Selected" in GalleryTests).
                void Press(string name) { s.FindControl<Button>(name)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Ui.Pump(); }
                var modes = s.FindControl<ComboBox>("ModeBox")!;
                modes.BringIntoView(); Check(s, "13a");
                modes.IsDropDownOpen = true; Check(s, "13b");
                modes.IsDropDownOpen = false;
                Press("ConfigureButton"); Check(s, "13h");                              // "Latest": number and orientation
                s.FindControl<NumericUpDown>("CfgCount")!.Value = 5;
                Press("CfgDone"); Check(s, "13i");                                      // out of range: the error, still open
                Press("CfgCancel");
                modes.SelectedIndex = 2; Ui.Pump(); modes.BringIntoView(); Check(s, "13f-none");
                Press("SaveButton"); modes.BringIntoView(); Check(s, "13g");           // no words: under the summary
                Press("ConfigureButton"); Check(s, "13j");                              // "By word": words and orientation
                Press("CfgDone"); Check(s, "13k");                                      // empty words: the error in the card
                s.FindControl<TextBox>("CfgWords")!.Text = lang == "uk" ? "осінь, #ліс, море, гори, захід сонця" : "autumn, #forest, sea, mountains, sunset";
                s.FindControl<RadioButton>("CfgAll")!.IsChecked = true;
                Press("CfgDone"); modes.BringIntoView(); Check(s, "13f");
                modes.SelectedIndex = 0; Ui.Pump();
                // 9i–9k: interval "Custom…" with its field, then its errors
                var segs = s.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Intervals")!.Children.OfType<RadioButton>().ToList();
                segs[^1].IsChecked = true; Ui.Pump();
                s.FindControl<NumericUpDown>("CustomValue")!.Value = 7;
                s.FindControl<NumericUpDown>("CustomValue")!.BringIntoView(); Check(s, "9i");
                s.FindControl<NumericUpDown>("CustomValue")!.Focus(); Check(s, "9w-focus"); // Д2: the focus ring with round corners
                s.FindControl<NumericUpDown>("CustomValue")!.Value = 0;
                s.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Ui.Pump(); s.FindControl<NumericUpDown>("CustomValue")!.BringIntoView(); Check(s, "9j");
                s.FindControl<NumericUpDown>("CustomValue")!.Value = 75;
                s.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Ui.Pump(); s.FindControl<NumericUpDown>("CustomValue")!.BringIntoView(); Check(s, "9k");
                segs[1].IsChecked = true; Ui.Pump();
                // 9r: wallpaper position with its description
                s.FindControl<ComboBox>("FitBox")!.SelectedIndex = 3;
                s.FindControl<ComboBox>("FitBox")!.BringIntoView(); Check(s, "9r");
                s.FindControl<ComboBox>("FitBox")!.IsDropDownOpen = true; Check(s, "9v");     // Д1: the open list, items centred
                s.FindControl<ComboBox>("FitBox")!.IsDropDownOpen = false;
                ScrollToEnd(s); Check(s, "4c-end");                                     // the bottom of the window too
                s.FindControl<Expander>("More")!.IsExpanded = true;
                // As signed in: the line and "Sign out" under "Advanced" are shown.
                s.FindControl<Button>("LogoutButton")!.IsVisible = true;
                s.FindControl<Border>("LogoutSeparator")!.IsVisible = true;
                ScrollToEnd(s); Check(s, "4d");
                s.FindControl<ScrollViewer>("Scroll")!.Offset = default;
                s.FindControl<TextBox>("ChannelBox")!.Text = "bad channel!";
                s.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Ui.Pump(); s.FindControl<ScrollViewer>("Scroll")!.Offset = default; Check(s, "4e-err");
                Ui.Call(s, "SetSaving", true); Check(s, "4e");
                Ui.Call(s, "SetSaving", false);
                s.Close();

                // ---- Channels (9a–9e) ----
                // Titles from the last sync (index.json): shown under the names of channels that are fine.
                var chDir = Path.Combine(dir.FullName, "channels");
                Directory.CreateDirectory(chDir);
                File.WriteAllText(Path.Combine(chDir, "index.json"), lang == "uk"
                    ? """{"version":1,"channels":[{"channel":"vizualhub","title":"Візуальний хаб — шпалери щодня","images":[]},{"channel":"art_daily","title":"Мистецтво щодня, дуже довга назва каналу, що не вміщається в рядок","images":[]}]}"""
                    : """{"version":1,"channels":[{"channel":"vizualhub","title":"Visual hub — daily wallpapers","images":[]},{"channel":"art_daily","title":"Art every day, a very long channel title that does not fit into the line","images":[]}]}""");
                var chApp = Fakes.Controller(chDir);
                var sc = new SettingsWindow(chApp);
                if (size == "min") { sc.Width = sc.MinWidth; sc.Height = sc.MinHeight; }
                sc.Show();
                var rowState = typeof(SettingsView).GetNestedType("RowState", BindingFlags.NonPublic)!;
                object Row(string name, string state, bool isNew = true)
                {
                    var m = typeof(SettingsView).GetMethod("AddRow", BindingFlags.NonPublic | BindingFlags.Instance)!;
                    return m.Invoke(sc.View, [name, Enum.Parse(rowState, state), isNew])!;
                }
                void ShowList() { Ui.Call(sc, "UpdateChannelTexts"); Ui.Pump(); sc.FindControl<Border>("ChannelList")!.BringIntoView(); }
                Row("wallpapers_daily_with_a_long_name", "Ok", isNew: false);                     // 9a: several, one long
                Row("art_daily", "Ok", isNew: false);
                ShowList(); Check(sc, "9a");
                Row("checking", "Checking");                                                 // 9b: every state line
                Row("nothere", "NotFound");
                Row("closedart", "Protected");
                Row("offline", "Unchecked");
                ShowList(); Check(sc, "9b");
                // 9c: Save blocked by new broken channels: red stripe on them, the footer error
                foreach (var r in new[] { "nothere", "closedart" })
                {
                    var rows = (System.Collections.IList)typeof(SettingsView).GetField("_rows", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(sc.View)!;
                    foreach (var row in rows)
                        if ((string)row.GetType().GetField("Name")!.GetValue(row)! == r)
                            ((Border)row.GetType().GetField("Stripe")!.GetValue(row)!).IsVisible = true;
                }
                sc.FindControl<TextBlock>("FooterErr")!.Text = T.Get("set.channelsFix");
                sc.FindControl<TextBlock>("FooterErr")!.IsVisible = true;
                ShowList(); Check(sc, "9c");
                sc.FindControl<TextBlock>("FooterErr")!.IsVisible = false;
                // 9d: errors under the "add" field (the window scrolls to them itself)
                var box = sc.FindControl<TextBox>("ChannelBox")!;
                box.Text = "art_daily"; sc.AddChannelAsync().GetAwaiter().GetResult();
                Ui.Pump(); Check(sc, "9d-dup");
                box.Text = "not a channel!"; sc.AddChannelAsync().GetAwaiter().GetResult();
                Ui.Pump(); Check(sc, "9d-invalid");
                // 9e: ten channels, the eleventh is refused
                for (var i = 0; i < 3; i++) Row($"more{i}", "Ok");               // 10 rows now
                box.Text = "eleventh"; sc.AddChannelAsync().GetAwaiter().GetResult();
                Ui.Pump(); Check(sc, "9e-max");
                sc.Close();
                chApp.DisposeAsync().AsTask().GetAwaiter().GetResult();

                // ---- Own API keys (builds with TwpOwnKeys): the fields and their placeholders ----
                var keysApp = Fakes.Controller(Path.Combine(dir.FullName, "keys"), ownKeys: true);
                var sk = new SettingsWindow(keysApp);
                if (size == "min") { sk.Width = sk.MinWidth; sk.Height = sk.MinHeight; }
                sk.Show();
                sk.FindControl<Expander>("More")!.IsExpanded = true;
                ScrollToEnd(sk); Check(sk, "4d-keys");
                sk.Close();
                keysApp.DisposeAsync().AsTask().GetAwaiter().GetResult();

                // ---- Sign out ----
                var so = new SignOutWindow(app);
                so.Show(); Check(so, "4f");
                so.ShowBusy(); Check(so, "4g");
                so.ShowFailed(); Check(so, "4h");
                so.Close();

                // ---- About (fixed size) ----
                var a = new AboutWindow(app);
                a.Show(); Check(a, "8a");
                // 11b–11g: the update line under the version
                foreach (var (id, state, version) in new[]
                {
                    ("11b", Twp.Core.Update.UpdateState.Latest, (string?)null), ("11c", Twp.Core.Update.UpdateState.Checking, null),
                    ("11d", Twp.Core.Update.UpdateState.Downloading, "0.2.1"), ("11e", Twp.Core.Update.UpdateState.Ready, "0.2.1"),
                    ("11f", Twp.Core.Update.UpdateState.Error, null), ("11g", Twp.Core.Update.UpdateState.Off, null),
                    ("11g-test", Twp.Core.Update.UpdateState.Test, null),
                })
                {
                    a.ShowUpdate(new Twp.Core.Update.UpdateStatus(state, version));
                    Check(a, id);
                }
                a.ShowNotices(true); Check(a, "8b");
                a.Close();
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
        }
        finally { dir.Delete(true); }
        Assert.True(issues.Count == 0, $"{issues.Count} layout issue(s):\n" + string.Join("\n", issues));
    }
}

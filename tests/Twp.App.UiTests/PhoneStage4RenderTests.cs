using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.UiTests;

/// <summary>
/// Stage 4: renders of the pages that need pictures in the cache (a channel's page with marks and ticks, albums, the
/// add / remove cards, one and ten channels), through the layout checks, uk/en × light/dark, 360 and 412 dp.
/// </summary>
public class PhoneStage4RenderTests
{
    [Theory]
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheChannelPagesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-s4r");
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
                    GalleryTelegram.MakeImage();
                    NextPreview.SizedMaker = (p, side) => Task.FromResult(NextPreview.Decode(p, side));
                    var app = Fakes.Controller(dir.FullName);
                    var tg = new GalleryTelegram();
                    tg.Channels["vizualhub"] = new() { Count = 30, Title = "Візуальний хаб" };
                    tg.Channels["mountains"] = new() { Count = 6, Title = "Гори · шпалери" };
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "mountains"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
                    app.Engine.SetSource(tg);
                    Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync && app.Engine.Current is not null, 30);
                    var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, width, height, controller: app);
                    var prefix = $"phone-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    RadioButton Seg(Control root, string grid, int i) =>
                        root.FindControl<Avalonia.Controls.Primitives.UniformGrid>(grid)!.Children.OfType<RadioButton>().ElementAt(i);

                    ui.ShowHome();
                    // 21a, 21g: "Newest" with the marks; N 10 → 20 marks 20 and, once applied and synced, 20 are in the mix.
                    ui.ShowChannel("vizualhub");
                    var page = ui.Channel!;
                    Wait.Until(() => page.Taken is not null, 10);
                    Check("21a");
                    page.FindControl<NumericUpDown>("ChannelCount")!.Value = 20;
                    Wait.Until(() => page.Taken?.Count == 20, 10);
                    Wait.Until(() => app.Engine.CountsByChannel().GetValueOrDefault("vizualhub") == 20, 20); // Д8д: the applied value
                    Ui.Pump();
                    Check("21g");
                    // 21c (rc.10, 26h): "Selected" with no tick is allowed — the info line, the channel gives 0.
                    // 22a: part of an album ticked.
                    Seg(page, "ChannelModes", 1).IsChecked = true;
                    Wait.Until(() => page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.pickedZero") && t.IsVisible), 10);
                    Wait.Until(() => !page.ApplyPending, 10);
                    Check("21c");
                    app.Engine.SetPicked(GalleryTelegram.Img("vizualhub", 30), true);
                    app.Engine.SetPicked(GalleryTelegram.Img("vizualhub", 27), true);
                    page.Gallery.RefreshMarks();
                    Check("22a");
                    // 22b: the album opened; 22c: "Each".
                    page.Gallery.OpenAlbum([GalleryTelegram.Img("vizualhub", 27), GalleryTelegram.Img("vizualhub", 28)]);
                    Check("22b");
                    page.Gallery.CloseAlbum();
                    Seg(page, "AlbumModes", 1).IsChecked = true;
                    Check("22c");
                    Seg(page, "AlbumModes", 0).IsChecked = true;
                    // 21d / 21e: "By word" with a word that is there, and one that is not; 26j: no words at all.
                    Seg(page, "ChannelModes", 2).IsChecked = true;
                    page.FindControl<TextBox>("ChannelWords")!.Text = "";
                    Thread.Sleep(400);
                    Check("26j");
                    page.FindControl<TextBox>("ChannelWords")!.Text = "ліс";
                    Thread.Sleep(400);
                    Wait.Until(() => !page.ApplyPending && app.Engine.CountsByChannel().GetValueOrDefault("vizualhub") == page.Taken?.Count, 20);
                    Ui.Pump();
                    Check("21d");
                    page.FindControl<TextBox>("ChannelWords")!.Text = "zzzz";
                    Thread.Sleep(400);
                    Check("21e");
                    // rc.10: "Back" goes at once (21f is gone), the words waiting for their pause are applied.
                    ui.Shell.GoBack(); Ui.Pump();
                    Assert.False(ui.Shell.ModalOpen);
                    // 20c–20e: adding — checking, not found, a bad name.
                    ui.ShowAddChannel();
                    var sheet = ui.Shell.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AddChannelSheet");
                    var box = sheet.GetVisualDescendants().OfType<TextBox>().First();
                    box.Text = "no such name"; Ui.Pump();
                    sheet.GetVisualDescendants().OfType<Button>().First(b => b.Name == "AddChannelOk").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check("20e");
                    box.Text = "missing_pics"; Ui.Pump();
                    sheet.GetVisualDescendants().OfType<Button>().First(b => b.Name == "AddChannelOk").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Wait.Until(() => sheet.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "AddChannelErr" && t.IsVisible), 20);
                    Check("20d");
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null;
                    // 20f: removing asks.
                    ui.Home!.Update(); Ui.Pump();
                    // rc.12 (Д9б): from the channel's page.
                    ui.ShowChannel("mountains"); Ui.Pump();
                    ui.Channel!.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ChannelDelete").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check("20f");
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null;
                    ui.Shell.GoBack(); Ui.Pump();
                    // 20g: one channel (its trash off, the note under the list); 20h: ten (no "Add").
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub" }));
                    ui.Home!.Update(); ui.Home.Scroller.Offset = new Vector(0, 2000); Check("20g");
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. Enumerable.Range(1, 10).Select(i => $"channel{i:00}x")], Channel = "channel01x" }));
                    ui.Home!.Update(); ui.Home.Scroller.Offset = new Vector(0, 4000); Check("20h");
                    // rc.10: the general settings apply a change at once; "Back" asks nothing (23c is gone).
                    ui.ShowSettings(); Ui.Pump();
                    // 23a / 23b: the general settings, top and bottom (segments' and number boxes' corners, rc.10 п.14).
                    ui.Settings!.FindControl<Button>("LogoutButton")!.IsVisible = true;            // as signed in (23b's card)
                    ui.Settings!.FindControl<Border>("LogoutSeparator")!.IsVisible = true;
                    Check("23a");
                    foreach (var sv in ui.Settings!.GetVisualDescendants().OfType<ScrollViewer>()) sv.Offset = new Vector(0, 600);
                    Check("23b");
                    foreach (var sv in ui.Settings!.GetVisualDescendants().OfType<ScrollViewer>()) sv.Offset = default;
                    ui.Settings!.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Targets")!.Children.OfType<RadioButton>().First().IsChecked = true;
                    Wait.Until(() => app.Engine.Settings.Target == Twp.Core.Abstractions.WallpaperScreen.Home, 10);
                    ui.Shell.GoBack(); Ui.Pump();
                    Assert.False(ui.Shell.ModalOpen);
                    Assert.Null(ui.Settings);
                    win.Close();
                    var stop = app.DisposeAsync().AsTask();
                    Wait.Until(() => stop.IsCompleted, 10);
                }
                finally
                {
                    T.DeviceKey = "app.device";
                    NextPreview.SizedMaker = (p, side) => Task.Run(() => NextPreview.Decode(p, side));
                    GalleryView.SharedFilter = GalleryFilter.None;
                }
            });
        }
        finally
        {
            TwpSettings.PlatformOrientation = orient;
            TwpSettings.PlatformMinInterval = min;
            for (var i = 0; i < 5; i++) { try { dir.Delete(true); break; } catch (IOException) { Thread.Sleep(100); } }
        }
        Assert.True(issues.Count == 0, $"{issues.Count} layout issue(s):\n" + string.Join("\n", issues.Take(60)));
    }

    [Theory] // rc.10 (Д8, group 26): the new states through the layout checks, uk/en × light/dark, 360 and 412 (and 640 high)
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheRc10StatesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-r10");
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
                    GalleryTelegram.MakeImage();
                    NextPreview.SizedMaker = (p, side) => Task.FromResult(NextPreview.Decode(p, side));
                    var app = Fakes.Controller(dir.FullName);
                    var tg = new GalleryTelegram();
                    tg.Channels["vizualhub"] = new() { Count = 30, Title = "Візуальний хаб" };
                    tg.Channels["mountains"] = new() { Count = 6, Title = "Гори · шпалери" };
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "mountains"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
                    app.Engine.SetSource(tg);
                    Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync && app.Engine.Current is not null, 30);
                    var prefix = $"phone-{lang}-{theme}-{width}-";
                    void CheckIn(Window w, string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(w, prefix + id);
                        issues.AddRange(LayoutChecks.Run(w).Concat(PhoneStateTests.UnderSystemBars(w, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }

                    // 26a-640 / -640b / -640c: a short screen — the scene gets smaller (one row of the list in sight).
                    if (width == 360)
                    {
                        var (_, ui640, win640) = PhoneStateTests.Phone(dir.FullName, 360, 640, controller: app);
                        ui640.ShowHome(); ui640.Home!.Update();
                        CheckIn(win640, "26a-640");
                        ui640.Home.StatusForTests = app.Engine.Status with { State = Twp.Core.Engine.EngineState.Offline };
                        ui640.Home.Update(); CheckIn(win640, "26a-640b");
                        ui640.Home.BannerForTests = "0.2.1";
                        ui640.Home.StatusForTests = app.Engine.Status with { State = Twp.Core.Engine.EngineState.Login };
                        ui640.Home.Update(); CheckIn(win640, "26a-640c");
                        ui640.Home.StatusForTests = null; ui640.Home.BannerForTests = null;
                        win640.Close();
                    }

                    var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, width, height, controller: app);
                    void Check(string id) => CheckIn(win, id);
                    ui.ShowHome(); ui.Home!.Update();
                    var home = ui.Home!;
                    // 26b: half way through a swipe to the left; 26c: the eye-off focused; 26e: "Setting…".
                    // 26b: the pictures slide out of their places on purpose — saved, not put through the layout checks.
                    home.SwipeForRenders(-60); for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); } Ui.Save(win, prefix + "26b");
                    home.SwipeForRenders(0);
                    home.FindControl<Button>("HideButton")!.Focus(Avalonia.Input.NavigationMethod.Tab); Check("26c");
                    home.SettingForRenders(true); Check("26e");
                    home.SettingForRenders(false);
                    // 26f: "Don't show again?"
                    home.FindControl<Button>("HideButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Check("26f");
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null;
                    // 26l: one channel gives 0 ("Selected" with no tick); 26k: all of them.
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings.WithSource("mountains", new ChannelSource { Mode = SourceMode.Posts })));
                    Wait.Until(() => app.Engine.SyncTask.IsCompleted, 20);
                    home.Update(); home.Scroller.Offset = new Vector(0, 2000); Check("26l");
                    home.Scroller.Offset = default;

                    // A channel's page: its tour (26m–26p), the words' hints (26t), "Clear all?" (26i).
                    ui.ShowChannel("vizualhub");
                    var page = ui.Channel!;
                    Wait.Until(() => page.Taken is not null, 10);
                    for (var step = 0; step < PhoneUi.ChannelTourSteps; step++)
                    {
                        ui.ShowChannelTour(page, step);
                        Check($"26{(char)('m' + step)}");
                    }
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null;
                    page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(2).IsChecked = true;
                    var box = page.FindControl<TextBox>("ChannelWords")!;
                    box.Text = ""; box.Focus(); Ui.Pump();
                    win.KeyTextInput("о"); win.KeyTextInput("с");
                    Wait.Until(() => page.HintsForTests.Count > 0, 10);
                    Check("26t");
                    page.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true;
                    for (var id = 1; id <= 12; id++) app.Engine.SetPicked(GalleryTelegram.Img("vizualhub", id), true);
                    Wait.Until(() => !page.ApplyPending, 10);
                    page.Gallery.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SelNone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check("26i");
                    page.Gallery.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "ConfirmOk")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ui.Shell.GoBack(); Ui.Pump();
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings.WithSource("vizualhub", new ChannelSource { Mode = SourceMode.Posts })));
                    Wait.Until(() => app.Engine.SyncTask.IsCompleted, 20);
                    home.Update(); Check("26k");

                    // 26q / 26r: "Diagnostics" shown, the log saved.
                    ui.ShowSettings(); Ui.Pump();
                    for (var i = 0; i < 5; i++) ui.Shell.Top!.TitleTapped!();
                    Check("26q");
                    ui.LogTargetForTests = () => Task.FromResult<Stream?>(new MemoryStream());
                    ui.Settings!.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SaveLog").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Wait.Until(() => ui.Shell.ToastForTests == T.Get("set.logSaved"), 10);
                    Check("26r");
                    win.Close();
                    var stop = app.DisposeAsync().AsTask();
                    Wait.Until(() => stop.IsCompleted, 10);
                }
                finally
                {
                    T.DeviceKey = "app.device";
                    NextPreview.SizedMaker = (p, side) => Task.Run(() => NextPreview.Decode(p, side));
                    GalleryView.SharedFilter = GalleryFilter.None;
                }
            });
        }
        finally
        {
            TwpSettings.PlatformOrientation = orient;
            TwpSettings.PlatformMinInterval = min;
            for (var i = 0; i < 5; i++) { try { dir.Delete(true); break; } catch (IOException) { Thread.Sleep(100); } }
        }
        Assert.True(issues.Count == 0, $"{issues.Count} layout issue(s):\n" + string.Join("\n", issues.Take(60)));
    }

    [Theory] // rc.12 (Д9, group 27): the new states through the layout checks, uk/en × light/dark, 360 and 412
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheRc12StatesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-r12");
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
                    GalleryTelegram.MakeImage();
                    NextPreview.SizedMaker = (p, side) => Task.FromResult(NextPreview.Decode(p, side));
                    var app = Fakes.Controller(dir.FullName);
                    var tg = new GalleryTelegram();
                    tg.Channels["vizualhub"] = new() { Count = 30, Title = "Візуальний хаб" };
                    tg.Channels["mountains"] = new() { Count = 6, Title = "Гори · шпалери" };
                    tg.Channels["plainpics"] = new() { Count = 8, NoCaptions = true };
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "mountains", "plainpics", "gonechannel"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
                    app.Engine.SetSource(tg);
                    Wait.Until(() => app.Engine.SyncTask.IsCompleted && app.Engine.Status.State != Twp.Core.Engine.EngineState.Sync && app.Engine.Current is not null, 30);
                    var prefix = $"phone-{lang}-{theme}-{width}-";
                    var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, width, height, controller: app);
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    RadioButton ModeSeg(ChannelPageView p, int n) => p.FindControl<Avalonia.Controls.Primitives.UniformGrid>("ChannelModes")!.Children.OfType<RadioButton>().ElementAt(n);
                    void Settle(ChannelPageView p) { Wait.Until(() => !p.ApplyPending, 10); Wait.Until(() => app.Engine.SyncTask.IsCompleted, 20); for (var i = 0; i < 20; i++) { Ui.Pump(); Thread.Sleep(15); } }

                    // 27d: the rows with a chevron (one channel not found at the end of the list).
                    ui.ShowHome(); ui.Home!.Update();
                    var home = ui.Home!;
                    home.Scroller.Offset = new Vector(0, 2000); Check("27d");
                    home.Scroller.Offset = default;

                    // 27a: a channel's numbers with "· 4 hidden" and "Remove".
                    foreach (var id in new[] { 3, 4, 8, 9 }) _ = app.Engine.HideAsync(GalleryTelegram.Img("vizualhub", id).Key);
                    Wait.Until(() => app.Engine.HiddenCountIn("vizualhub") == 4, 10);
                    ui.ShowChannel("vizualhub");
                    var page = ui.Channel!;
                    Wait.Until(() => page.Taken is not null, 10);
                    Check("27a");
                    // 27b: "Selected" — 12 ticked, some not downloaded yet.
                    for (var id = 10; id <= 21; id++) app.Engine.SetPicked(GalleryTelegram.Img("vizualhub", id), true);
                    ModeSeg(page, 1).IsChecked = true; Settle(page);
                    Check("27b");
                    // 27n: the ⋮ menu (its note wraps).
                    (page.Gallery.PhoneActions as Button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check("27n");
                    page.Gallery.CloseMenuForTests(); Ui.Pump();
                    // 27h: the channel turned off.
                    page.GetVisualDescendants().OfType<ToggleSwitch>().First(t => t.Name == "ChannelOn").IsChecked = false; Settle(page);
                    Check("27h");
                    page.GetVisualDescendants().OfType<ToggleSwitch>().First(t => t.Name == "ChannelOn").IsChecked = true; Settle(page);
                    // 27g / 27k / 27l: "By word" — "#" only, matches, nothing found; the pills without the focus.
                    ModeSeg(page, 2).IsChecked = true;
                    var box = page.FindControl<TextBox>("ChannelWords")!;
                    box.Text = "#"; Settle(page);
                    Wait.Until(() => page.HintsForTests.Count > 0, 10);
                    Check("27g");
                    box.Text = "ліс"; Settle(page); Wait.Until(() => page.Taken is { Count: > 0 }, 10);
                    Check("27k");
                    box.Text = "жирафа"; Settle(page);
                    // QA: the number under the bar follows (0), not the previous word's count.
                    Wait.Until(() => app.Engine.CountsByChannel().GetValueOrDefault("vizualhub") == 0, 20);
                    Wait.Until(() => page.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ChannelSub").Inlines!.OfType<Avalonia.Controls.Documents.Run>().First().Text == T.Get("ch.count", ("n", 0)), 10);
                    Check("27l");
                    // 27c: "Newest" taking more than is downloaded yet — "Taking M, K not downloaded yet" over the grid.
                    tg.HoldOriginals = new TaskCompletionSource();
                    ModeSeg(page, 0).IsChecked = true;
                    page.FindControl<NumericUpDown>("ChannelCount")!.Value = 30;
                    Wait.Until(() => !page.ApplyPending, 10);
                    Wait.Until(() => page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "ChannelTaken" && t.IsEffectivelyVisible && t.Text?.Length > 0), 20);
                    // QA 27c: "K not downloaded" = what it takes − what is in the mix, also after the mix grows.
                    Wait.Until(() => page.Taken is { } tk && page.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ChannelTaken").Text
                        == T.Get("chp.takenPending", ("m", tk.Count), ("n", tk.Count - app.Engine.CountsByChannel().GetValueOrDefault("vizualhub"))), 10);
                    Check("27c");
                    tg.HoldOriginals.TrySetResult(); tg.HoldOriginals = null;
                    Settle(page);
                    ui.Shell.GoBack(); Ui.Pump();

                    // 27m: a channel without captions.
                    ui.ShowChannel("plainpics");
                    var plain = ui.Channel!;
                    ModeSeg(plain, 2).IsChecked = true; Settle(plain);
                    Check("27m");
                    ui.Shell.GoBack(); Ui.Pump();

                    // 27f: a channel not found — its page opens: the numbers, "Remove", the banner.
                    ui.ShowChannel("gonechannel"); Ui.Pump();
                    Check("27f");
                    // 20f from the page: "Remove @gonechannel?"
                    ui.Channel!.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ChannelDelete").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check("27e2");
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null;
                    ui.Shell.GoBack(); Ui.Pump();

                    // 27i / 27j: a channel off on the home page; all of them off.
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings.WithSource("mountains", new ChannelSource { Off = true })));
                    Wait.Until(() => app.Engine.SyncTask.IsCompleted, 20);
                    home.Update(); home.Scroller.Offset = new Vector(0, 2000); Check("27i");
                    home.Scroller.Offset = default;
                    var off = app.Engine.Settings;
                    foreach (var c in off.AllChannels) off = off.WithSource(c, (off.SourceOf(c) ?? new ChannelSource()) with { Off = true });
                    Assert.Empty(app.Engine.ApplySettings(off));
                    Wait.Until(() => app.Engine.SyncTask.IsCompleted, 20);
                    home.Update(); Check("27j");

                    // 27e: the only channel — "Remove" off with the reason.
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub", Sources = null }));
                    Wait.Until(() => app.Engine.SyncTask.IsCompleted, 20);
                    ui.ShowChannel("vizualhub"); Wait.Until(() => ui.Channel!.Taken is not null, 10);
                    Check("27e");
                    ui.Shell.GoBack(); Ui.Pump();

                    // 27p / 27p2: "How to fit" in the settings; 27r2: the current one in "Fit".
                    ui.ShowSettings(); Ui.Pump();
                    Check("27p");
                    ui.Settings!.FindControl<Avalonia.Controls.Primitives.UniformGrid>("FitPs")!.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true;
                    Wait.Until(() => app.Engine.Settings.Fit == WallpaperFit.Fit, 10);
                    Check("27p2");
                    ui.Shell.GoBack(); Ui.Pump();
                    home.Update(); Check("27r2");
                    // 27r / 27r3: the current one in "Fill" and "Stretch".
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Fit = WallpaperFit.Fill }));
                    home.Update(); Check("27r");
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Fit = WallpaperFit.Stretch }));
                    home.Update(); Check("27r3");
                    win.Close();
                    var stop = app.DisposeAsync().AsTask();
                    Wait.Until(() => stop.IsCompleted, 10);
                }
                finally
                {
                    T.DeviceKey = "app.device";
                    NextPreview.SizedMaker = (p, side) => Task.Run(() => NextPreview.Decode(p, side));
                    GalleryView.SharedFilter = GalleryFilter.None;
                }
            });
        }
        finally
        {
            TwpSettings.PlatformOrientation = orient;
            TwpSettings.PlatformMinInterval = min;
            for (var i = 0; i < 5; i++) { try { dir.Delete(true); break; } catch (IOException) { Thread.Sleep(100); } }
        }
        Assert.True(issues.Count == 0, $"{issues.Count} layout issue(s):\n" + string.Join("\n", issues.Take(60)));
    }
}

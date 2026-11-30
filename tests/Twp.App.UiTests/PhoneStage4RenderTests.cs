using Avalonia;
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
                    // 21a, 21g: "Newest" with the marks; N 10 → 20 marks 20 while 10 are in the mix.
                    ui.ShowChannel("vizualhub");
                    var page = ui.Channel!;
                    Wait.Until(() => page.Taken is not null, 10);
                    Check("21a");
                    page.FindControl<NumericUpDown>("ChannelCount")!.Value = 20;
                    Wait.Until(() => page.Taken!.Count == 20, 10);
                    Check("21g");
                    // 21b / 21c: "Selected" with ticks; without one, Save says so. 22a: part of an album ticked.
                    Seg(page, "ChannelModes", 1).IsChecked = true;
                    Check("21c-empty");
                    page.FindControl<Button>("ChannelSave")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Wait.Until(() => page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.pickedNone") && t.IsVisible), 10);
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
                    // 21d / 21e: "By word" with a word that is there, and one that is not.
                    Seg(page, "ChannelModes", 2).IsChecked = true;
                    page.FindControl<TextBox>("ChannelWords")!.Text = "ліс";
                    Thread.Sleep(400);
                    Check("21d");
                    page.FindControl<TextBox>("ChannelWords")!.Text = "zzzz";
                    Thread.Sleep(400);
                    Check("21e");
                    // 21f: "Back" with changes asks.
                    ui.Shell.GoBack();
                    Check("21f");
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null;
                    ui.Shell.Close(ui.Shell.Top!);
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
                    ui.Home!.GetVisualDescendants().OfType<Button>().First(b => b.Name == "Remove_mountains").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check("20f");
                    ui.Shell.CloseModal(); ui.Shell.ModalBack = null;
                    // 20g: one channel (its trash off, the note under the list); 20h: ten (no "Add").
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"], Channel = "vizualhub" }));
                    ui.Home!.Update(); ui.Home.Scroller.Offset = new Vector(0, 2000); Check("20g");
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. Enumerable.Range(1, 10).Select(i => $"channel{i:00}x")], Channel = "channel01x" }));
                    ui.Home!.Update(); ui.Home.Scroller.Offset = new Vector(0, 4000); Check("20h");
                    // 23c: the general settings, "Back" with a change asks.
                    ui.ShowSettings(); Ui.Pump();
                    ui.Settings!.FindControl<Avalonia.Controls.Primitives.UniformGrid>("Targets")!.Children.OfType<RadioButton>().First().IsChecked = true;
                    ui.Shell.GoBack();
                    Check("23c");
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

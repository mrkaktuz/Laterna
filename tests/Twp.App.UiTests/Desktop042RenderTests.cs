using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// Windows 0.4.2: the new states — tiles on their blurred previews, compressed photos (the mark, Laterna's note, the
/// menu's switch, the view's chip), the empty states, «M з N» — uk/en, light/dark, the smallest window, 1280×688 and
/// 1920×1032; layout checks and frames.
/// </summary>
public class Desktop042RenderTests
{
    public static IEnumerable<object[]> Variants() =>
        from lang in new[] { "uk", "en" }
        from theme in new[] { "light", "dark" }
        from size in new[] { (720, 560), (1280, 688), (1920, 1032) }
        select new object[] { lang, theme, size.Item1, size.Item2 };

    [Theory]
    [MemberData(nameof(Variants))]
    public void TheNewStatesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-r042");
        var orient = TwpSettings.PlatformOrientation;
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    var (app, ui, win) = DesktopW2RenderTests.Desktop(dir.FullName, width, height);
                    var prefix = $"r042-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    var tg = DesktopW2RenderTests.Source!;
                    tg.HoldOriginals = new TaskCompletionSource(); // the previews' frame: nothing downloaded ahead yet
                    tg.Channels["esthetic_foryou"] = new() { Count = 30, Photos = [.. Enumerable.Range(1, 30)], AllLandscape = true, TinyPreviews = true };
                    tg.Channels["nothing_here"] = new() { Count = 0 };
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. app.Engine.Settings.AllChannels, "esthetic_foryou", "nothing_here"] }));
                    Wait.Until(() => { Settle(); return app.Engine.PhotosOf("esthetic_foryou").Checked; }, 20);

                    // Tiles on their blurred previews, then a channel of photos taken by Laterna.
                    tg.HoldThumbs = new TaskCompletionSource();
                    ui.ShowChannel("esthetic_foryou");
                    var page = ui.ChannelMix!;
                    Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
                    Check("previews");
                    tg.HoldThumbs.SetResult();
                    tg.HoldOriginals.SetResult();
                    Wait.Until(() => { Settle(); return page.Gallery.LiveTiles.Where(t => t.Image is not null).All(t => t.HasBitmap); }, 20);
                    Wait.For(300);
                    Check("photos");
                    // The view of a photo: the chip after the source line.
                    ui.ShowMixViewer(null, page.Gallery.ShownImages, 0, "esthetic_foryou");
                    Settle();
                    Check("photo-view");
                    ui.Shell.GoBack();
                    Settle();
                    // The photos off: the empty state's offer.
                    app.Engine.ChoosePhotos("esthetic_foryou", false);
                    Wait.Until(() => { Settle(); return page.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "PhotosOn" && b.IsEffectivelyVisible); }, 20);
                    Check("photos-offer");
                    ui.Shell.GoBack();
                    Settle();
                    // No pictures at all.
                    ui.ShowChannel("nothing_here");
                    Wait.Until(() => { Settle(); return ui.ChannelMix!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.noPicsT", ("channel", "nothing_here"))); }, 20);
                    Check("no-pictures");
                    ui.Shell.GoBack();
                    Settle();
                    // «M з N» at the end under a filter.
                    ui.ShowChannel("vizualhub");
                    var viz = ui.ChannelMix!.Gallery;
                    Wait.Until(() => { Settle(); viz.ScrollToEnd(); return viz.LoadedCount > 0; }, 20);
                    viz.SetOrientation(ImageOrientation.Portrait);
                    Settle();
                    viz.ScrollToEnd();
                    Check("m-of-n");
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
            Assert.True(issues.Count == 0, string.Join("\n", issues));
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }
}

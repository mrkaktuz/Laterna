using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// 0.4.2 on the phone: the new states — tiles and album cards on their blurred previews, a channel of compressed photos
/// (Laterna's note, the mark, the ⋮ menu's switch, the view's chip), the photos' offer, no pictures — uk/en, light/dark,
/// 360 and 412; layout checks, nothing under the system bars, and frames.
/// </summary>
public class Phone042RenderTests
{
    [Theory]
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheNewStatesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-p042");
        var orient = TwpSettings.PlatformOrientation;
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    T.DeviceKey = "app.deviceAndroid";
                    GalleryTelegram.MakeImage();
                    var app = Fakes.Controller(dir.FullName, screens: true);
                    var tg = new GalleryTelegram { HoldOriginals = new TaskCompletionSource() }; // the previews' frames: nothing downloaded ahead
                    tg.Channels["vizualhub"] = new() { Count = 30, TinyPreviews = true };
                    tg.Channels["esthetic_foryou"] = new() { Count = 30, Photos = [.. Enumerable.Range(1, 30)], TinyPreviews = true };
                    tg.Channels["nothing_here"] = new() { Count = 0 };
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with
                    {
                        Channels = ["vizualhub", "esthetic_foryou", "nothing_here"], Channel = "vizualhub",
                        LatestOrientation = ImageOrientation.All,
                    }));
                    app.Engine.SetSource(tg);
                    var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, width, height, controller: app);
                    ui.ShowHome();
                    var prefix = $"p042-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    Wait.Until(() => { Settle(); return app.Engine.PhotosOf("esthetic_foryou").Checked; }, 20);

                    // Tiles and album cards on their blurred previews.
                    tg.HoldThumbs = new TaskCompletionSource();
                    ui.ShowChannel("vizualhub");
                    var viz = ui.ChannelMix!;
                    Wait.Until(() => { Settle(); return viz.Gallery.LoadedCount > 0 && viz.Gallery.LiveTiles.Any(t => t.PreviewShown); }, 20);
                    viz.Gallery.SetOrientation(ImageOrientation.All);                       // the albums too
                    Wait.Until(() => { Settle(); return viz.Gallery.LiveAlbumPreviews.Count > 0; }, 20);
                    Assert.All(viz.Gallery.LiveAlbumPreviews, a => Assert.Equal(a.Cards, a.Previews));
                    Check("previews");
                    tg.HoldThumbs.SetResult();
                    ui.Shell.GoBack();
                    Settle();

                    // A channel of photos taken by Laterna: its note, the marks; the ⋮ menu with the switch; a photo's view.
                    ui.ShowChannel("esthetic_foryou");
                    var page = ui.ChannelMix!;
                    Wait.Until(() => { Settle(); return page.Gallery.LiveTiles.Where(t => t.Image is not null).Any(t => t.HasBitmap); }, 20);
                    Wait.For(300);
                    Check("photos");
                    Click(Find<Button>(ui.Shell, "ChannelMenu"));
                    Check("photos-menu");
                    ui.CloseMenuForTests();
                    Settle();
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
                    tg.HoldOriginals.SetResult();
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
        }
        finally
        {
            for (var i = 0; i < 5; i++)
            {
                try { dir.Delete(true); break; }
                catch (IOException) { Thread.Sleep(100); }
            }
        }
        Assert.True(issues.Count == 0, string.Join("\n", issues.Distinct().Take(60)));
    }
}

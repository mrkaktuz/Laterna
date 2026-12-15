using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows 0.4.1: «Спосіб установки» — 5 ways, a preview, applied on «Готово» (Cancel keeps the old way).</summary>
public class DesktopFitTests
{
    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-fit");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var orient = TwpSettings.PlatformOrientation;
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try { Localization.Apply(UiLanguage.En); body(dir.FullName); }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }

    [Fact]
    public void FiveWaysAPreviewAndTheWayGoesOnDone() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        var (_, mine) = app.Host.Mixes!.Create("Mine", null, auto: false);
        ui.ShowMix(mine!.Id);
        Settle();
        Click(Find<Button>(ui.MixPage!, "FitRow"));
        Settle();
        var sheet = ui.SheetForTests!;
        Assert.Equal(["MixFit_fill", "MixFit_fit", "MixFit_stretch", "MixFit_tile", "MixFit_center"],
            sheet.GetVisualDescendants().OfType<RadioButton>().Select(r => r.Name));
        var preview = sheet.GetVisualDescendants().OfType<FitPreview>().Single();
        Assert.Equal("Diagram: the mix has no pictures yet", Find<TextBlock>(sheet, "FitCaption").Text); // an empty mix: the diagram
        Assert.Equal(224, preview.FrameForTests.Width);                                 // a window lower than 720
        Assert.Equal(126, preview.FrameForTests.Height);                                // 16:9 by default
        var fill = Assert.Single(preview.PiecesForTests);
        Assert.True(fill.Width >= 224 && fill.Height >= 126);                           // Fill covers the frame
        Find<RadioButton>(sheet, "MixFit_center").IsChecked = true;
        Settle();
        var center = Assert.Single(preview.PiecesForTests);
        Assert.Equal(112, center.X + center.Width / 2, 1);                              // in the middle, its real size
        Assert.True(center.Height < 126);
        Assert.Equal(WallpaperFit.Fill, app.Host.Mixes.Find(mine.Id)!.Fit);           // not yet: on «Готово»
        Find<RadioButton>(sheet, "MixFit_tile").IsChecked = true;
        Settle();
        Ui.Save(win, "w9c-fit-tile");
        Assert.True(preview.PiecesForTests.Count > 1);                                 // tiles from the top left
        Assert.Equal(0, preview.PiecesForTests[0].X);
        Assert.Equal(0, preview.PiecesForTests[0].Y);
        Assert.Equal("Preview: Tile", Avalonia.Automation.AutomationProperties.GetName(preview));
        Click(Find<Button>(sheet, "FitDone"));
        Settle();
        Assert.False(ui.Shell.ModalOpen);
        Assert.Equal(WallpaperFit.Tile, app.Host.Mixes.Find(mine.Id)!.Fit);
        Stop(app, win);
    });

    [Fact]
    public void CancelAndEscKeepTheWay() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        var (_, mine) = app.Host.Mixes!.Create("Mine", null, auto: false);
        ui.ShowMix(mine!.Id);
        Settle();
        Click(Find<Button>(ui.MixPage!, "FitRow"));
        Settle();
        Find<RadioButton>(ui.SheetForTests!, "MixFit_stretch").IsChecked = true;
        Click(Find<Button>(ui.SheetForTests!, "FitCancel"));
        Settle();
        Assert.Equal(WallpaperFit.Fill, app.Host.Mixes.Find(mine.Id)!.Fit);
        Click(Find<Button>(ui.MixPage!, "FitRow"));
        Settle();
        Find<RadioButton>(ui.SheetForTests!, "MixFit_fit").IsChecked = true;
        ui.Shell.GoBack();                                                              // Esc
        Settle();
        Assert.Equal(WallpaperFit.Fill, app.Host.Mixes.Find(mine.Id)!.Fit);
        Assert.False(ui.Shell.ModalOpen);
        Stop(app, win);
    });

    [Fact]
    public void SetAsWallpaperHasThePreviewAndFiveWays() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        ui.ShowPut(GalleryTelegram.Img("vizualhub", 30), WallpaperFit.Fill, "help", null);
        Settle();
        var sheet = ui.SheetForTests!;
        Assert.Equal(5, sheet.GetVisualDescendants().OfType<RadioButton>().Count());
        var preview = sheet.GetVisualDescendants().OfType<FitPreview>().Single();
        Find<RadioButton>(sheet, "PutFit_fit").IsChecked = true;
        Settle();
        Ui.Save(win, "w9d-put-fit");
        Assert.Equal(WallpaperFit.Fit, preview.Fit);
        Assert.Null(sheet.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "FitCaption")); // no caption here
        Stop(app, win);
    });

    [Fact]
    public void ThePhoneKeepsThreeWaysAndAppliesAtOnce()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-fit-phone");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var (orient, min) = (TwpSettings.PlatformOrientation, TwpSettings.PlatformMinInterval);
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                TwpSettings.PlatformMinInterval = 15;
                try
                {
                    Localization.Apply(UiLanguage.En);
                    var (app, ui, win) = PhoneMixesTests.Started(dir.FullName);
                    ui.ShowMix("new");
                    Settle();
                    Click(Find<Button>(ui.MixPage!, "FitRow"));
                    Settle();
                    var sheet = ui.SheetForTests!;
                    Assert.Equal(3, sheet.GetVisualDescendants().OfType<RadioButton>().Count());
                    Assert.Empty(sheet.GetVisualDescendants().OfType<FitPreview>());
                    Find<RadioButton>(sheet, "MixFit_stretch").IsChecked = true;
                    Assert.Equal(WallpaperFit.Stretch, app.Host.Mixes!.Find("new")!.Fit);   // at once, as before
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; TwpSettings.PlatformMinInterval = min; }
            });
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }

    [Theory] // the frame takes what is left — Hs = H − 56 − 72 − 16, Ws = C − 32 − (C ≥ 840 ? 136 : 0); the strips from 840
    [InlineData(1120, 760)]
    [InlineData(1920, 1032)]
    [InlineData(720, 560)]
    public void TheViewersFrameTakesWhatIsLeft(int width, int height) => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, width, height);
        StartScreens(app, ui);
        var mix = app.Host.Mixes!.Find("new")!;
        ui.ShowMixViewer(mix, app.Host.Screens!.PicturesOf(mix), 0);
        Settle();
        var view = ui.MixView!;
        var c = view.Bounds.Width;
        var bar = Find<Border>(view, "ViewerBar");
        Assert.Equal(72, bar.Bounds.Height);
        Assert.Equal(view.Bounds.Height, bar.Bounds.Bottom, 1);                         // the bar at the bottom
        var frame = view.FrameForTests;
        var ratio = view.Current is { Width: > 0 and var w, Height: > 0 and var h } ? (double)w / h : 16.0 / 9;
        double ws = c - 32 - (c >= 840 ? 136 : 0), hs = view.Bounds.Height - 72 - 16;
        Assert.True(Math.Abs(frame.Width - Math.Floor(Math.Min(ws, hs * ratio))) <= 1, $"{frame} in {ws}×{hs}");
        Assert.Equal(c >= 840, view.SidesShownForTests);
        Assert.False(view.ArrowsShownForTests);                                         // only with the pointer over the scene
        view.PointerOverForTests(true);
        Assert.True(view.ArrowsShownForTests);
        Settle();
        Ui.Save(win, $"w9a-viewer-{width}x{height}");
        Stop(app, win);
    });

    [Theory] // кр. 40: the preview lays out the geometry the Windows side makes (WallpaperLayout), scaled; a switch is quick
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public void ThePreviewIsTheSameGeometryAsTheWallpaper(int mw, int mh) => OnDesktop(_ =>
    {
        var preview = new FitPreview((double)mw / mh, (mw, mh), small: false, path: null, size: (800, 600), lockOnly: false, WallpaperFit.Fill);
        var k = preview.FrameForTests.Width / mw;
        void Same(Twp.Core.Platform.PixelRect r, Avalonia.Rect p)
        {
            Assert.Equal(r.X * k, p.X, 1);
            Assert.Equal(r.Y * k, p.Y, 1);
            Assert.Equal(r.Width * k, p.Width, 1);
            Assert.Equal(r.Height * k, p.Height, 1);
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        preview.Fit = WallpaperFit.Center;
        Assert.True(watch.ElapsedMilliseconds < 300, $"{watch.ElapsedMilliseconds} ms");
        Same(Twp.Core.Platform.WallpaperLayout.CenterRect(800, 600, mw, mh), Assert.Single(preview.PiecesForTests));
        preview.Fit = WallpaperFit.Fit;
        Same(Twp.Core.Platform.WallpaperLayout.FitRect(800, 600, mw, mh), Assert.Single(preview.PiecesForTests));
        preview.Fit = WallpaperFit.Tile;
        var tiles = Twp.Core.Platform.WallpaperLayout.Tiles(800, 600, mw, mh).ToList();
        Assert.Equal(tiles.Count, preview.PiecesForTests.Count);
        for (var i = 0; i < tiles.Count; i++) Same(tiles[i], preview.PiecesForTests[i]);
        preview.Fit = WallpaperFit.Stretch;
        Same(Twp.Core.Platform.WallpaperLayout.StretchRect(mw, mh), Assert.Single(preview.PiecesForTests));
    });
}

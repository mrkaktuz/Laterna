using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows 0.4.0: a mix's pictures with a mouse and keys in the window.</summary>
public class DesktopW4Tests
{
    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-w4");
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

    [Fact] // Delete on a tile takes the picture out of the mix, «Скасувати» in the toast brings it back
    public void DeleteTakesAPictureOutAndUndoBringsItBack() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        ui.ShowMix("new");
        Settle();
        var screens = app.Host.Screens!;
        var mixes = app.Host.Mixes!;
        var before = screens.PicturesOf(mixes.Find("new")!).Count;
        Wait.Until(() => ui.MixPage!.GetVisualDescendants().OfType<Button>().Any(b => b.Name?.StartsWith("Tile_", StringComparison.Ordinal) == true), 20);
        var tile = ui.MixPage!.GetVisualDescendants().OfType<Button>().First(b => b.Name?.StartsWith("Tile_", StringComparison.Ordinal) == true);
        tile.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete, Source = tile });
        Settle();
        Assert.Equal(before - 1, screens.PicturesOf(mixes.Find("new")!).Count);
        Assert.Equal(T.Get("view.removed", ("name", mixes.Find("new")!.Name)), ui.Shell.ToastForTests);
        Click(ui.Shell.ToastActionForTests);
        Assert.Equal(before, screens.PicturesOf(mixes.Find("new")!).Count);
        Stop(app, win);
    });
}

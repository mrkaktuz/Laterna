using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows 0.4.0 (21.3 and 21.7): a channel's pictures with a mouse and keys in the window.</summary>
public class DesktopW3Tests
{
    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-w3");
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

    private static List<Button> Tiles(Control page)
    {
        Wait.Until(() => page.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("tile") && b.IsEnabled), 20);
        return [.. page.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tile") && b.IsEnabled)];
    }

    [Fact] // A click opens the view (a phone: the menu); ←/→ go through the pictures; Esc closes it
    public void AClickOpensTheViewAndKeysGoThrough() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        ui.ShowChannel("vizualhub");
        Settle();
        var tiles = Tiles(ui.ChannelMix!);
        Click(tiles[0]);
        Assert.NotNull(ui.MixView);
        Assert.Null(ui.PictureMenuForTests);                                         // no menu on a click
        var at = ui.MixView!.Index;
        win.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right, Source = win });
        Assert.Equal(at + 1, ui.MixView.Index);
        win.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Left, Source = win });
        Assert.Equal(at, ui.MixView.Index);
        win.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = win });
        Settle();
        Assert.IsNotType<MixViewer>(ui.Shell.Top?.Content);
        Stop(app, win);
    });

    [Fact] // Shift+click chooses a range; Esc ends choosing
    public void ShiftChoosesARangeAndEscEndsIt() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        ui.ShowChannel("vizualhub");
        Settle();
        var page = ui.ChannelMix!;
        Tiles(page);
        var shown = page.Gallery.ShownImages;
        page.Gallery.SelectRange(shown[1], shown[4]);
        Settle();
        Assert.True(page.Selecting);
        Assert.Equal(4, page.Gallery.Local!.Count);
        page.Gallery.SelectRange(shown[6], shown[5]);                               // either way round
        Assert.Equal(6, page.Gallery.Local!.Count);
        win.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = win });
        Settle();
        Assert.False(page.Selecting);
        Stop(app, win);
    });
}

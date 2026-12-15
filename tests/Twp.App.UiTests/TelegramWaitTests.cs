using Avalonia.Controls;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>0.4.1: Telegram's short waits and its own failures on a channel's page — a countdown and a quiet retry, not an error.</summary>
[Collection("TelegramWait")] // the account's wait is one for the process
public class TelegramWaitTests
{
    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-wait");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var orient = TwpSettings.PlatformOrientation;
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try { Localization.Apply(UiLanguage.En); TelegramWait.ResetForTests(); body(dir.FullName); }
                finally { TwpSettings.PlatformOrientation = orient; TelegramWait.ResetForTests(); }
            });
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }

    [Theory]
    [InlineData("mtproto:              → RpcError 420 FLOOD_WAIT_26            #EFAB", 26)]
    [InlineData("RpcError 420 FLOOD_WAIT_5", 5)]
    [InlineData("RpcError 500 RPC_CALL_FAIL", null)]
    [InlineData("FLOOD_WAIT_", null)]
    public void TheSecondsOfALibraryLine(string line, int? seconds) => Assert.Equal(seconds, TelegramWait.SecondsIn(line));

    [Fact]
    public void ATelegramFailureIsTriedAgainQuietly() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        var tg = DesktopW2RenderTests.Source!;
        tg.PageErrorOnce = new TelegramRequestException(500, "RPC_CALL_FAIL");
        ui.ShowChannel("vizualhub");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return gallery.LoadedCount > 0; }, 30);             // the pictures came by themselves
        Assert.False(Find<Border>(gallery, "ErrBanner").IsVisible);                      // no "Try again"
        Stop(app, win);
    });

    [Fact]
    public void AWaitTheLibrarySitsOutShowsAndAsksNothing() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688, count: 300);
        Settle();
        var tg = DesktopW2RenderTests.Source!;
        ui.ShowChannel("vizualhub");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return gallery.LoadedCount > 0; }, 30);
        TelegramWait.Notice(60);                                                          // FLOOD_WAIT_60 from the library
        Settle();
        Assert.True(Find<Border>(gallery, "WaitBanner").IsVisible);
        int asked;
        lock (tg.Pages) asked = tg.Pages.Count;
        for (var i = 0; i < 5; i++) { gallery.ScrollToEnd(); Settle(); }
        lock (tg.Pages) Assert.Equal(asked, tg.Pages.Count);                              // nothing asked while waiting
        Stop(app, win);
    });

    [Fact] // кр. 13–14: a FLOOD_WAIT on the first page — the countdown, nothing asked meanwhile, then the page by itself
    public void AWaitOnTheFirstPageEndsInThePageByItself() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        var tg = DesktopW2RenderTests.Source!;
        tg.PageErrorOnce = new FloodWaitException(3, new Exception("FLOOD_WAIT_3"));
        ui.ShowChannel("vizualhub");
        var gallery = ui.ChannelMix!.Gallery;
        Wait.Until(() => { Settle(); return tg.Pages.Count >= 1; }, 10);
        Settle();
        var asked = tg.Pages.Count;
        Assert.Equal(0, gallery.LoadedCount);
        Assert.False(Find<Border>(gallery, "ErrBanner").IsVisible);                    // not an error
        Wait.For(1500);
        Settle();
        Assert.Equal(asked, tg.Pages.Count);                                            // nothing before the wait ends
        Wait.Until(() => { Settle(); return gallery.LoadedCount > 0; }, 15);            // then the page, with no action
        Stop(app, win);
    });
}

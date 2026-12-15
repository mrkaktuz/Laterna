using Avalonia.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Platform;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows: the autostart switch of the settings page writes the Run entry at once (no "Save" on this page).</summary>
public class DesktopAutostartTests
{
    private sealed class FakeAutoStart : IAutoStart
    {
        public bool IsSupported => true;
        public bool IsEnabled { get; set; }
        public bool Refuse { get; set; }
        public List<bool> Calls { get; } = [];
        public void SetEnabled(bool enabled)
        {
            Calls.Add(enabled);
            if (Refuse) throw new UnauthorizedAccessException();
            IsEnabled = enabled;
        }
    }

    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-autostart");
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
    public void TheSwitchWritesTheEntryAtOnceAndOnlyOnce() => OnDesktop(dir =>
    {
        var auto = new FakeAutoStart();
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688, autoStart: auto);
        app.ShowSettings();
        Settle();
        var toggle = Find<ToggleSwitch>(ui.Settings!, "Autostart");
        Assert.False(toggle.IsChecked);
        toggle.IsChecked = true;
        Settle();
        Assert.Equal([true], auto.Calls);                                                // on: one write, no "Save"
        Assert.True(auto.IsEnabled);
        toggle.IsChecked = false;
        Settle();
        Assert.Equal([true, false], auto.Calls);                                         // off: the entry goes
        Assert.False(auto.IsEnabled);
        Stop(app, win);
    });

    [Fact]
    public void ARefusalPutsTheSwitchBack() => OnDesktop(dir =>
    {
        var auto = new FakeAutoStart { Refuse = true };
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688, autoStart: auto);
        app.ShowSettings();
        Settle();
        var toggle = Find<ToggleSwitch>(ui.Settings!, "Autostart");
        bool? applied = true;
        ui.Settings!.AutostartApplied += a => applied = a;
        toggle.IsChecked = true;
        Settle();
        Assert.False(toggle.IsChecked);                                                   // back to what Windows has
        Assert.Null(applied);                                                             // the page says it failed
        Assert.Single(auto.Calls);                                                        // no second try from the revert
        Stop(app, win);
    });

    [Theory] // the first line of the log says why the app started
    [InlineData(true, false, false, "autostart")]
    [InlineData(false, false, false, "manual")]
    [InlineData(false, true, false, "update restart")]
    [InlineData(true, true, false, "update restart")]
    [InlineData(false, false, true, "context menu")]
    public void TheStartReason(bool autostartArgument, bool afterUpdate, bool next, string reason) =>
        Assert.Equal(reason, StartReason.Of(autostartArgument, afterUpdate, next));

    private sealed class FakeMenu : IDesktopMenu
    {
        public bool IsEnabled { get; set; }
        public bool Refuse { get; set; }
        public string? Text { get; private set; }
        public void SetEnabled(bool enabled, string text)
        {
            if (Refuse) throw new UnauthorizedAccessException();
            IsEnabled = enabled;
            Text = text;
        }
    }

    [Fact] // 0.4.1: the desktop menu's item can be turned off (and stays off at the next start), on again; a refusal goes back
    public void TheDesktopMenuItemHasItsSwitch() => OnDesktop(dir =>
    {
        var menu = new FakeMenu { IsEnabled = true };
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688, desktopMenu: menu);
        app.ShowSettings();
        Settle();
        var toggle = Find<ToggleSwitch>(ui.Settings!, "DesktopMenuSwitch");
        Assert.True(toggle.IsChecked);
        toggle.IsChecked = false;
        Settle();
        Assert.False(menu.IsEnabled);
        Assert.True(File.Exists(app.DesktopMenuOffFile));
        app.RefreshDesktopMenu();                                                       // the next start: not put back
        Assert.False(menu.IsEnabled);
        toggle.IsChecked = true;
        Settle();
        Assert.True(menu.IsEnabled);
        Assert.Equal("Laterna: next wallpaper", menu.Text);
        menu.Refuse = true;
        toggle.IsChecked = false;
        Settle();
        Assert.True(toggle.IsChecked);                                                  // Windows said no: back
        Stop(app, win);
    });

    [Fact] // кр. 35: the switch's toast says what happened, in the page's words
    public void TheAutostartToastSaysWhatHappened() => OnDesktop(dir =>
    {
        var auto = new FakeAutoStart();
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688, autoStart: auto);
        app.ShowSettings();
        Settle();
        var toggle = Find<ToggleSwitch>(ui.Settings!, "Autostart");
        toggle.IsChecked = true;
        Settle();
        Assert.Equal(T.Get("win.autoOn"), ui.Shell.ToastForTests);
        toggle.IsChecked = false;
        Settle();
        Assert.Equal(T.Get("win.autoOff"), ui.Shell.ToastForTests);
        auto.Refuse = true;
        toggle.IsChecked = true;
        Settle();
        Assert.Equal(T.Get("win.autoFail"), ui.Shell.ToastForTests);
        Stop(app, win);
    });

    [Fact] // кр. 22: a channel's page opens with this device's orientation (Windows: landscape); not kept for the next page
    public void AChannelsPageStartsWithThisDevicesOrientation() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        ui.ShowChannel("vizualhub");
        Settle();
        Assert.Equal(ImageOrientation.Landscape, ui.ChannelMix!.Strip.Orientation);
        ui.ChannelMix.Gallery.SetOrientation(ImageOrientation.All);                   // a person's choice on this page
        ui.Shell.GoBack();
        Settle();
        ui.ShowChannel("vizualhub");
        Settle();
        Assert.Equal(ImageOrientation.Landscape, ui.ChannelMix!.Strip.Orientation);   // the next page starts anew
        Stop(app, win);
    });

    [Fact] // кр. 32: the lock screen card's link opens Windows' lock screen settings
    public void TheLockScreenLinkOpensItsSettings() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        Settle();
        var before = DesktopW2RenderTests.LockSettingsOpened;
        var link = Find<Button>(ui.ScreensTab!.LockCard, "CardLockMore");
        Assert.True(link.IsVisible);
        Click(link);
        Assert.Equal(before + 1, DesktopW2RenderTests.LockSettingsOpened);
        Stop(app, win);
    });
}

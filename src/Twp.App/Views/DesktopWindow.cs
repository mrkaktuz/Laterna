using Avalonia.Controls;
using Avalonia.Input;

namespace Twp.App.Views;

/// <summary>
/// Windows 0.4.0: the one window of the Windows app — the phone's pages (<see cref="PhoneUi"/>) in a
/// window with the tabs on a rail. Minimum 720×560 DIP. × and Alt+F4 hide it (the app lives in the tray); "Close" in the
/// tray quits. Keys: Esc / Alt+← / the mouse's "back" button — back (a menu, a dialog, the view, the
/// selection, the page, in that order — the shell's own "Back"); Ctrl+1/2/3 — the tabs; Ctrl+, — settings; F5 — refresh
/// the channels.
/// </summary>
internal sealed class DesktopWindow : Window
{
    private readonly AppController _app;
    private readonly PhoneUi _ui;

    public const double MinW = 720, MinH = 560;

    /// <summary>The rail's width (tests: the content's width is the window's minus it).</summary>
    internal const double RailForTests = PhoneShell.RailWidth;

    public DesktopWindow(AppController app, PhoneUi ui)
    {
        _app = app;
        _ui = ui;
        Name = "DesktopWindow";
        Title = T.Raw("app.name");
        MinWidth = MinW;
        MinHeight = MinH;
        Width = 1120;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Twp.App/Assets/app.ico"))); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Info($"Window icon not loaded ({ex.GetType().Name})."); }
        Content = ui.Shell;
        Closing += (_, e) =>
        {
            if (e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return; // "Close" in the tray shuts the app down
            e.Cancel = true; // the app lives in the tray
            Hide();
            ThumbMemory.Clear(); // 0.4.2: no bitmaps kept while it waits in the tray
        };
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsXButton1Pressed) { _ui.Shell.GoBack(); e.Handled = true; }
        };
    }

    /// <summary>Brings the window up (from the tray, a notification of the app, a second start).</summary>
    public void ShowUp()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        // Text boxes keep their own keys (Ctrl+1 is not a tab inside a field; Esc there still goes back).
        var inText = FocusManager?.GetFocusedElement() is TextBox;
        switch (e.Key)
        {
            case Key.Escape:
            case Key.Left when e.KeyModifiers == KeyModifiers.Alt:
                if (_ui.Shell.GoBack()) e.Handled = true;
                break;
            case Key.D1 or Key.NumPad1 when ctrl && !inText && _ui.Shell.TabsOn:
                _ui.Shell.SwitchTab(NavTab.Channels); e.Handled = true; break;
            case Key.D2 or Key.NumPad2 when ctrl && !inText && _ui.Shell.TabsOn:
                _ui.Shell.SwitchTab(NavTab.Wallpapers); e.Handled = true; break;
            case Key.D3 or Key.NumPad3 when ctrl && !inText && _ui.Shell.TabsOn:
                _ui.Shell.SwitchTab(NavTab.Mixes); e.Handled = true; break;
            // ←/→ in a mix's or a channel's view — the pictures beside (the swipe of a phone).
            case Key.Left or Key.Right when !inText && e.KeyModifiers == KeyModifiers.None && !_ui.Shell.ModalOpen && _ui.Shell.Top?.Content is MixViewer viewer:
                viewer.Go(e.Key == Key.Left ? -1 : 1); e.Handled = true; break;
            case Key.S when ctrl && !_ui.Shell.ModalOpen && _ui.Shell.Top?.Content is MixViewer saveIn:
                saveIn.SaveCurrent(); e.Handled = true; break;
            // Enter on a focused button presses it (keyboard only); F11 always opens the whole picture.
            case Key.Enter or Key.F11 when !inText && !_ui.Shell.ModalOpen && _ui.Shell.Top?.Content is MixViewer whole && (e.Key == Key.F11 || FocusManager?.GetFocusedElement() is not Button):
                whole.WholeCurrent(); e.Handled = true; break;
            case Key.Z when ctrl && !inText && !_ui.Shell.ModalOpen:
                if (_ui.Shell.UndoFromToast()) e.Handled = true;
                break;
            case Key.A when ctrl && !inText && !_ui.Shell.ModalOpen && _ui.ChannelMix is { } page && _ui.Shell.Tab == NavTab.Channels && _ui.Shell.Top?.Content == page:
                if (!page.Selecting) page.Gallery.StartSelecting(null); // the bar «Вибрано: N» with its «Додати в добірку…»
                page.Gallery.SelectAllForPhone(); e.Handled = true; break;
            case Key.N when ctrl && !inText && !_ui.Shell.ModalOpen && _ui.Shell.TabsOn && _ui.Shell.Tab == NavTab.Mixes:
                _ui.ShowNewMix(null); e.Handled = true; break;
            case Key.OemComma when ctrl && _app.SignedIn:
                _app.ShowSettings(); e.Handled = true; break;
            case Key.F5 when _app.SignedIn:
                _ = _app.Engine.SyncNowAsync(); e.Handled = true; break;
        }
    }
}

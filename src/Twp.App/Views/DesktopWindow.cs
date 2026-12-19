using Avalonia;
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
        Restore();
        // 0.4.4: the normal bounds follow the window while it is neither maximized nor minimized.
        PositionChanged += (_, _) => Track();
        Resized += (_, _) => Track();
        try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Twp.App/Assets/app.ico"))); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Info($"Window icon not loaded ({ex.GetType().Name})."); }
        Content = ui.Shell;
        Closing += (_, e) =>
        {
            Keep(); // 0.4.4: to the tray, quitting, an update — the next start opens it the same
            if (e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return; // "Close" in the tray shuts the app down
            e.Cancel = true; // the app lives in the tray
            HideToTray();
            ThumbMemory.Clear(); // 0.4.2: no bitmaps kept while it waits in the tray
        };
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsXButton1Pressed) { _ui.Shell.GoBack(); e.Handled = true; }
        };
    }

    private PixelRect? _normal;
    private bool _maximizeOnOpen;

    private void Track()
    {
        if (WindowState != WindowState.Normal || !IsVisible) return;
        var scale = RenderScaling > 0 ? RenderScaling : 1;
        _normal = new PixelRect(Position, new PixelSize((int)Math.Round(Bounds.Width * scale), (int)Math.Round(Bounds.Height * scale)));
    }

    /// <summary>Windows 0.4.4: the window's place for the next start (<see cref="WindowPlacement"/>).</summary>
    internal void Keep()
    {
        Track();
        if (_normal is not { } n) return;
        new WindowPlacement(n.X, n.Y, n.Width, n.Height, WindowState == WindowState.Maximized).Save(_app.WindowFile);
    }

    private void Restore()
    {
        if (WindowPlacement.Load(_app.WindowFile) is not { } saved) return;
        var screens = Screens?.All.Select(s => new WindowPlacement.Area(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling, s.IsPrimary)).ToList() ?? [];
        var p = saved.Fit(screens, MinW, MinH);
        var scale = screens.FirstOrDefault(a => p.X >= a.X && p.X < a.X + a.Width && p.Y >= a.Y && p.Y < a.Y + a.Height) is { Scale: > 0 } on ? on.Scale : 1;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(p.X, p.Y);
        Width = Math.Max(MinW, p.Width / scale);
        Height = Math.Max(MinH, p.Height / scale);
        _normal = new PixelRect(p.X, p.Y, p.Width, p.Height);
        if (p.Maximized && !_maximizeOnOpen) { _maximizeOnOpen = true; Opened += (_, _) => { if (_maximizeOnOpen) { _maximizeOnOpen = false; WindowState = WindowState.Maximized; } }; }
    }

    /// <summary>Tests: the bounds the window keeps (null until known).</summary>
    internal PixelRect? NormalForTests => _normal;

    // 0.4.6: the state it was hidden in (maximized or normal) — shown again the same, whatever brings it up.
    private WindowState? _hiddenAs;

    /// <summary>To the tray: its state kept for <see cref="ShowUp"/>.</summary>
    internal void HideToTray()
    {
        _hiddenAs = WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        Hide();
        Twp.Core.AppLog.Info($"Window hidden to the tray ({_hiddenAs}).");
    }

    /// <summary>Brings the window up (from the tray, a notification of the app, a link, a second start) as it was hidden.</summary>
    public void ShowUp()
    {
        if (!IsVisible)
        {
            // The state first, then shown (0.4.6 showed it a moment in the other size).
            if (_hiddenAs is { } was) { _hiddenAs = null; _maximizeOnOpen = false; WindowState = was; }
            Show();
            Twp.Core.AppLog.Info($"Window shown ({WindowState}).");
        }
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

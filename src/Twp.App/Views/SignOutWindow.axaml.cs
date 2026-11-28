using Avalonia.Controls;

namespace Twp.App.Views;

/// <summary>Sign out on Windows: a window around <see cref="SignOutView"/> (4f–4h).</summary>
public partial class SignOutWindow : Window
{
    public SignOutWindow() : this(null!) { } // designer

    public SignOutWindow(AppController app)
    {
        InitializeComponent();
        Title = T.Get("logout.title");
        View = new SignOutView(app);
        Content = View;
        View.CloseRequested += Close;
        View.TitleChanged += t => Title = t;
        // While signing out (≤ 15 s) the window cannot be closed. Never block an app or Windows shutdown.
        Closing += (_, e) => { if (View.Busy && e.CloseReason is not (WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)) e.Cancel = true; };
        KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape && !View.Busy) Close(); };
    }

    internal SignOutView View { get; }

    internal void ShowBusy() => View.ShowBusy();
    internal void ShowFailed() => View.ShowFailed();
}

using Avalonia.Controls;
using Twp.Core;

namespace Twp.App.Views;

/// <summary>"What to show" on Windows: a window around <see cref="SettingsView"/> (HANDOFF 4a–4f).</summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow() : this(null!) { } // designer

    public SettingsWindow(AppController app)
    {
        InitializeComponent();
        Title = $"{T.Get("set.title")} — {T.Get("app.name")}";
        View = new SettingsView(app);
        Content = View;
        View.Init(this);
        View.CloseRequested += Close;
        // While "Checking…" the window stays (Cancel stops the check). Never block an app or Windows shutdown.
        Closing += (_, e) => { if (View.Saving && e.CloseReason is not (WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)) e.Cancel = true; };
        Opened += (_, _) => { FitToScreen(); View.OnOpened(); };
        Closed += (_, _) => View.OnClosed();
    }

    /// <summary>The content (shared with the phone page).</summary>
    internal SettingsView View { get; }

    /// <summary>A named control of the content (tests; the view has its own name scope).</summary>
    internal T? FindControl<T>(string name) where T : Control => View.FindControl<T>(name);

    // The view's members the tests and the app use through the window.
    internal void UpdateStatus() => View.UpdateStatus();
    internal void UpdateGalleryLine() => View.UpdateGalleryLine();
    internal void UpdateNextTip() => View.UpdateNextTip();
    internal Task ShowNextTip(ChannelImage? next, string? path) => View.ShowNextTip(next, path);
    internal Task AddChannelAsync() => View.AddChannelAsync();
    internal IReadOnlyList<(string Name, string State, bool Stripe, Button Remove, string? Title)> ChannelRowsShown => View.ChannelRowsShown;

    /// <summary>
    /// Never taller than 90 % of the screen's working area (the taskbar excluded) and fully on it: with 125–150 %
    /// scaling a laptop screen is shorter than the default 820 px height.
    /// </summary>
    internal void FitToScreen()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;
        var (height, minHeight, position) = Fit(screen.WorkingArea, screen.Scaling, Width, Height, MinHeight);
        MinHeight = minHeight;
        Height = height;
        Position = position;
    }

    /// <summary>
    /// Height (≤ 90 % of the working area, in DIP), minimum height and the centred position (device pixels) of a
    /// window of <paramref name="width"/> × <paramref name="height"/> DIP on a working area with this scaling.
    /// </summary>
    internal static (double Height, double MinHeight, Avalonia.PixelPoint Position) Fit(
        Avalonia.PixelRect area, double scaling, double width, double height, double minHeight)
    {
        var scale = scaling > 0 ? scaling : 1;
        var maxHeight = Math.Floor(area.Height / scale * 0.9);
        if (maxHeight < minHeight) minHeight = maxHeight; // a very small screen: fit it anyway
        if (height > maxHeight) height = maxHeight;
        var w = (int)Math.Round(width * scale);
        var h = (int)Math.Round(height * scale);
        var x = area.X + Math.Max(0, (area.Width - w) / 2);
        var y = area.Y + Math.Max(0, (area.Height - h) / 2);
        return (height, minHeight, new Avalonia.PixelPoint(x, y));
    }

}

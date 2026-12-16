using Avalonia.Controls;
using Twp.Core;

namespace Twp.App.Views;

/// <summary>The gallery on Windows: a window around <see cref="GalleryView"/>.</summary>
public partial class GalleryWindow : Window
{
    public GalleryWindow() : this(null!) { } // designer

    public GalleryWindow(AppController app)
    {
        InitializeComponent();
        Title = $"{T.Get("gal.title")} — {T.Raw("app.name")}";
        View = new GalleryView(app);
        Content = View;
        View.CloseRequested += Close;
        KeyDown += View.OnKeyDown;
        Opened += (_, _) => { FitToScreen(); View.OnOpened(); };
        Closed += (_, _) => View.OnClosed();
    }

    /// <summary>The content (shared with the phone page).</summary>
    internal GalleryView View { get; }

    /// <summary>The filters, shared by every gallery until the app quits.</summary>
    internal static GalleryFilter SharedFilter { get => GalleryView.SharedFilter; set => GalleryView.SharedFilter = value; }

    /// <summary>A named control of the content (tests; the view has its own name scope).</summary>
    internal T? FindControl<T>(string name) where T : Control => View.FindControl<T>(name);

    // The view's members the tests and the app use through the window.
    internal int LiveBitmaps => View.LiveBitmaps;
    internal int Columns => View.Columns;
    internal IReadOnlyList<string> TabNames => View.TabNames;
    internal string? ActiveTab => View.ActiveTab;
    internal int LoadedCount => View.LoadedCount;
    internal bool ViewerOpen => View.ViewerOpen;
    internal bool ConfirmOpen => View.ConfirmOpen;
    internal int ShownCount => View.ShownCount;
    internal IReadOnlyList<GalleryView.TileView> LiveTiles => View.LiveTiles;
    internal (bool Prev, bool Next, double Offset) TabArrows => View.TabArrows;
    internal void Toggle(ChannelImage image) => View.Toggle(image);
    internal void ShowWait(int seconds) => View.ShowWait(seconds);
    internal void OpenViewer(ChannelImage image) => View.OpenViewer(image);
    internal void CloseViewer() => View.CloseViewer();
    internal void ScrollToEnd() => View.ScrollToEnd();
    internal (string Title, bool Avatar, string Letter, bool Problem) TabLook(string channel) => View.TabLook(channel);
    internal void ScrollTabsBy(double dx) => View.ScrollTabsBy(dx);
    internal void SetFilterForTests(GalleryFilter filter) => View.SetFilterForTests(filter);
    internal void FailPageForTests() => View.FailPageForTests();
    internal void ShowWaitForTests(int seconds) => View.ShowWait(seconds);
    internal void ShowTab(string channel) => View.ShowTab(channel);

    /// <summary>Never taller than 90 % of the screen's working area and fully on it (as the settings window).</summary>
    private void FitToScreen()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;
        var (height, minHeight, position) = SettingsWindow.Fit(screen.WorkingArea, screen.Scaling, Width, Height, MinHeight);
        MinHeight = minHeight;
        Height = height;
        Position = position;
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Views;

namespace Twp.App;

/// <summary>
/// The first-run tours (HANDOFF 11 П8; rc.10 Д8з): tips over a page, each with a cut-out around its target in a 66 %
/// dimming. The home page's — 4 steps (the stage, the current picture, the channels, the gear); a channel's page's — 4
/// steps the first time any channel is opened. Each is shown once (its marker is written at the first show).
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>The tour is open (tests).</summary>
    internal int? TourStep { get; private set; }

    /// <summary>The channel page's tour step, while it is open (tests).</summary>
    internal int? ChannelTourStep { get; private set; }

    // rc.10: a new marker for the home page's tour, so that it shows again after an update from rc.9 (its steps changed).
    private string HomeTourMarker => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_app.Host.Paths.TourFile)!, "tour-home-2.shown");
    private string ChannelTourMarker => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_app.Host.Paths.TourFile)!, "tour-channel.shown");

    private static bool TakeMarker(string marker)
    {
        if (File.Exists(marker)) return false;
        try { File.WriteAllBytes(marker, []); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Twp.Core.AppLog.Warn($"Tour marker not written ({ex.GetType().Name})."); }
        return true;
    }

    /// <summary>After the first wallpaper's page (OK, or "Not now"): the tour, if it has never been shown.</summary>
    internal void ShowTourIfNew()
    {
        if (_homeView is null || _home is null || Shell.Top != _home || Shell.ModalOpen) return;
        if (!TakeMarker(HomeTourMarker)) return;
        ShowTour(0);
    }

    internal const int HomeTourSteps = 4;

    internal void ShowTour(int step)
    {
        if (_homeView is not { } home) return;
        TourStep = step;
        var target = home.TourTarget(step, _gearButton);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Place($"tour.{step + 1}", step, HomeTourSteps, target, round: step == 3,
            above: step == 2, next: step + 1 < HomeTourSteps ? () => ShowTour(step + 1) : null, close: () => TourStep = null),
            Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>A channel's page opened for the first time ever: its own tour (26m–26p).</summary>
    internal void ShowChannelTourIfNew(ChannelPageView page)
    {
        if (Shell.ModalOpen || !TakeMarker(ChannelTourMarker)) return;
        ShowChannelTour(page, 0);
    }

    internal const int ChannelTourSteps = 4;

    internal void ShowChannelTour(ChannelPageView page, int step)
    {
        if (Channel != page) return;
        ChannelTourStep = step;
        var target = page.TourTarget(step);
        // Steps 3–4 are further down: the page scrolls itself first (a scroll, not an action for the person).
        if (step >= 2) target.BringIntoView();
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Place($"tour.c{step + 1}", step, ChannelTourSteps, target, round: step == 1 && page.TourRound,
            above: step >= 2, next: step + 1 < ChannelTourSteps ? () => ShowChannelTour(page, step + 1) : null, close: () => ChannelTourStep = null),
            Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>0.3.0 (31u2): "Show tips again" — the tour of the tabs (when "Wallpapers" opens next), the view's and the choosing hints.</summary>
    internal void ShowHintsAgain()
    {
        var dir = System.IO.Path.GetDirectoryName(_app.Host.Paths.TourFile)!;
        foreach (var name in new[] { "tour-tabs.shown", "view-hint.done", "select-hint.done" })
        {
            try { File.Delete(System.IO.Path.Combine(dir, name)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Twp.Core.AppLog.Warn($"Hint marker not removed ({ex.GetType().Name})."); }
        }
        _tabsTourPending = true;
        Shell.ShowToast(T.Get("gs.hintsDone"));
    }

    private bool _tabsTourPending;

    /// <summary>0.3.0 (31h): the tour of the tabs — the home screen's card, "Mixes", "Channels" — once, after the first choice.</summary>
    internal void ShowTabsTourIfNew()
    {
        if (_screensView is null || Shell.Tab != NavTab.Wallpapers || Shell.Depth != 1 || Shell.ModalOpen) return;
        if (!TakeMarker(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_app.Host.Paths.TourFile)!, "tour-tabs.shown"))) return;
        ShowTabsTour(0);
    }

    internal const int TabsTourSteps = 3;

    internal void ShowTabsTour(int step)
    {
        if (_screensView is not { } view) return;
        TourStep = step;
        Control target = step switch { 0 => view.HomeCard, 1 => Shell.NavButton(NavTab.Mixes), _ => Shell.NavButton(NavTab.Channels) };
        if (step == 0) view.ScrollToTop();
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Place($"tour.r{step + 1}", step, TabsTourSteps, target, round: false,
            above: step > 0, next: step + 1 < TabsTourSteps ? () => ShowTabsTour(step + 1) : null, close: () => TourStep = null),
            Avalonia.Threading.DispatcherPriority.Background);
    }

    private void Place(string key, int step, int total, Control target, bool round, bool above, Action? next, Action close)
    {
        var size = TopLevel.GetTopLevel(Shell)?.ClientSize ?? Shell.Bounds.Size;
        var r = target.TransformToVisual(Shell) is { } m ? new Rect(target.Bounds.Size).TransformToAABB(m).Inflate(6) : new Rect(16, 100, size.Width - 32, 300);
        r = r.Intersect(new Rect(size).Deflate(2));                // the cut-out stays on the screen
        if (round) { var side = Math.Max(r.Width, r.Height); r = new Rect(r.Center.X - side / 2, r.Center.Y - side / 2, side, side); }
        var hole = round ? new EllipseGeometry(r) : (Geometry)new RectangleGeometry(r, 20, 20);
        var dim = new Avalonia.Controls.Shapes.Path
        {
            Data = new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { new RectangleGeometry(new Rect(size)), hole } },
            Fill = new SolidColorBrush(Color.FromArgb(168, 0x0A, 0x09, 0x08)),
        };
        var frame = new Border { Width = r.Width, Height = r.Height, CornerRadius = new CornerRadius(round ? r.Width / 2 : 20), BorderThickness = new Thickness(2),
            IsHitTestVisible = false };
        frame[!Border.BorderBrushProperty] = frame.GetResourceObservable("Accent").ToBinding();
        Canvas.SetLeft(frame, r.X);
        Canvas.SetTop(frame, r.Y);

        var title = new TextBlock { Text = T.Get($"{key}t"), FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var count = new TextBlock { Text = T.Get("tour.step", ("n", step + 1), ("total", total)), FontSize = 12, LineHeight = 16, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        count[!TextBlock.ForegroundProperty] = count.GetResourceObservable("Muted").ToBinding();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(count, 1);
        head.Children.AddRange([title, count]);
        var body = new TextBlock { Text = T.Get($"{key}b"), FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) };
        var skip = new Button { Name = "TourSkip", Background = Brushes.Transparent, BorderThickness = default, Padding = new Thickness(12, 0), MinHeight = 44,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = T.Get("tour.skip") };
        skip[!Button.ForegroundProperty] = skip.GetResourceObservable("Muted").ToBinding();
        var nextButton = new Button { Name = "TourNext", Background = Brushes.Transparent, BorderThickness = default, Padding = new Thickness(12, 0), MinHeight = 44,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = T.Get(next is null ? "tour.done" : "tour.next"),
            FontWeight = FontWeight.SemiBold };
        nextButton[!Button.ForegroundProperty] = nextButton.GetResourceObservable("Accent").ToBinding();
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < total; i++)
        {
            var d = new Border { Width = i == step ? 16 : 6, Height = 6, CornerRadius = new CornerRadius(3) };
            d[!Border.BackgroundProperty] = d.GetResourceObservable(i == step ? "Accent" : "BorderStrong").ToBinding();
            dots.Children.Add(d);
        }
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(dots, 1);
        Grid.SetColumn(nextButton, 2);
        buttons.Children.AddRange([skip, dots, nextButton]);
        var card = new Border { Name = "TourCard", CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 16, 8, 8), Width = size.Width - 32, BorderThickness = new Thickness(1),
            Child = new StackPanel { Children = { head, body, buttons } } };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("Border").ToBinding();
        Avalonia.Automation.AutomationProperties.SetLiveSetting(card, Avalonia.Automation.AutomationLiveSetting.Polite);
        card.Measure(new Size(size.Width - 32, double.PositiveInfinity));
        // Under the hole unless asked above; when it does not fit there, on the other side.
        var fitsBelow = r.Bottom + 14 + card.DesiredSize.Height + 16 <= size.Height;
        var fitsAbove = r.Y - 14 - card.DesiredSize.Height >= 8;
        var below = above ? !fitsAbove : fitsBelow || !fitsAbove;
        Canvas.SetLeft(card, 16);
        Canvas.SetTop(card, below ? Math.Min(r.Bottom + 14, size.Height - card.DesiredSize.Height - 8) : Math.Max(8, r.Y - 14 - card.DesiredSize.Height));
        // "modal": while it is shown, it is the page (taps do not go through, the layout checks look at it only).
        var layer = new Canvas { Name = "Tour", Classes = { "modal" }, Width = size.Width, Height = size.Height, Background = Brushes.Transparent, Children = { dim, frame, card } };
        void Close() { close(); Shell.ModalBack = null; Shell.CloseModal(); }
        skip.Click += (_, _) => Close();
        nextButton.Click += (_, _) => { if (next is null) Close(); else next(); };
        Shell.ModalBack = () => { Close(); return true; };
        Shell.ShowOverlay(layer);
    }
}

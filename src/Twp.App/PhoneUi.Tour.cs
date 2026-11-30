using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Views;

namespace Twp.App;

/// <summary>
/// Stage 4 (HANDOFF 11, П8): the first-run tour — three tips over the home page (the player, the channels, the gear),
/// each with a cut-out around its target in a 66 % dimming. Shown once (the marker is written at the first show).
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>The tour is open (tests).</summary>
    internal int? TourStep { get; private set; }

    /// <summary>After the first wallpaper's page (OK, or "Not now"): the tour, if it has never been shown.</summary>
    internal void ShowTourIfNew()
    {
        var marker = _app.Host.Paths.TourFile;
        if (File.Exists(marker) || _homeView is null || _home is null || Shell.Top != _home) return;
        try { File.WriteAllBytes(marker, []); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Twp.Core.AppLog.Warn($"Tour marker not written ({ex.GetType().Name})."); }
        ShowTour(0);
    }

    internal void ShowTour(int step)
    {
        if (_homeView is not { } home) return;
        TourStep = step;
        var target = home.TourTarget(step, _gearButton);
        // The player and the gear are at the page's top (step 2 may have scrolled to the channels).
        if (step == 1) target.BringIntoView();
        else home.Scroller.Offset = default;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Place(step, target), Avalonia.Threading.DispatcherPriority.Background);
    }

    private void Place(int step, Control target)
    {
        var size = TopLevel.GetTopLevel(Shell)?.ClientSize ?? Shell.Bounds.Size;
        var r = target.TransformToVisual(Shell) is { } m ? new Rect(target.Bounds.Size).TransformToAABB(m).Inflate(6) : new Rect(16, 100, size.Width - 32, 300);
        r = r.Intersect(new Rect(size).Deflate(2));                // the cut-out stays on the screen
        var round = step == 2;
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

        var title = new TextBlock { Text = T.Get($"tour.{step + 1}t"), FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var count = new TextBlock { Text = T.Get("tour.step", ("n", step + 1), ("m", 3)), FontSize = 12, LineHeight = 16, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        count[!TextBlock.ForegroundProperty] = count.GetResourceObservable("Muted").ToBinding();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(count, 1);
        head.Children.AddRange([title, count]);
        var body = new TextBlock { Text = T.Get($"tour.{step + 1}b"), FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) };
        var skip = new Button { Name = "TourSkip", Background = Brushes.Transparent, BorderThickness = default, Padding = new Thickness(12, 0), MinHeight = 44,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = T.Get("tour.skip") };
        skip[!Button.ForegroundProperty] = skip.GetResourceObservable("Muted").ToBinding();
        var next = new Button { Name = "TourNext", Background = Brushes.Transparent, BorderThickness = default, Padding = new Thickness(12, 0), MinHeight = 44,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = T.Get(step == 2 ? "tour.done" : "tour.next"),
            FontWeight = FontWeight.SemiBold };
        next[!Button.ForegroundProperty] = next.GetResourceObservable("Accent").ToBinding();
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < 3; i++)
        {
            var d = new Border { Width = i == step ? 16 : 6, Height = 6, CornerRadius = new CornerRadius(3) };
            d[!Border.BackgroundProperty] = d.GetResourceObservable(i == step ? "Accent" : "BorderStrong").ToBinding();
            dots.Children.Add(d);
        }
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(dots, 1);
        Grid.SetColumn(next, 2);
        buttons.Children.AddRange([skip, dots, next]);
        var card = new Border { Name = "TourCard", CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 16, 8, 8), Width = size.Width - 32, BorderThickness = new Thickness(1),
            Child = new StackPanel { Children = { head, body, buttons } } };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("Border").ToBinding();
        Avalonia.Automation.AutomationProperties.SetLiveSetting(card, Avalonia.Automation.AutomationLiveSetting.Polite);
        card.Measure(new Size(size.Width - 32, double.PositiveInfinity));
        var below = step != 1 && r.Bottom + 14 + card.DesiredSize.Height < size.Height;
        Canvas.SetLeft(card, 16);
        Canvas.SetTop(card, below ? r.Bottom + 14 : Math.Max(8, r.Y - 14 - card.DesiredSize.Height));
        // "modal": while it is shown, it is the page (taps do not go through, the layout checks look at it only).
        var layer = new Canvas { Name = "Tour", Classes = { "modal" }, Width = size.Width, Height = size.Height, Background = Brushes.Transparent, Children = { dim, frame, card } };
        void Close() { TourStep = null; Shell.ModalBack = null; Shell.CloseModal(); }
        skip.Click += (_, _) => Close();
        next.Click += (_, _) => { if (step == 2) Close(); else ShowTour(step + 1); };
        Shell.ModalBack = () => { Close(); return true; };
        Shell.ShowOverlay(layer);
    }
}

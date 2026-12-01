using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace Twp.App;

/// <summary>
/// 0.3.0 (31t2, 31t12, 31m6): a menu by what it is about — a card (radius 12, a shadow) under it when it fits, else
/// over it, 8 from the screen's edges, over a dimmed page; the tile it belongs to stays lit in an Accent frame.
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>The menu open now (tests).</summary>
    internal Border? MenuForTests { get; private set; }

    /// <param name="highlight">Light the anchor (a picture's tile): a hole in the dimming and an Accent frame of 3.</param>
    private void ShowMenu(Control anchor, Panel items, double width, bool highlight, string name)
    {
        var size = TopLevel.GetTopLevel(Shell)?.ClientSize ?? Shell.Bounds.Size;
        var r = anchor.TransformToVisual(Shell) is { } m ? new Rect(anchor.Bounds.Size).TransformToAABB(m) : new Rect(size.Width / 2, size.Height / 2, 0, 0);
        var card = new Border { Name = name, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Width = Math.Min(width, size.Width - 16), ClipToBounds = true,
            BoxShadow = BoxShadows.Parse("0 8 24 0 #33000000"), Child = items };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("Border").ToBinding();
        card.Measure(new Size(card.Width, double.PositiveInfinity));
        var h = card.DesiredSize.Height;
        // Under it when it fits, else over it; centred on it across, 8 from the edges.
        var below = r.Bottom + 8 + h + 8 <= size.Height;
        var top = below ? r.Bottom + 8 : Math.Max(8, r.Top - 8 - h);
        var left = Math.Clamp(r.Center.X - card.Width / 2, 8, Math.Max(8, size.Width - 8 - card.Width));
        Canvas.SetLeft(card, left);
        Canvas.SetTop(card, top);
        var dimBrush = (IBrush?)(Shell.TryFindResource("Scrim", Shell.ActualThemeVariant, out var sc) ? sc : null) ?? new SolidColorBrush(Color.FromArgb(102, 0, 0, 0));
        Geometry dimGeo = highlight
            ? new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { new RectangleGeometry(new Rect(size)), new RectangleGeometry(r, 8, 8) } }
            : new RectangleGeometry(new Rect(size));
        var dim = new Avalonia.Controls.Shapes.Path { Data = dimGeo, Fill = dimBrush };
        var layer = new Canvas { Name = "MenuLayer", Width = size.Width, Height = size.Height, Background = Brushes.Transparent, Classes = { "modal" } };
        layer.Children.Add(dim);
        if (highlight)
        {
            var frame = new Border { Width = r.Width, Height = r.Height, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(3), IsHitTestVisible = false };
            frame[!Border.BorderBrushProperty] = frame.GetResourceObservable("Accent").ToBinding();
            Canvas.SetLeft(frame, r.X);
            Canvas.SetTop(frame, r.Y);
            layer.Children.Add(frame);
        }
        layer.Children.Add(card);
        layer.PointerPressed += (_, e) => { if (e.Source == layer || e.Source == dim) { e.Handled = true; CloseMenu(); } };
        MenuForTests = card;
        Shell.ModalBack = () => { CloseMenu(); return true; };
        Shell.ShowOverlay(layer);
    }

    private void CloseMenu()
    {
        MenuForTests = null;
        Shell.ModalBack = null;
        Shell.CloseModal();
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace Twp.App;

/// <summary>
/// 0.3.0 (31t12): a menu by what it is about — a card (radius 12, a shadow) under it when it fits, else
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
        var card = new Border { Name = name, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Width = Math.Max(1, Math.Min(width, size.Width - 16)), ClipToBounds = true,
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

    /// <summary>Tests: the open menu closes.</summary>
    internal void CloseMenuForTests() => CloseMenu();

    private void CloseMenu()
    {
        MenuForTests = null;
        Shell.ModalBack = null;
        Shell.CloseModal();
    }

    /// <summary>0.3.1: the orientation menu under its chip — all / portrait / landscape, the chosen one Accent with a check.</summary>
    internal void ShowOrientationMenu(Views.FilterStrip strip, Control anchor)
    {
        var items = new StackPanel { Name = "OrientMenu", Width = 220 };
        foreach (var (o, key, icon) in new[] { (Twp.Core.ImageOrientation.All, "gal.f.all", "Icon.ratio"), (Twp.Core.ImageOrientation.Portrait, "gal.f.port", "Icon.rectV"),
                     (Twp.Core.ImageOrientation.Landscape, "gal.f.land", "Icon.rectH") })
        {
            var on = strip.Orientation == o;
            var brush = on ? "Accent" : "Text";
            var label = new TextBlock { Text = T.Get(key), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal };
            label[!TextBlock.ForegroundProperty] = label.GetResourceObservable(brush).ToBinding();
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
            var check = Views.MixUi.Icon("Icon.check", 16, "Accent");
            check.IsVisible = on;
            Grid.SetColumn(label, 1);
            Grid.SetColumn(check, 2);
            row.Children.AddRange([Views.MixUi.Icon(icon, 16, brush), label, check]);
            var b = new Button { Name = $"Orient_{o}", MinHeight = 48, Padding = new Thickness(16, 0), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default, Content = row };
            Avalonia.Automation.AutomationProperties.SetName(b, T.Get(key));
            var chosen = o;
            b.Click += (_, _) => { CloseMenu(); strip.SetOrientation(chosen); };
            items.Children.Add(b);
        }
        ShowMenu(anchor, items, 220, highlight: false, "OrientMenuCard");
    }
}

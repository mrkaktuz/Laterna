using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Twp.App.Controls;

/// <summary>
/// A UniformGrid whose columns share the width exactly: with layout rounding a plain UniformGrid gives every column the
/// rounded width (378 / 5 → 5 × 76 = 380), so the last segment stuck out of its rounded frame by 2 px and lost its edge
/// (phone widths, stage 3). Here column edges are rounded one by one, so the columns add up to the width.
/// </summary>
public sealed class EvenGrid : UniformGrid
{
    protected override Size ArrangeOverride(Size finalSize)
    {
        var n = Children.Count(c => c.IsVisible);
        if (n == 0) return finalSize;
        var cols = Columns > 0 ? Columns : n;
        var rows = (n + cols - 1) / cols;
        var scale = LayoutHelper.GetLayoutScale(this);
        double Edge(double total, int i, int parts) => Math.Round(total * i / parts * scale) / scale;
        var i = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            int col = i % cols, row = i / cols;
            double x0 = Edge(finalSize.Width, col, cols), x1 = Edge(finalSize.Width, col + 1, cols);
            double y0 = Edge(finalSize.Height, row, rows), y1 = Edge(finalSize.Height, row + 1, rows);
            child.Arrange(new Rect(x0, y0, x1 - x0, y1 - y0));
            i++;
        }
        return finalSize;
    }
}

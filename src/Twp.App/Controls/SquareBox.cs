using Avalonia;
using Avalonia.Controls;

namespace Twp.App.Controls;

/// <summary>A box as high as it is wide (a gallery tile).</summary>
public sealed class SquareBox : Decorator
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsInfinity(availableSize.Width) ? 120 : availableSize.Width;
        Child?.Measure(new Size(w, w));
        return new Size(w, w);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var side = finalSize.Width;
        Child?.Arrange(new Rect(0, 0, side, side));
        return new Size(side, side);
    }
}

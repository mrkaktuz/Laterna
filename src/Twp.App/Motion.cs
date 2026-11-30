using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media;

namespace Twp.App;

/// <summary>
/// Stage 4 (HANDOFF 11, П11): the app's motion — durations follow the system's animation scale (Android "Remove
/// animations" = 0: no motion at all; 0.5× / 2× scale them). Appearing things use cubic-bezier(0.2, 0, 0, 1).
/// </summary>
internal static class Motion
{
    /// <summary>The system's animation scale (1 = normal, 0 = off); set by the head at start.</summary>
    public static double Scale { get => _scale; set => _scale = double.IsFinite(value) ? Math.Clamp(value, 0, 10) : 1; }
    private static double _scale = 1;

    public static bool Off => Scale <= 0;

    /// <summary>
    /// "Remove animations": the spinners stand still too. Their endless rotations are app-wide styles (App.axaml, the
    /// "spin" class); with the scale at 0 they are taken out of the application's styles.
    /// </summary>
    public static void StopSpinners(Avalonia.Styling.Styles? styles)
    {
        if (styles is null || !Off) return;
        foreach (var s in styles.ToList())
        {
            if (s is Avalonia.Styling.Style st && st.Animations.Count > 0 && st.Selector?.ToString()?.EndsWith(".spin", StringComparison.Ordinal) == true)
                styles.Remove(s);
            else if (s is Avalonia.Styling.Styles nested) StopSpinners(nested);
        }
    }

    public static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(Math.Max(0, ms * Scale));

    /// <summary>The curve of everything that appears (fast start, soft stop).</summary>
    public static readonly Easing Appear = new SplineEasing(0.2, 0, 0, 1);

    /// <summary>Fades and scales a picture in (opacity 0 → 1, scale 0.96 → 1 from its centre), or shows it at once.</summary>
    public static void Reveal(Visual v, double ms, double fromScale = 0.96)
    {
        if (Off || ms <= 0) { v.Opacity = 1; v.RenderTransform = null; return; }
        v.Transitions = null;
        v.Opacity = 0;
        v.RenderTransformOrigin = RelativePoint.Center;
        v.RenderTransform = new ScaleTransform(fromScale, fromScale);
        v.Transitions =
        [
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = Ms(ms), Easing = Appear },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Ms(ms), Easing = Appear },
        ];
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            v.Opacity = 1;
            v.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("scale(1)");
        }, Avalonia.Threading.DispatcherPriority.Render);
    }

    /// <summary>A width that moves to its new value (linear) or jumps when motion is off.</summary>
    public static void WidthTo(Avalonia.Layout.Layoutable v, double width, double ms = 200)
    {
        if (!Off && v.Transitions is null)
            v.Transitions = [new DoubleTransition { Property = Avalonia.Layout.Layoutable.WidthProperty, Duration = Ms(ms) }];
        v.Width = Math.Max(0, width);
    }
}

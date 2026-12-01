using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Controls.Primitives;
using Twp.Core;

namespace Twp.App.Controls;

/// <summary>
/// 0.3.0 (Д11в, «Колір»): a colour label's sample — a circle in fixed colours (the same in both themes) with a thin inner
/// line, so yellow and the white half of black-and-white stay visible; "Many colours" is four sectors, "Black and white"
/// is split diagonally. Decoration only: the label's name is always next to it as text.
/// </summary>
public sealed class ColorSwatch : Control
{
    public static readonly StyledProperty<ColorTag> LabelProperty = AvaloniaProperty.Register<ColorSwatch, ColorTag>(nameof(Label));

    static ColorSwatch() => AffectsRender<ColorSwatch>(LabelProperty);

    public ColorSwatch(ColorTag tag, double size)
    {
        Label = tag;
        Width = Height = size;
        IsHitTestVisible = false;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public ColorTag Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <summary>The label's colour (HANDOFF «Колір»); null for the two drawn ones.</summary>
    public static Color? Of(ColorTag tag) => tag switch
    {
        ColorTag.Red => Color.Parse("#D7362E"),
        ColorTag.Orange => Color.Parse("#EC8526"),
        ColorTag.Yellow => Color.Parse("#F2C53D"),
        ColorTag.Green => Color.Parse("#3E9E52"),
        ColorTag.Teal => Color.Parse("#1E9E94"),
        ColorTag.Blue => Color.Parse("#2F6BD6"),
        ColorTag.Purple => Color.Parse("#8250C4"),
        ColorTag.Pink => Color.Parse("#E7799F"),
        ColorTag.Brown => Color.Parse("#8A5A36"),
        _ => null,
    };

    /// <summary>The order of the labels everywhere.</summary>
    public static readonly ColorTag[] Order =
        [ColorTag.Red, ColorTag.Orange, ColorTag.Yellow, ColorTag.Green, ColorTag.Teal, ColorTag.Blue, ColorTag.Purple, ColorTag.Pink, ColorTag.Brown, ColorTag.Multi, ColorTag.Mono];

    /// <summary>The label's name (plural, as in "Red", "Black and white").</summary>
    public static string NameOf(ColorTag tag) => T.Get(tag switch
    {
        ColorTag.Red => "col.red",
        ColorTag.Orange => "col.orange",
        ColorTag.Yellow => "col.yellow",
        ColorTag.Green => "col.green",
        ColorTag.Teal => "col.teal",
        ColorTag.Blue => "col.blue",
        ColorTag.Purple => "col.purple",
        ColorTag.Pink => "col.pink",
        ColorTag.Brown => "col.brown",
        ColorTag.Multi => "col.multi",
        _ => "col.bw",
    });

    public override void Render(DrawingContext context)
    {
        var r = new Rect(Bounds.Size);
        var c = r.Center;
        var radius = Math.Min(r.Width, r.Height) / 2;
        if (Of(Label) is { } color) context.DrawEllipse(new SolidColorBrush(color), null, c, radius, radius);
        else if (Label == ColorTag.Multi)
        {
            string[] parts = ["#D7362E", "#F2C53D", "#3E9E52", "#2F6BD6"];
            for (var i = 0; i < 4; i++) context.DrawGeometry(new SolidColorBrush(Color.Parse(parts[i])), null, Sector(c, radius, -90 + i * 90, 90));
        }
        else
        {
            context.DrawGeometry(new SolidColorBrush(Color.Parse("#F4F4F4")), null, Sector(c, radius, -45 - 180, 180));
            context.DrawGeometry(new SolidColorBrush(Color.Parse("#111111")), null, Sector(c, radius, -45, 180));
        }
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var line = new Pen(new SolidColorBrush(dark ? Color.FromArgb(71, 255, 255, 255) : Color.FromArgb(51, 0, 0, 0)), 1);
        context.DrawEllipse(null, line, c, radius - 0.5, radius - 0.5);
    }

    private static StreamGeometry Sector(Point c, double r, double startDeg, double sweepDeg)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        double Rad(double d) => d * Math.PI / 180;
        var a = new Point(c.X + r * Math.Cos(Rad(startDeg)), c.Y + r * Math.Sin(Rad(startDeg)));
        var b = new Point(c.X + r * Math.Cos(Rad(startDeg + sweepDeg)), c.Y + r * Math.Sin(Rad(startDeg + sweepDeg)));
        ctx.BeginFigure(c, true);
        ctx.LineTo(a);
        ctx.ArcTo(b, new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise);
        ctx.EndFigure(true);
        return g;
    }
}

/// <summary>
/// 0.3.0: the colour chips (the rule's «Колір», the gallery's colour sheet): 36 high, a sample and the name; chosen —
/// AccentSoft with an Accent frame and a check. Wrapped in rows.
/// </summary>
public sealed class ColorChips : WrapPanel
{
    private readonly List<(ColorTag? Tag, Button Chip)> _chips = [];
    private readonly HashSet<ColorTag> _chosen;

    /// <param name="any">With the first chip «Будь-які» (the rule): on while nothing is chosen.</param>
    public ColorChips(IEnumerable<ColorTag> chosen, bool any, string name)
    {
        Name = name;
        _chosen = [.. chosen];
        ItemSpacing = 8;
        LineSpacing = 8;
        if (any) Add(null);
        foreach (var t in ColorSwatch.Order) Add(t);
        Refresh();
    }

    public IReadOnlyCollection<ColorTag> Chosen => _chosen;

    public event Action? Changed;

    public void Clear()
    {
        _chosen.Clear();
        Refresh();
        Changed?.Invoke();
    }

    private void Add(ColorTag? tag)
    {
        var text = new TextBlock { Text = tag is { } t ? ColorSwatch.NameOf(t) : T.Get("col.any"), FontSize = 13, FontWeight = FontWeight.Medium,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var check = new LineIcon { Size = 16, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        check[!LineIcon.DataProperty] = check.GetResourceObservable("Icon.check").ToBinding();
        check[!LineIcon.ForegroundProperty] = check.GetResourceObservable("Accent").ToBinding();
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6, Children = { check } };
        if (tag is { } tg) row.Children.Add(new ColorSwatch(tg, 20) { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        row.Children.Add(text);
        var chip = new Button { Name = tag is { } n ? $"Color_{n}" : "Color_Any", Height = 36, MinHeight = 0, MinWidth = 44, CornerRadius = new CornerRadius(18),
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Padding = new Thickness(8, 0, 12, 0), BorderThickness = new Thickness(1), Content = row, Classes = { "chip" } };
        Avalonia.Automation.AutomationProperties.SetName(chip, text.Text);
        chip.Click += (_, _) =>
        {
            if (tag is { } c) { if (!_chosen.Remove(c)) _chosen.Add(c); }
            else _chosen.Clear();
            Refresh();
            Changed?.Invoke();
        };
        _chips.Add((tag, chip));
        Children.Add(chip);
    }

    private void Refresh()
    {
        foreach (var (tag, chip) in _chips)
        {
            var on = tag is { } t ? _chosen.Contains(t) : _chosen.Count == 0;
            chip.Classes.Set("on", on);
            ((StackPanel)chip.Content!).Children[0].IsVisible = on;
            chip[!TemplatedControl.BackgroundProperty] = chip.GetResourceObservable(on ? "AccentSoft" : "Surface").ToBinding();
            chip[!TemplatedControl.BorderBrushProperty] = chip.GetResourceObservable(on ? "Accent" : "Border").ToBinding();
            chip[!TemplatedControl.ForegroundProperty] = chip.GetResourceObservable("Text").ToBinding();
        }
    }
}

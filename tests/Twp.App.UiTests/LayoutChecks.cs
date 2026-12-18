using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Twp.App.Controls;

namespace Twp.App.UiTests;

/// <summary>
/// Programmatic layout checks on a rendered window: the classes of mistakes the manual runs found
/// (cut text, things outside their box, overlapping controls, icons / radio circles / numbers off centre, uneven
/// segments). Each check returns readable issues; an empty list means the window passes.
/// </summary>
public static class LayoutChecks
{
    /// <summary>Allowed deviation from a centre, px.</summary>
    public const double Tolerance = 1.0;

    /// <summary>A TextBlock with this class may be cut with "…" on purpose (long channel names, status lines).</summary>
    public const string MayTrim = "may-trim";

    /// <summary>
    /// A control drawn on purpose over its sibling (the gallery tick over its thumbnail). Only pairs with the same parent
    /// are exempt; it still must not stick out of its container.
    /// </summary>
    public const string OnTop = "on-top";

    /// <summary>A button whose content is a picture with labels placed freely (a gallery thumbnail): no centring checks.</summary>
    public const string FreeContent = "free-content";

    /// <summary>A label inside a control that may take more than one line on purpose (choice titles with a help line).</summary>
    public const string MayWrap = "may-wrap";

    public static List<string> Run(Window w)
    {
        var issues = new List<string>();
        issues.AddRange(CutText(w));
        issues.AddRange(OutsideWindow(w));
        issues.AddRange(OutsideContainer(w));
        issues.AddRange(OutsideParent(w));
        issues.AddRange(OverlappingControls(w));
        issues.AddRange(IconsOffCentre(w));
        issues.AddRange(ButtonTextOffCentre(w));
        issues.AddRange(ButtonContentOffCentre(w));
        issues.AddRange(RadiosOffCentre(w));
        issues.AddRange(SwitchesOffCentre(w));
        issues.AddRange(NumbersOffCentre(w));
        issues.AddRange(UnevenSegments(w));
        issues.AddRange(ComboTextOffCentre(w));
        issues.AddRange(NumberFramesWrong(w));
        issues.AddRange(ButtonTextUnseen(w));
        return issues;
    }

    // ---- helpers ---------------------------------------------------------------------------------------------

    internal static IEnumerable<Visual> Shown(Window w) =>
        w.GetVisualDescendants().Where(v => IsShown(v) && v.Bounds.Width > 0 && v.Bounds.Height > 0);

    private static bool IsShown(Visual v)
    {
        for (Visual? x = v; x is not null; x = x.GetVisualParent())
        {
            if (!x.IsVisible || x.Opacity <= 0) return false;
        }
        return true;
    }

    /// <summary>The control's box in window coordinates, with render transforms (scaled scroll bars, view boxes).</summary>
    internal static Rect InWindow(Visual v, Window w)
    {
        var m = v.TransformToVisual(w);
        return m is { } t ? new Rect(v.Bounds.Size).TransformToAABB(t) : new Rect(double.NaN, double.NaN, 0, 0);
    }

    /// <summary>The visible part of the control: its box clipped by every scroll viewport above it.</summary>
    internal static Rect Visible(Visual v, Window w)
    {
        var r = InWindow(v, w);
        foreach (var sp in v.GetVisualAncestors().OfType<ScrollContentPresenter>())
            r = r.Intersect(InWindow(sp, w));
        return r;
    }

    private static string Name(Visual v)
    {
        var named = v.GetSelfAndVisualAncestors().OfType<Control>()
            .FirstOrDefault(c => !string.IsNullOrEmpty(c.Name) && !c.Name.StartsWith("PART_", StringComparison.Ordinal));
        var text = v is TextBlock tb ? $" \"{Short(tb.Text)}\"" : "";
        return $"{v.GetType().Name}{text} in {(named is null ? "?" : named.Name)}";
    }

    private static string Short(string? s) => s is null ? "" : s.Length > 40 ? s[..40] + "…" : s;

    private static bool InsideScroller(Visual v, Window w) =>
        v.GetVisualAncestors().TakeWhile(a => a != w).Any(a => a is ScrollContentPresenter);

    // ---- 1. cut text ------------------------------------------------------------------------------------------

    /// <summary>
    /// Text that must fit: a one-line TextBlock (no wrapping) whose text is wider than its box, or a TextBlock cut
    /// with "…", unless it carries the <see cref="MayTrim"/> class. Text inside a text box is skipped.
    /// </summary>
    public static IEnumerable<string> CutText(Window w)
    {
        foreach (var tb in Shown(w).OfType<TextBlock>())
        {
            if (string.IsNullOrEmpty(tb.Text) || tb.Classes.Contains(MayTrim)) continue;
            if (tb.GetVisualAncestors().Any(a => a is TextBox)) continue;
            var layout = tb.TextLayout;
            // Cut with "…", or silently by MaxLines (more lines than allowed, no trimming).
            var trimmed = layout.TextLines.Any(l => l.HasCollapsed)
                          || (tb.MaxLines > 0 && FullHeight(tb, ignoreMaxLines: true) > FullHeight(tb) + 0.5);
            var width = tb.Bounds.Width - tb.Padding.Left - tb.Padding.Right;
            var tooWide = tb.TextWrapping == TextWrapping.NoWrap && tb.TextTrimming == TextTrimming.None
                          && layout.WidthIncludingTrailingWhitespace > width + 0.5;
            // A box narrower than its text because the parent gave it less room (clipped, no ellipsis).
            var clipped = tb.TextWrapping == TextWrapping.NoWrap
                          && tb.DesiredSize.Width - tb.Margin.Left - tb.Margin.Right > tb.Bounds.Width + 0.5 && !trimmed;
            if (trimmed || tooWide || clipped)
            {
                yield return $"cut text: {Name(tb)} (needs {layout.WidthIncludingTrailingWhitespace:0.#} px, has {width:0.#})";
                continue;
            }
            // Texts wrap by default in this app: a control label (button, radio, segment, switch) broken into lines,
            // or any text taller than its box, is "cut" too. A label that may take two lines carries "may-wrap".
            var inControl = tb.GetVisualAncestors().TakeWhile(a => a != w).Any(a => a is Button or RadioButton or ToggleSwitch);
            if (inControl && layout.TextLines.Count > 1 && !tb.Classes.Contains(MayWrap))
                yield return $"wrapped control label: {Name(tb)} ({layout.TextLines.Count} lines)";
            else if (FullHeight(tb) > tb.Bounds.Height - tb.Padding.Top - tb.Padding.Bottom + 0.5)
                yield return $"text taller than its box: {Name(tb)} (needs {FullHeight(tb):0.#} px, has {tb.Bounds.Height:0.#})";
        }
    }

    /// <summary>
    /// Height of all the text's lines at the box's width. The TextBlock's own layout is built with the height the
    /// parent gave it and silently drops the lines that do not fit, so it cannot tell.
    /// </summary>
    private static double FullHeight(TextBlock tb, bool ignoreMaxLines = false)
    {
        var width = Math.Max(1, tb.Bounds.Width - tb.Padding.Left - tb.Padding.Right);
        var layout = new TextLayout(tb.Text, new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch),
            tb.FontSize, null, tb.TextAlignment, tb.TextWrapping, tb.TextTrimming, null, tb.FlowDirection,
            width, double.PositiveInfinity, tb.LineHeight, tb.LetterSpacing, ignoreMaxLines ? 0 : tb.MaxLines);
        return layout.Height;
    }

    // ---- 2c. sideways outside its parent ----

    /// <summary>
    /// 0.4.3: a main button sticking out of its own parent sideways (not cut by a clip, so drawn — but over something
    /// else or off the screen: the photos' offer had its button pushed out to the right). Sideways only; a sideways
    /// scroller and popups are left out.
    /// </summary>
    public static IEnumerable<string> OutsideParent(Window w)
    {
        // The main (orange) buttons: switches and ghost buttons reach past their slot on purpose (their touch zone).
        foreach (var c in Shown(w).OfType<Button>().Where(b => b.Classes.Contains("primary")))
        {
            if (c.Classes.Contains(OnTop) || c.GetVisualAncestors().Any(a => a is Popup or OverlayLayer or TextBox or ComboBox)) continue;
            if (c.GetVisualParent() is not Control parent || parent is ScrollContentPresenter || parent is Window) continue;
            if (c.GetVisualAncestors().OfType<ScrollViewer>().Any(s => s.HorizontalScrollBarVisibility != Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled)) continue;
            var r = InWindow(c, w);
            var p = InWindow(parent, w).Inflate(new Thickness(0.5, 0));
            if (double.IsNaN(r.X) || double.IsNaN(p.X) || r.Width <= 0) continue;
            if (r.X < p.X || r.Right > p.Right)
                yield return $"outside its parent sideways: {Name(c)} {r.X:0}–{r.Right:0} in {parent.GetType().Name} {p.X + 0.5:0}–{p.Right - 0.5:0}";
        }
    }

    // ---- 2b. outside its clipping container ---------------------------------------------------------------------

    /// <summary>
    /// A named control or a text cut by the nearest ancestor that clips (ClipToBounds), e.g. a card with rounded corners.
    /// Only clipping containers count (a card without ClipToBounds draws what sticks out, and the overlap check sees it).
    /// The search stops at a scroll viewport (scrolling is how it shows the rest).
    /// </summary>
    public static IEnumerable<string> OutsideContainer(Window w)
    {
        foreach (var c in Shown(w).OfType<Control>().Where(c => c is TextBlock or Button or RadioButton or ToggleSwitch or TextBox or NumericUpDown or ComboBox
                                                               || (!string.IsNullOrEmpty(c.Name) && !c.Name.StartsWith("PART_", StringComparison.Ordinal))))
        {
            if (c.GetVisualAncestors().Any(a => a is TextBox or NumericUpDown or ComboBox)) continue; // inside a control's own template
            // Stop at a scroll viewport: what it hides is scrolled to, not cut.
            var clip = c.GetVisualAncestors().TakeWhile(a => a != w && a is not ScrollContentPresenter).OfType<Control>()
                .FirstOrDefault(a => a.ClipToBounds && a is not ScrollViewer);
            if (clip is null) continue;
            var r = InWindow(c, w);
            var box = InWindow(clip, w).Inflate(0.5);
            if (!double.IsNaN(r.X) && !box.Contains(r))
                yield return $"outside its container: {Name(c)} sticks out of {clip.GetType().Name}";
        }
    }

    // ---- 2. outside the window --------------------------------------------------------------------------------

    /// <summary>Anything shown outside the window's client area (content in a scroller is checked only sideways).</summary>
    public static IEnumerable<string> OutsideWindow(Window w)
    {
        var client = new Rect(w.ClientSize).Inflate(0.5);
        foreach (var c in Shown(w).OfType<Control>())
        {
            if (c is Window || c.GetVisualAncestors().Any(a => a is Popup or OverlayLayer)) continue;
            var r = InWindow(c, w);
            if (double.IsNaN(r.X)) continue;
            // What a clipping container (not a scroller: those are below) cuts off is not drawn: only its visible part
            // counts (the home page's background layer moves up with the scroll, under the page's clip).
            foreach (var clip in c.GetVisualAncestors().TakeWhile(a => a != w).OfType<Control>()
                         .Where(a => a.ClipToBounds && a is not ScrollViewer and not ScrollContentPresenter))
                r = r.Intersect(InWindow(clip, w));
            var scrolled = InsideScroller(c, w);
            // A sideways scroller (gallery tabs) shows the rest by scrolling sideways: only up and down count there.
            var sideways = c.GetVisualAncestors().TakeWhile(a => a != w).OfType<ScrollViewer>().FirstOrDefault()
                is { HorizontalScrollBarVisibility: not Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility: Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
            var bad = sideways ? r.Y < client.Y || r.Bottom > client.Bottom
                : scrolled ? r.X < client.X || r.Right > client.Right : !client.Contains(r);
            if (bad) yield return $"outside the window: {Name(c)} at {r.X:0},{r.Y:0} {r.Width:0}×{r.Height:0}";
        }
    }

    // ---- 3. overlapping controls --------------------------------------------------------------------------------

    private static bool IsInteractive(Visual v) =>
        v is Button or RadioButton or ToggleSwitch or TextBox or NumericUpDown or ComboBox or CheckBox;

    /// <summary>
    /// A modal layer (a dialog card over the dimmed window, class <c>modal</c>): while it is shown, the controls under it
    /// cannot be reached, so only the ones inside it are compared.
    /// </summary>
    public const string Modal = "modal";

    /// <summary>Two interactive controls (not one inside the other) that overlap.</summary>
    public static IEnumerable<string> OverlappingControls(Window w)
    {
        // An open flyout (the ⋮ menu) is over everything and closes on a tap outside: it is the layer then.
        var modal = (Visual?)Shown(w).OfType<FlyoutPresenter>().LastOrDefault()
            ?? Shown(w).OfType<StyledElement>().LastOrDefault(e => e.Classes.Contains(Modal)) as Visual;
        var items = Shown(w).Where(IsInteractive)
            .Where(v => modal is null || v.GetVisualAncestors().Contains(modal))
            .Where(v => !v.GetVisualAncestors().Any(IsInteractive))
            .Select(v => (v, r: Visible(v, w)))
            .Where(x => !double.IsNaN(x.r.X) && x.r.Width > 0 && x.r.Height > 0)
            .ToList();
        for (var i = 0; i < items.Count; i++)
        for (var j = i + 1; j < items.Count; j++)
        {
            var o = items[i].r.Intersect(items[j].r);
            var (a, b) = (items[i].v, items[j].v);
            if ((a is StyledElement sa && sa.Classes.Contains(OnTop) || b is StyledElement sb && sb.Classes.Contains(OnTop))
                && a.GetVisualParent() == b.GetVisualParent()) continue;
            if (o.Width > 1 && o.Height > 1)
                yield return $"overlap: {Name(items[i].v)} and {Name(items[j].v)}";
        }
    }

    // ---- 4. icon in an icon-only button ---------------------------------------------------------------------------

    /// <summary>A button that shows only an icon: the icon's centre is within 1 px of the button's centre.</summary>
    public static IEnumerable<string> IconsOffCentre(Window w)
    {
        foreach (var b in Shown(w).OfType<Button>().Where(b => !b.Classes.Contains(FreeContent)))
        {
            var shown = b.GetVisualDescendants().Where(IsShown).ToList();
            if (shown.OfType<TextBlock>().Any(t => !string.IsNullOrEmpty(t.Text))) continue;
            var icons = shown.OfType<LineIcon>().Where(i => i.Bounds.Width > 0).ToList();
            if (icons.Count != 1) continue;
            var ic = InWindow(icons[0], w).Center;
            var bc = InWindow(b, w).Center;
            if (Math.Abs(ic.X - bc.X) > Tolerance || Math.Abs(ic.Y - bc.Y) > Tolerance)
                yield return $"icon off centre: {Name(b)} by {ic.X - bc.X:0.#},{ic.Y - bc.Y:0.#} px";
        }
    }

    // ---- 4b. text in a button ----------------------------------------------------------------------------------

    /// <summary>A button with a one-line text label (not a link): the text line is vertically centred in the button.</summary>
    /// <summary>0.4.6: the contrast under which a button's label counts as not seen (0.4.5: «Додати» drawn in its own colour).</summary>
    public const double MinButtonTextContrast = 3.0;

    /// <summary>
    /// 0.4.6: a button whose label is (nearly) the colour of what is under it — the button's own background, or the
    /// nearest one behind it when the button has none.
    /// </summary>
    public static IEnumerable<string> ButtonTextUnseen(Window w)
    {
        foreach (var b in Shown(w).OfType<Button>().Where(b => b.IsEffectivelyEnabled && !b.Classes.Contains(FreeContent)))
        {
            foreach (var t in b.GetVisualDescendants().OfType<TextBlock>().Where(t => IsShown(t) && !string.IsNullOrWhiteSpace(t.Text)))
            {
                if (t.Foreground is not ISolidColorBrush fg || Behind(t, b) is not { } bg) continue;
                var c = Contrast(Over(fg.Color, bg), bg);
                if (c < MinButtonTextContrast) yield return $"button text not seen: {Name(b)} «{t.Text}» contrast {c:0.0}";
            }
        }
    }

    // The background inside the button (its template's border, its presenter, the button itself); none of its own — not
    // judged (a segment's pill or a row's highlight is drawn beside the label, not under it in the tree).
    private static Color? Behind(Visual v, Button button)
    {
        for (var p = v.GetVisualParent(); p is not null; p = p == button ? null : p.GetVisualParent())
        {
            var brush = p switch { Border x => x.Background, Panel x => x.Background, ContentPresenter x => x.Background, TemplatedControl x => x.Background, _ => null };
            if (brush is ISolidColorBrush s && s.Color.A > 200 && s.Opacity > 0.8) return s.Color;
            if (brush is ISolidColorBrush { Color.A: > 0 } || brush is not null and not ISolidColorBrush) return null; // see-through or a picture: not judged
        }
        return null;
    }

    private static Color Over(Color fg, Color? bg) => bg is not { } b || fg.A == 255 ? fg : Color.FromRgb(
        (byte)((fg.R * fg.A + b.R * (255 - fg.A)) / 255), (byte)((fg.G * fg.A + b.G * (255 - fg.A)) / 255), (byte)((fg.B * fg.A + b.B * (255 - fg.A)) / 255));

    private static double Contrast(Color a, Color? b)
    {
        static double L(Color c)
        {
            static double Ch(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }
        if (b is not { } bb) return 21;
        var (x, y) = (L(a), L(bb));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static IEnumerable<string> ButtonTextOffCentre(Window w)
    {
        foreach (var b in Shown(w).OfType<Button>().Where(b => b is not ToggleButton && !b.Classes.Contains("link") && !b.Classes.Contains("row")
                     && !b.Classes.Contains(FreeContent)))
        {
            var texts = b.GetVisualDescendants().OfType<TextBlock>().Where(t => IsShown(t) && !string.IsNullOrEmpty(t.Text)).ToList();
            if (texts.Count != 1 || texts[0].TextLayout.TextLines.Count != 1) continue;
            var t = texts[0];
            var line = t.TextLayout.TextLines[0];
            var ty = InWindow(t, w).Y + t.Padding.Top + line.Height / 2;
            var by = InWindow(b, w).Center.Y;
            if (Math.Abs(ty - by) > Tolerance)
                yield return $"button text off centre: {Name(b)} by {ty - by:0.#} px";
        }
    }

    /// <summary>
    /// 0.4.3: a button that centres its content has it in the middle across too (an icon and its label as one group —
    /// the photos' offer had its label pushed aside by an empty icon).
    /// </summary>
    public static IEnumerable<string> ButtonContentOffCentre(Window w)
    {
        foreach (var b in Shown(w).OfType<Button>().Where(b => b is not ToggleButton && b.HorizontalContentAlignment == Avalonia.Layout.HorizontalAlignment.Center
                     && !b.Classes.Contains("link") && !b.Classes.Contains(FreeContent)))
        {
            if (b.Presenter?.Child is not Control content || !IsShown(content)) continue;
            var cx = InWindow(content, w).Center.X;
            var bx = InWindow(b, w).Center.X;
            if (Math.Abs(cx - bx) > Tolerance)
                yield return $"button content off centre: {Name(b)} by {cx - bx:0.#} px across";
        }
    }

    // ---- 5. radio circle vs its label --------------------------------------------------------------------------

    /// <summary>A radio button's circle is on the line of its label: centre of the circle = centre of the first text line.</summary>
    public static IEnumerable<string> RadiosOffCentre(Window w)
    {
        foreach (var rb in Shown(w).OfType<RadioButton>().Where(r => !r.Classes.Contains("seg")))
        {
            var circle = rb.GetVisualDescendants().OfType<Ellipse>().Where(IsShown).OrderByDescending(e => e.Bounds.Width).FirstOrDefault();
            var text = rb.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => IsShown(t) && !string.IsNullOrEmpty(t.Text));
            if (circle is null || text is null) continue;
            var cy = InWindow(circle, w).Center.Y;
            var line = text.TextLayout.TextLines.FirstOrDefault();
            if (line is null) continue;
            var ty = InWindow(text, w).Y + text.Padding.Top + line.Height / 2;
            if (Math.Abs(cy - ty) > Tolerance)
                yield return $"radio off its label: {Name(rb)} circle {cy:0.#}, text {ty:0.#}";
        }
    }

    // ---- 6. toggle switch vs its row ---------------------------------------------------------------------------

    /// <summary>A toggle switch track is vertically centred in its row (the nearest Grid: label and switch side by side).</summary>
    public static IEnumerable<string> SwitchesOffCentre(Window w)
    {
        foreach (var ts in Shown(w).OfType<ToggleSwitch>())
        {
            var track = ts.GetVisualDescendants().OfType<Border>().Where(IsShown)
                .Where(b => b.Bounds.Width >= 30 && b.Bounds.Height >= 14 && b.Bounds.Height <= 30)
                .OrderBy(b => b.Bounds.Width).FirstOrDefault();
            // The row is the nearest Grid around the switch (label and switch side by side, as in the app).
            if (track is null || ts.GetVisualAncestors().OfType<Grid>().FirstOrDefault() is not Visual row) continue;
            var ty = InWindow(track, w).Center.Y;
            var ry = InWindow(row, w).Center.Y;
            if (Math.Abs(ty - ry) > Tolerance)
                yield return $"switch off its row: {Name(ts)} by {ty - ry:0.#} px";
        }
    }

    // ---- 7. number in a number box -------------------------------------------------------------------------------

    /// <summary>The number in a NumericUpDown is vertically centred in the box.</summary>
    public static IEnumerable<string> NumbersOffCentre(Window w)
    {
        foreach (var n in Shown(w).OfType<NumericUpDown>())
        {
            var presenter = n.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault(IsShown);
            if (presenter is null) continue;
            var line = presenter.TextLayout.TextLines.FirstOrDefault();
            if (line is null) continue;
            var ty = InWindow(presenter, w).Y + line.Height / 2;
            var ny = InWindow(n, w).Center.Y;
            if (Math.Abs(ty - ny) > Tolerance)
                yield return $"number off centre: {Name(n)} by {ty - ny:0.#} px";
            // The number must fit the room the spinner buttons leave (a 2-digit value shown as one digit).
            var box = presenter.GetVisualAncestors().OfType<ScrollContentPresenter>().FirstOrDefault() as Visual ?? presenter;
            if (presenter.TextLayout.WidthIncludingTrailingWhitespace > box.Bounds.Width + 0.5)
                yield return $"number cut: {Name(n)} needs {presenter.TextLayout.WidthIncludingTrailingWhitespace:0.#} px, has {box.Bounds.Width:0.#}";
        }
    }

    // ---- 8. segments ---------------------------------------------------------------------------------------------

    /// <summary>Segments sized by their text on purpose (the gallery's orientation filter, 10a/10u).</summary>
    public const string SizedByText = "pad";

    /// <summary>Segments of one group (RadioButton.seg with the same parent) have the same width.</summary>
    public static IEnumerable<string> UnevenSegments(Window w)
    {
        foreach (var group in Shown(w).OfType<RadioButton>().Where(r => r.Classes.Contains("seg") && !r.Classes.Contains(SizedByText)).GroupBy(r => r.GetVisualParent()))
        {
            var widths = group.Select(r => r.Bounds.Width).ToList();
            if (widths.Count > 1 && widths.Max() - widths.Min() > Tolerance)
                yield return $"uneven segments in {Name(group.First())}: {string.Join(", ", widths.Select(x => x.ToString("0.#")))}";
        }
    }

    // ---- 9. text in a drop-down list -------------------------------------------------------------------------------

    /// <summary>
    /// The text of a ComboBox (closed: its chosen item) and of every item of an open list is vertically centred
    ///. An item with two columns (name and resolution) has both lines centred.
    /// </summary>
    public static IEnumerable<string> ComboTextOffCentre(Window w)
    {
        foreach (var box in Shown(w).Where(v => v is ComboBox or ComboBoxItem).Cast<Control>())
        {
            // A closed box: only its own presenter (the open list is checked through its items).
            var texts = box.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => IsShown(t) && !string.IsNullOrEmpty(t.Text) && t.TextLayout.TextLines.Count == 1
                            && t.Bounds.Width > 0 && !t.GetVisualAncestors().TakeWhile(a => a != box).Any(a => a is Popup or ComboBoxItem)
                            && !t.Classes.Contains(MayWrap)); // an item with a help line under its name
            var by = InWindow(box, w).Center.Y;
            foreach (var t in texts)
            {
                var line = t.TextLayout.TextLines[0];
                var ty = InWindow(t, w).Y + t.Padding.Top + line.Height / 2;
                if (Math.Abs(ty - by) > Tolerance)
                    yield return $"drop-down text off centre: {Name(t)} by {ty - by:0.#} px";
            }
        }
    }

    // ---- 10. frame of a number box ---------------------------------------------------------------------------------

    /// <summary>Corner radius of number boxes, as TextBox and ComboBox.</summary>
    public const double NumberRadius = 8;

    /// <summary>
    /// A number box has round corners of <see cref="NumberRadius"/>; its focus/error ring (Border.numframe around it) is
    /// <see cref="NumberRadius"/> + 2 wide-cornered, 2 px, and not cut by any clipping ancestor; the spinner button at the
    /// right edge follows the corners (radius − 1), so its hover fill does not square them off.
    /// </summary>
    public static IEnumerable<string> NumberFramesWrong(Window w)
    {
        static bool Is(CornerRadius r, double v) => Math.Abs(r.TopLeft - v) < 0.01 && Math.Abs(r.TopRight - v) < 0.01
                                                    && Math.Abs(r.BottomLeft - v) < 0.01 && Math.Abs(r.BottomRight - v) < 0.01;
        foreach (var n in Shown(w).OfType<NumericUpDown>())
        {
            if (!Is(n.CornerRadius, NumberRadius))
                yield return $"number box corners: {Name(n)} has {n.CornerRadius}, expected {NumberRadius}";
            var last = n.GetVisualDescendants().OfType<RepeatButton>().Where(IsShown).OrderBy(b => InWindow(b, w).Right).LastOrDefault();
            if (last is not null && (Math.Abs(last.CornerRadius.TopRight - (NumberRadius - 1)) > 0.01 || Math.Abs(last.CornerRadius.BottomRight - (NumberRadius - 1)) > 0.01))
                yield return $"spinner button corners: {Name(n)} has {last.CornerRadius}, expected {NumberRadius - 1} on the right";
            if (n.GetVisualParent() is not Border ring || !ring.Classes.Contains("numframe")) continue;
            if (!Is(ring.CornerRadius, NumberRadius + 2) || ring.BorderThickness != new Thickness(2))
                yield return $"number ring: {Name(n)} has corners {ring.CornerRadius} and frame {ring.BorderThickness}, expected {NumberRadius + 2} and 2";
            var r = InWindow(ring, w);
            foreach (var clip in ring.GetVisualAncestors().TakeWhile(a => a != w && a is not ScrollContentPresenter).OfType<Control>().Where(a => a.ClipToBounds && a is not ScrollViewer))
            {
                if (!InWindow(clip, w).Inflate(0.5).Contains(r))
                    yield return $"number ring cut: {Name(n)} by {clip.GetType().Name}";
            }
        }
    }
}

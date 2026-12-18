using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Twp.App.Controls;
using Twp.Core.Engine;

namespace Twp.App.Views;

/// <summary>
/// 0.4.6: «що Laterna робить зараз» on «Канали» — in place of «Оновлено о … · Оновити»: while something works, a banner
/// (a ring turning around the work's icon, its text, the downloads' line and bar); nothing works — the row with
/// «Оновити» again. No ×: it shows as long as the work goes on. A warning (space) is a banner with the row under it.
/// </summary>
internal sealed class StatusLine : StackPanel
{
    private readonly Func<StatusNow> _wanted;
    private readonly Func<DateTimeOffset?> _lastSync;
    private readonly StatusPace _pace;
    private readonly Border _banner = new() { Name = "StatusBanner", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), MinHeight = 64,
        Padding = new Thickness(10, 10, 14, 10), Margin = new Thickness(0, 0, 0, 12) };
    private readonly Border _circle = new() { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), VerticalAlignment = VerticalAlignment.Top };
    private readonly LineIcon _icon = new() { Size = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Avalonia.Controls.Shapes.Path _ring = new() { Width = 40, Height = 40, StrokeThickness = 2, Data = Geometry.Parse("M 20,1 A 19,19 0 0 1 38.58,23.95"),
        RenderTransform = new RotateTransform(), RenderTransformOrigin = RelativePoint.Center, IsHitTestVisible = false };
    private readonly TextBlock _title = new() { Name = "StatusText", FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap,
        MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _second = new() { Name = "StatusSecond", FontSize = 12, LineHeight = 16, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-trim" } };
    private readonly ProgressBar _bar = new() { Height = 4, MinHeight = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 6, 0, 0), Minimum = 0, Maximum = 1 };
    private readonly Control _row;
    private readonly Grid _offer = new() { Name = "ShadeOffer", ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, -6, 0, 12), IsVisible = false };
    private Func<bool>? _offerWanted;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(0.5) };

    /// <param name="row">«Оновлено о … · Оновити» (shown when nothing works, and under a warning).</param>
    public StatusLine(Control row, Func<StatusNow> wanted, Func<DateTimeOffset?> lastSync, Func<DateTimeOffset> now)
    {
        _row = row;
        _wanted = wanted;
        _lastSync = lastSync;
        _pace = new StatusPace(now);
        Name = "StatusLine";
        _ring[!Shape.StrokeProperty] = _ring.GetResourceObservable("Accent").ToBinding();
        if (!Motion.Off) _ring.Classes.Add("spin");
        _circle.Child = new Grid { Children = { _icon } };
        var circleHost = new Grid { Width = 40, Height = 40, VerticalAlignment = VerticalAlignment.Top, Children = { _circle, _ring } };
        _second[!TextBlock.ForegroundProperty] = _second.GetResourceObservable("Muted").ToBinding();
        _bar[!ProgressBar.BackgroundProperty] = _bar.GetResourceObservable("Border").ToBinding();
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { _title, _second, _bar } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        Grid.SetColumn(texts, 1);
        grid.Children.AddRange([circleHost, texts]);
        _banner.Child = grid;
        _banner[!Border.BackgroundProperty] = _banner.GetResourceObservable("Surface").ToBinding();
        Avalonia.Automation.AutomationProperties.SetLiveSetting(_banner, Avalonia.Automation.AutomationLiveSetting.Off);
        Children.AddRange([_banner, _offer, row]);
        _tick.Tick += (_, _) => Update();
        AttachedToVisualTree += (_, _) => Update();
        DetachedFromVisualTree += (_, _) => _tick.Stop();
        Update();
    }

    /// <summary>
    /// Android 13+ without the permission: «Показувати це й у шторці» under the banner while it works (the permission is
    /// asked only by a tap on it); × — never again.
    /// </summary>
    public void OfferShade(Func<bool> wanted, Action ask, Action never)
    {
        _offerWanted = wanted;
        var link = new Button { Name = "ShadeOfferAsk", Classes = { "ghost" }, Width = double.NaN, HorizontalAlignment = HorizontalAlignment.Left, MinHeight = 40, Padding = new Thickness(8, 0),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { MixUi.Icon("Icon.bell", 16, "Accent"), new TextBlock { Text = T.Get("now.ntAsk"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Classes = { "may-wrap" } } } } };
        ((TextBlock)((StackPanel)link.Content).Children[1])[!TextBlock.ForegroundProperty] = link.GetResourceObservable("Accent").ToBinding();
        var no = new Button { Name = "ShadeOfferNo", Classes = { "ghost" }, Width = 40, Height = 40, Padding = default, Content = MixUi.Icon("Icon.x", 16, "Muted") };
        ((Control)no.Content).HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(no, T.Get("now.ntAskNo"));
        link.Click += (_, _) => { ask(); _offer.IsVisible = false; };
        no.Click += (_, _) => { never(); _offer.IsVisible = false; };
        Grid.SetColumn(no, 1);
        _offer.Children.AddRange([link, no]);
        Shown = StatusNow.Nothing with { Text = "\0" };                                  // shown again with the offer
        Update();
    }

    /// <summary>What it shows now (tests).</summary>
    internal StatusNow Shown { get; private set; } = StatusNow.Nothing;

    public void Update()
    {
        var s = _pace.Next(_wanted(), _lastSync());
        // The pace may hold a text back: looked at again soon while anything shows.
        if (s.Look == StatusLook.None) _tick.Stop(); else if (!_tick.IsEnabled && VisualRoot is not null) _tick.Start();
        if (s == Shown) return;
        Shown = s;
        var banner = s.Look != StatusLook.None;
        _banner.IsVisible = banner;
        _offer.IsVisible = s.Look == StatusLook.Work && _offerWanted?.Invoke() == true;
        _row.IsVisible = s.Look is StatusLook.None or StatusLook.Warn;                   // «Оновити» only when nothing works
        if (!banner) return;
        var warn = s.Look == StatusLook.Warn;
        var working = s.Look == StatusLook.Work;
        _banner[!Border.BorderBrushProperty] = _banner.GetResourceObservable(warn ? "WarnSoft" : "Border").ToBinding();
        _banner[!Border.BackgroundProperty] = _banner.GetResourceObservable(warn ? "WarnSoft" : "Surface").ToBinding();
        _circle[!Border.BackgroundProperty] = _circle.GetResourceObservable(warn ? "WarnSoft" : working ? "AccentSoft" : "Surface2").ToBinding();
        _icon[!LineIcon.DataProperty] = _icon.GetResourceObservable(s.Icon).ToBinding();
        _icon[!LineIcon.ForegroundProperty] = _icon.GetResourceObservable(warn ? "Warn" : working || s.Look == StatusLook.Done ? "Accent" : "Muted").ToBinding();
        _icon.Size = warn ? 24 : 16;
        _ring.IsVisible = working;
        _title.Text = s.Text;
        _title[!TextBlock.ForegroundProperty] = _title.GetResourceObservable(warn ? "Warn" : "Text").ToBinding();
        _second.Text = s.Second ?? "";
        _second.IsVisible = s.Second is not null;
        _bar.IsVisible = s.Share is not null;
        _bar.Value = s.Share ?? 0;
        _bar[!ProgressBar.ForegroundProperty] = _bar.GetResourceObservable(working ? "Accent" : "Muted").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(_banner, s.Spoken);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Mixes;
using Screens = Twp.Core.Mixes.Screens;

namespace Twp.App.Views;

/// <summary>
/// 0.3.0 (Д11б, К; 31t–31t12): a channel's page — @username and "N pictures in M mixes", "Delete", the hint about
/// choosing, the colour filter and the channel's gallery without ticks: a tap opens the picture's menu, a long press
/// starts choosing several (a bar of its own at the top, "Add to mix… (n)" at the bottom).
/// </summary>
public sealed class ChannelMixPageView : UserControl
{
    private readonly AppController _app;
    private readonly Screens _screens;
    private readonly MixStore _mixes;
    private readonly string _channel;
    private readonly Grid _info = new() { Name = "ChannelInfo", ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 0, 8, 0), MinHeight = 56 };
    private readonly TextBlock _counter = new() { Name = "ChannelInMixes", FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _delete = new() { Name = "ChannelDelete", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, Padding = new Thickness(12, 0) };
    private readonly Grid _hint = new() { Name = "SelectHint", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(16, 0, 16, 8) };
    private readonly Grid _selBar = new() { Name = "SelectionBar", ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = 56 };
    private readonly TextBlock _selCount = new() { Name = "SelectionCount", FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _footer;
    private readonly Button _addTo = new() { Name = "SelectionAdd", Classes = { "primary" }, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Button _colorButton = new() { Name = "ColorFilter", Height = 36, MinHeight = 0, MinWidth = 44, CornerRadius = new CornerRadius(18), Padding = new Thickness(10, 0, 8, 0), BorderThickness = new Thickness(1) };
    private readonly ScrollViewer _filterStrip = new() { Name = "FilterStrip", Margin = new Thickness(16, 0, 16, 0), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    private readonly HashSet<ColorTag> _colors = [];
    private readonly TextBlock _deleteLast = new() { Name = "DeleteLast", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, -4, 16, 8) };
    private readonly Border _selBarHost;

    public ChannelMixPageView(AppController app, Screens screens, MixStore mixes, string channel, bool hint)
    {
        _app = app;
        _screens = screens;
        _mixes = mixes;
        _channel = channel;
        Name = "ChannelMixPage";
        Gallery = new GalleryView(app, phone: true, onlyChannel: channel)
        {
            Local = new GalleryView.LocalSelection(),
            InMix = i => InMixKeys.Contains(i.Key),
            ExtraFilter = i => _colors.Count == 0 || _app.Engine.ColorOf(i)?.Tag is { } t && _colors.Contains(t),
        };
        // ⋮ of the page: "Select several" (the same as a long press).
        var at = new TextBlock { Text = "@" + channel, FontSize = 12, LineHeight = 16, Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis };
        var counterRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4 };
        Grid.SetColumn(_counter, 1);
        counterRow.Children.AddRange([MixUi.Icon("Icon.layers", 16, "Accent"), _counter]);
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { at, counterRow } };
        var delText = new TextBlock { Text = T.Get("chp.delete"), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Medium };
        delText[!TextBlock.ForegroundProperty] = delText.GetResourceObservable("Danger").ToBinding();
        _delete.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { MixUi.Icon("Icon.trash", 16, "Danger"), delText } };
        _delete.Click += (_, _) => DeleteRequested?.Invoke(_channel);
        Grid.SetColumn(_delete, 1);
        _info.Children.AddRange([left, _delete]);
        _deleteLast.Text = T.Get("chp.deleteLast");
        _deleteLast[!TextBlock.ForegroundProperty] = _deleteLast.GetResourceObservable("Muted").ToBinding();
        var hintText = MixUi.Muted(T.Get("chp.selHint"));
        Grid.SetColumn(hintText, 1);
        _hint.Children.AddRange([MixUi.Icon("Icon.info", 16, "Muted"), hintText]);
        _hint.IsVisible = hint;
        _colorButton.Click += (_, _) => ColorSheetRequested?.Invoke(this);
        var line = new Border { Width = 1, Height = 24, VerticalAlignment = VerticalAlignment.Center };
        line[!Border.BackgroundProperty] = line.GetResourceObservable("Border").ToBinding();
        _filterStrip.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { _colorButton, line, MixUi.OrientationPills(Twp.Core.ImageOrientation.All, o => Gallery.SetOrientation(o)) } };

        // The bar while choosing: ×, "Chosen: n", ⋮ (all / none / invert).
        var exit = new Button { Name = "SelectionExit", Classes = { "ghost" }, Width = 44, Height = 44, Content = MixUi.Icon("Icon.x", 24, "Text") };
        ((LineIcon)exit.Content).HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(exit, T.Get("sel.exit"));
        exit.Click += (_, _) => Gallery.StopSelecting();
        var more = new Button { Name = "SelectionMenu", Classes = { "ghost" }, Width = 44, Height = 44, Content = MixUi.Icon("Icon.dots", 24, "Text") };
        ((LineIcon)more.Content).HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(more, T.Get("gal.selMenuName"));
        more.Click += (_, _) => SelectionMenuRequested?.Invoke(more);
        _selCount.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(_selCount, 1);
        Grid.SetColumn(more, 2);
        _selBar.Children.AddRange([exit, _selCount, more]);
        _selBarHost = new Border { Child = _selBar, Padding = new Thickness(4, 0) };
        _selBarHost[!Border.BackgroundProperty] = _selBarHost.GetResourceObservable("AccentSoft").ToBinding();
        _selBarHost.IsVisible = false;

        _addTo.Click += (_, _) => AddRequested?.Invoke(Gallery.Local!.Chosen);
        _footer = new Border { Name = "SelectionFooter", BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 12), Child = _addTo, IsVisible = false };
        _footer[!Border.BackgroundProperty] = _footer.GetResourceObservable("Bg").ToBinding();
        _footer[!Border.BorderBrushProperty] = _footer.GetResourceObservable("Border").ToBinding();

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto") };
        var infoBox = new StackPanel { Children = { _info, _deleteLast } };
        Grid.SetRow(infoBox, 1);
        Grid.SetRow(_hint, 2);
        Grid.SetRow(_filterStrip, 3);
        Grid.SetRow(Gallery, 4);
        Grid.SetRow(_footer, 5);
        root.Children.AddRange([_selBarHost, infoBox, _hint, _filterStrip, Gallery, _footer]);
        Content = root;
        Gallery.SelectionModeChanged += on =>
        {
            _selBarHost.IsVisible = _footer.IsVisible = on;
            _info.IsVisible = !on;
            _deleteLast.IsVisible = !on && _app.Engine.Settings.AllChannels.Count <= 1;
            if (on) _hint.IsVisible = false;
            SelectionChanged?.Invoke(on);
            UpdateSelection();
        };
        Gallery.PicksChanged += UpdateSelection;
        _mixes.Changed += OnChanged;
        _screens.Changed += OnChanged;
        RefreshColorButton();
        Update();
    }

    public GalleryView Gallery { get; }
    public string Channel => _channel;
    internal IReadOnlyCollection<ColorTag> Colors => _colors;
    public bool Selecting => Gallery.Local?.Active == true;
    internal bool HintShown => _hint.IsVisible;

    public event Action<string>? DeleteRequested;
    public event Action<ChannelMixPageView>? ColorSheetRequested;
    public event Action<Control>? SelectionMenuRequested;
    public event Action<IReadOnlyList<ChannelImage>>? AddRequested;
    /// <summary>Choosing started / ended (the page's bar and the bottom bar hide while choosing).</summary>
    public event Action<bool>? SelectionChanged;

    private HashSet<string> InMixKeys { get; set; } = new(StringComparer.Ordinal);

    private void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { Update(); Gallery.RefreshMarks(); });

    public void OnClosed()
    {
        _mixes.Changed -= OnChanged;
        _screens.Changed -= OnChanged;
    }

    public void SetBottomInset(double inset)
    {
        _footer.Padding = new Thickness(16, 12, 16, 12 + inset);
        Gallery.SetBottomInset(_footer.IsVisible ? 0 : inset);
    }

    public void SetColors(IEnumerable<ColorTag> colors)
    {
        _colors.Clear();
        _colors.UnionWith(colors);
        RefreshColorButton();
        Gallery.Rebuild();
    }

    public void Update()
    {
        InMixKeys = [.. _mixes.All.SelectMany(_screens.PicturesOf).Where(i => i.Channel.Equals(_channel, StringComparison.OrdinalIgnoreCase)).Select(i => i.Key)];
        var (n, m) = ChannelsView.InMixes(_screens, _mixes, _channel);
        _counter.Text = ChannelsView.InMixesText(n, m);
        _counter[!TextBlock.ForegroundProperty] = _counter.GetResourceObservable(n > 0 ? "Text" : "Muted").ToBinding();
        // The only channel cannot go (27e).
        var only = _app.Engine.Settings.AllChannels.Count <= 1;
        _delete.IsEnabled = !only;
        _deleteLast.IsVisible = only && !Selecting;
        ToolTip.SetTip(_delete, only ? T.Get("chp.deleteLast") : null);
        Avalonia.Automation.AutomationProperties.SetHelpText(_delete, only ? T.Get("chp.deleteLast") : "");
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var n = Gallery.Local?.Count ?? 0;
        _selCount.Text = T.Get("sel.count", ("n", n));
        _addTo.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { MixUi.Icon("Icon.listPlus", 16, "OnAccent"), new TextBlock { Text = T.Get("sel.addTo", ("n", n)), VerticalAlignment = VerticalAlignment.Center } } };
        _addTo.IsEnabled = n > 0;
    }

    private void RefreshColorButton()
    {
        var on = _colors.Count > 0;
        _colorButton[!Button.BackgroundProperty] = this.GetResourceObservable(on ? "AccentSoft" : "Surface").ToBinding();
        _colorButton[!Button.BorderBrushProperty] = this.GetResourceObservable(on ? "Accent" : "Border").ToBinding();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (!on) row.Children.Add(MixUi.Icon("Icon.palette", 16, "Text"));
        else
        {
            var chosen = ColorSwatch.Order.Where(_colors.Contains).ToList();
            var stack = new Canvas { Width = 14 + 10 * (Math.Min(3, chosen.Count) - 1), Height = 14, VerticalAlignment = VerticalAlignment.Center };
            for (var i = 0; i < Math.Min(3, chosen.Count); i++) { var sw = new ColorSwatch(chosen[i], 14); Canvas.SetLeft(sw, i * 10); stack.Children.Add(sw); }
            row.Children.Add(stack);
        }
        row.Children.Add(new TextBlock { Text = T.Get("col.title") + (_colors.Count > 3 ? $" +{_colors.Count - 3}" : ""), FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(MixUi.Icon("Icon.chevDown", 16, "Text"));
        _colorButton.Content = row;
        Avalonia.Automation.AutomationProperties.SetName(_colorButton, on
            ? T.Get("col.name", ("list", string.Join(", ", ColorSwatch.Order.Where(_colors.Contains).Select(ColorSwatch.NameOf))))
            : T.Get("col.nameAny"));
    }
}

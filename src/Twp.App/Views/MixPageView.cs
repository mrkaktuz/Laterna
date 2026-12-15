using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Screens = Twp.Core.Mixes.Screens;

namespace Twp.App.Views;

/// <summary>
/// 0.3.0 (Д, 31m–31m11): a mix's page — the rule and the way of placing (an automatic mix) or "Add from channels"
/// (a static one), the count and the screen chip, the filters (colour, orientation) and the grid of its pictures; a tap
/// opens the view of the mix at that picture.
/// </summary>
public sealed class MixPageView : UserControl
{
    private readonly AppController _app;
    private readonly Screens _screens;
    private readonly MixStore _mixes;
    private readonly string _id;
    private readonly StackPanel _head = new() { Margin = new Thickness(16, 4, 16, 0) };
    private readonly StackPanel _top = new();
    private Grid? _filters;
    private readonly ItemsControl _grid = new() { Name = "MixGrid" };
    private readonly StackPanel _empty = new() { Name = "MixEmpty", Spacing = 8, Margin = new Thickness(32, 40, 32, 0), HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
    private readonly TextBlock _pending = new() { Name = "ColorPending", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _pendingRow = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(16, 8, 16, 0), IsVisible = false };
    private readonly Grid _root = new() { RowDefinitions = new RowDefinitions("Auto,*") };
    /// <summary>0.3.1: «Колір ▾ | Орієнтація ▾» (no albums in a mix).</summary>
    internal FilterStrip Strip { get; } = new(albums: false) { Margin = default };
    private ImageOrientation _orientation => Strip.Orientation;
    private IReadOnlyCollection<ColorTag> _colors => Strip.Colors;
    private IReadOnlyList<ChannelImage> _shown = [];
    private double _bottom;

    public MixPageView(AppController app, Screens screens, MixStore mixes, string id)
    {
        _app = app;
        _screens = screens;
        _mixes = mixes;
        _id = id;
        Name = "MixPage";
        _pending[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var spin = MixUi.Icon("Icon.loader", 16, "Muted");
        spin.Classes.Add("spin");
        Grid.SetColumn(_pending, 1);
        _pendingRow.Children.AddRange([spin, _pending]);
        Strip.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(Update);
        _grid.ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
        // The tiles are sized from the grid's width: a new width lays them out again.
        _grid.SizeChanged += (_, e) =>
        {
            if (Math.Abs(e.NewSize.Width - _tilesFor) < 1) return;
            _tilesFor = e.NewSize.Width;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _grid.ItemsSource = _shown.Chunk(Cols).ToList());
        };
        _grid.ItemTemplate = new FuncDataTemplate<ChannelImage[]>((row, _) => RowOf(row), supportsRecycling: false);
        var scroll = new ScrollViewer { Name = "MixScroll", Content = new StackPanel { Children = { _empty, _grid } }, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1);
        _root.Children.AddRange([_head, scroll]);
        Content = _root;
        _mixes.Changed += OnChanged;
        _screens.Changed += OnChanged;
    }

    internal string MixId => _id;
    internal Mix? Mix => _mixes.Find(_id);
    internal IReadOnlyList<ChannelImage> Shown => _shown;
    internal IReadOnlyCollection<ColorTag> Colors => _colors;

    public event Action<Mix>? RuleRequested;
    public event Action<Mix>? FitRequested;
    public event Action<Mix>? AddFromRequested;
    /// <summary>A tile: the view of the mix (the pictures as filtered now) at that picture.</summary>
    public event Action<Mix, IReadOnlyList<ChannelImage>, int>? ViewRequested;
    /// <summary>Windows 0.4.0: a picture's menu at its tile (the right button).</summary>
    public event Action<Mix, ChannelImage, Control>? TileMenuRequested;
    /// <summary>Windows 0.4.0: Delete on a tile — «Прибрати з добірки» (with «Скасувати»).</summary>
    public event Action<Mix, ChannelImage>? RemoveRequested;

    private void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Update);

    public void OnClosed()
    {
        _mixes.Changed -= OnChanged;
        _screens.Changed -= OnChanged;
    }

    public void SetBottomInset(double inset)
    {
        _bottom = inset;
        _grid.Margin = new Thickness(16, 12, 16, 16 + inset);
    }

    public void SetColors(IEnumerable<ColorTag> colors) => Strip.SetColors(colors);

    private string _countKey = "";

    /// <summary>
    /// 0.3.2: the engine changed (at most once a second) — the page follows when its
    /// count or what is downloaded changed (the grid is not made again for nothing).
    /// </summary>
    public void UpdateFromEngine()
    {
        if (Mix is not { } mix) return;
        var all = _screens.PicturesOf(mix);
        var notDl = all.Count(i => _app.Engine.PathOf(i) is null);
        var f = _app.Engine.Fill;
        var rest = notDl == 0 ? null : f.State == Twp.Core.Engine.FillState.Running || _app.Engine.DownloadingNow is not null
            ? T.Get("mix.dlNow", ("n", all.Count - notDl), ("total", all.Count)) : T.Get("mix.dlQueue", ("n", notDl));
        if ($"{all.Count}|{notDl}|{rest}" != _countKey) Update();
    }

    public void Update()
    {
        if (Mix is not { } mix) return;
        var all = _screens.PicturesOf(mix);
        // The filters: orientation, then colour (a picture whose colour is not known yet is left out and counted).
        var byOrientation = all.Where(i => ImageClassifier.Fits(i.Target, _orientation)).ToList();
        var unknown = _colors.Count > 0 ? byOrientation.Count(i => _app.Engine.ColorOf(i) is null) : 0;
        _shown = _colors.Count == 0 ? byOrientation : byOrientation.Where(i => _app.Engine.ColorOf(i)?.Tag is { } t && _colors.Contains(t)).ToList();
        BuildHead(mix, all);
        if (_filters is not null) _filters.IsVisible = all.Count > 0; // nothing to filter in an empty mix
        _pendingRow.IsVisible = unknown > 0;
        _pending.Text = T.Get("col.pending", ("n", unknown));
        _grid.ItemsSource = _shown.Chunk(Cols).ToList();
        _grid.Margin = new Thickness(16, 12, 16, 16 + _bottom);
        BuildEmpty(mix, all.Count, _shown.Count);
    }

    private void BuildHead(Mix mix, IReadOnlyList<ChannelImage> all)
    {
        _top.Children.Clear();
        var card = new StackPanel();
        if (mix.Auto)
        {
            card.Children.Add(CardRow("RuleRow", "Icon.wand", T.Get("mix.rule"), RuleSummary(mix), () => RuleRequested?.Invoke(mix), null));
            card.Children.Add(Line());
        }
        else
        {
            var add = new Button { Name = "AddFrom", MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { MixUi.Icon("Icon.plus", 16, "Text"), new TextBlock { Text = T.Get("mix.addFrom"), VerticalAlignment = VerticalAlignment.Center } } } };
            add.Click += (_, _) => AddFromRequested?.Invoke(mix);
            _top.Children.Add(add);
        }
        var fitValue = T.Get($"set.fitP.{FitKey(mix.Fit)}");
        card.Children.Add(CardRow("FitRow", "Icon.scan", T.Get("set.fitP"), fitValue, () => FitRequested?.Invoke(mix), T.Get("mix.fitName", ("value", fitValue))));
        var box = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), ClipToBounds = true, Child = card, Margin = new Thickness(0, mix.Auto ? 0 : 8, 0, 0) };
        box[!Border.BackgroundProperty] = box.GetResourceObservable("Surface").ToBinding();
        box[!Border.BorderBrushProperty] = box.GetResourceObservable("Border").ToBinding();
        _top.Children.Add(box);
        // The count (+ "N not downloaded yet") and the screen chip.
        var notDl = all.Count(i => _app.Engine.PathOf(i) is null);
        var count = all.Count > 0 ? T.Plural("mix.count", all.Count) : T.Get("mix.empty");
        // 0.3.2: what happens with the rest — downloading now, or waiting.
        var fill = _app.Engine.Fill;
        var rest = notDl == 0 ? null : fill.State == Twp.Core.Engine.FillState.Running || _app.Engine.DownloadingNow is not null
            ? T.Get("mix.dlNow", ("n", all.Count - notDl), ("total", all.Count)) : T.Get("mix.dlQueue", ("n", notDl));
        _countKey = $"{all.Count}|{notDl}|{rest}";
        var countText = new TextBlock { Name = "MixCount", Text = rest is not null ? $"{count} · {rest}" : count, FontSize = 13, LineHeight = 18,
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } };
        var countRow = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), ItemSpacing = 8, LineSpacing = 4, Children = { countText } };
        if (MixUi.ScreenChip(_screens, mix.Id, _app.Host.WindowLayout) is { } chip) countRow.Children.Add(chip);
        _top.Children.Add(countRow);
        // 0.3.5: a picture is removed in its view («Ще»), the grid has no menu.
        if (all.Count > 0) _top.Children.Add(MixUi.Hint("MixRemoveHint", T.Get(_app.Host.WindowLayout ? "win.removeHint" : "mix.removeHint"), new Thickness(0, 8, 0, 0)));
        if (_filters is null)
        {
            _filters = BuildFilters();
            _pendingRow.Margin = new Thickness(0, 8, 0, 0);
            _head.Children.AddRange([_top, _filters, _pendingRow]);
        }
    }

    /// <summary>The filter strip (made once: it lives as long as the page).</summary>
    private Grid BuildFilters() => new() { Margin = new Thickness(0, 12, 0, 0), Children = { Strip } };

    private void BuildEmpty(Mix mix, int total, int shown)
    {
        _empty.Children.Clear();
        _empty.IsVisible = shown == 0;
        if (shown > 0) return;
        string icon, title, body;
        Button? action = null;
        if (total > 0)
        {
            // The filters leave nothing.
            (icon, title, body) = ("Icon.palette", T.Get("col.none"), "");
            action = new Button { Name = "FiltersReset", Content = T.Get("col.reset"), MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Center };
            action.Click += (_, _) =>
            {
                Strip.SetColors([]);
                Strip.SetOrientation(ImageOrientation.All);
                Update();
            };
        }
        else if (mix.Auto)
        {
            (icon, title, body) = ("Icon.wand", T.Get("mix.ruleEmptyT"), T.Get("mix.ruleEmptyB"));
            action = new Button { Name = "EditRule", Content = T.Get("mix.editRule"), MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Center };
            action.Click += (_, _) => RuleRequested?.Invoke(mix);
        }
        else (icon, title, body) = ("Icon.layers", T.Get("mix.emptyT"), T.Get("mix.emptyB"));
        var i = MixUi.Icon(icon, 48, "Muted");
        i.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.Children.Add(i);
        _empty.Children.Add(new TextBlock { Text = title, FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        if (body.Length > 0)
        {
            var b = MixUi.Muted(body, 14, 20);
            b.TextAlignment = TextAlignment.Center;
            _empty.Children.Add(b);
        }
        if (action is not null) { action.Margin = new Thickness(0, 8, 0, 0); _empty.Children.Add(action); }
    }

    private double GridWidth => _grid.Bounds.Width > 0 ? _grid.Bounds.Width : (TopLevel.GetTopLevel(this)?.ClientSize.Width ?? 360) - 32;

    /// <summary>
    /// Three square tiles across a phone's grid; Windows 0.4.0: as many as fit, clamp(⌊(P − 28)/144⌋, 3, 12).
    /// </summary>
    internal int Cols => _app.Host.WindowLayout ? Math.Clamp((int)Math.Floor((GridWidth + 32 - 28) / 144), 3, 12) : 3;

    /// <summary>Square tiles across the grid's width, 4 apart.</summary>
    private double TileSize => Math.Max(48, Math.Floor((GridWidth - 4 * (Cols - 1)) / Cols));

    private double _tilesFor;

    private Control RowOf(ChannelImage[]? row)
    {
        if (row is null) return new Panel(); // a container between two lists
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",4,", Enumerable.Repeat("*", Cols))), Margin = new Thickness(0, 0, 0, 4) };
        for (var i = 0; i < row.Length; i++)
        {
            var image = row[i];
            var tile = new Panel();
            var size = TileSize;
            var pic = new MiniPicture(size, size, 6) { DecodeWidth = 280 };
            pic.ShowImage(image, _app.Engine);
            tile.Children.Add(pic);
            if (_app.Engine.PathOf(image) is null)
            {
                // Not downloaded yet: the pill at the bottom right.
                var pill = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 6, 6), Background = new SolidColorBrush(Color.FromArgb(158, 0, 0, 0)),
                    // 0.3.2: the arrow in the middle of its circle.
                    Child = new LineIcon { Name = "NotDownloaded", Size = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                ((LineIcon)pill.Child)[!LineIcon.DataProperty] = pill.GetResourceObservable("Icon.download").ToBinding();
                ToolTip.SetTip(pill, T.Get("tile.notDl"));
                tile.Children.Add(pill);
            }
            var button = new Button { Name = $"Tile_{image.MessageId}", Classes = { "free-content" }, Padding = default, Background = Brushes.Transparent, BorderThickness = default,
                HorizontalAlignment = HorizontalAlignment.Left, Width = size, Height = size, Content = tile };
            Avalonia.Automation.AutomationProperties.SetName(button, T.Get("player.viewFrom", ("channel", image.Channel), ("post", image.MessageId)));
            var index = _shown.ToList().FindIndex(x => x.Key == image.Key);
            button.Click += (_, _) => { if (Mix is { } m) ViewRequested?.Invoke(m, _shown, Math.Max(0, index)); };
            if (_app.Host.WindowLayout)
            {
                // Windows 0.4.0: the right button (or the menu key) — the picture's menu with «Прибрати з добірки».
                button.AddHandler(PointerPressedEvent, (_, e) =>
                {
                    if (!e.GetCurrentPoint(button).Properties.IsRightButtonPressed || Mix is not { } m) return;
                    e.Handled = true;
                    TileMenuRequested?.Invoke(m, image, button);
                }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
                button.KeyDown += (_, e) =>
                {
                    if (Mix is not { } m) return;
                    if (e.Key == Avalonia.Input.Key.Apps || e.Key == Avalonia.Input.Key.F10 && e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift)) { e.Handled = true; TileMenuRequested?.Invoke(m, image, button); }
                    else if (e.Key == Avalonia.Input.Key.Delete) { e.Handled = true; RemoveRequested?.Invoke(m, image); }
                };
            }
            Grid.SetColumn(button, i * 2);
            grid.Children.Add(button);
        }
        return grid;
    }

    private Control CardRow(string name, string icon, string title, string value, Action click, string? automation)
    {
        var circle = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Child = MixUi.Icon(icon, 20, "Accent") };
        ((LineIcon)circle.Child).HorizontalAlignment = HorizontalAlignment.Center;
        circle[!Border.BackgroundProperty] = circle.GetResourceObservable("AccentSoft").ToBinding();
        var valueText = new TextBlock { Text = value, FontSize = 12, LineHeight = 16, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "muted", "may-trim" } };
        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = title, FontWeight = FontWeight.SemiBold }, valueText } };
        var chev = MixUi.Icon("Icon.right", 16, "Muted");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        Grid.SetColumn(col, 1);
        Grid.SetColumn(chev, 2);
        grid.Children.AddRange([circle, col, chev]);
        var b = new Button { Name = name, Classes = { "free-content" }, MinHeight = 64, Padding = new Thickness(12, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default, Content = grid };
        if (automation is not null) Avalonia.Automation.AutomationProperties.SetName(b, automation);
        b.Click += (_, _) => click();
        return b;
    }

    private static Border Line()
    {
        var l = new Border { Height = 1 };
        l[!Border.BackgroundProperty] = l.GetResourceObservable("Border").ToBinding();
        return l;
    }

    internal static string FitKey(WallpaperFit fit) => fit switch
    {
        WallpaperFit.Fit => "fit", WallpaperFit.Stretch => "stretch", WallpaperFit.Tile => "tile", WallpaperFit.Center => "center", _ => "fill",
    };

    /// <summary>"All channels · new 10 · portrait" (+ the colour: one label, or "colours: N").</summary>
    internal static string RuleSummary(Mix mix)
    {
        if (mix.Rule is not { } r) return T.Get("mix.ruleSnap");
        var chans = r.AllChannels ? T.Get("rule.sumAll") : T.Get("rule.sumSome", ("n", r.Channels.Count));
        var take = r.Take == MixTake.Keywords ? T.Get("rule.word") : T.Get("rule.sumNew", ("n", r.Count));
        var orient = T.Get(r.Orientation switch { ImageOrientation.Portrait => "gal.f.port", ImageOrientation.Landscape => "gal.f.land", _ => "gal.f.all" });
        var sum = T.Get("rule.sum", ("chans", chans), ("take", take), ("orient", orient.ToLower(T.Culture)));
        if (r.Colors.Count == 1) sum += " · " + ColorSwatch.NameOf(r.Colors[0]).ToLower(T.Culture);
        else if (r.Colors.Count > 1) sum += " · " + T.Get("rule.sumColN", ("n", r.Colors.Count));
        return sum;
    }
}

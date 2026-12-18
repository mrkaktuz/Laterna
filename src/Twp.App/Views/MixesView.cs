using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Mixes;
using Screens = Twp.Core.Mixes.Screens;

namespace Twp.App.Views;

/// <summary>0.3.0: what the mixes' pages share — names, covers, the screen chip, the count line.</summary>
internal static class MixUi
{
    /// <summary>
    /// Windows 0.4.4: the row of what is open beside the list — AccentSoft under it,
    /// radius 12, a 3 px Accent bar on its left; one row at a time.
    /// </summary>
    internal static void MarkOpen(Button row, bool open)
    {
        row.Classes.Set("open", open);
        if (open)
        {
            row[!Button.BackgroundProperty] = row.GetResourceObservable("AccentSoft").ToBinding();
            row[!Button.BorderBrushProperty] = row.GetResourceObservable("Accent").ToBinding();
            row.BorderThickness = new Thickness(3, 0, 0, 0);
            row.CornerRadius = new CornerRadius(12);
        }
        else
        {
            row.ClearValue(Button.BackgroundProperty);
            row.Background = Brushes.Transparent;
            row.BorderThickness = default;
            row.CornerRadius = default;
        }
    }

    public static string NameOf(Mix m) => ScreensView.NameOf(m);

    /// <summary>The cover (56, radius 10): the first picture as the left half and the next two as squares on the right; grey with "layers" when empty.</summary>
    public static Control Cover(IReadOnlyList<ChannelImage> pictures, Twp.Core.Engine.WallpaperEngine engine, double size = 56, double radius = 10)
    {
        var shown = pictures.Take(3).ToList();
        var frame = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), ClipToBounds = true };
        frame[!Border.BackgroundProperty] = frame.GetResourceObservable("Surface2").ToBinding();
        if (shown.Count == 0)
        {
            var icon = new LineIcon { Size = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            icon[!LineIcon.DataProperty] = icon.GetResourceObservable("Icon.layers").ToBinding();
            icon[!LineIcon.ForegroundProperty] = icon.GetResourceObservable("Muted").ToBinding();
            frame.Child = icon;
            return frame;
        }
        if (shown.Count == 1)
        {
            var one = new MiniPicture(size, size, 0);
            one.ShowImage(shown[0], engine);
            frame.Child = one;
            return frame;
        }
        var half = (size - 2) / 2;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{half},2,{half}"), RowDefinitions = new RowDefinitions($"{half},2,{half}") };
        var left = new MiniPicture(half, size, 0);
        left.ShowImage(shown[0], engine);
        Grid.SetRowSpan(left, 3);
        grid.Children.Add(left);
        for (var i = 1; i < shown.Count; i++)
        {
            var m = new MiniPicture(half, half, 0);
            m.ShowImage(shown[i], engine);
            Grid.SetColumn(m, 2);
            Grid.SetRow(m, i == 1 ? 0 : 2);
            grid.Children.Add(m);
        }
        if (shown.Count == 2) { var g = new Border(); g[!Border.BackgroundProperty] = g.GetResourceObservable("Surface2").ToBinding(); Grid.SetColumn(g, 2); Grid.SetRow(g, 2); grid.Children.Add(g); }
        frame.Child = grid;
        return frame;
    }

    /// <summary>
    /// 0.3.1: «Індексую… знайдено N» (a spinning loader) while the channel's deep index is read, «Індекс у
    /// черзі» (a clock) while it waits; null when the index is complete.
    /// </summary>
    public static Control? IndexLine(Twp.Core.Engine.WallpaperEngine engine, string channel)
    {
        // 0.3.2: until its first pictures are here the channel cannot be used — «Готую перші картинки: N з 50».
        if (!engine.IsReady(channel) && engine.Status.ChannelProblems.ContainsKey(channel) == false)
        {
            var (here, need) = engine.Readiness(channel);
            var prepLine = new Grid { Name = "PrepLine", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4, Margin = new Thickness(0, 2, 0, 0) };
            var loader = Icon("Icon.loader", 16, "Accent");
            loader.Classes.Add("spin");
            // 0.4.3: before its first page there is nothing to count — «Читаю канал…», never «0 з 0».
            var prepText = new TextBlock { Text = need > 0 && here > 0 ? T.Get("ch.prep", ("n", here), ("total", need)) : T.Get("ch.firstRead"), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Classes = { "muted", "may-wrap" } };
            Grid.SetColumn(prepText, 1);
            prepLine.Children.AddRange([loader, prepText]);
            return prepLine;
        }
        if (engine.IndexingImages(channel) is not { } n) return null;
        var running = engine.DeepRunning;
        var line = new Grid { Name = "IndexLine", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4, Margin = new Thickness(0, 2, 0, 0) };
        var icon = Icon(running ? "Icon.loader" : "Icon.clock", 16, running ? "Accent" : "Muted");
        if (running) icon.Classes.Add("spin");
        var text = new TextBlock { Text = running ? T.Get("idx.run", ("n", n)) : T.Get("idx.queued"), FontSize = 12, LineHeight = 16,
            TextWrapping = TextWrapping.Wrap, Classes = { "muted", "may-wrap" } };
        Grid.SetColumn(text, 1);
        line.Children.AddRange([icon, text]);
        return line;
    }

    /// <summary>The key of <see cref="IndexLine"/> (a page rebuilds when it changes).</summary>
    public static string IndexKey(Twp.Core.Engine.WallpaperEngine engine, string channel) =>
        !engine.IsReady(channel) && !engine.Status.ChannelProblems.ContainsKey(channel) ? $"prep{engine.Readiness(channel).Here}"
        : engine.IndexingImages(channel) is { } n ? (engine.DeepRunning ? $"run{n}" : "queued") : "done";

    /// <summary>"On home" / "On lock" / "On both screens" (AccentSoft, an icon); null when no screen follows it.</summary>
    public static Control? ScreenChip(Screens screens, string mixId, bool desk = false)
    {
        var (home, lockScreen) = screens.Using(mixId);
        if (!home && !lockScreen) return null;
        var icon = new LineIcon { Size = 16, VerticalAlignment = VerticalAlignment.Center };
        icon[!LineIcon.DataProperty] = icon.GetResourceObservable(lockScreen && !home ? "Icon.lock" : desk ? "Icon.monitor" : "Icon.phone").ToBinding();
        icon[!LineIcon.ForegroundProperty] = icon.GetResourceObservable("Accent").ToBinding();
        var text = new TextBlock { Text = T.Get(home && lockScreen ? "mix.onBoth" : home ? (desk ? "win.mixOnDesk" : "mix.onHome") : "mix.onLock"), FontSize = 12, LineHeight = 16, FontWeight = FontWeight.Medium,
            VerticalAlignment = VerticalAlignment.Center };
        var chip = new Border { Name = "ScreenChip", CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { icon, text } } };
        chip[!Border.BackgroundProperty] = chip.GetResourceObservable("AccentSoft").ToBinding();
        return chip;
    }

    public static LineIcon Icon(string key, double size, string brush)
    {
        var icon = new LineIcon { Size = size, VerticalAlignment = VerticalAlignment.Center };
        icon[!LineIcon.DataProperty] = icon.GetResourceObservable(key).ToBinding();
        icon[!LineIcon.ForegroundProperty] = icon.GetResourceObservable(brush).ToBinding();
        return icon;
    }

    /// <summary>
    /// The filter strip's orientations as pills (36, radius 18, like "Colour"): All / Portrait / Landscape with their
    /// icons; the chosen one AccentSoft with an Accent frame.
    /// </summary>
    public static StackPanel OrientationPills(Twp.Core.ImageOrientation current, Action<Twp.Core.ImageOrientation> chosen)
    {
        var row = new StackPanel { Name = "OrientationPills", Orientation = Orientation.Horizontal, Spacing = 8 };
        var pills = new List<(Twp.Core.ImageOrientation O, Button B)>();
        void Paint(Twp.Core.ImageOrientation on)
        {
            foreach (var (o, b) in pills)
            {
                var sel = o == on;
                b[!Button.BackgroundProperty] = b.GetResourceObservable(sel ? "AccentSoft" : "Surface").ToBinding();
                b[!Button.BorderBrushProperty] = b.GetResourceObservable(sel ? "Accent" : "Border").ToBinding();
                b.Classes.Set("on", sel);
            }
        }
        foreach (var (o, key, icon) in new[] { (Twp.Core.ImageOrientation.All, "gal.f.all", (string?)null), (Twp.Core.ImageOrientation.Portrait, "gal.f.port", "Icon.rectV"),
                     (Twp.Core.ImageOrientation.Landscape, "gal.f.land", "Icon.rectH") })
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            if (icon is not null) content.Children.Add(Icon(icon, 16, "Text"));
            content.Children.Add(new TextBlock { Text = T.Get(key), FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Name = $"Orient_{o}", Height = 36, MinHeight = 0, CornerRadius = new CornerRadius(18), Padding = new Thickness(icon is null ? 14 : 10, 0, 14, 0),
                BorderThickness = new Thickness(1), VerticalContentAlignment = VerticalAlignment.Center, Content = content };
            Avalonia.Automation.AutomationProperties.SetName(b, T.Get(key));
            b.Click += (_, _) => { Paint(o); chosen(o); };
            pills.Add((o, b));
            row.Children.Add(b);
        }
        Paint(current);
        return row;
    }

    public static TextBlock Muted(string text, double size = 12, double line = 16) =>
        new() { Text = text, FontSize = size, LineHeight = line, TextWrapping = TextWrapping.Wrap, Classes = { "muted" } };

    /// <summary>0.3.5: a tip that stays — info 16 + 12/16 Muted, no frame.</summary>
    public static Grid Hint(string name, string text, Thickness margin)
    {
        var t = Muted(text);
        t.Name = name + "Text";
        Grid.SetColumn(t, 1);
        var g = new Grid { Name = name, ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, Margin = margin };
        g.Children.AddRange([Icon("Icon.info", 16, "Muted"), t]);
        return g;
    }
}

/// <summary>0.3.0 (Д): the "Mixes" tab — the built-in ones, then the person's own, and "New mix".</summary>
public sealed class MixesView : UserControl
{
    private readonly AppController _app;
    private readonly Screens _screens;
    private readonly MixStore _mixes;
    private readonly StackPanel _rows = new() { Name = "MixRows" };
    private readonly StackPanel _body;
    private readonly ScrollViewer _scroll;

    public MixesView(AppController app, Screens screens, MixStore mixes)
    {
        _app = app;
        _screens = screens;
        _mixes = mixes;
        Name = "MixesView";
        var card = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), ClipToBounds = true, Child = _rows };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("Border").ToBinding();
        // 0.3.5: where a mix goes on a screen (its page has no such action).
        _body = new StackPanel { Margin = new Thickness(16, 4, 16, 16), Children = { card, MixUi.Hint("MixPutHint", T.Get("mix.putHint"), new Thickness(4, 12, 4, 0)) } };
        _scroll = new ScrollViewer { Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Content = _scroll;
        _mixes.Changed += OnChanged;
        _screens.Changed += OnChanged;
    }

    public event Action<string>? MixRequested;
    public event Action? AddRequested;

    private void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Update);

    public void OnClosed()
    {
        _mixes.Changed -= OnChanged;
        _screens.Changed -= OnChanged;
    }

    /// <summary>0.3.2: the background download's banner at the top.</summary>
    internal void SetDownloadBanner(Control banner)
    {
        banner.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Insert(0, banner);
    }

    public void SetBottomInset(double inset) => _body.Margin = new Thickness(16, 4, 16, 16 + inset);

    public void ScrollToTop() => _scroll.Offset = default;

    public void Update()
    {
        _rows.Children.Clear();
        _rowsBy.Clear();
        var all = _mixes.All;
        foreach (var m in all)
        {
            if (_rows.Children.Count > 0) _rows.Children.Add(Line());
            _rows.Children.Add(Row(m));
        }
        _rows.Children.Add(Line());
        var custom = all.Count(m => m.Kind == MixKind.Custom);
        var full = custom >= Mix.MaxCustom;
        var plus = MixUi.Icon("Icon.plus", 24, full ? "Muted" : "Accent");
        var text = new TextBlock { Text = T.Get(full ? "mix.max" : "mix.add"), FontSize = full ? 13 : 14, LineHeight = full ? 18 : 20, FontWeight = full ? FontWeight.Normal : FontWeight.Medium,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        text[!TextBlock.ForegroundProperty] = text.GetResourceObservable(full ? "Muted" : "Accent").ToBinding();
        var addGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("56,*"), ColumnSpacing = 12 };
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(text, 1);
        addGrid.Children.AddRange([plus, text]);
        var add = new Button { Name = "MixAdd", Classes = { "row" }, MinHeight = 64, Padding = new Thickness(12, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default,
            IsEnabled = !full, Content = addGrid };
        add.Click += (_, _) => AddRequested?.Invoke();
        _rows.Children.Add(add);
        // 0.4.4: «Отримати добірку» — a shared mix by its link (or a QR on a phone).
        _rows.Children.Add(Line());
        var qr = MixUi.Icon("Icon.qr", 20, full ? "Muted" : "Accent");
        qr.HorizontalAlignment = HorizontalAlignment.Center;
        var getText = new TextBlock { Text = T.Get("mix.get"), FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        getText[!TextBlock.ForegroundProperty] = getText.GetResourceObservable(full ? "Muted" : "Accent").ToBinding();
        var getGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("56,*"), ColumnSpacing = 12 };
        Grid.SetColumn(getText, 1);
        getGrid.Children.AddRange([qr, getText]);
        var get = new Button { Name = "MixGet", Classes = { "row" }, MinHeight = 64, Padding = new Thickness(12, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default,
            IsEnabled = !full, Content = getGrid };
        get.Click += (_, _) => GetRequested?.Invoke();
        _rows.Children.Add(get);
    }

    /// <summary>0.4.4: «Отримати добірку» was tapped.</summary>
    public event Action? GetRequested;

    private static Border Line()
    {
        var l = new Border { Height = 1 };
        l[!Border.BackgroundProperty] = l.GetResourceObservable("Border").ToBinding();
        return l;
    }

    private string? _open;
    private readonly Dictionary<string, Button> _rowsBy = [];

    /// <summary>Windows 0.4.4: the mix open beside the list (null: none) — its row marked, also after the list is built again.</summary>
    internal void Highlight(string? mixId)
    {
        _open = mixId;
        foreach (var (id, row) in _rowsBy) MixUi.MarkOpen(row, id == mixId);
    }

    /// <summary>Tests: the mixes whose rows are marked open.</summary>
    internal IReadOnlyList<string> OpenRowsForTests => [.. _rowsBy.Where(r => r.Value.Classes.Contains("open")).Select(r => r.Key)];

    private Button Row(Mix m)
    {
        var pictures = _screens.PicturesOf(m);
        var name = new TextBlock { Text = MixUi.NameOf(m), FontSize = 16, LineHeight = 22, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-wrap" } };
        var count = pictures.Count > 0 ? T.Plural("mix.count", pictures.Count) : T.Get("mix.empty");
        var sub = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4, Margin = new Thickness(0, 2, 0, 0) };
        var subText = MixUi.Muted($"{count} · {T.Get(m.Auto ? "mix.auto" : "mix.static")}");
        subText.Classes.Add("may-wrap");
        Grid.SetColumn(subText, 1);
        sub.Children.AddRange([MixUi.Icon(m.Auto ? "Icon.wand" : "Icon.pin", 16, "Muted"), subText]);
        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, sub } };
        if (MixUi.ScreenChip(_screens, m.Id, _app.Host.WindowLayout) is { } chip) { chip.Margin = new Thickness(0, 6, 0, 0); col.Children.Add(chip); }
        var chev = MixUi.Icon("Icon.right", 20, "Muted");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,44"), ColumnSpacing = 12 };
        Grid.SetColumn(col, 1);
        Grid.SetColumn(chev, 2);
        chev.HorizontalAlignment = HorizontalAlignment.Center;
        var cover = MixUi.Cover(pictures, _app.Engine);
        cover.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.AddRange([cover, col, chev]);
        var row = new Button { Name = $"Mix_{m.Id}", Classes = { "row", "free-content" }, MinHeight = 84, Padding = new Thickness(12, 10, 0, 10), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default, Content = grid };
        Avalonia.Automation.AutomationProperties.SetName(row, $"{MixUi.NameOf(m)}, {count}");
        row.Click += (_, _) => MixRequested?.Invoke(m.Id);
        _rowsBy[m.Id] = row;
        if (m.Id == _open) MixUi.MarkOpen(row, true);
        return row;
    }
}

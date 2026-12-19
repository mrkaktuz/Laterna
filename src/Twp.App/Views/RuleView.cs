using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Screens = Twp.Core.Mixes.Screens;

namespace Twp.App.Views;

/// <summary>
/// 0.3.0 (Д): an automatic mix's rule — which channels, what to take (the newest N / by word), the
/// orientation, the colours (any of), per channel exceptions. Creating: "Create" in the footer; editing: every change
/// applies at once (a typed value a second after the last key). The footer counts what the rule takes now.
/// </summary>
public sealed class RuleView : UserControl
{
    private readonly AppController _app;
    private readonly Screens _screens;
    private readonly MixRule _rule;
    private readonly bool _creating;
    private readonly StackPanel _body = new() { Margin = new Thickness(16, 4, 16, 16) };
    private readonly TextBlock _found = new() { Name = "RuleFound", FontSize = 13, LineHeight = 18, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Button _create = new() { Name = "RuleCreate", Classes = { "primary" }, MinHeight = 44 };
    private readonly Border _footer;
    private readonly Grid _liveHint = MixUi.Hint("RuleLiveHint", T.Get("rule.liveHint"), new Thickness(0, 0, 0, 8));
    private readonly StackPanel _chips = new() { Name = "RuleChannelChips" };
    private readonly TextBlock _noChans = new() { Name = "RuleNoChans", FontSize = 12, LineHeight = 16, IsVisible = false };
    private readonly StackPanel _newestPanel = new();
    private readonly StackPanel _wordPanel = new();
    private readonly NumericUpDown _count = new() { Name = "RuleCount", Minimum = 1, Maximum = 100, Increment = 1, FormatString = "0", MinHeight = 44, Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _words = new() { Name = "RuleWords", MinHeight = 44, TextWrapping = TextWrapping.NoWrap };
    /// <summary>0.4.8: words the field does not take (too many, too long for a shared link) — the rule keeps its last ones.</summary>
    private readonly TextBlock _wordErr = new() { Name = "RuleWordsErr", Classes = { "errtext" }, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _perRows = new() { Name = "RulePerRows" };
    private readonly Avalonia.Threading.DispatcherTimer _debounce = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>0.3.1: the rule as it is now in the form (the tour's checklist).</summary>
    internal MixRule Current => Copy(_rule);

    /// <summary>Tests: the form's rule as if filled in by hand.</summary>
    internal void SetForTests(MixRule rule)
    {
        var r = Copy(rule);
        _rule.AllChannels = r.AllChannels; _rule.Channels = r.Channels; _rule.Take = r.Take; _rule.Count = r.Count; _rule.Orientation = r.Orientation;
        _rule.Keywords = r.Keywords; _rule.PerChannel = r.PerChannel; _rule.Colors = r.Colors;
    }

    /// <summary>0.3.1: the word hints under the field (tests).</summary>
    internal WordHintsRow? Hints { get; private set; }

    public RuleView(AppController app, Screens screens, MixRule rule, bool creating)
    {
        _app = app;
        _screens = screens;
        _rule = Copy(rule);
        _creating = creating;
        Name = "RuleView";
        _create.Content = T.Get("new.create");
        _create.Click += (_, _) => { if (Valid) CreateRequested?.Invoke(Copy(_rule)); };
        var footGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        Grid.SetColumn(_create, 1);
        _create.IsVisible = creating;
        footGrid.Children.AddRange([_found, _create]);
        _footer = new Border { Name = "RuleFooter", BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 10), Child = new StackPanel { Children = { _liveHint, footGrid } }, MinHeight = 56 };
        // 0.3.5: editing has no «Зберегти» — every change applies at once.
        _liveHint.IsVisible = !creating && Valid;
        _footer[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        _footer[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        var scroll = new ScrollViewer { Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetRow(_footer, 1);
        root.Children.AddRange([scroll, _footer]);
        Content = root;
        _debounce.Tick += (_, _) => { _debounce.Stop(); Apply(); };
        Build();
        Recount();
    }

    /// <summary>"Create" (creating): the rule as it is now.</summary>
    public event Action<MixRule>? CreateRequested;
    /// <summary>Editing: a change to apply (every change, at once).</summary>
    public event Action<MixRule>? Changed;
    /// <summary>A channel's own row: what to take from it (the channel, its current values).</summary>
    public event Action<string, ChannelSource?>? PerChannelRequested;

    internal MixRule Rule => Copy(_rule);

    /// <summary>Something was edited (creating: "Back" asks before dropping it).</summary>
    public bool Dirty { get; private set; }

    public bool Valid => _rule.AllChannels || _rule.Channels.Count > 0;

    public void SetBottomInset(double inset) => _footer.Padding = new Thickness(16, 10, 16, 10 + inset);

    /// <summary>A channel's own values came back from its dialog.</summary>
    public void SetPerChannel(string channel, ChannelSource? source)
    {
        _rule.PerChannel ??= new Dictionary<string, ChannelSource>(StringComparer.OrdinalIgnoreCase);
        if (source is null || source.IsEmpty) _rule.PerChannel.Remove(channel);
        else _rule.PerChannel[channel] = source;
        if (_rule.PerChannel.Count == 0) _rule.PerChannel = null;
        Touched(now: true);
        BuildPerRows();
    }

    private static MixRule Copy(MixRule r) => new()
    {
        AllChannels = r.AllChannels, Channels = [.. r.Channels], Take = r.Take, Count = r.Count, Orientation = r.Orientation, Keywords = r.Keywords,
        PerChannel = r.PerChannel is null ? null : new Dictionary<string, ChannelSource>(r.PerChannel, StringComparer.OrdinalIgnoreCase), Colors = [.. r.Colors],
    };

    private void Touched(bool now)
    {
        Dirty = true;
        _noChans.IsVisible = !Valid;
        _create.IsEnabled = Valid;
        _liveHint.IsVisible = !_creating && Valid;
        if (now) { _debounce.Stop(); Apply(); }
        else { _debounce.Stop(); _debounce.Start(); }
    }

    private void Apply()
    {
        Recount();
        if (!_creating && Valid) Changed?.Invoke(Copy(_rule));
    }

    private void Recount()
    {
        var probe = new Mix { Auto = true, Rule = Copy(_rule) };
        _found.Text = T.Get("rule.found", ("n", _screens.PicturesOf(probe).Count));
    }

    private static TextBlock Section(string text) =>
        new() { Text = text, FontSize = 13, LineHeight = 18, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 24, 0, 8), TextWrapping = TextWrapping.Wrap };

    private void Build()
    {
        var channels = _app.Engine.Settings.AllChannels;
        // 1. Channels.
        var first = Section(T.Get("rule.chans"));
        first.Margin = new Thickness(0, 8, 0, 8);
        _body.Children.Add(first);
        var group = "rulechans-" + Guid.NewGuid().ToString("N");
        var all = new RadioButton { Name = "RuleAll", GroupName = group, Content = T.Get("rule.all"), IsChecked = _rule.AllChannels, MinHeight = 44 };
        var some = new RadioButton { Name = "RuleSome", GroupName = group, Content = T.Get("rule.some"), IsChecked = !_rule.AllChannels, MinHeight = 44 };
        all.IsCheckedChanged += (_, _) => { if (all.IsChecked == true && !_rule.AllChannels) { _rule.AllChannels = true; _chips.IsVisible = false; BuildPerRows(); Touched(now: true); } };
        some.IsCheckedChanged += (_, _) => { if (some.IsChecked == true && _rule.AllChannels) { _rule.AllChannels = false; _chips.IsVisible = true; BuildPerRows(); Touched(now: true); } };
        _body.Children.AddRange([all, some]);
        var wrap = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var c in channels)
        {
            var chip = new Button { Name = $"RuleChan_{c}", Height = 36, CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 0), BorderThickness = new Thickness(1) };
            void Paint()
            {
                var on = _rule.Channels.Contains(c, StringComparer.OrdinalIgnoreCase);
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                if (on) row.Children.Add(MixUi.Icon("Icon.check", 16, "Accent"));
                row.Children.Add(new TextBlock { Text = "@" + c, FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
                chip.Content = row;
                chip[!Button.BackgroundProperty] = chip.GetResourceObservable(on ? "AccentSoft" : "Surface").ToBinding();
                chip[!Button.BorderBrushProperty] = chip.GetResourceObservable(on ? "Accent" : "Border").ToBinding();
            }
            Paint();
            // 0.3.2: a channel still getting its first pictures is not chosen yet (it is greyed, with why below).
            if (!_app.Engine.IsReady(c) && !_rule.Channels.Contains(c, StringComparer.OrdinalIgnoreCase)) { chip.IsEnabled = false; chip.Opacity = 0.5; }
            chip.Click += (_, _) =>
            {
                if (_rule.Channels.Contains(c, StringComparer.OrdinalIgnoreCase)) _rule.Channels.RemoveAll(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase));
                else _rule.Channels.Add(c);
                Paint();
                BuildPerRows();
                Touched(now: true);
            };
            wrap.Children.Add(chip);
        }
        _noChans.Text = T.Get("rule.noChans");
        _noChans[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Danger").ToBinding();
        _noChans.Margin = new Thickness(0, 6, 0, 0);
        _chips.Children.AddRange([wrap, _noChans]);
        foreach (var c in channels.Where(c => !_app.Engine.IsReady(c)))
            _chips.Children.Add(new TextBlock { Name = $"RuleNotReady_{c}", Text = T.Get("ch.notReady", ("channel", c)), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0), Classes = { "muted" } });
        _chips.IsVisible = !_rule.AllChannels;
        _body.Children.Add(_chips);

        // 2. What to take.
        _body.Children.Add(Section(T.Get("rule.take")));
        var takeSegs = new EvenGrid { Rows = 1 };
        var takeGroup = "ruletake-" + Guid.NewGuid().ToString("N");
        foreach (var (t, key) in new[] { (MixTake.Latest, "rule.newest"), (MixTake.Keywords, "rule.word") })
        {
            var b = new RadioButton { Name = $"RuleTake_{t}", Classes = { "seg" }, GroupName = takeGroup, Content = T.Get(key), IsChecked = _rule.Take == t };
            if (takeSegs.Children.Count == 0) b.Classes.Add("first");
            b.IsCheckedChanged += (_, _) =>
            {
                if (b.IsChecked != true || _rule.Take == t) return;
                _rule.Take = t;
                _newestPanel.IsVisible = t == MixTake.Latest;
                _wordPanel.IsVisible = t == MixTake.Keywords;
                Touched(now: true);
            };
            takeSegs.Children.Add(b);
        }
        _body.Children.Add(new Border { Classes = { "segs" }, Child = takeSegs });
        _count.Value = Math.Clamp(_rule.Count, 1, 100);
        _count.ValueChanged += (_, _) => { if (_count.Value is { } v) { _rule.Count = (int)v; Touched(now: false); } };
        _newestPanel.Children.AddRange([new TextBlock { Text = T.Get("rule.count"), FontSize = 13, Margin = new Thickness(0, 12, 0, 6) }, _count]);
        _words.Text = _rule.Keywords;
        _words.TextChanged += (_, _) =>
        {
            var problem = KeywordMatcher.FieldProblem(_words.Text);
            _wordErr.Text = problem is null ? "" : T.Get(problem, ("n", KeywordMatcher.MaxKeywords));
            _wordErr.IsVisible = problem is not null;
            if (problem is not null) return; // not taken: the rule keeps its last words
            _rule.Keywords = _words.Text ?? "";
            Touched(now: false);
        };
        _wordPanel.Children.Add(new Border { Height = 12 });
        _wordPanel.Children.Add(_words);
        _wordPanel.Children.Add(_wordErr);
        // 0.3.1: the words of all the rule's channels (off ones per channel left out), from their whole index.
        Hints = new WordHintsRow(_app, _words, () => [.. (_rule.AllChannels ? _app.Engine.Settings.AllChannels : _rule.Channels)
            .Where(c => _rule.PerChannel?.TryGetValue(c, out var own) != true || own?.Off != true)], T.Get("rule.suggName"), "rule.noCaptions");
        _wordPanel.Children.Add(Hints);
        _newestPanel.IsVisible = _rule.Take == MixTake.Latest;
        _wordPanel.IsVisible = _rule.Take == MixTake.Keywords;
        _body.Children.AddRange([_newestPanel, _wordPanel]);

        // 3. Orientation.
        _body.Children.Add(Section(T.Get("gal.f.orient")));
        var orient = new EvenGrid { Rows = 1 };
        var orientGroup = "ruleorient-" + Guid.NewGuid().ToString("N");
        foreach (var (o, key) in new[] { (ImageOrientation.All, "gal.f.all"), (ImageOrientation.Landscape, "gal.f.land"), (ImageOrientation.Portrait, "gal.f.port") })
        {
            var b = new RadioButton { Name = $"RuleOrient_{o}", Classes = { "seg" }, GroupName = orientGroup, Content = T.Get(key), IsChecked = _rule.Orientation == o };
            if (orient.Children.Count == 0) b.Classes.Add("first");
            b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true && _rule.Orientation != o) { _rule.Orientation = o; Touched(now: true); } };
            orient.Children.Add(b);
        }
        _body.Children.Add(new Border { Classes = { "segs" }, Child = orient });

        // 3а. Colour.
        _body.Children.Add(Section(T.Get("col.title")));
        var colors = new ColorChips(_rule.Colors, any: true, "RuleColors");
        colors.Changed += () => { _rule.Colors = [.. ColorSwatch.Order.Where(colors.Chosen.Contains)]; Touched(now: true); };
        _body.Children.Add(colors);
        var help = MixUi.Muted(T.Get("col.help"));
        help.Margin = new Thickness(0, 6, 0, 0);
        _body.Children.Add(help);

        // 4. Per channel.
        _body.Children.Add(Section(T.Get("rule.per")));
        var perCard = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true, Child = _perRows };
        perCard[!Border.BackgroundProperty] = perCard.GetResourceObservable("Surface").ToBinding();
        perCard[!Border.BorderBrushProperty] = perCard.GetResourceObservable("Border").ToBinding();
        _body.Children.Add(perCard);
        BuildPerRows();
        _noChans.IsVisible = !Valid;
        _create.IsEnabled = Valid;
        _liveHint.IsVisible = !_creating && Valid;
    }

    private void BuildPerRows()
    {
        _perRows.Children.Clear();
        var channels = _rule.AllChannels ? _app.Engine.Settings.AllChannels : _rule.Channels;
        foreach (var c in channels)
        {
            var own = _rule.PerChannel is { } map && map.TryGetValue(c, out var o) ? o : null;
            var value = own is null ? T.Get("rule.perSame")
                : own.Off == true ? T.Get("rule.perOff")
                : own.Mode == SourceMode.Keywords ? T.Get("rule.word").ToLower(T.Culture)
                : T.Get("rule.sumNew", ("n", own.LatestCount ?? _rule.Count));
            if (_perRows.Children.Count > 0)
            {
                var l = new Border { Height = 1 };
                l[!Border.BackgroundProperty] = l.GetResourceObservable("Border").ToBinding();
                _perRows.Children.Add(l);
            }
            var avatar = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), ClipToBounds = true,
                Child = new TextBlock { Text = c[..1].ToUpperInvariant(), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            avatar[!Border.BackgroundProperty] = avatar.GetResourceObservable("Surface2").ToBinding();
            if (_app.Engine.StoredAvatar(c) is { } file)
            {
                try { using var fs = File.OpenRead(file); avatar.Child = new Image { Source = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(fs, 64), Stretch = Stretch.UniformToFill }; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Avatar not shown ({ex.GetType().Name})."); }
            }
            var name = new TextBlock { Text = "@" + c, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Classes = { "may-trim" } };
            var val = new TextBlock { Text = value, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 10 };
            Grid.SetColumn(name, 1);
            Grid.SetColumn(val, 2);
            var chev = MixUi.Icon("Icon.right", 16, "Muted");
            Grid.SetColumn(chev, 3);
            grid.Children.AddRange([avatar, name, val, chev]);
            var row = new Button { Name = $"RulePer_{c}", Classes = { "free-content" }, MinHeight = 56, Padding = new Thickness(12, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default, Content = grid };
            Avalonia.Automation.AutomationProperties.SetName(row, $"@{c}: {value}");
            row.Click += (_, _) => PerChannelRequested?.Invoke(c, own);
            _perRows.Children.Add(row);
        }
    }
}

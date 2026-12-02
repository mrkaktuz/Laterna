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
/// 0.3.0 (Д11б, Ш; 31c–31e): a screen's card — its picture now with the "showcase" (icons and a dock on the home screen,
/// the time and date on the lock screen), what it shows, "Up next" and Back / Pause / Next.
/// </summary>
public sealed class ScreenCard : Border
{
    /// <summary>What the card shows (31a–31e).</summary>
    public enum CardState { NotSet, Mixes, Paused, Empty, Single, LikeHome, Off }

    /// <summary>0.3.2: the screen follows mixes but its first picture is not here yet («Готую першу картинку…»).</summary>
    internal bool Preparing { get; private set; }

    /// <summary>0.3.5: the card shows a picture (a tap on it opens the view).</summary>
    internal bool HasPicture { get; private set; }

    private readonly ScreensView _view;
    private readonly ScreenKind _screen;
    private readonly Button _change = new() { Name = "ChangeButton", Classes = { "ghost" }, MinHeight = 44, Width = double.NaN, Padding = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _bodyGrid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
    private readonly ContentControl _thumbSlot = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel _right = new() { Margin = new Thickness(14, 0, 10, 0) };
    private readonly TextBlock _line1 = new() { Name = "CardLine1", FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
        MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Grid _line2 = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4, Margin = new Thickness(0, 2, 0, 0) };
    private readonly LineIcon _line2Icon = new() { Size = 16, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _line2Text = new() { Name = "CardLine2", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _upNext = new() { Name = "UpNext", Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 10, 0, 6) };
    private readonly MiniPicture[] _next = [new(28, 50, 5), new(28, 50, 5), new(28, 50, 5)];
    private readonly StackPanel _buttons = new() { Name = "CardButtons", Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly Button _prev;
    private readonly Button _pause;
    private readonly Button _nextButton;
    private readonly LineIcon _pauseIcon = new() { Size = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _restore = new() { Name = "RestoreButton", MinHeight = 44, Padding = new Thickness(12, 6), HorizontalAlignment = HorizontalAlignment.Left,
        Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock _restoreText = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Classes = { "may-wrap" } };
    private MiniPicture? _picture;
    private Border? _placeholder;
    private readonly TextBlock _time = new() { FontWeight = FontWeight.Medium, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _date = new() { Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
    private bool _busy;
    private double _width;

    public ScreenCard(ScreensView view, ScreenKind screen)
    {
        _view = view;
        _screen = screen;
        Name = screen == ScreenKind.Home ? "HomeCard" : "LockCard";
        CornerRadius = new CornerRadius(16);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(14, 2, 4, 14);
        Margin = new Thickness(0, 0, 0, 12);
        this[!BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        this[!BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 48, ColumnSpacing = 8 };
        head.Children.Add(view.Icon(screen == ScreenKind.Home ? "Icon.phone" : "Icon.lock", 24, "Accent"));
        var title = new TextBlock { Text = T.Get(screen == ScreenKind.Home ? "scr.home" : "scr.lock"), FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(title, 1);
        head.Children.Add(title);
        _change[!Button.ForegroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        _change.Click += (_, _) => _view.RaiseChange(_screen);
        Grid.SetColumn(_change, 2);
        head.Children.Add(_change);

        _line2Text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        Grid.SetColumn(_line2Text, 1);
        _line2.Children.AddRange([_line2Icon, _line2Text]);
        var upLabel = new TextBlock { Text = T.Get("scr.upNext"), FontSize = 12, LineHeight = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 0) };
        upLabel[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        _upNext.Children.Add(upLabel);
        _upNext.Children.AddRange(_next);
        Avalonia.Automation.AutomationProperties.SetAccessibilityView(_upNext, Avalonia.Automation.AccessibilityView.Raw); // decoration for the screen reader

        var screenName = T.Get(screen == ScreenKind.Home ? "scr.homeS" : "scr.lockS");
        _prev = CircleButton("CardPrev", "Icon.prev", T.Get("scr.prevName", ("screen", screenName)), () => RunAsync(() => _view.Screens.BackAsync(_screen)));
        _pause = CircleButton("CardPause", null, "", () =>
        {
            _view.Screens.Pause(_screen, !_view.Screens.PlanOf(_screen).Paused);
            return Task.CompletedTask;
        });
        _pauseIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.pause").ToBinding();
        _pause.Content = _pauseIcon;
        _nextButton = CircleButton("CardNext", "Icon.next", T.Get("scr.nextName", ("screen", screenName)), () => RunAsync(() => _view.Screens.NextAsync(_screen)));
        _buttons.Children.AddRange([_prev, _pause, _nextButton]);

        var restoreGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6 };
        Grid.SetColumn(_restoreText, 1);
        restoreGrid.Children.AddRange([view.Icon("Icon.undo", 16, "Text"), _restoreText]);
        _restore.Content = restoreGrid;
        _restore.HorizontalContentAlignment = HorizontalAlignment.Left;
        _restore.Click += async (_, _) => await RunAsync(() => _view.Screens.BringBackAsync(_screen));

        _right.Children.AddRange([_line1, _line2, _upNext, _buttons, _restore]);
        Grid.SetColumn(_right, 1);
        _bodyGrid.Children.AddRange([_thumbSlot, _right]);
        Child = new StackPanel { Children = { head, _bodyGrid } };
        SizeChanged += (_, e) =>
        {
            // 412 wide and more: the larger picture (108 × 192).
            var wide = e.NewSize.Width >= 360;
            if (wide == _width >= 360 && _width > 0) return;
            _width = e.NewSize.Width;
            _picture = null;
            Update();
        };
    }

    public CardState State { get; private set; }

    /// <summary>Someone else's wallpaper is on this screen now ("Not from Laterna"); the next change by Laterna ends it.</summary>
    public bool External { get; private set; }

    internal bool? ExternalForTests { get; set; }

    /// <summary>
    /// 0.3.5 (owner's note 0.3.4-dev п. 10): «Добірка: Чорно-білі» — what the name is (Muted, regular), then the name.
    /// </summary>
    private void MixLine(IReadOnlyList<string> mixIds)
    {
        var names = _view.NamesOf(mixIds);
        _line1Plain = names;
        var label = new Avalonia.Controls.Documents.Run(T.Get(mixIds.Count > 1 ? "scr.mixesLabel" : "scr.mixLabel") + " ") { FontWeight = FontWeight.Normal };
        label[!Avalonia.Controls.Documents.TextElement.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        _line1.Inlines = [label, new Avalonia.Controls.Documents.Run(names)];
    }

    internal string Line1 => _line1Plain ?? _line1.Text ?? "";
    private string? _line1Plain;
    internal string Line2 => _line2Text.Text ?? "";
    internal int UpNextShown => _upNext.IsVisible ? _next.Count(n => n.IsVisible) : 0;
    internal bool NextEnabled => _nextButton.IsEnabled;
    internal string? PicturePath => _picture?.Path;
    internal bool RestoreShown => _restore.IsVisible;
    internal string RestoreText => _restoreText.Text ?? "";
    internal Button ChangeButton => _change;
    internal Button PrevButton => _prev;
    internal Button PauseButton => _pause;
    internal Button NextButton => _nextButton;
    internal Button RestoreButton => _restore;

    private Button CircleButton(string name, string? icon, string automation, Func<Task> click)
    {
        var b = new Button { Name = name, Width = 44, Height = 44, Padding = default, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        b[!Button.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        b[!Button.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        if (icon is not null) b.Content = _view.Icon(icon, 24, "Text");
        Avalonia.Automation.AutomationProperties.SetName(b, automation);
        b.Click += async (_, _) => await click();
        return b;
    }

    private async Task RunAsync(Func<Task<bool>> action)
    {
        if (_busy) return;
        _busy = true;
        Update();
        try { await action(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Screen change failed ({ex.GetType().Name})."); }
        finally { _busy = false; Update(); }
    }

    public void Update()
    {
        var screens = _view.Screens;
        var plan = screens.PlanOf(_screen);
        var current = screens.CurrentOf(_screen);
        var mode = plan.Mode;
        var homePlan = screens.PlanOf(ScreenKind.Home);
        var mixPlan = mode == ScreenMode.LikeHome ? homePlan : plan;
        // 0.3.2: a channel still getting its first pictures — the mix is not empty, it is coming («Готую першу картинку…»).
        var coming = mode == ScreenMode.Mixes && current is null && _view.App.Engine.Settings.AllChannels.Any(c => !_view.App.Engine.IsReady(c));
        var empty = mode == ScreenMode.Mixes && !coming && mixPlan.MixIds.Select(_view.Mixes.Find).All(m => m is null || screens.PicturesOf(m).Count == 0);
        State = mode switch
        {
            ScreenMode.None => CardState.NotSet,
            ScreenMode.Off => CardState.Off,
            ScreenMode.Single => CardState.Single,
            ScreenMode.LikeHome => CardState.LikeHome,
            _ => empty ? CardState.Empty : plan.Paused ? CardState.Paused : CardState.Mixes,
        };
        External = ExternalForTests ?? screens.External(_screen);
        _change.Content = T.Get(State == CardState.NotSet ? "scr.setup" : "scr.change");
        Avalonia.Automation.AutomationProperties.SetName(_change, State == CardState.NotSet ? T.Get("scr.setup")
            : T.Get("scr.changeName", ("screen", T.Get(_screen == ScreenKind.Home ? "scr.home" : "scr.lock"))));

        // The picture.
        var shown = State switch
        {
            CardState.NotSet or CardState.Off => null,
            CardState.LikeHome => screens.CurrentOf(ScreenKind.Home),
            _ => current,
        };
        var path = _view.PathOf(shown);
        // 0.3.2 (owner's note 0.3.1-dev пп. 19, 23; HANDOFF 18.8): set up, the first picture still coming.
        Preparing = State == CardState.Mixes && shown is null && !External;
        HasPicture = !(State is CardState.NotSet or CardState.Off || path is null || External);
        if (!HasPicture) ShowPlaceholder(State == CardState.NotSet);
        else ShowPicture(path!);
        _bodyGrid.ColumnDefinitions = new ColumnDefinitions("Auto,*");
        _bodyGrid.VerticalAlignment = VerticalAlignment.Top;
        _right.VerticalAlignment = State == CardState.NotSet ? VerticalAlignment.Center : VerticalAlignment.Top;

        // The lines.
        _line2Text[!TextBlock.ForegroundProperty] = this.GetResourceObservable(State == CardState.Empty ? "Warn" : "Muted").ToBinding();
        string? icon = null;
        _line1Plain = null;
        _line1.Inlines = null;
        switch (State)
        {
            case CardState.NotSet: _line1.Text = T.Get("src.notSet"); _line2Text.Text = T.Get("src.notSetHelp"); break;
            case CardState.Off: _line1.Text = T.Get("src.off"); _line2Text.Text = T.Get("src.offHelp"); break;
            case CardState.Single: _line1.Text = T.Get("src.one"); _line2Text.Text = T.Get("src.oneHelp"); break;
            case CardState.LikeHome: _line1.Text = T.Get("src.same"); _line2Text.Text = T.Get("src.sameHelp"); break;
            case CardState.Empty:
                MixLine(plan.MixIds);
                _line2Text.Text = T.Get(plan.MixIds.Count > 1 ? "src.emptyN" : "src.empty");
                icon = "Icon.warn";
                break;
            case CardState.Paused:
                MixLine(plan.MixIds);
                _line2Text.Text = T.Get("player.paused");
                icon = "Icon.pause";
                break;
            default:
                MixLine(plan.MixIds);
                // The parts never break inside: a line breaks only after " · ".
                var parts = new List<string> { T.Every(plan.IntervalMinutes), T.Get(plan.Order == QueueOrder.Newest ? "ord.newS" : "ord.randomS") };
                if (!Preparing && screens.NextAt(_screen) is { } at)
                {
                    var time = at < _view.Now ? _view.Now : at;
                    parts.Add(T.Get("scr.nextAt", ("time", T.Time(time))));
                }
                _line2Text.Text = string.Join(" · ", parts.Select(p => p.Replace(' ', ' ')));
                icon = "Icon.clock";
                break;
        }
        if (External)
        {
            _line2Text.Text = T.Get("src.external");
            icon = "Icon.info";
        }
        _line2Icon.IsVisible = icon is not null;
        _line2.ColumnSpacing = icon is not null ? 4 : 0;
        if (icon is not null)
        {
            _line2Icon[!LineIcon.DataProperty] = this.GetResourceObservable(icon).ToBinding();
            _line2Icon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(State == CardState.Empty ? "Warn" : "Muted").ToBinding();
        }

        // "Up next" and the buttons: a screen with mixes only.
        var withMixes = State is CardState.Mixes or CardState.Paused or CardState.Empty;
        var upcoming = withMixes && State != CardState.Empty ? screens.Upcoming(_screen, 3) : [];
        _upNext.IsVisible = upcoming.Count > 0;
        for (var i = 0; i < _next.Length; i++)
        {
            _next[i].IsVisible = i < upcoming.Count;
            _next[i].Show(i < upcoming.Count ? _view.PathOf(upcoming[i]) : null);
        }
        if (!_upNext.IsVisible && withMixes) _buttons.Margin = new Thickness(0, 12, 0, 0);
        else _buttons.Margin = default;
        _buttons.IsVisible = withMixes;
        _prev.IsEnabled = !_busy && screens.PeekPrevious(_screen) is not null;
        _nextButton.IsEnabled = !_busy && State != CardState.Empty && upcoming.Count > 0;
        _nextButton.Opacity = _prev.Opacity = 1;
        foreach (var b in new[] { _prev, _nextButton }) b.Opacity = b.IsEnabled || _busy ? 1 : 0.4;
        var paused = State == CardState.Paused || State == CardState.Empty && plan.Paused;
        _pauseIcon[!LineIcon.DataProperty] = this.GetResourceObservable(paused ? "Icon.play" : "Icon.pause").ToBinding();
        _pauseIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(paused ? "Accent" : "Text").ToBinding();
        _pause[!Button.BackgroundProperty] = this.GetResourceObservable(paused ? "AccentSoft" : "Surface").ToBinding();
        _pause[!Button.BorderBrushProperty] = this.GetResourceObservable(paused ? "Accent" : "Border").ToBinding();
        var screenName = T.Get(_screen == ScreenKind.Home ? "scr.homeS" : "scr.lockS");
        Avalonia.Automation.AutomationProperties.SetName(_pause, T.Get(paused ? "scr.playName" : "scr.pauseName", ("screen", screenName)));

        // "Bring back mix «X»" (one picture, set over mixes).
        var before = State == CardState.Single ? screens.MixesBefore(_screen) : null;
        var beforeMixes = before?.Select(_view.Mixes.Find).OfType<Mix>().ToList() ?? [];
        _restore.IsVisible = beforeMixes.Count > 0;
        _restore.IsEnabled = !_busy;
        if (beforeMixes.Count > 0)
            _restoreText.Text = beforeMixes.Count > 1
                ? T.Get("src.restoreN", ("name", ScreensView.NameOf(beforeMixes[0])), ("n", beforeMixes.Count - 1))
                : T.Get("src.restore", ("name", ScreensView.NameOf(beforeMixes[0])));

        // The lock screen's time and date over its picture.
        var now = _view.Now;
        _time.Text = now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        _date.Text = now.ToString("dddd, d MMMM", T.Culture);
    }

    private (double W, double H) Size => _width >= 360 ? (108, 192) : (96, 171);

    private void ShowPicture(string path)
    {
        var (w, h) = Size;
        if (_picture is null || Math.Abs(_picture.Width - w) > 0.5)
        {
            _picture = new MiniPicture(w, h, 14) { Name = "CardPicture", BoxShadow = BoxShadows.Parse("0 6 20 0 #38000000"), ClipToBounds = false };
            Showcase(_picture.Overlay, w, h);
            _picture.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
            _picture.Tapped += (_, _) => _view.RaisePreview(_screen);
            Avalonia.Automation.AutomationProperties.SetName(_picture, T.Get("scr.previewName", ("screen", T.Get(_screen == ScreenKind.Home ? "scr.home" : "scr.lock"))));
        }
        _placeholder = null;
        if (_thumbSlot.Content != _picture) _thumbSlot.Content = _picture;
        _picture.Show(path);
        _thumbSlot.VerticalAlignment = VerticalAlignment.Top;
    }

    private void ShowPlaceholder(bool notSet)
    {
        var (w, h) = notSet ? (44.0, 78.0) : Size;
        _picture = null;
        var icon = _view.Icon(External ? "Icon.info" : _screen == ScreenKind.Home ? "Icon.phone" : "Icon.lock", notSet ? 16 : 24, "Muted");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var content = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { icon } };
        if (Preparing)
        {
            // HANDOFF 18.8: no dashes, a loader and «Готую першу картинку…».
            var loader = _view.Icon("Icon.loader", 16, "Accent");
            loader.HorizontalAlignment = HorizontalAlignment.Center;
            loader.Classes.Add("spin");
            var prep = new TextBlock { Name = "CardPreparing", Text = T.Get("scr.prep"), FontSize = 12, LineHeight = 16, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0) };
            prep[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            var box = new Border { Name = "CardPlaceholder", Width = w, Height = h, CornerRadius = new CornerRadius(14),
                Child = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { loader, prep } } };
            box[!Border.BackgroundProperty] = this.GetResourceObservable("Surface2").ToBinding();
            _placeholder = box;
            _thumbSlot.Content = box;
            _thumbSlot.VerticalAlignment = VerticalAlignment.Top;
            return;
        }
        if (!notSet)
        {
            var label = new TextBlock { Text = State == CardState.Off ? T.Get("src.off") : External ? "" : T.Get("src.notSet"), FontSize = 12, LineHeight = 16, TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0) };
            label[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            content.Children.Add(label);
        }
        var dash = new Avalonia.Controls.Shapes.Rectangle { StrokeThickness = 1, StrokeDashArray = [4, 3], RadiusX = notSet ? 8 : 14, RadiusY = notSet ? 8 : 14, IsHitTestVisible = false };
        dash[!Avalonia.Controls.Shapes.Shape.StrokeProperty] = this.GetResourceObservable("BorderStrong").ToBinding();
        _placeholder = new Border { Name = "CardPlaceholder", Width = w, Height = h, CornerRadius = new CornerRadius(notSet ? 8 : 14), Child = new Panel { Children = { content, dash } } };
        _placeholder[!Border.BackgroundProperty] = this.GetResourceObservable("Surface2").ToBinding();
        _thumbSlot.Content = _placeholder;
        _thumbSlot.VerticalAlignment = notSet ? VerticalAlignment.Center : VerticalAlignment.Top;
    }

    /// <summary>The showcase over the picture (decoration): 4 × 2 icons and a dock, or the time and the date.</summary>
    private void Showcase(Panel overlay, double w, double h)
    {
        overlay.Children.Clear();
        foreach (var t in new[] { _time, _date }) (t.Parent as Panel)?.Children.Remove(t);
        if (_screen == ScreenKind.Lock)
        {
            _time.FontSize = w * 0.24;
            _time.LineHeight = w * 0.24 * 1.1;
            _date.FontSize = w * 0.075;
            _date.LineHeight = w * 0.075 * 1.3;
            _time.Effect = _date.Effect = new DropShadowEffect { BlurRadius = 6, OffsetX = 0, OffsetY = 1, Color = Color.FromArgb(90, 0, 0, 0) };
            overlay.Children.Add(new StackPanel { Margin = new Thickness(0, h * 0.13, 0, 0), VerticalAlignment = VerticalAlignment.Top, Children = { _time, _date } });
            return;
        }
        var white34 = new SolidColorBrush(Color.FromArgb(87, 255, 255, 255));
        var gap = w * 0.08;
        var icon = (w * 0.8 - 3 * gap) / 4;
        Border App() => new() { Width = icon, Height = icon, CornerRadius = new CornerRadius(icon * 0.3), Background = white34 };
        var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = 4, Rows = 2, Width = w * 0.8, Height = icon * 2 + w * 0.09, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, h * 0.22) };
        for (var i = 0; i < 8; i++) grid.Children.Add(App());
        var dockRow = new Avalonia.Controls.Primitives.UniformGrid { Columns = 4 };
        for (var i = 0; i < 4; i++) dockRow.Children.Add(App());
        var dock = new Border { Width = w * 0.88, Padding = new Thickness(w * 0.04), CornerRadius = new CornerRadius(w * 0.08), Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, h * 0.04), Child = dockRow };
        overlay.Children.Add(grid);
        overlay.Children.Add(dock);
    }
}

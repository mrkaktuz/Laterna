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
/// 0.3.0 (Ш): a screen's card — its picture now with the "showcase" (icons and a dock on the home screen,
/// the time and date on the lock screen), what it shows, "Up next" and Back / Pause / Next.
/// </summary>
public sealed class ScreenCard : Border
{
    /// <summary>What the card shows.</summary>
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
    private readonly MiniPicture[] _next;
    /// <summary>Windows 0.4.0: the card of a desktop window — "Desktop" with a monitor, 16:9 pictures.</summary>
    private readonly bool _desk;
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
    // Windows shows the person's own lock screen — Laterna waits; how to bring the pictures back.
    private readonly Border _modeBlock = new() { Name = "CardModeBlock", CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10), Margin = new Thickness(0, 12, 0, 0), IsVisible = false };
    private readonly TextBlock _modeTitle = new() { FontSize = 13, LineHeight = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _modeBody = new() { FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap };
    internal string? ModeForTests { get; set; }
    internal bool HeldByWindows => _modeBlock.IsVisible;
    private readonly Border _bgBlock = new() { Name = "CardBgBlock", CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10), Margin = new Thickness(0, 12, 0, 0), IsVisible = false };
    private readonly TextBlock _bgBody = new() { FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap };
    private readonly Button _lockMore = new() { Name = "CardLockMore", Classes = { "link" }, MinHeight = 44, Padding = new Thickness(0, 10), Margin = new Thickness(0, 0, 0, -10), HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };
    internal bool SwitchedShown => _bgBlock.IsVisible;
    internal string? SwitchedForTests { get; set; }
    internal string? DesktopModeForTests { get; set; }
    private readonly TextBlock _failNote = new() { Name = "CardFailNote", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 2, 0, 0), IsVisible = false };

    public ScreenCard(ScreensView view, ScreenKind screen)
    {
        _view = view;
        _screen = screen;
        _desk = view.App.Host.WindowLayout;
        _next = _desk ? [new(64, 36, 5), new(64, 36, 5), new(64, 36, 5)] : [new(28, 50, 5), new(28, 50, 5), new(28, 50, 5)];
        Name = screen == ScreenKind.Home ? "HomeCard" : "LockCard";
        CornerRadius = new CornerRadius(16);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(14, 2, 4, 14);
        Margin = new Thickness(0, 0, 0, 12);
        this[!BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        this[!BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 48, ColumnSpacing = 8 };
        head.Children.Add(view.Icon(screen == ScreenKind.Home ? _desk ? "Icon.monitor" : "Icon.phone" : "Icon.lock", 24, "Accent"));
        var title = new TextBlock { Text = ScreenTitle, FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold,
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

        var screenName = ScreenShort;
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

        _failNote.Text = T.Get("win.lk.failB");
        _failNote[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        if (_desk && screen == ScreenKind.Lock)
        {
            _modeBlock[!Border.BackgroundProperty] = this.GetResourceObservable("WarnSoft").ToBinding();
            _modeTitle[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Warn").ToBinding();
            var body = _modeBody;
            body.Text = T.Get("win.lk.modeB");
            var open = new Button { Name = "CardLockSettings", MinHeight = 36, Classes = { "outline" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = T.Get("win.lk.open"), VerticalAlignment = VerticalAlignment.Center }, view.Icon("Icon.ext", 16, "Text") } } };
            open.Click += (_, _) => _view.App.Host.OpenLockScreenSettings?.Invoke();
            var warn = view.Icon("Icon.warn", 16, "Warn");
            warn.VerticalAlignment = VerticalAlignment.Top;
            var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6 };
            Grid.SetColumn(_modeTitle, 1);
            titleRow.Children.AddRange([warn, _modeTitle]);
            body.Margin = new Thickness(22, 0, 0, 0);
            open.Margin = new Thickness(22, 4, 0, 0);
            _modeBlock.Child = new StackPanel { Spacing = 6, Children = { titleRow, body, open } };
        }
        if (_desk && screen == ScreenKind.Home)
        {
            // 0.4.1: Laterna switched Windows' background to "Picture" — says from what, until «Зрозуміло».
            _bgBlock[!Border.BackgroundProperty] = this.GetResourceObservable("Surface2").ToBinding();
            var info = view.Icon("Icon.info", 16, "Accent");
            info.VerticalAlignment = VerticalAlignment.Top;
            var bgTitle = new TextBlock { Text = T.Get("win.bg.switchedT"), FontSize = 13, LineHeight = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
            var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
            Grid.SetColumn(bgTitle, 1);
            titleRow.Children.AddRange([info, bgTitle]);
            _bgBody.Margin = new Thickness(24, 0, 0, 0);
            var settings = new Button { Name = "CardBgSettings", MinHeight = 36, Classes = { "outline" },
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = T.Get("win.lk.open"), VerticalAlignment = VerticalAlignment.Center }, view.Icon("Icon.ext", 16, "Text") } } };
            settings.Click += (_, _) => _view.App.Host.OpenBackgroundSettings?.Invoke();
            var ok = new Button { Name = "CardBgOk", MinHeight = 36, Classes = { "primary" }, Content = T.Get("win.bg.ok") };
            ok.Click += (_, _) => { _view.App.Host.AckDesktopSwitched?.Invoke(); Update(); };
            // A narrow card: the buttons go one under the other rather than out of it.
            var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { settings, ok } };
            _bgBlock.Child = new StackPanel { Spacing = 6, Children = { titleRow, _bgBody, row } };

            // 0.4.1: the person chose another mode in Windows after Laterna's picture — no change on schedule until
            // «Повернути Laterna» (an explicit «Next») or «Зображення» in Windows.
            _modeBlock[!Border.BackgroundProperty] = this.GetResourceObservable("WarnSoft").ToBinding();
            _modeTitle[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Warn").ToBinding();
            var warn = view.Icon("Icon.warn", 16, "Warn");
            warn.VerticalAlignment = VerticalAlignment.Top;
            var heldTitle = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6 };
            Grid.SetColumn(_modeTitle, 1);
            heldTitle.Children.AddRange([warn, _modeTitle]);
            _modeBody.Margin = new Thickness(22, 0, 0, 0);
            var heldSettings = new Button { Name = "CardBgHeldSettings", MinHeight = 36, Classes = { "outline" },
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = T.Get("win.lk.open"), VerticalAlignment = VerticalAlignment.Center }, view.Icon("Icon.ext", 16, "Text") } } };
            heldSettings.Click += (_, _) => _view.App.Host.OpenBackgroundSettings?.Invoke();
            var back = new Button { Name = "CardBgBack", MinHeight = 36, Classes = { "primary" }, Content = T.Get("win.bg.back") };
            back.Click += async (_, _) => await RunAsync(() => _view.Screens.NextAsync(ScreenKind.Home));
            // A narrow card: the buttons go one under the other rather than out of it.
            var heldRow = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { heldSettings, back } };
            _modeBlock.Child = new StackPanel { Spacing = 6, Children = { heldTitle, _modeBody, heldRow } };
        }
        if (_desk && screen == ScreenKind.Lock)
        {
            // 0.4.1: the rest of the lock screen (facts and tips, the sign-in background) is Windows' own.
            var moreText = new TextBlock { Text = T.Get("win.lk.more"), FontSize = 13, LineHeight = 18, FontWeight = FontWeight.Medium,
                TextDecorations = TextDecorations.Underline, VerticalAlignment = VerticalAlignment.Center };
            _lockMore.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { moreText, view.Icon("Icon.ext", 14, "Accent") } };
            ToolTip.SetTip(_lockMore, T.Get("win.lk.moreTip"));
            _lockMore.Click += (_, _) => _view.App.Host.OpenLockScreenSettings?.Invoke();
        }
        _right.Children.AddRange([_line1, _line2, _failNote, _upNext, _buttons, _modeBlock, _bgBlock, _restore, _lockMore]);
        Grid.SetColumn(_right, 1);
        _bodyGrid.Children.AddRange([_thumbSlot, _right]);
        Child = new StackPanel { Children = { head, _bodyGrid } };
        SizeChanged += (_, e) =>
        {
            if (_desk)
            {
                // The picture follows the window's height; the layout the card's width (beside or over the text).
                if (Math.Abs(e.NewSize.Width - _width) < 0.5 && Math.Abs(DeskSize().W - (_picture?.Width ?? 0)) < 0.5) return;
                _width = e.NewSize.Width;
                _picture = null;
                Update();
                return;
            }
            // 412 wide and more: the larger picture (108 × 192).
            var wide = e.NewSize.Width >= 360;
            if (wide == _width >= 360 && _width > 0) return;
            _width = e.NewSize.Width;
            _picture = null;
            Update();
        };
    }

    /// <summary>"Home screen" / "Desktop" (Windows) / "Lock screen".</summary>
    private string ScreenTitle => T.Get(_screen == ScreenKind.Home ? _desk ? "win.desk" : "scr.home" : "scr.lock");

    /// <summary>The screen's name inside other texts ("Next: Desktop").</summary>
    private string ScreenShort => _screen == ScreenKind.Home && _desk ? T.Get("win.desk") : T.Get(_screen == ScreenKind.Home ? "scr.homeS" : "scr.lockS");

    /// <summary>
    /// The picture at the main monitor's proportions (16:9 when not known), its height th = clamp(H·0.3,
    /// 160, 280) of the window's height.
    /// </summary>
    private (double W, double H) DeskSize()
    {
        var h = TopLevel.GetTopLevel(this)?.ClientSize.Height ?? 688;
        var th = Math.Clamp(h * 0.3, 160, 280);
        var ratio = _view.App.Host.DesktopRatio?.Invoke() is > 0.5 and < 4 and var r ? r : 16.0 / 9;
        return (Math.Round(th * ratio), Math.Round(th));
    }

    /// <summary>The picture beside the text when 260 are left for it, else over it.</summary>
    private bool DeskBeside => _width - 18 - DeskSize().W - 14 >= 260;

    public CardState State { get; private set; }

    /// <summary>Someone else's wallpaper is on this screen now ("Not from Laterna"); the next change by Laterna ends it.</summary>
    public bool External { get; private set; }

    internal bool? ExternalForTests { get; set; }

    /// <summary>
    /// 0.3.5: «Добірка: Чорно-білі» — what the name is (Muted, regular), then the name.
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
        if (_desk) ToolTip.SetTip(b, automation); // The three icon buttons say what they do on a PC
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

    /// <summary>A policy of this PC forbids changing the lock screen.</summary>
    internal bool Blocked { get; private set; }

    /// <summary>Windows refused the lock screen's last change (tests set it).</summary>
    internal (DateTimeOffset At, string Reason)? FailureForTests { get; set; }

    public void Update()
    {
        var screens = _view.Screens;
        Blocked = _desk && _screen == ScreenKind.Lock && _view.App.Host.LockScreenBlocked?.Invoke() == true;
        if (Blocked) { ShowBlocked(); return; }
        _change.IsEnabled = true;
        _change.Opacity = 1;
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
            : T.Get("scr.changeName", ("screen", ScreenTitle)));

        // The picture.
        var shown = State switch
        {
            CardState.NotSet or CardState.Off => null,
            CardState.LikeHome => screens.CurrentOf(ScreenKind.Home),
            _ => current,
        };
        var path = _view.PathOf(shown);
        // 0.3.2: set up, the first picture still coming.
        Preparing = State == CardState.Mixes && shown is null && !External;
        HasPicture = !(State is CardState.NotSet or CardState.Off || path is null || External);
        if (!HasPicture) ShowPlaceholder(State == CardState.NotSet);
        else ShowPicture(path!);
        if (_desk && !DeskBeside)
        {
            // The picture over the text (12 between).
            _bodyGrid.ColumnDefinitions = new ColumnDefinitions("*");
            _bodyGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetColumn(_right, 0);
            Grid.SetRow(_right, 1);
            _right.Margin = new Thickness(0, 12, 10, 0);
            _thumbSlot.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            _bodyGrid.ColumnDefinitions = new ColumnDefinitions("Auto,*");
            _bodyGrid.RowDefinitions = new RowDefinitions("Auto");
            Grid.SetColumn(_right, 1);
            Grid.SetRow(_right, 0);
            _right.Margin = new Thickness(14, 0, 10, 0);
        }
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
            case CardState.LikeHome: _line1.Text = T.Get(_desk ? "win.same" : "src.same"); _line2Text.Text = T.Get(_desk ? "win.sameHelp" : "src.sameHelp"); break;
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
        // The person's own lock screen in Windows after Laterna's picture — no automatic change until "Next".
        var other = _desk && _screen == ScreenKind.Lock && State is CardState.Mixes or CardState.Paused or CardState.LikeHome && current is not null
            ? ModeForTests ?? _view.App.Host.LockScreenOtherMode?.Invoke() : null;
        _modeBlock.IsVisible = other is not null;
        // 0.4.1: the desktop — the person's own mode in Windows after Laterna's picture: no automatic change.
        var deskOther = _desk && _screen == ScreenKind.Home && State is CardState.Mixes && current is not null
            ? DesktopModeForTests ?? _view.App.Host.DesktopOtherMode?.Invoke() : null;
        if (deskOther is not null)
        {
            _line2Text.Text = T.Get("win.lk.held");
            icon = "Icon.pause";
            _modeBlock.IsVisible = true;
            _modeTitle.Text = T.Get("win.bg.heldT", ("mode", T.Get(deskOther switch { "slideshow" => "win.bg.slide", "spotlight" => "win.bg.spot", _ => "win.bg.color" })));
            _modeBody.Text = T.Get("win.bg.heldB");
        }
        var switched = _desk && _screen == ScreenKind.Home && deskOther is null ? SwitchedForTests ?? _view.App.Host.DesktopSwitchedFrom?.Invoke() : null;
        _bgBlock.IsVisible = switched is not null;
        if (switched is not null)
            _bgBody.Text = T.Get("win.bg.switchedB", ("mode", T.Get(switched switch { "slideshow" => "win.bg.slide", "spotlight" => "win.bg.spot", _ => "win.bg.color" })));
        _lockMore.IsVisible = _desk && _screen == ScreenKind.Lock && other is null;
        if (other is not null)
        {
            _modeTitle.Text = T.Get(other == "slideshow" ? "win.lk.slideT" : "win.lk.spotT");
            // A slideshow stays on after a set, and "Same as desktop" has no "Next" of its own: no "Next" in the text there.
            _modeBody.Text = T.Get(other == "slideshow" || State == CardState.LikeHome ? "win.lk.slideB" : "win.lk.modeB");
            _line2Text.Text = T.Get("win.lk.held");
            icon = "Icon.pause";
        }
        // "Same as desktop" — Windows refused the desktop's picture on the lock screen; again with the next desktop change.
        if (_desk && _screen == ScreenKind.Lock && State == CardState.LikeHome && _view.App.Host.LockLikeDesktopFailedAt?.Invoke() is not null)
        {
            _line2Text.Text = T.Get("win.lk.failSame");
            _line2Text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Danger").ToBinding();
            icon = "Icon.alert";
        }
        // Windows did not take the lock screen's picture — when it is tried again; the desktop goes on.
        _failNote.IsVisible = false;
        if (_desk && _screen == ScreenKind.Lock && (FailureForTests ?? screens.FailureOf(ScreenKind.Lock)) is { } failure && State is CardState.Mixes or CardState.Paused)
        {
            var again = failure.At + TimeSpan.FromMinutes(plan.IntervalMinutes);
            _line2Text.Text = T.Get("win.lk.fail", ("time", T.Time(again < _view.Now ? _view.Now : again)));
            _line2Text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Danger").ToBinding();
            icon = "Icon.alert";
            _failNote.IsVisible = true;
        }
        _line2Icon.IsVisible = icon is not null;
        _line2.ColumnSpacing = icon is not null ? 4 : 0;
        if (icon is not null)
        {
            _line2Icon[!LineIcon.DataProperty] = this.GetResourceObservable(icon).ToBinding();
            _line2Icon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(_failNote.IsVisible || icon == "Icon.alert" ? "Danger" : State == CardState.Empty ? "Warn" : "Muted").ToBinding();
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
        var screenName = ScreenShort;
        Avalonia.Automation.AutomationProperties.SetName(_pause, T.Get(paused ? "scr.playName" : "scr.pauseName", ("screen", screenName)));
        if (_desk) ToolTip.SetTip(_pause, T.Get(paused ? "scr.playName" : "scr.pauseName", ("screen", screenName)));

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

    /// <summary>«Заборонено на цьому ПК» — a placeholder with a crossed lock, no buttons, «Змінити» off (40 %).</summary>
    private void ShowBlocked()
    {
        _lockMore.IsVisible = false; // forbidden on this PC: nothing to adjust in Windows either
        State = CardState.Off;
        HasPicture = false;
        Preparing = false;
        _picture = null;
        var (w, h) = Size;
        var icon = _view.Icon("Icon.lockOff", 24, "Muted");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var dash = new Avalonia.Controls.Shapes.Rectangle { StrokeThickness = 1, StrokeDashArray = [4, 3], RadiusX = 14, RadiusY = 14, IsHitTestVisible = false };
        dash[!Avalonia.Controls.Shapes.Shape.StrokeProperty] = this.GetResourceObservable("BorderStrong").ToBinding();
        _placeholder = new Border { Name = "CardPlaceholder", Width = w, Height = h, CornerRadius = new CornerRadius(14), Child = new Panel { Children = { icon, dash } } };
        _placeholder[!Border.BackgroundProperty] = this.GetResourceObservable("Surface2").ToBinding();
        _thumbSlot.Content = _placeholder;
        _line1Plain = null;
        _line1.Inlines = null;
        _line1.Text = T.Get("win.lk.policyT");
        _line2Text.Text = T.Get("win.lk.policyB");
        _line2Text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        _line2Icon.IsVisible = false;
        _line2.ColumnSpacing = 0;
        _failNote.IsVisible = _upNext.IsVisible = _buttons.IsVisible = _restore.IsVisible = _modeBlock.IsVisible = false;
        _change.Content = T.Get("scr.change");
        _change.IsEnabled = false;
        _change.Opacity = 0.4;
    }

    private (double W, double H) Size => _desk ? DeskSize() : _width >= 360 ? (108, 192) : (96, 171);

    private void ShowPicture(string path)
    {
        var (w, h) = Size;
        if (_picture is null || Math.Abs(_picture.Width - w) > 0.5)
        {
            _picture = new MiniPicture(w, h, 14) { Name = "CardPicture", BoxShadow = BoxShadows.Parse("0 6 20 0 #38000000"), ClipToBounds = false };
            Showcase(_picture.Overlay, w, h);
            _picture.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
            _picture.Tapped += (_, _) => _view.RaisePreview(_screen);
            Avalonia.Automation.AutomationProperties.SetName(_picture, T.Get("scr.previewName", ("screen", ScreenTitle)));
        }
        _placeholder = null;
        if (_thumbSlot.Content != _picture) _thumbSlot.Content = _picture;
        _picture.Show(path);
        _thumbSlot.VerticalAlignment = VerticalAlignment.Top;
    }

    private void ShowPlaceholder(bool notSet)
    {
        var (w, h) = notSet ? _desk ? (Math.Round(Size.W * 0.5), Math.Round(Size.H * 0.5)) : (44.0, 78.0) : Size;
        _picture = null;
        var icon = _view.Icon(External ? "Icon.info" : _screen == ScreenKind.Home ? _desk ? "Icon.monitor" : "Icon.phone" : "Icon.lock", notSet ? 16 : 24, "Muted");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var content = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { icon } };
        if (Preparing)
        {
            // No dashes, a loader and «Готую першу картинку…».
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

    /// <summary>
    /// decoration, not for the screen reader: the desktop — a taskbar of 7 % of the height (#18161C 55 %) with 6
    /// squares in the middle and 3 "icons" at the top left; the lock screen — the time (22 % of the height) and the date (7 %)
    /// at the top in the middle, as Windows 11 shows them.
    /// </summary>
    private void DeskShowcase(Panel overlay, double w, double h)
    {
        if (_screen == ScreenKind.Lock)
        {
            _time.FontSize = h * 0.22;
            _time.LineHeight = h * 0.22 * 1.1;
            _date.FontSize = h * 0.07;
            _date.LineHeight = h * 0.07 * 1.3;
            _time.Effect = _date.Effect = new DropShadowEffect { BlurRadius = 6, OffsetX = 0, OffsetY = 1, Color = Color.FromArgb(90, 0, 0, 0) };
            overlay.Children.Add(new StackPanel { Margin = new Thickness(0, h * 0.14, 0, 0), VerticalAlignment = VerticalAlignment.Top, Children = { _time, _date } });
            return;
        }
        var bar = h * 0.07;
        var square = bar * 0.5;
        var white = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));
        var squares = new StackPanel { Orientation = Orientation.Horizontal, Spacing = square * 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < 6; i++) squares.Children.Add(new Border { Width = square, Height = square, CornerRadius = new CornerRadius(square * 0.2), Background = white });
        overlay.Children.Add(new Border { Height = bar, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(140, 0x18, 0x16, 0x1C)), Child = squares });
        var icons = new StackPanel { Spacing = h * 0.03, Margin = new Thickness(h * 0.04), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        for (var i = 0; i < 3; i++) icons.Children.Add(new Border { Width = h * 0.08, Height = h * 0.08, CornerRadius = new CornerRadius(h * 0.015), Background = white });
        overlay.Children.Add(icons);
    }

    /// <summary>The showcase over the picture (decoration): 4 × 2 icons and a dock, or the time and the date.</summary>
    private void Showcase(Panel overlay, double w, double h)
    {
        overlay.Children.Clear();
        foreach (var t in new[] { _time, _date }) (t.Parent as Panel)?.Children.Remove(t);
        if (_desk)
        {
            DeskShowcase(overlay, w, h);
            return;
        }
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

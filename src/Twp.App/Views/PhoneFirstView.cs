using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Abstractions;
using Twp.Core.Engine;

namespace Twp.App.Views;

/// <summary>
/// 15o–15q: after the sign-in, the first wallpaper — the steps while it is being found and set (as 3a), then the
/// vertical preview 150×266 with first.doneBodyPhone (3b), or first.emptyPhone when the channels have nothing (3c).
/// "OK" goes home, "Set up" opens "What to show". I7: on a new installation the first picture is not set by itself —
/// once one is downloaded the page asks (its preview, "Home / Lock / Both", "Set" or "Not now").
/// </summary>
public sealed class PhoneFirstView : UserControl
{
    private readonly AppController _app;
    private readonly TextBlock _title = new() { Classes = { "h1" }, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _steps = new() { Spacing = 12 };
    private readonly (LineIcon Icon, TextBlock Text)[] _step = new (LineIcon, TextBlock)[3];
    private readonly Border _preview = new() { Width = 150, Height = 266, CornerRadius = new CornerRadius(12), ClipToBounds = true,
        HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
    private readonly TextBlock _body = new() { Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _emptyText = new() { Classes = { "hint" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 0) };
    private readonly StackPanel _empty;
    private readonly Border _footer;
    private readonly Button _left, _right;
    private readonly StackPanel _ask;
    private readonly TextBlock _askHelp = new() { Classes = { "help" }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _askTitle = new() { Classes = { "h1" }, TextWrapping = TextWrapping.Wrap };
    private readonly Grid _failRow = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 6, 0, 0), IsVisible = false };
    private readonly TextBlock _rightText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly LineIcon _rightSpinner = new() { Size = 16, Classes = { "spin" }, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<RadioButton> _targetButtons = [];
    private bool _asking, _choosing, _failed;
    private string? _previewKey;

    public PhoneFirstView(AppController app)
    {
        _app = app;
        Name = "PhoneFirst";
        _preview.Child = _image;
        _preview[!Border.BackgroundProperty] = this.GetResourceObservable("Surface2").ToBinding();
        for (var i = 0; i < 3; i++)
        {
            var icon = new LineIcon { Size = 20, VerticalAlignment = VerticalAlignment.Center };
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            Grid.SetColumn(text, 1);
            row.Children.Add(icon);
            row.Children.Add(text);
            _steps.Children.Add(row);
            _step[i] = (icon, text);
        }
        var ok = new Button { Name = "FirstOk", Classes = { "primary" }, Content = T.Get("first.ok"), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 44 };
        var settings = new Button { Name = "FirstSettings", Content = T.Get("first.settings"), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 44 };
        _left = settings;
        _right = ok;
        _rightSpinner[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.loader").ToBinding();
        _rightSpinner[!LineIcon.ForegroundProperty] = ok.GetObservable(ForegroundProperty).ToBinding();
        ok.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center,
            Children = { _rightSpinner, _rightText } };
        ok.Click += async (_, _) => { if (_asking) await SetAsync(); else Ok?.Invoke(); };
        settings.Click += (_, _) => { if (_asking) Ok?.Invoke(); else Settings?.Invoke(); };
        // I7: "Where to set" as on the settings page (the saved target chosen), the text of the chosen one under it.
        var targets = new EvenGrid { Name = "FirstTargets", Columns = 3 };
        Avalonia.Automation.AutomationProperties.SetName(targets, T.Get("set.target"));
        foreach (var (screen, key) in new[] { (WallpaperScreen.Home, "home"), (WallpaperScreen.Lock, "lock"), (WallpaperScreen.Both, "both") })
        {
            var b = new RadioButton { Classes = { "seg" }, GroupName = "firstTarget", Content = T.Get($"set.target.{key}"), Tag = screen };
            if (_targetButtons.Count == 0) b.Classes.Add("first");
            b.IsChecked = app.Engine.Settings.Target == screen;
            b.IsCheckedChanged += (_, _) => UpdateAskHelp();
            _targetButtons.Add(b);
            targets.Children.Add(b);
        }
        UpdateAskHelp();
        // 15w: under the segments, before the text — circle-alert 16 Danger and first.setFail, read out at once.
        var failIcon = new LineIcon { Size = 16, VerticalAlignment = VerticalAlignment.Top };
        failIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.alert").ToBinding();
        failIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Danger").ToBinding();
        var failText = new TextBlock { Classes = { "errtext" }, Margin = new Thickness(6, 0, 0, 0), TextWrapping = TextWrapping.Wrap, Text = T.Get("first.setFail") };
        Avalonia.Automation.AutomationProperties.SetLiveSetting(failText, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Grid.SetColumn(failText, 1);
        _failRow.Children.Add(failIcon);
        _failRow.Children.Add(failText);
        _askTitle.Text = T.Get("first.askTitle");
        // 15u: the question (h1) 24 under the preview, "Where to set" of 16b 16 under it.
        _ask = new StackPanel { IsVisible = false, Spacing = 16, Children =
        {
            _askTitle,
            new StackPanel { Children =
            {
                new TextBlock { Classes = { "label" }, Text = T.Get("set.target") },
                new Border { Classes = { "segs" }, Child = targets },
                _failRow,
                _askHelp,
            } },
        } };
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        Grid.SetColumn(ok, 2);
        buttons.Children.Add(settings);
        buttons.Children.Add(ok);
        _footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 12), Child = buttons };
        _footer[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        _footer[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        // 15q as 3c: an image icon 40, then a Warn banner with first.emptyPhone across the content.
        var emptyIcon = new LineIcon { Size = 40, HorizontalAlignment = HorizontalAlignment.Center };
        emptyIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.image").ToBinding();
        emptyIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var warnIcon = new LineIcon { Size = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
        warnIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.warn").ToBinding();
        warnIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Warn").ToBinding();
        _emptyText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Warn").ToBinding();
        var bannerRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(_emptyText, 1);
        bannerRow.Children.Add(warnIcon);
        bannerRow.Children.Add(_emptyText);
        var banner = new Border { Classes = { "banner" }, Child = bannerRow };
        banner[!Border.BackgroundProperty] = this.GetResourceObservable("WarnSoft").ToBinding();
        _empty = new StackPanel { Spacing = 16, Margin = new Thickness(0, 32, 0, 0), Children = { emptyIcon, banner } };
        // The title is in the page bar (it follows the state, see PageTitle). 15o: the place of the wallpaper is kept
        // (a 150x266 skeleton, 24 under the steps) so 15p shows it where it was expected.
        var body = new StackPanel { Margin = new Thickness(16, 16, 16, 24), Spacing = 24, Children = { _steps, _preview, _ask, _body, _empty } };
        var grid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        Grid.SetRow(_footer, 1);
        grid.Children.Add(new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        grid.Children.Add(_footer);
        Content = grid;
        ActualThemeVariantChanged += (_, _) => Update();
    }

    private WallpaperScreen SelectedTarget() =>
        _targetButtons.FirstOrDefault(b => b.IsChecked == true)?.Tag is WallpaperScreen s ? s : _app.Engine.Settings.Target;

    private void UpdateAskHelp() => _askHelp.Text = T.Get(SelectedTarget() switch
    {
        WallpaperScreen.Home => "set.target.homeHelp",
        WallpaperScreen.Lock => "set.target.lockHelp",
        _ => "set.target.bothHelp",
    });

    /// <summary>I7, "Set" (15v): the target goes into the settings, then the picture is set and the wait ends; 15w if not.</summary>
    private async Task SetAsync()
    {
        if (_choosing) return;
        _choosing = true;
        _failed = false;
        Update();
        try
        {
            var target = SelectedTarget();
            if (_app.Engine.Settings.Target != target && _app.Engine.ApplySettings(_app.Engine.Settings with { Target = target }).Count > 0)
                AppLog.Warn("First wallpaper: the target was not saved; the saved one is used.");
            _failed = !await _app.Engine.ChooseFirstAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"First wallpaper not set ({ex.GetType().Name}).");
            _failed = true;
        }
        finally
        {
            _choosing = false;
            Update();
        }
    }

    /// <summary>The system "Back" while setting (15v): nothing.</summary>
    public bool Busy => _choosing;

    /// <summary>The page bar's title: "Done, setting…" while finding, "Wallpaper set" after.</summary>
    public string PageTitle => _title.Text ?? T.Get("first.titlePhone");

    public event Action? PageTitleChanged;

    public event Action? Ok;
    public event Action? Settings;

    public void SetBottomInset(double inset) => _footer.Padding = new Thickness(16, 12, 16, 12 + inset);

    /// <summary>The engine's status (UI thread): the steps, then the preview or the "nothing yet" text.</summary>
    /// <summary>Renders (UI tests): 0 = finding (15o), 1 = set with this preview (15p), 2 = nothing yet (15q), 3 = the question (15u),
    /// 4 = setting (15v), 5 = not set (15w).</summary>
    internal (int State, string? Preview)? ForTests { get; set; }

    public void Update()
    {
        var st = _app.Engine.Status;
        var current = _app.Engine.Current;
        var empty = current is null && (st.NothingFound || st.ProtectedChannel || st.ChannelNotFound
            || (st.State == EngineState.Empty && st.LastSync is not null));
        var done = current is not null;
        var candidate = done ? null : _app.Engine.FirstCandidate;
        var asking = candidate is not null || (_choosing && !done);
        if (ForTests is { } t)
        {
            done = t.State == 1;
            empty = t.State == 2;
            asking = t.State is 3 or 4 or 5;
            _choosing = t.State == 4;
            _failed = t.State == 5;
            if ((done || asking) && t.Preview is { } file && file != _previewKey) { _previewKey = file; _ = LoadAsync(file, file); }
        }
        if (asking) empty = false;
        _asking = asking;
        // The bar: "First wallpaper" while finding and when there is none (first.title is too long for 360), then "set".
        var title = T.Get(done ? "first.doneTitle" : "first.titlePhone");
        if (_title.Text != title) { _title.Text = title; PageTitleChanged?.Invoke(); }
        _steps.IsVisible = !done && !empty && !asking;
        _preview.IsVisible = !empty;            // the skeleton while finding, the wallpaper when set (or asked about)
        _image.IsVisible = done || asking;
        _ask.IsVisible = asking;
        _failRow.IsVisible = asking && _failed && !_choosing;
        _left.Content = T.Get(asking ? "first.later" : "first.settings");
        _rightText.Text = T.Get(!asking ? "first.ok" : _choosing ? "first.setting" : "first.set");
        _rightSpinner.IsVisible = asking && _choosing;
        _left.IsEnabled = !_choosing;
        foreach (var b in _targetButtons) b.IsEnabled = !_choosing;
        _body.IsVisible = done;
        _body.Text = T.Get("first.doneBodyPhone", ("interval", T.Every(_app.Engine.Settings.IntervalMinutes)));
        _empty.IsVisible = empty;
        _emptyText.Text = T.Get("first.emptyPhone");
        Step(0, T.Get("first.s1"), 2);
        Step(1, T.Get("first.s2", ("channel", _app.Engine.Settings.Channel)), st.ImageCount > 0 ? 2 : 1);
        Step(2, T.Get("first.s3"), st.ImageCount > 0 ? 1 : 0);
        var shown = done ? current : candidate;
        if (shown is not null && ForTests is null && shown.Key != _previewKey)
        {
            _previewKey = shown.Key;
            _ = LoadAsync(Path.Combine(_app.Host.Paths.CacheDir, shown.CacheFileName), shown.Key);
        }
    }

    /// <summary>0 waiting, 1 running, 2 done (as 3a).</summary>
    private void Step(int i, string text, int state)
    {
        var (icon, label) = _step[i];
        label.Text = text;
        label.Foreground = Res(state == 0 ? "Muted" : "Text");
        if (this.TryFindResource(state switch { 2 => "Icon.check", 1 => "Icon.loader", _ => "Icon.pending" }, out var g) && g is Geometry geometry) icon.Data = geometry;
        icon.Foreground = Res(state switch { 2 => "Ok", 1 => "Accent", _ => "Muted" });
        icon.Classes.Set("spin", state == 1);
    }

    private async Task LoadAsync(string path, string key)
    {
        Bitmap? bitmap = null;
        try { bitmap = await Task.Run(() => { using var fs = File.OpenRead(path); return Bitmap.DecodeToWidth(fs, 300); }); }
        catch (Exception ex) { AppLog.Warn($"Preview not shown ({ex.GetType().Name})."); }
        if (bitmap is null) return;
        if (_previewKey != key) { bitmap.Dispose(); return; }
        var old = _image.Source as IDisposable;
        _image.Source = bitmap;
        old?.Dispose();
    }

    public void OnClosed()
    {
        var old = _image.Source as IDisposable;
        _image.Source = null;
        old?.Dispose();
    }

    private IBrush Res(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Transparent;
}

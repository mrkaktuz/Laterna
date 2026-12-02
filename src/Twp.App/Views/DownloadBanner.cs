using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core.Engine;

namespace Twp.App.Views;

/// <summary>
/// 0.3.2 (owner's decision on 0.3.1-dev, п. 34; HANDOFF 18.5, 33h–33h3): the background download's banner at the top of
/// «Шпалери», «Канали» and «Добірки» — «Докачую картинки», «N з M · @канал» and a bar; a pause (Wi-Fi, Telegram's wait)
/// in Muted; low storage or a full cache as a warning (no ×). × hides it until this download ends or the app restarts.
/// Not while the tour or the first load runs. The page calls <see cref="Update"/> (the engine's changes come at most once
/// a second); nothing is read aloud on every picture.
/// </summary>
internal sealed class DownloadBanner : Border
{
    private readonly WallpaperEngine _engine;
    private readonly Func<bool> _held;
    private readonly LineIcon _icon = new() { Size = 24, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _title = new() { FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _line = new() { Name = "DownloadLine", FontSize = 12, LineHeight = 16, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-trim" } };
    private readonly ProgressBar _bar = new() { Height = 4, MinHeight = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _hide;
    private string _key = "";

    /// <summary>× was tapped: hidden on every tab until the download ends (or the app restarts).</summary>
    internal static bool Hidden { get; set; }

    /// <param name="held">The tour or the first load is on (no banner then).</param>
    public DownloadBanner(WallpaperEngine engine, Func<bool> held)
    {
        _engine = engine;
        _held = held;
        Name = "DownloadBanner";
        CornerRadius = new CornerRadius(12);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 4, 4, 12);
        MinHeight = 64;
        _hide = new Button { Name = "DownloadHide", Classes = { "ghost" }, Width = 44, Height = 44, VerticalAlignment = VerticalAlignment.Top, Content = MixUi.Icon("Icon.x", 20, "Muted") };
        Avalonia.Automation.AutomationProperties.SetName(_hide, T.Get("dl.hide"));
        _hide.Click += (_, _) => { Hidden = true; Update(); };
        var texts = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Children = { _title, _line, _bar } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        _icon.Margin = new Thickness(0, 8, 0, 0);
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(_hide, 2);
        grid.Children.AddRange([_icon, texts, _hide]);
        Child = grid;
        // 0.3.4 (owner's note 0.3.2-dev п. 20): a tap explains what is going on.
        PointerReleased += (_, e) => { if (e.Source is Visual v && !v.GetSelfAndVisualAncestors().Contains(_hide)) InfoRequested?.Invoke(); };
        Avalonia.Automation.AutomationProperties.SetLiveSetting(this, Avalonia.Automation.AutomationLiveSetting.Off);
        IsVisible = false;
        Update();
    }

    /// <summary>The banner was tapped: the page shows what the download is and why.</summary>
    public event Action? InfoRequested;

    public void Update()
    {
        var f = _engine.Fill;
        if (f.State == FillState.Done) Hidden = false; // the next download shows again
        var warn = f.State is FillState.LowSpace or FillState.CacheFull;
        var show = f.Total > f.Done && f.State != FillState.Done && !_held() && (warn || !Hidden);
        var key = $"{show}|{Hidden}|{f.State}|{f.Done}|{f.Total}|{f.Channel}|{f.Until}|{_engine.Settings.CacheLimitGb}";
        if (key == _key) return;
        _key = key;
        IsVisible = show;
        if (!show) return;
        var pause = f.State is FillState.WaitingWifi or FillState.Flood or FillState.Offline or FillState.Waiting && f.Channel is null;
        this[!BackgroundProperty] = this.GetResourceObservable(warn ? "WarnSoft" : "Surface").ToBinding();
        this[!BorderBrushProperty] = this.GetResourceObservable(warn ? "WarnSoft" : "Border").ToBinding();
        _icon[!LineIcon.DataProperty] = _icon.GetResourceObservable(warn ? "Icon.warn" : f.State == FillState.WaitingWifi ? "Icon.wifi" : f.State == FillState.Flood ? "Icon.hourglass" : "Icon.download").ToBinding();
        _icon[!LineIcon.ForegroundProperty] = _icon.GetResourceObservable(warn ? "Warn" : pause ? "Muted" : "Accent").ToBinding();
        _hide.IsVisible = !warn;
        _title.Text = warn ? T.Get(f.State == FillState.LowSpace ? "dl.space" : "dl.cacheFull", ("limit", _engine.Settings.CacheLimitGb)) : T.Get("dl.title");
        _title[!TextBlock.ForegroundProperty] = _title.GetResourceObservable(warn ? "Warn" : "Text").ToBinding();
        _line.Text = f.State switch
        {
            FillState.WaitingWifi => T.Get("dl.wifi"),
            FillState.Flood => T.Get("dl.flood", ("time", f.Until is { } u ? T.Time(u) : "")),
            _ => T.Get("dl.prog", ("n", f.Done), ("total", f.Total), ("channel", f.Channel ?? "")),
        };
        _line[!TextBlock.ForegroundProperty] = _line.GetResourceObservable("Muted").ToBinding();
        _line.IsVisible = !warn;
        _bar.IsVisible = !warn;
        _bar.Maximum = Math.Max(1, f.Total);
        _bar.Value = f.Done;
        _bar[!ProgressBar.ForegroundProperty] = _bar.GetResourceObservable(pause ? "Muted" : "Accent").ToBinding();
        _bar[!ProgressBar.BackgroundProperty] = _bar.GetResourceObservable("Border").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(this, warn ? _title.Text : T.Get("dl.name", ("n", f.Done), ("total", f.Total)));
    }
}

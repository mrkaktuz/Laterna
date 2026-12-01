using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// 0.3.0 ("Change", C1): how often — 30 min / 1 h / 3 h / a day / "Custom…" (a number and minutes or hours, 15 min to
/// 24 h on a phone), with the help line under it.
/// </summary>
public sealed class IntervalChooser : StackPanel
{
    private const int Custom = -1;
    private readonly List<RadioButton> _buttons = [];
    private readonly NumericUpDown _number = new() { Name = "CustomNumber", Minimum = 1, Maximum = 1440, Increment = 1, FormatString = "0", MinHeight = 44, Width = 140 };
    private readonly ComboBox _unit = new() { Name = "CustomUnit", MinHeight = 44, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _customRow = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock _error = new() { Name = "CustomError", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private static readonly string Group = "interval-" + Guid.NewGuid().ToString("N");

    public IntervalChooser(int minutes, string name)
    {
        Name = name;
        var segs = new Twp.App.Controls.EvenGrid { Rows = 1 };
        var group = Group + name;
        foreach (var m in TwpSettings.IntervalPresets.Append(Custom))
        {
            var b = new RadioButton { Classes = { "seg" }, GroupName = group, Tag = m, Name = $"{name}_{(m == Custom ? "custom" : m.ToString(System.Globalization.CultureInfo.InvariantCulture))}",
                Content = T.Get(m == Custom ? "set.int.custom" : $"set.int.{m}") };
            if (_buttons.Count == 0) b.Classes.Add("first");
            b.IsCheckedChanged += (_, _) => Refresh();
            _buttons.Add(b);
            segs.Children.Add(b);
        }
        Children.Add(new Border { Classes = { "segs" }, Child = segs });
        _unit.ItemsSource = new[] { T.Get("set.int.unitMin"), T.Get("set.int.unitHour") };
        _customRow.Children.AddRange([_number, _unit]);
        Children.Add(_customRow);
        _error[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Danger").ToBinding();
        Children.Add(_error);
        var help = new TextBlock { Text = T.Get("set.int.helpPhone"), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Classes = { "muted" } };
        Children.Add(help);
        _number.ValueChanged += (_, _) => { Refresh(); Changed?.Invoke(); };
        _unit.SelectionChanged += (_, _) => { Refresh(); Changed?.Invoke(); };
        foreach (var b in _buttons) b.IsCheckedChanged += (_, _) => Changed?.Invoke();
        Set(minutes);
    }

    public event Action? Changed;

    public void Set(int minutes)
    {
        var preset = TwpSettings.IntervalPresets.Contains(minutes);
        foreach (var b in _buttons) b.IsChecked = preset ? (int)b.Tag! == minutes : (int)b.Tag! == Custom;
        var hours = minutes % 60 == 0;
        _unit.SelectedIndex = hours ? 1 : 0;
        _number.Value = hours ? minutes / 60 : minutes;
        Refresh();
    }

    private bool CustomOn => _buttons.Any(b => b.IsChecked == true && (int)b.Tag! == Custom);

    /// <summary>The minutes chosen, or null while "Custom…" holds no allowed value.</summary>
    public int? Minutes
    {
        get
        {
            if (_buttons.FirstOrDefault(b => b.IsChecked == true) is not { } on) return null;
            if ((int)on.Tag! != Custom) return (int)on.Tag!;
            if (_number.Value is not { } v) return null;
            var minutes = (int)v * (_unit.SelectedIndex == 1 ? 60 : 1);
            return minutes >= TwpSettings.PlatformMinInterval && minutes <= TwpSettings.MaxInterval ? minutes : null;
        }
    }

    private void Refresh()
    {
        _customRow.IsVisible = CustomOn;
        string? error = null;
        if (CustomOn)
        {
            if (_number.Value is not { } v) error = T.Get("set.int.errEmpty");
            else
            {
                var minutes = (int)v * (_unit.SelectedIndex == 1 ? 60 : 1);
                if (minutes < TwpSettings.PlatformMinInterval) error = T.Get("set.int.errMinPhone");
                else if (minutes > TwpSettings.MaxInterval) error = T.Get("set.int.errMax");
            }
        }
        _error.Text = error;
        _error.IsVisible = error is not null;
    }
}

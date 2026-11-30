using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;

namespace Twp.App.Views;

/// <summary>
/// An error under a field (design check: 20d, 20e, 21c): circle-alert 16 and the text 13/18 in Danger. Callers show and
/// hide the text itself (<see cref="Text"/>.IsVisible); the row follows it, and so may a line it replaces.
/// </summary>
internal sealed class ErrLine : Grid
{
    public TextBlock Text { get; }

    public ErrLine(TextBlock text, params Control[] replaces)
    {
        Text = text;
        ColumnDefinitions = new ColumnDefinitions("Auto,*");
        Margin = new Thickness(0, 6, 0, 0);
        text.Margin = new Thickness(6, 0, 0, 0);
        text.FontSize = 13;
        text.LineHeight = 18;
        text.TextWrapping = TextWrapping.Wrap;
        text.Classes.Remove("errtext");
        text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Danger").ToBinding();
        var icon = new LineIcon { Size = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
        icon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.alert").ToBinding();
        icon[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Danger").ToBinding();
        SetColumn(text, 1);
        Children.Add(icon);
        Children.Add(text);
        void Sync()
        {
            IsVisible = text.IsVisible;
            foreach (var r in replaces) r.IsVisible = !text.IsVisible;
        }
        text.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Sync(); };
        Sync();
    }
}

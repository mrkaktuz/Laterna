using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Twp.App;

/// <summary>
/// 0.4.6: «Видалити @x?» with two ways — «Лишити в кеші» (as before: the files wait in the cache, the pictures come back
/// with the channel) and «Видалити звідусіль» (its files, its pictures in every mix and «Не показувати» go; added again,
/// it starts from nothing). The main button says the way chosen; «Скасувати» has the focus.
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>Tests: the open question's ways.</summary>
    internal (RadioButton Keep, RadioButton All, Button Ok)? RemoveChoiceForTests { get; private set; }

    /// <summary>Tests: the question of removing a channel, as its page's «Видалити» asks it.</summary>
    internal void ConfirmRemoveForTests(string channel) => ConfirmRemove(channel, null);

    private void ShowRemoveChannel(string channel, string body, Action<bool> confirmed)
    {
        RadioButton Way(string name, string title, string note, bool on, out Border card)
        {
            var radio = new RadioButton { Name = name, GroupName = "RemoveWay", IsChecked = on, VerticalAlignment = VerticalAlignment.Top,
                Content = new StackPanel { Spacing = 2, Children =
                {
                    new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap, Classes = { "may-wrap" } },
                    new TextBlock { Text = note, Classes = { "muted", "may-wrap" }, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap },
                } } };
            card = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12), BorderThickness = new Thickness(on ? 2 : 1), Child = radio };
            var c = card;
            c[!Border.BorderBrushProperty] = c.GetResourceObservable(on ? "Accent" : "Border").ToBinding();
            return radio;
        }
        var keep = Way("RemoveKeep", T.Get("ch.delKeep"), T.Get("ch.delKeepB"), true, out var keepCard);
        var all = Way("RemoveAll", T.Get("ch.delAll"), T.Get("ch.delAllB"), false, out var allCard);
        var cancel = new Button { Name = "QuestionCancel", Content = T.Get("set.cancel"), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 44 };
        var ok = new Button { Name = "QuestionOk", Content = T.Get("ch.delKeep"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 44 };
        void Follow()
        {
            var everywhere = all.IsChecked == true;
            ok.Content = T.Get(everywhere ? "ch.delAll" : "ch.delKeep");
            ok.Classes.Set("danger", everywhere);
            if (everywhere) ok[!Button.BackgroundProperty] = ok.GetResourceObservable("Danger").ToBinding();
            else ok.ClearValue(Button.BackgroundProperty);
            keepCard.BorderThickness = new Thickness(everywhere ? 1 : 2);
            allCard.BorderThickness = new Thickness(everywhere ? 2 : 1);
            keepCard[!Border.BorderBrushProperty] = keepCard.GetResourceObservable(everywhere ? "Border" : "Accent").ToBinding();
            allCard[!Border.BorderBrushProperty] = allCard.GetResourceObservable(everywhere ? "Accent" : "Border").ToBinding();
        }
        keep.IsCheckedChanged += (_, _) => Follow();
        all.IsCheckedChanged += (_, _) => Follow();
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*"), RowDefinitions = new RowDefinitions("Auto,8,Auto"), Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(cancel, 2);
        buttons.Children.AddRange([ok, cancel]);
        var title = new TextBlock { Text = T.Get("ch.delTitle", ("channel", channel)), FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var text = new TextBlock { Text = body, Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };
        var stack = new StackPanel { Spacing = 12, Children = { title, text, keepCard, allCard, buttons } };
        var card = new Border { Name = "QuestionCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), MaxWidth = _app.Host.WindowLayout ? 520 : 400,
            Margin = new Thickness(16, 24), VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(20),
            Child = new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("ModalBorder").ToBinding();
        void Close() { Shell.ModalBack = null; Shell.CloseModal(); RemoveChoiceForTests = null; }
        cancel.Click += (_, _) => Close();
        ok.Click += (_, _) => { var everywhere = all.IsChecked == true; Close(); confirmed(everywhere); };
        Shell.ModalBack = () => { Close(); return true; };
        RemoveChoiceForTests = (keep, all, ok);
        Shell.ShowModal(card);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => cancel.Focus());
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;

namespace Twp.App.Views;

/// <summary>
/// 0.3.3 (owner's note 0.3.2-dev п. 1): the app's own update is offered on «Канали» and «Добірки» too (the full banner with
/// the download's progress stays on «Шпалери»): «Доступна версія X» and «Оновити», which goes to «Шпалери» and starts it.
/// </summary>
internal sealed class UpdateHintBanner : Border
{
    private readonly AppController _app;
    private readonly TextBlock _text = new() { Name = "UpdateHintText", FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private string? _shown;

    public UpdateHintBanner(AppController app, Action install)
    {
        _app = app;
        Name = "UpdateHint";
        CornerRadius = new CornerRadius(12);
        MinHeight = 48;
        Padding = new Thickness(12, 6, 4, 6);
        this[!BackgroundProperty] = this.GetResourceObservable("AccentSoft").ToBinding();
        var icon = MixUi.Icon("Icon.download", 24, "Accent");
        var act = new Button { Name = "UpdateHintInstall", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, Padding = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center,
            Content = T.Get("selfupd.install"), FontWeight = FontWeight.SemiBold };
        act[!Button.ForegroundProperty] = act.GetResourceObservable("Accent").ToBinding();
        act.Click += (_, _) => install();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(_text, 1);
        Grid.SetColumn(act, 2);
        grid.Children.AddRange([icon, _text, act]);
        Child = grid;
        IsVisible = false;
        Update();
    }

    public void Update()
    {
        var u = _app.Host.Updater;
        var version = u is { Enabled: true } && (u.BannerWanted || u.Status is { State: Twp.Core.Update.UpdateState.Ready, Version: { } }) && u.Status.Version is { } v && !u.IsDismissed(v) ? v : null;
        if (version == _shown && IsVisible == (version is not null)) return;
        _shown = version;
        IsVisible = version is not null;
        if (version is not null) _text.Text = T.Get("upd.banner", ("version", version));
    }
}

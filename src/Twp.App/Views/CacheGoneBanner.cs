using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Twp.App.Views;

/// <summary>
/// Windows 0.4.1: the chosen cache folder's drive is gone — a Warn banner (hdd 24, the title and what to do,
/// «Повернути типову теку» with a frame, 36) on «Шпалери» over the cards and at the top of the settings.
/// </summary>
internal static class CacheGoneBanner
{
    public static Border Build(AppController app, Action reset)
    {
        var title = new TextBlock { Text = T.Get("win.cacheGoneT"), FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var body = new TextBlock { Name = "CacheGoneBody", Text = T.Get("win.cacheGoneB", ("disk", AppController.DiskOf(app.Host.Paths.CacheDir))), FontSize = 13, LineHeight = 18,
            TextWrapping = TextWrapping.Wrap };
        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { title, body } };
        var button = new Button { Name = "CacheReset", Content = T.Get("win.cacheReset"), MinHeight = 36, Classes = { "outline" }, VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => reset();
        var icon = MixUi.Icon("Icon.hdd", 24, "Warn");
        icon.VerticalAlignment = VerticalAlignment.Top;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(button, 2);
        grid.Children.AddRange([icon, texts, button]);
        var banner = new Border { Name = "CacheGoneBanner", CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10), Child = grid };
        banner[!Border.BackgroundProperty] = banner.GetResourceObservable("WarnSoft").ToBinding();
        foreach (var t in new[] { title, body }) t[!TextBlock.ForegroundProperty] = t.GetResourceObservable("Text").ToBinding();
        Avalonia.Automation.AutomationProperties.SetLiveSetting(title, Avalonia.Automation.AutomationLiveSetting.Polite);
        return banner;
    }
}

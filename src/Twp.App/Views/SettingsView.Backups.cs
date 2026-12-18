using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Backups;

namespace Twp.App.Views;

/// <summary>
/// 0.4.4: the group «Копії» — automatic backups (off until the person agrees: turning it on is the
/// agreement), «Зробити копію зараз» with the date of this device's last one and how it went, «Відновити з копії» → the
/// backups' page. Without a session the rows that need Telegram are off.
/// </summary>
public partial class SettingsView
{
    /// <summary>«Відновити з копії» was tapped: the page of backups opens.</summary>
    public event Action? BackupsRequested;

    private TextBlock? _bkLast, _bkProblem;
    private Button? _bkNow;

    internal Control BackupsGroup()
    {
        var service = _app.Host.Backups;
        var signedIn = _app.SignedIn || _app.Engine.Saved is not null;
        var auto = new ToggleSwitch { Name = "BackupsAuto", IsChecked = service.State.Auto, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center, IsEnabled = signedIn };
        Avalonia.Automation.AutomationProperties.SetName(auto, T.Get("bk.auto"));
        var autoTitle = new TextBlock { Text = T.Get("bk.auto"), FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Medium, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var autoHelp = MixUi.Muted(T.Get("bk.autoHelp"));
        var autoRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, MinHeight = 56, Margin = new Thickness(16, 6) };
        Grid.SetColumn(auto, 1);
        autoRow.Children.AddRange([new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { autoTitle, autoHelp } }, auto]);
        auto.IsCheckedChanged += (_, _) =>
        {
            var on = auto.IsChecked == true;
            service.SetAuto(on);
            AppLog.Info($"Automatic backups {(on ? "on" : "off")} (the person's choice).");
            if (on) _ = MakeBackupAsync(automatic: true);
        };
        _bkNow = Row("BackupNow", "Icon.archive", T.Get("bk.now"), "Accent", null, () => _ = MakeBackupAsync(automatic: false));
        _bkLast = MixUi.Muted("");
        _bkLast.Margin = new Thickness(48, -10, 16, 8);
        _bkProblem = new TextBlock { FontSize = 12, LineHeight = 16, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(48, 0, 16, 10), IsVisible = false };
        var restore = Row("BackupRestore", "Icon.archiveRestore", T.Get("bk.restore"), "Text", T.Get("bk.restoreHelp"), () => BackupsRequested?.Invoke());
        foreach (var b in new[] { _bkNow, restore }) { b.IsEnabled = signedIn; if (!signedIn) b.Opacity = 0.4; }
        ShowLast();
        Border Line() { var l = new Border { Height = 1 }; l[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding(); return l; }
        var card = new Border { Name = "BackupsCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new StackPanel { Children = { autoRow, Line(), _bkNow, _bkLast, _bkProblem, Line(), restore } } };
        card[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        var what = MixUi.Hint("BackupsWhat", T.Get(signedIn ? "bk.what" : "bk.loggedOut"), default);
        return Group("gs.bk", first: false, card, what);
    }

    private void ShowLast()
    {
        if (_bkLast is null) return;
        var last = _app.Host.Backups.State.LastAt;
        _bkLast.Text = last is { } at ? T.Get("bk.last", ("when", When(at))) : T.Get("bk.none");
    }

    internal static string When(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        var today = DateTimeOffset.Now.Date;
        var time = local.ToString("t", T.Culture);
        return local.Date == today ? T.Get("bk.today", ("time", time)) : local.Date == today.AddDays(-1) ? T.Get("bk.yesterday", ("time", time))
            : local.ToString("d MMM", T.Culture) + ", " + time;
    }

    /// <summary>A backup now (by hand, or the first after turning the automatic ones on); the row says how it goes.</summary>
    private async Task MakeBackupAsync(bool automatic)
    {
        if (_bkNow is null || _bkProblem is null) return;
        _bkNow.IsEnabled = false;
        _bkProblem.IsVisible = false;
        try
        {
            var (sent, _) = await Task.Run(() => _app.Host.Backups.MakeAsync(automatic: false));
            if (sent is not null) ToastRequested?.Invoke(T.Get("bk.done"));
        }
        catch (FloodWaitException ex) { ShowBackupProblem(T.Get("bk.wait", ("time", DateTimeOffset.Now.AddSeconds(ex.Seconds).ToString("t", T.Culture))), "Warn"); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Backup not made ({ex.GetType().Name}).");
            ShowBackupProblem(T.Get(Twp.Core.NetworkErrors.IsNetwork(ex) ? "bk.fail" : "bk.failOther"), "Danger");
        }
        finally
        {
            _bkNow.IsEnabled = _app.SignedIn || _app.Engine.Saved is not null;
            ShowLast();
        }
    }

    private void ShowBackupProblem(string text, string brush)
    {
        if (_bkProblem is null) return;
        _bkProblem.Text = text;
        _bkProblem[!TextBlock.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
        _bkProblem.IsVisible = true;
    }
}

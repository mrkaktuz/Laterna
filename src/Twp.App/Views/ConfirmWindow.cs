using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Twp.App.Views;

/// <summary>
/// Windows 0.4.0: a small question over everything, in the middle of the work area — the tray's
/// "Don't show this one" asks first (without it the tray's action could not be undone). "Cancel" has the focus; Esc and
/// the window's × are "Cancel".
/// </summary>
internal sealed class ConfirmWindow : Window
{
    public ConfirmWindow(string title, string body, string cancel, string ok, bool danger)
    {
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var keep = new Button { Name = "QuestionCancel", Content = cancel, MinWidth = 120, HorizontalContentAlignment = HorizontalAlignment.Center };
        var act = new Button { Name = "QuestionOk", Content = ok, MinWidth = 120, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { danger ? "danger" : "primary" } };
        if (danger) act.Classes.Add("primary");
        keep.Click += (_, _) => Close();
        act.Click += (_, _) => { _confirmed = true; Close(); };
        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = title, FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = body, Classes = { "muted" }, TextWrapping = TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { keep, act } },
            },
        };
        Opened += (_, _) => keep.Focus();
        KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) Close(); };
    }

    private bool _confirmed;

    /// <summary>Shows the question; true when the action was confirmed (false: Cancel, Esc or the window closed).</summary>
    public Task<bool> AskAsync()
    {
        var done = new TaskCompletionSource<bool>();
        Closed += (_, _) => done.TrySetResult(_confirmed);
        Show();
        Activate();
        return done.Task;
    }
}

using Avalonia.Controls;
using Avalonia.Media;
using Twp.Core;

namespace Twp.App.Views;

/// <summary>
/// "Sign out of Telegram?" (4f) → "Signing out…" (4g) → result (sign-in 1f/1g, or 4h): the content of
/// <see cref="SignOutWindow"/> and of the phone's modal card (16i: its own texts, no path and no "Open folder").
/// </summary>
public partial class SignOutView : UserControl
{
    private readonly AppController _app;
    private readonly bool _phone;
    private bool _busy;
    private bool _failed;

    public SignOutView() : this(null!) { } // designer

    public SignOutView(AppController app, bool phone = false)
    {
        _app = app;
        _phone = phone;
        InitializeComponent();
        Head.Text = T.Get("logout.title");
        Body.Text = phone ? T.Get("logout.bodyPhone") : T.Get("logout.body");
        SecondaryText.Text = T.Get("set.cancel");
        Primary.Content = T.Get("logout.ok");
        Secondary.Click += (_, _) => { if (_failed) _app.OpenCacheFolderOf(_app.Host.Paths.SessionFile); else CloseRequested?.Invoke(); };
        Primary.Click += async (_, _) => { if (_failed) CloseRequested?.Invoke(); else await SignOutAsync(); };
        if (phone && Content is StackPanel p) p.Margin = new Avalonia.Thickness(20);
    }

    /// <summary>"Cancel", Esc, or the end of a sign-out (the window or the card closes).</summary>
    public event Action? CloseRequested;

    /// <summary>The window title follows the state (Windows).</summary>
    public event Action<string>? TitleChanged;

    /// <summary>Signing out (≤ 15 s): the window cannot be closed, "Back" does nothing (4g).</summary>
    internal bool Busy => _busy;

    private async Task SignOutAsync()
    {
        ShowBusy();
        var result = await _app.SignOutAsync();
        _busy = false;
        HeadIcon.Classes.Set("spin", false);
        switch (result)
        {
            case SignOutResult.Done:
                CloseRequested?.Invoke();
                _app.CloseSettings();
                _app.ShowLogin(LoginBanner.SignedOut);
                break;
            case SignOutResult.LocalOnly:
                CloseRequested?.Invoke();
                _app.CloseSettings();
                _app.ShowLogin(LoginBanner.SignedOutLocalOnly);
                break;
            default:
                ShowFailed();
                break;
        }
    }

    /// <summary>4g: signing out (≤ 15 s), both buttons inactive, the window cannot be closed.</summary>
    internal void ShowBusy()
    {
        _busy = true;
        Primary.IsEnabled = Secondary.IsEnabled = false;
        HeadIcon.IsVisible = true;
        HeadIcon.Data = Res<Geometry>("Icon.loader");
        HeadIcon.Foreground = Res<IBrush>("Accent");
        HeadIcon.Classes.Set("spin", true);
        Head.Text = T.Get("logout.busy");
        TitleChanged?.Invoke(T.Get("logout.busy"));
        Body.Text = T.Get("logout.busyBody");
    }

    /// <summary>4h: the session file could not be deleted; shows its path and "Open folder".</summary>
    internal void ShowFailed()
    {
        _busy = false;
        HeadIcon.Classes.Set("spin", false);
        _failed = true;
        HeadIcon.Data = Res<Geometry>("Icon.alert");
        HeadIcon.Foreground = Res<IBrush>("Danger");
        Head.Text = T.Get("logout.failTitle");
        TitleChanged?.Invoke(T.Get("logout.failTitle"));
        Body.Text = _phone ? T.Get("logout.failBodyPhone") : T.Get("logout.failBody");
        // A phone: no path and no "Open folder" (16i), one button.
        PathBox.IsVisible = !_phone;
        if (!_phone) PathText.Text = T.Get("logout.failPath", ("path", _app.Host.Paths.SessionFile));
        SecondaryText.Text = T.Get("set.openFolder");
        SecondaryIcon.IsVisible = true;
        Secondary.IsVisible = !_phone;
        Primary.Content = T.Get("first.ok");
        Primary.Classes.Set("danger", false);
        Primary.Classes.Set("primary", true);
        Primary.IsEnabled = Secondary.IsEnabled = true;
    }

    private TRes Res<TRes>(string key) where TRes : class =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is TRes t ? t : throw new InvalidOperationException($"Resource {key} missing.");
}

using Avalonia.Controls;

namespace Twp.App.Views;

/// <summary>"About Laterna" on Windows: a window around <see cref="AboutView"/> (8a, 8b).</summary>
public partial class AboutWindow : Window
{
    internal static Uri Repo => AboutView.Repo;
    internal static Uri Discussions => AboutView.Discussions;
    internal static Uri Privacy => AboutView.Privacy;
    internal static Uri PrivacyUk => AboutView.PrivacyUk;
    internal static Uri License => AboutView.License;

    public AboutWindow() : this(null!) { } // designer

    public AboutWindow(AppController app)
    {
        InitializeComponent();
        Title = T.Get("about.title");
        View = new AboutView(app);
        Content = View;
        View.WireKeys(this);
        View.CloseRequested += Close;
        Closed += (_, _) => View.OnClosed();
    }

    internal AboutView View { get; }

    /// <summary>A named control of the content (tests; the view has its own name scope).</summary>
    internal T? FindControl<T>(string name) where T : Control => View.FindControl<T>(name);

    internal bool ShowingNotices => View.ShowingNotices;
    internal void ShowUpdate(Twp.Core.Update.UpdateStatus s) => View.ShowUpdate(s);
    internal void ShowNotices(bool show) => View.ShowNotices(show);
}

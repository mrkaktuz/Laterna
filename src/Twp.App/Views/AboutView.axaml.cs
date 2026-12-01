using Avalonia.Controls;
using Avalonia.Input;

namespace Twp.App.Views;

/// <summary>
/// "About Laterna" (8a) with "Third-party libraries" (8b) in the same place: the content of <see cref="AboutWindow"/> and of
/// the phone page (16k; there "Back" goes from 8b to 8a, and there is no "Close").
/// </summary>
public partial class AboutView : UserControl
{
    // Fixed addresses (not in resources): the repository, its Discussions, PRIVACY.md and LICENSE on the default branch.
    internal const string RepoUrl = "https://github.com/mrkaktuz/Laterna";
    internal static readonly Uri Repo = new(RepoUrl);
    /// <summary>rc.13 (Д10а): the author's site (no tracking parameters).</summary>
    internal static readonly Uri Site = new("https://yydev.top/");
    internal static readonly Uri Discussions = new(RepoUrl + "/discussions");
    internal static readonly Uri Privacy = new(RepoUrl + "/blob/main/PRIVACY.md");
    internal static readonly Uri PrivacyUk = new(RepoUrl + "/blob/main/PRIVACY.uk.md");
    internal static readonly Uri License = new(RepoUrl + "/blob/main/LICENSE");

    private readonly AppController _app;
    private bool _noticesLoaded;

    private readonly bool _phone;

    public AboutView() : this(null!) { } // designer

    public AboutView(AppController app, bool phone = false)
    {
        _app = app;
        _phone = phone;
        InitializeComponent();
        AppName.Text = T.Get("app.name");
        Tagline.Text = T.Get("app.tagline");
        VersionText.Text = T.Get("about.version", ("version", app?.Host.Version ?? "0.0.0"));
        Disclaimer.Text = T.Raw("about.disclaimer"); // legal text: no {app} substitution
        GithubText.Text = T.Get("about.github");
        DiscussionsText.Text = T.Get("about.discussions");
        PrivacyText.Text = T.Get("about.privacy");
        LicenseText.Text = T.Get("about.license");
        NoticesText.Text = T.Get("about.notices");
        NoticesTitle.Text = T.Get("about.notices");
        NoticesLead.Text = T.Get("about.noticesLead");
        BackText.Text = T.Get("about.back");
        CloseButton.Content = T.Get("about.close");
        // rc.13 (Д10): fixed, as in LICENSE (changed together with it, never from the clock).
        CopyrightText.Text = T.Get("about.copyright");
        Avalonia.Automation.AutomationProperties.SetName(CopyrightText, T.Get("about.copyrightName"));
        // rc.13 (Д10а): the author's site — only "yydev.top" is a link.
        SiteText.Text = T.Get("about.site");
        Avalonia.Automation.AutomationProperties.SetName(SiteLink, T.Get("about.siteName"));
        SiteLink.Click += (_, _) => Open(Site);

        Avalonia.Automation.AutomationProperties.SetName(VersionButton, T.Get("about.checkName", ("version", app?.Host.Version ?? "0.0.0")));
        VersionButton.Click += (_, _) => CheckNow();
        GithubRow.Click += (_, _) => Open(Repo);
        ReleaseLink.Click += (_, _) => { if (ReleaseLink.Tag is string v) Open(Twp.Core.Update.Updater.ReleasePage(v)); };
        DiscussionsRow.Click += (_, _) => Open(Discussions);
        // The policy in the interface language (Ukrainian UI → PRIVACY.uk.md).
        PrivacyRow.Click += (_, _) => Open(T.Culture.TwoLetterISOLanguageName == "uk" ? PrivacyUk : Privacy);
        LicenseRow.Click += (_, _) => Open(License);
        NoticesRow.Click += (_, _) => ShowNotices(true);
        BackButton.Click += (_, _) => ShowNotices(false);
        CloseButton.Click += (_, _) => CloseRequested?.Invoke();
        if (app?.Host.Updater is { } updater)
        {
            void OnUpdate(Twp.Core.Update.UpdateStatus s) => Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowUpdate(s));
            updater.Changed += OnUpdate;
            _unsubscribe = () => updater.Changed -= OnUpdate;
            ShowUpdate(updater.Status);
        }
        if (_phone)
        {
            // 16k: the page bar has "Back"; no "Close" (its footer goes), no "Back" link on 8b.
            CloseButton.IsVisible = false; // rc.13 (28b): the footer stays for "© 2026 YYdev" at the page's bottom
            if (Content is Grid root) root.Margin = new Avalonia.Thickness(16, 8, 16, 24);
            BackButton.IsVisible = false;
            NoticesTitle.Margin = new Avalonia.Thickness(0, 0, 0, 4);
        }
    }

    private Action? _unsubscribe;

    /// <summary>"Close" (the window closes).</summary>
    public event Action? CloseRequested;

    /// <summary>The page bar's title: the notices have their own (8b).</summary>
    public string PageTitle => NoticesPanel.IsVisible ? T.Get("about.notices") : T.Get("about.title");

    public event Action? PageTitleChanged;

    /// <summary>Esc (the window) and the phone's "Back": 8b goes back to 8a; true = handled.</summary>
    public bool HandleBack()
    {
        if (!NoticesPanel.IsVisible) return false;
        ShowNotices(false);
        return true;
    }

    /// <summary>Esc goes back from 8b, else closes (tunnel: the notices TextBox would otherwise take Esc for itself).</summary>
    internal void WireKeys(Avalonia.Input.InputElement keyRoot) =>
        keyRoot.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (!HandleBack()) CloseRequested?.Invoke();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

    internal void OnClosed() => _unsubscribe?.Invoke();

    internal bool ShowingNotices => NoticesPanel.IsVisible;

    private static long? _lastCheckTap;
    private const long CheckTapPause = 30_000;

    /// <summary>Tests: the next tap checks at once.</summary>
    internal static void ResetCheckTapForTests() => _lastCheckTap = null;

    /// <summary>
    /// rc.11: a tap on the version checks for updates at once — the line under it shows "Checking…" and the result. Off
    /// ("Check for updates" turned off) it does nothing: no request the person turned off.
    /// </summary>
    private void CheckNow()
    {
        if (_app?.Host.Updater is not { } updater || !updater.Enabled) return;
        // Many taps are one check per 30 s: the release feed allows few anonymous requests an hour.
        var now = Environment.TickCount64;
        if (_lastCheckTap is { } last && now - last < CheckTapPause) return;
        _lastCheckTap = now;
        _ = Task.Run(async () =>
        {
            try { await updater.CheckNowAsync(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Warn($"Update check failed ({ex.GetType().Name})."); }
        });
    }

    /// <summary>The line under the version (HANDOFF 11b–11g); nothing before the first check.</summary>
    internal void ShowUpdate(Twp.Core.Update.UpdateStatus s)
    {
        var (icon, brush, key) = s.State switch
        {
            Twp.Core.Update.UpdateState.Latest => ("Icon.okc", "Ok", "upd.latest"),
            Twp.Core.Update.UpdateState.Checking => (null, "Muted", "upd.checking"),
            Twp.Core.Update.UpdateState.Downloading => ("Icon.download", "Muted", "upd.downloading"),
            Twp.Core.Update.UpdateState.Ready => ("Icon.download", "Accent", "upd.ready"),
            Twp.Core.Update.UpdateState.Error => ("Icon.warn", "Warn", "upd.err"),
            Twp.Core.Update.UpdateState.Off => ("Icon.power", "Muted", _phone ? "upd.offPhone" : "upd.off"),
            Twp.Core.Update.UpdateState.Available => ("Icon.download", "Accent", "upd.available"),
            Twp.Core.Update.UpdateState.Test => ("Icon.code", "Muted", "upd.test"),
            _ => (null, "Muted", ""),
        };
        UpdateRow.IsVisible = key.Length > 0;
        UpdateSpinner.IsVisible = s.State == Twp.Core.Update.UpdateState.Checking;
        UpdateIcon.IsVisible = icon is not null;
        if (icon is not null && this.TryFindResource(icon, out var g) && g is Avalonia.Media.Geometry geometry) UpdateIcon.Data = geometry;
        if (this.TryFindResource(brush, ActualThemeVariant, out var b) && b is Avalonia.Media.IBrush ib) UpdateIcon.Foreground = ib;
        UpdateText.Text = key.Length > 0 ? T.Get(key, ("version", s.Version ?? "")) : "";
        // "Ready" is the one that matters: its text in Text, the others Muted.
        var strong = s.State is Twp.Core.Update.UpdateState.Ready or Twp.Core.Update.UpdateState.Available;
        if (this.TryFindResource(strong ? "Text" : "Muted", ActualThemeVariant, out var t) && t is Avalonia.Media.IBrush tb)
            UpdateText.Foreground = tb;
        // 16k: the release page link under "Version X is available" (a phone downloads nothing itself).
        ReleaseLink.IsVisible = s.State == Twp.Core.Update.UpdateState.Available && s.Version is not null;

        ReleaseLinkText.Text = T.Get("upd.releasePage");
        ReleaseLink.Tag = s.Version;
    }

    private void Open(Uri uri)
    {
        try { _app.Host.OpenUrl(uri); }
        catch (Exception ex) { Twp.Core.AppLog.Warn($"Could not open the browser ({ex.GetType().Name})."); }
    }

    internal void ShowNotices(bool show)
    {
        if (show && !_noticesLoaded)
        {
            string? text = null;
            try { text = _app.Host.ThirdPartyNotices(); }
            catch (Exception ex) { Twp.Core.AppLog.Warn($"Third-party notices not read ({ex.GetType().Name})."); }
            NoticesBox.Text = string.IsNullOrEmpty(text) ? T.Get("about.noticesMissing") : NoticesReflow.Apply(text);
            _noticesLoaded = true;
        }
        HeaderPanel.IsVisible = !show; // 8b starts with "Back" (no header)
        if (_phone) NoticesTitle.IsVisible = false; // the page bar says it
        MainPanel.IsVisible = !show;
        CopyrightRow.IsVisible = !show; // 8b (third-party notices): not there
        NoticesPanel.IsVisible = show;
        CloseButton.Classes.Set("primary", !show); // 8b: Close is secondary
        if (show) NoticesBox.Focus(); else NoticesRow.Focus();
        PageTitleChanged?.Invoke();
    }
}

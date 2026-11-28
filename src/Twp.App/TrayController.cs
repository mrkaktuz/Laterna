using Avalonia;
using Avalonia.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.App;

/// <summary>Tray icon, its menu (HANDOFF 6a–6g) and tooltip, driven by the engine status.</summary>
internal sealed class TrayController : IDisposable
{
    private readonly AppController _app;
    private readonly TrayIcon _icon;
    private readonly NativeMenuItem _status, _update, _signIn, _next, _hide, _refresh, _folder, _settings, _about, _logout, _quit;
    // At most 4 states × 2 themes + 8 sync frames × 2 themes, loaded once each (never a new icon per frame).
    private readonly Dictionary<(TrayIconKind, bool, int), WindowIcon> _icons = [];
    private (TrayIconKind, bool, int)? _shown;

    public TrayController(AppController app)
    {
        _app = app;
        _status = new NativeMenuItem { IsEnabled = false };
        _update = Item("tray.updateReady", _app.InstallUpdateAndRestart); // 11a: right under the status, only when ready
        _signIn = Item("tray.signin", _app.ShowSignIn);
        _next = Item("tray.next", () => Run(_app.Engine.NextAsync));
        _hide = Item("tray.hide", () => Run(_app.Engine.HideCurrentAsync));
        _refresh = Item("tray.refresh", () => Run(_app.Engine.SyncNowAsync));
        _folder = Item("tray.folder", _app.OpenCacheFolder);
        _settings = Item("tray.settings", _app.ShowSettings);
        _about = Item("tray.about", _app.ShowAbout);
        _logout = Item("tray.logout", () => _app.ShowSignOut());
        _quit = Item("tray.quit", _app.Quit);

        _icon = new TrayIcon
        {
            Menu =
            [
                _status, _update, _signIn, new NativeMenuItemSeparator(),
                _next, _hide, new NativeMenuItemSeparator(),
                _refresh, _folder, _settings, new NativeMenuItemSeparator(),
                _about, _logout, _quit,
            ],
        };
        _icon.Clicked += (_, _) => _app.OnTrayClicked();
        TrayIcon.SetIcons(Application.Current!, [_icon]);
        Update(_app.Engine.Status);
    }

    /// <summary>Menu texts in the current UI language (after a language change).</summary>
    public void RefreshTexts()
    {
        foreach (var (item, key) in new[] { (_signIn, "tray.signin"), (_next, "tray.next"), (_hide, "tray.hide"), (_refresh, "tray.refresh"),
                     (_folder, "tray.folder"), (_settings, "tray.settings"), (_about, "tray.about"), (_logout, "tray.logout"), (_quit, "tray.quit") })
            item.Header = T.Get(key);
        Update(_app.Engine.Status);
    }

    private static NativeMenuItem Item(string key, Action action)
    {
        var item = new NativeMenuItem(T.Get(key));
        item.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception ex) { AppLog.Error($"Tray action {key} failed", ex); }
        };
        return item;
    }

    /// <summary>Menu actions are fire-and-forget: errors go to the log, never crash the app.</summary>
    private static async void Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { AppLog.Error("Tray action failed", ex); }
    }

    public void Update(EngineStatus st)
    {
        var settings = _app.Engine.Settings;
        // "Updating…" as long as the window and the icon say so (at least 1 s, HANDOFF 8 Ф1–Ф2).
        var statusText = _app.Sync.Shown && st.State is EngineState.Ok or EngineState.Empty ? T.Get("tray.st.syncNoCount") : StatusText(st, settings);
        _status.Header = statusText;

        var update = _app.Host.Updater?.Status;
        _update.IsVisible = update is { State: Twp.Core.Update.UpdateState.Ready };
        if (update?.Version is { } v) _update.Header = T.Get("tray.updateReady", ("version", v));
        var signedIn = st.State != EngineState.Login;
        _signIn.IsVisible = !signedIn && !_app.SigningOut;
        _logout.IsVisible = _app.SignedIn;
        var changing = _app.Engine.IsChanging; // a wallpaper is being set: one change at a time
        _next.IsEnabled = st.CanAdvance && !changing;
        _hide.IsEnabled = st.CurrentKey is not null && WallpaperIsOurs() && !changing;
        _refresh.IsEnabled = st.State is EngineState.Ok or EngineState.Empty;

        // Login > offline > the turning sync arrows (Ф2; shown at least 1 s) > normal. FLOOD_WAIT is normal + its text.
        var kind = st.State switch
        {
            EngineState.Login => TrayIconKind.Error,
            EngineState.Offline => TrayIconKind.Offline,
            _ when _app.Sync.Shown => TrayIconKind.Sync,
            _ => TrayIconKind.Normal,
        };
        SetIcon(kind, _app.Host.TaskbarIsLight(), kind == TrayIconKind.Sync ? _app.Sync.Frame : 0);

        _icon.ToolTipText = TipText(st, statusText);
    }

    /// <summary>
    /// Tooltip (≤ 127 characters): "Updated at" only when all is well; a problem (nothing found, channel gone or
    /// protected) is said there too, as in the menu.
    /// </summary>
    internal static string TipText(EngineStatus st, string statusText)
    {
        var allWell = st.State == EngineState.Ok && !st.NothingFound && !st.ProtectedChannel && !st.ChannelNotFound && st.ChannelProblems.Count == 0;
        var tip = allWell && st.LastSync is { } last
            ? T.Get("tray.tip", ("time", T.Time(last)))
            : $"{T.Raw("app.name")} — {statusText}";
        return tip.Length > 127 ? Truncate(tip, 126) + "…" : tip;
    }

    internal static string StatusText(EngineStatus st, TwpSettings settings) => st.State switch
    {
        EngineState.Login => T.Get("tray.st.login"),
        EngineState.Offline => T.Get("tray.st.offline"),
        EngineState.Flood => T.Get("tray.st.flood", ("min", Math.Max(1, (int)Math.Ceiling(((st.FloodUntil ?? DateTimeOffset.UtcNow) - DateTimeOffset.UtcNow).TotalMinutes)))),
        EngineState.Sync => T.Get("tray.st.syncNoCount"),
        _ when st.ProtectedChannel => T.Get("tray.st.protected", ("channel", Short(settings.Channel))),
        _ when st.ChannelNotFound => T.Get("tray.st.notFound", ("channel", Short(settings.Channel))),
        // Stage 2: some channels are missing, restrict saving or fail (HANDOFF 9q); also when all of them fail for
        // different reasons (the two lines above are for "all with the same problem").
        _ when st.ChannelProblems.Count > 0 && st.ChannelCount > 1 =>
            T.Get("tray.st.channelsIssue", ("n", st.ChannelProblems.Count)),
        _ when (st.NothingFound || st.State == EngineState.Empty) && settings.Mode == SourceMode.Keywords =>
            T.Get("tray.st.empty", ("word", Short(settings.Keywords))),
        _ when st.NothingFound || st.State == EngineState.Empty => T.Get("tray.st.noneInChannel", ("channel", Short(settings.Channel))),
        _ when st.LastSync is { } t => T.Plural("tray.st.ok", st.ImageCount, ("time", T.Time(t))),
        _ => T.Plural("tray.st.okNoTime", st.ImageCount),
    };

    /// <summary>A channel name or words in the tray menu: Win32 menus neither wrap nor cut, so long ones are shortened to 24.</summary>
    internal static string Short(string channel) => channel.Length > 24 ? Truncate(channel, 23) + "…" : channel;

    /// <summary>Cuts at a text element boundary (never inside an emoji / surrogate pair).</summary>
    private static string Truncate(string s, int max)
    {
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(s);
        var end = 0;
        while (e.MoveNext() && e.ElementIndex + ((string)e.Current).Length <= max) end = e.ElementIndex + ((string)e.Current).Length;
        return s[..end];
    }

    private bool WallpaperIsOurs() => _app.Engine.CurrentIsOnScreen();

    private bool _frameFailed;

    /// <summary>The next frame of the turning icon (10 times a second): nothing else of the menu is touched.</summary>
    public void ShowSyncFrame()
    {
        if (_shown is not { } s || s.Item1 != TrayIconKind.Sync || !_app.Sync.Shown) return;
        try
        {
            SetIcon(TrayIconKind.Sync, _app.Host.TaskbarIsLight(), _app.Sync.Frame);
            _frameFailed = false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_frameFailed) AppLog.Warn($"Tray sync frame not shown ({ex.GetType().Name})."); // once, not 10 times a second
            _frameFailed = true;
        }
    }

    private void SetIcon(TrayIconKind kind, bool light, int frame)
    {
        if (_shown == (kind, light, frame) || _app.Host.TrayIcon is null) return;
        if (!_icons.TryGetValue((kind, light, frame), out var icon))
        {
            using var stream = _app.Host.TrayIcon(kind, light, frame);
            icon = new WindowIcon(stream);
            _icons[(kind, light, frame)] = icon;
        }
        _icon.Icon = icon;
        _shown = (kind, light, frame);
    }

    public void Dispose()
    {
        _icon.IsVisible = false;
        _icon.Dispose();
    }
}

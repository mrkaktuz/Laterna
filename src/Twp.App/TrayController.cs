using Avalonia;
using Avalonia.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Mixes;
using Screens = Twp.Core.Mixes.Screens;
using Twp.Core.Settings;

namespace Twp.App;

/// <summary>Tray icon, its menu and tooltip, driven by the engine status.</summary>
internal sealed class TrayController : IDisposable
{
    private readonly AppController _app;
    private readonly TrayIcon _icon;
    private readonly NativeMenuItem _status, _update, _signIn, _next, _hide, _refresh, _folder, _settings, _about, _logout, _quit;
    // Windows 0.4.0: with screens the tray drives the "Desktop" screen only.
    private readonly NativeMenuItem? _prev, _pause, _open;
    private Screens? Desk => _app.Host.Screens;
    // At most 4 states × 2 themes + 8 sync frames × 2 themes, loaded once each (never a new icon per frame).
    private readonly Dictionary<(TrayIconKind, bool, int), WindowIcon> _icons = [];
    private (TrayIconKind, bool, int)? _shown;

    public TrayController(AppController app)
    {
        _app = app;
        _status = new NativeMenuItem { IsEnabled = false };
        _update = Item("tray.updateReady", _app.InstallUpdateAndRestart); // right under the status, only when ready
        _signIn = Item("tray.signin", _app.ShowSignIn);
        _next = Item("tray.next", () => Run(_app.Engine.NextAsync));
        _hide = Item("tray.hide", () => Run(_app.Engine.HideCurrentAsync));
        _refresh = Item("tray.refresh", () => Run(_app.Engine.SyncNowAsync));
        _folder = Item("tray.folder", _app.OpenCacheFolder);
        _settings = Item("tray.settings", _app.ShowSettings);
        _about = Item("tray.about", _app.ShowAbout);
        _logout = Item("tray.logout", () => _app.ShowSignOut());
        _quit = Item("tray.quit", _app.Quit);

        if (Desk is { } desk)
        {
            _next = Item("tray.next", () => Run(() => desk.NextAsync(ScreenKind.Home)));
            _prev = Item("win.tray.prev", () => Run(() => desk.BackAsync(ScreenKind.Home)));
            _pause = Item("win.tray.pause", TogglePause);
            _hide = Item("tray.hide", () => Run(HideCurrentAsync));
            _refresh = Item("win.tray.refresh", () => Run(_app.Engine.SyncNowAsync));
            _open = Item("win.tray.open", _app.OnTrayClicked);
            desk.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(() => Update(_app.Engine.Status));
        }
        _icon = new TrayIcon
        {
            Menu = Desk is null
                ?
                [
                    _status, _update, _signIn, new NativeMenuItemSeparator(),
                    _next, _hide, new NativeMenuItemSeparator(),
                    _refresh, _folder, _settings, new NativeMenuItemSeparator(),
                    _about, _logout, _quit,
                ]
                :
                [
                    _status, _update, _signIn, new NativeMenuItemSeparator(),
                    _next, _prev!, _pause!, _hide, new NativeMenuItemSeparator(),
                    _refresh, new NativeMenuItemSeparator(),
                    _open!, new NativeMenuItemSeparator(),
                    _quit,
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
        if (Desk is not null)
            foreach (var (item, key) in new[] { (_prev!, "win.tray.prev"), (_refresh, "win.tray.refresh"), (_open!, "win.tray.open") })
                item.Header = T.Get(key);
        Update(_app.Engine.Status);
    }

    /// <summary>"Pause" stops only the automatic changes of the desktop; "Resume" lets them go on.</summary>
    private void TogglePause()
    {
        if (Desk is not { } desk) return;
        desk.Pause(ScreenKind.Home, !desk.PlanOf(ScreenKind.Home).Paused);
        Update(_app.Engine.Status);
    }

    /// <summary>"Don't show this one" asks first; the picture leaves every mix and the desktop takes the next one.</summary>
    private ConfirmWindow? _asking;

    private async Task HideCurrentAsync()
    {
        if (_asking is { } open) { open.Activate(); return; } // one question at a time
        if (Desk is not { } desk || desk.CurrentOf(ScreenKind.Home) is not { } image) return;
        var ask = _asking = new ConfirmWindow(T.Get("player.hideTitle"), T.Get("hide.body"), T.Get("set.cancel"), T.Get("player.hide"), danger: true);
        bool yes;
        try { yes = await ask.AskAsync(); }
        finally { _asking = null; }
        // The picture asked about (it may have changed on the desktop meanwhile: that one is still the one hidden).
        if (!yes) return;
        if (!await _app.Engine.HideAsync(image.Key)) return;
        await desk.PictureHiddenAsync(image.Key);
        AppLog.Info("Picture hidden from the tray.");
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

    /// <summary>«1,2 ГБ» / «1.2 GB» (megabytes under 1 GB).</summary>
    internal static string Gb(long bytes)
    {
        var uk = T.Culture.TwoLetterISOLanguageName == "uk";
        return bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0", T.Culture) + "\u00a0" + (uk ? "ГБ" : "GB")
            : (bytes / 1048576.0).ToString("0", T.Culture) + "\u00a0" + (uk ? "МБ" : "MB");
    }

    public void Update(EngineStatus st)
    {
        var settings = _app.Engine.Settings;
        // "Updating…" as long as the window and the icon say so (at least 1 s).
        var statusText = _app.Sync.Shown && st.State is EngineState.Ok or EngineState.Empty ? T.Get("tray.st.syncNoCount")
            : Desk is { } d ? DeskStatus(st, d) : StatusText(st, settings);
        // Windows 0.4.1: the cache being moved, or its drive gone, is said first.
        if (_app.CacheMoving is { } moving)
            statusText = moving == Twp.Core.Engine.CacheMoveStage.Copying
                ? T.Get("win.cacheMoving", ("done", Gb(_app.CacheMoveDone.Done)), ("total", Gb(_app.CacheMoveDone.Total)))
                : T.Get(moving == Twp.Core.Engine.CacheMoveStage.Checking ? "win.cacheChecking" : "win.cacheCleaning");
        else if (_app.CacheGone) statusText = T.Get("win.cacheGoneT");
        _status.Header = statusText;

        var update = _app.Host.Updater?.Status;
        _update.IsVisible = update is { State: Twp.Core.Update.UpdateState.Ready };
        if (update?.Version is { } v) _update.Header = T.Get("tray.updateReady", ("version", v));
        var signedIn = st.State != EngineState.Login;
        _signIn.IsVisible = !signedIn && !_app.SigningOut;
        _logout.IsVisible = _app.SignedIn;
        var changing = _app.Engine.IsChanging; // a wallpaper is being set: one change at a time
        if (Desk is { } desk)
        {
            var plan = desk.PlanOf(ScreenKind.Home);
            var mixes = plan.Mode == ScreenMode.Mixes;
            _next.IsEnabled = mixes && !changing; // One change at a time (a double click queued two)
            _prev!.IsEnabled = desk.PeekPrevious(ScreenKind.Home) is not null && !changing;
            _pause!.Header = T.Get(plan.Paused ? "win.tray.resume" : "win.tray.pause");
            _pause.IsEnabled = mixes;
            _hide.IsEnabled = desk.CurrentOf(ScreenKind.Home) is not null && _app.Host.Wallpaper.IsOurs(Twp.Core.Abstractions.WallpaperScreen.Home) != false;
        }
        else
        {
            _next.IsEnabled = st.CanAdvance && !changing;
            _hide.IsEnabled = st.CurrentKey is not null && WallpaperIsOurs() && !changing;
        }
        _refresh.IsEnabled = st.State is EngineState.Ok or EngineState.Empty;

        // Error > offline > an update ready > the turning sync arrows (shown at least 1 s) > paused > normal (0.4.1: the
        // colour icon has the pause and the update too). FLOOD_WAIT is normal + its text.
        var kind = st.State switch
        {
            EngineState.Login => TrayIconKind.Error,
            EngineState.Offline => TrayIconKind.Offline,
            _ when Desk is not null && update is { State: Twp.Core.Update.UpdateState.Ready } => TrayIconKind.Update,
            _ when _app.Sync.Shown => TrayIconKind.Sync,
            _ when Desk is { } paused && paused.PlanOf(ScreenKind.Home).Paused => TrayIconKind.Paused,
            _ => TrayIconKind.Normal,
        };
        SetIcon(kind, _app.Host.TaskbarIsLight(), kind == TrayIconKind.Sync ? _app.Sync.Frame : 0);

        _icon.ToolTipText = Desk is { } dk ? DeskTip(statusText, dk) : TipText(st, statusText);
    }

    /// <summary>
    /// The first line — a problem first (sign-in, offline, Telegram's pause, channels), else what the desktop does:
    /// «Desktop: "Night", every hour» / paused / one picture / Laterna leaves it alone / not set up yet.
    /// </summary>
    internal static string DeskStatus(EngineStatus st, Screens desk)
    {
        switch (st.State)
        {
            case EngineState.Login: return T.Get("tray.st.login");
            case EngineState.Offline: return T.Get("tray.st.offline");
            case EngineState.Flood: return T.Get("tray.st.flood", ("min", Math.Max(1, (int)Math.Ceiling(((st.FloodUntil ?? DateTimeOffset.UtcNow) - DateTimeOffset.UtcNow).TotalMinutes))));
            case EngineState.Sync: return T.Get("tray.st.syncNoCount");
        }
        if (st.ChannelProblems.Count > 0) return T.Get("tray.st.channelsIssue", ("n", st.ChannelProblems.Count));
        var plan = desk.PlanOf(ScreenKind.Home);
        return plan.Mode switch
        {
            ScreenMode.Mixes when plan.Paused => T.Get("win.tray.st.paused"),
            ScreenMode.Mixes => T.Get("win.tray.st.desk", ("name", Short(MixNames(desk))), ("every", T.Every(plan.IntervalMinutes))),
            ScreenMode.Single => T.Get("win.tray.st.one"),
            ScreenMode.Off => T.Get("win.tray.st.off"),
            _ => T.Get("win.tray.st.notSet"),
        };
    }

    /// <summary>"Night", or "Night and 1 more" (the first in the screen's order).</summary>
    private static string MixNames(Screens desk)
    {
        var mixes = desk.MixesInUse().ToDictionary(m => m.Id);
        var ids = desk.MixIdsOf(ScreenKind.Home).Where(mixes.ContainsKey).ToList();
        if (ids.Count == 0) return "";
        var first = mixes[ids[0]].Name;
        return ids.Count == 1 ? first : T.Get("mix.andMore", ("name", first), ("n", ids.Count - 1));
    }

    /// <summary>Two lines, «Laterna» and the menu's first line (+ « · next at 14:30» while a mix runs); ≤ 127 characters.</summary>
    internal static string DeskTip(string statusText, Screens desk)
    {
        var status = desk.NextAt(ScreenKind.Home) is { } at ? $"{statusText} · {T.Get("scr.nextAt", ("time", T.Time(at)))}" : statusText;
        var tip = T.Get("win.tip", ("status", status));
        if (tip.Length <= 127) return tip;
        var room = 126 - (tip.Length - status.Length);
        return T.Get("win.tip", ("status", Truncate(status, Math.Max(1, room)) + "…"));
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
        // Some channels are missing, restrict saving or fail; also when all of them fail for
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

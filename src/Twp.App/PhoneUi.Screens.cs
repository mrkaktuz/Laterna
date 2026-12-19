using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Screens = Twp.Core.Mixes.Screens;

namespace Twp.App;

/// <summary>
/// 0.3.0: three tabs — "Channels", "Wallpapers" (the start tab: the two screens), "Mixes" — under
/// the bottom bar, each with its own stack; the "Change" sheet, the first choice (C1) and the
/// self-update's permission sheet.
/// </summary>
internal sealed partial class PhoneUi
{
    private ScreensView? _screensView;
    private bool _tabsShown;

    /// <summary>The tour of the tabs after the first choice (tests that do not look at it turn it off).</summary>
    internal bool TabsTourAfterFirst { get; set; } = true;

    /// <summary>The "Wallpapers" tab's view (tests).</summary>
    internal ScreensView? ScreensTab => _screensView;

    private Screens ScreensOrThrow => _app.Host.Screens ?? throw new InvalidOperationException("No screens on this platform.");
    private MixStore MixesOrThrow => _app.Host.Mixes ?? throw new InvalidOperationException("No mixes on this platform.");

    private void ShowTabs()
    {
        if (_tabsShown && Shell.TabsOn) { UpdateTabs(); return; }
        _tabsShown = true;
        _login = null;
        StartWatchdog();
        StartTour31(); // 0.3.1: the first load and the tour of a new install (before the old cache: it waits for the tour)
        // 0.3.1: the old cache becomes master copies while the app is open (not during the tour).
        _ = Task.Run(() => { try { _app.Engine.ProcessOldCache(); } catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Old cache not checked ({ex.GetType().Name})."); } });
        Shell.ResetToTabs(tab => tab switch
        {
            NavTab.Channels => ChannelsTabPage(),
            NavTab.Mixes => MixesTabPage(),
            _ => WallpapersPage(),
        });
        UpdateTabs();
    }

    private static UiWatchdog? _watchdog;
    private volatile string _pageName = "-";

    /// <summary>0.3.2: one watchdog for the process (the phone's pages); what it says is read off the UI thread.</summary>
    private void StartWatchdog()
    {
        Shell.TabChanged += _ => _pageName = Shell.Top?.Content?.GetType().Name ?? "-";
        if (_watchdog is not null) return;
        var engine = _app.Engine;
        _watchdog = new UiWatchdog(() =>
        {
            var f = engine.Fill;
            return $"page {_pageName}; sync {(engine.Status.State == Twp.Core.Engine.EngineState.Sync ? "on" : "off")}, deep {(engine.DeepRunning ? "on" : "off")}, "
                + $"download {(engine.DownloadingNow is not null ? "on" : "off")}, background {f.State} {f.Done}/{f.Total}, masters {engine.MastersQueued}";
        });
    }

    private void UpdateTabs()
    {
        _screensView?.Update();
        _screensView?.SetOffer(OfferWanted()); // 0.3.7: the notifications' card, then the battery's
        _channelsView?.Update();
        _channelPage?.UpdateIndex();
        MixPage?.UpdateFromEngine();
        _pageName = Shell.Top?.Content?.GetType().Name ?? "-";
        Shell.SetChannelsBadge(_app.Engine.Status.ChannelProblems.Values.Any(p => p is Twp.Core.Engine.ChannelProblem.NotFound or Twp.Core.Engine.ChannelProblem.Protected));
        foreach (var s in _statusLines.Values) s.Update();
        foreach (var b in _updateHints.Values) b.Update();
    }

    private readonly Dictionary<NavTab, UpdateHintBanner> _updateHints = [];

    /// <summary>0.3.3: the update's offer on «Канали» / «Добірки»: «Оновити» goes to «Шпалери» and starts it there.</summary>
    private UpdateHintBanner NewUpdateHint(NavTab tab)
    {
        var b = new UpdateHintBanner(_app, () => { Shell.SwitchTab(NavTab.Wallpapers); _ = InstallUpdateAsync(); });
        _updateHints[tab] = b;
        return b;
    }

    // ---- 0.3.2: the background download's banner on the three tabs ------------------------------------------

    // 0.4.7: the status line on «Шпалери» and «Добірки» too (as on «Канали», without its «Оновити» row).
    private readonly Dictionary<NavTab, Views.StatusLine> _statusLines = [];

    /// <summary>The status lines of the tabs (tests).</summary>
    internal IReadOnlyDictionary<NavTab, Views.StatusLine> StatusLinesForTests => _statusLines;

    private Views.StatusLine NewStatusLine(NavTab tab)
    {
        var line = new Views.StatusLine(new Border { IsVisible = false, Height = 0 },
            () => _tour31 is not null ? StatusNow.Nothing // not while the tour runs (as the download banner was)
                : StatusNow.Of(_app.Engine.Activity, _app.Engine.Fill, _app.Host.BackupSending, _app.Engine.Settings.CacheLimitGb),
            () => _app.Engine.Status.LastSync, () => DateTimeOffset.UtcNow) { Name = $"StatusLine_{tab}" };
        _statusLines[tab] = line;
        return line;
    }


    /// <summary>A tapped notification: "wallpapers", "update", "channels" or "channel:&lt;name&gt;" (not during the tour).</summary>
    internal void OpenFromNotification(string open)
    {
        if (!Shell.TabsOn || _tour31 is not null) return;
        // 0.4.4: a shared mix's link (Android's laterna:// intent).
        if (open.StartsWith("link:", StringComparison.Ordinal)) { Shell.SwitchTab(NavTab.Mixes); Shell.PopToRoot(); OpenLink(open["link:".Length..]); return; }
        if (open == "getmix") { Shell.SwitchTab(NavTab.Mixes); Shell.PopToRoot(); ShowGetMix(); return; } // 0.4.4: the scanner's «Вставити посилання»
        if (open == "channels" || open.StartsWith("channel:", StringComparison.Ordinal))
        {
            Shell.SwitchTab(NavTab.Channels);
            Shell.PopToRoot();
            var name = open.StartsWith("channel:", StringComparison.Ordinal) ? open["channel:".Length..] : null;
            var known = name is null ? null : _app.Engine.Settings.AllChannels.FirstOrDefault(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));
            if (known is not null) ShowChannel(known); // a channel removed meanwhile: «Канали»
            return;
        }
        Shell.SwitchTab(NavTab.Wallpapers);
        Shell.PopToRoot();
    }

    // ---- 0.3.7: «Працювати без обмежень батареї?» — once, after the notifications' card (as it is) --------------

    private Border? _batteryOffer;
    private string BatteryOfferMarker => System.IO.Path.Combine(_app.Host.Paths.Root, "battery-offer.done");

    private bool BatteryOfferWanted() =>
        _app.Host.AskBatteryUnrestricted is not null && !Tour31Running && _app.Engine.Status.LastSync is not null
        && !NotifyOfferWanted() && !File.Exists(BatteryOfferMarker) && _app.Host.BatteryUnrestricted?.Invoke() != true;

    private Control? OfferWanted() => DeskOfferWanted() ? _deskOffer ??= DeskOffer()
        : NotifyOfferWanted() ? _notifyOffer ??= NotifyOffer() : BatteryOfferWanted() ? _batteryOffer ??= BatteryOffer()
        : BackupOfferWanted() ? _backupOffer ??= BackupOffer() : null;

    // ---- 0.4.4: the offer of automatic backups — once, after the first offers, while they are off -------------------

    private Border? _backupOffer;
    private string BackupOfferMarker => System.IO.Path.Combine(_app.Host.Paths.Root, "backup-offer.done");

    private bool BackupOfferWanted() =>
        !Tour31Running && _app.Engine.Status.LastSync is not null && _app.Engine.Saved is not null && !File.Exists(BackupOfferMarker)
        && !_app.Host.Backups.State.Auto && (MixesOrThrow.All.Any(m => m.Kind == MixKind.Custom) || _app.Engine.Settings.AllChannels.Count > 2);

    internal Border? BackupOfferForTests => _backupOffer;

    private Border BackupOffer()
    {
        void Done()
        {
            try { File.WriteAllBytes(BackupOfferMarker, []); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _screensView?.SetOffer(null);
        }
        return OfferCard("BackupOffer", "Icon.archive", T.Get("bk.offerT"), T.Get("bk.offerB"), ("BackupOfferNo", T.Get("bk.offerNo")), ("BackupOfferYes", T.Get("bk.offerYes")),
            no: Done, yes: () =>
            {
                Done();
                _app.Host.Backups.SetAuto(true);
                AppLog.Info("Automatic backups on (the offer card).");
                Shell.ShowToast(T.Get("bk.offerDone"));
                _ = Task.Run(async () =>
                {
                    try { await _app.Host.Backups.MakeAsync(automatic: false); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"The first backup not made ({ex.GetType().Name})."); }
                });
            });
    }

    // ---- Windows 0.4.0: no tour — one offer over the cards while the desktop is not set up ----------

    private Border? _deskOffer;
    private bool _deskOfferLater;

    /// <summary>The offer: while the desktop is "not set up yet" and not put off in this run of the app (it comes back at the next start).</summary>
    private bool DeskOfferWanted() =>
        _app.Host.WindowLayout && !_deskOfferLater && ScreensOrThrow.PlanOf(ScreenKind.Home).Mode == ScreenMode.None;

    internal Border? DeskOfferForTests => _deskOffer;

    private Border DeskOffer()
    {
        var name = T.Get("mig.new");
        return OfferCard("DeskOffer", "Icon.monitor", T.Get("win.offerT", ("name", name)), T.Get("win.offerB", ("every", T.Every(60))),
            ("DeskOfferLater", T.Get("win.offerLater")), ("DeskOfferYes", T.Get("win.offerYes")),
            no: () => { _deskOfferLater = true; _screensView?.SetOffer(null); },
            yes: () =>
            {
                // «Нове з каналів»: the 10 newest landscape pictures of each channel, "Fill", every hour, shuffled.
                var mixes = MixesOrThrow;
                // An own mix of that name with the same rule is taken; another of that name (a portrait one) is not — "Name 2".
                var mix = mixes.All.FirstOrDefault(m => m.Name == name && m.Rule is { AllChannels: true, Take: MixTake.Latest, Orientation: Twp.Core.ImageOrientation.Landscape });
                for (var n = 1; mix is null && n < 10; n++)
                {
                    var (error, made) = mixes.Create(n == 1 ? name : $"{name} {n}", new MixRule { AllChannels = true, Take = MixTake.Latest, Count = 10, Orientation = Twp.Core.ImageOrientation.Landscape }, auto: true);
                    if (made is not null) mix = made;
                    else if (error != MixError.NameTaken) break;
                }
                if (mix is null) { Shell.ShowToast(T.Get("put.fail")); return; }
                ScreensOrThrow.FollowMixes(ScreenKind.Home, [mix.Id], 60, QueueOrder.Random);
                AppLog.Info("Desktop set up from the first offer.");
                _screensView?.SetOffer(null);
                _ = ScreensOrThrow.FirstIfNoneAsync();
                UpdateTabs();
            });
    }

    private Border BatteryOffer()
    {
        void Done()
        {
            try { File.WriteAllBytes(BatteryOfferMarker, []); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _screensView?.SetOffer(null);
        }
        return OfferCard("BatteryOffer", "Icon.clock", T.Get("bg.offerT"), T.Get("bg.offerB"), ("BatteryNo", T.Get("bg.offerNo")), ("BatteryYes", T.Get("bg.offerYes")),
            no: Done, yes: () => { Done(); AppLog.Info("Battery limits: asked from the card."); _app.Host.AskBatteryUnrestricted?.Invoke(); });
    }

    /// <summary>A card on «Шпалери» that offers one thing once: an icon and a title, a text, «no» and «yes».</summary>
    private static Border OfferCard(string name, string icon, string titleText, string bodyText, (string Name, string Text) noButton, (string Name, string Text) yesButton, Action no, Action yes)
    {
        var title = new TextBlock { Text = titleText, FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
        Grid.SetColumn(title, 1);
        head.Children.AddRange([MixUi.Icon(icon, 24, "Accent"), title]);
        var body = new TextBlock { Text = bodyText, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12), Classes = { "muted" } };
        var n = new Button { Name = noButton.Name, Content = noButton.Text, MinHeight = 44, Classes = { "outline" } };
        var y = new Button { Name = yesButton.Name, Content = yesButton.Text, MinHeight = 44, Classes = { "primary" } };
        n.Click += (_, _) => no();
        y.Click += (_, _) => yes();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { n, y } };
        var card = new Border { Name = name, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(16, 12, 16, 16), Margin = new Thickness(0, 0, 0, 12),
            Child = new StackPanel { Children = { head, body, buttons } } };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("Border").ToBinding();
        return card;
    }

    // ---- 0.3.1: «Сповіщати про нове?» — once, after the tour (or its skip) and the first sync ------------

    private Border? _notifyOffer;
    private string NotifyOfferMarker => System.IO.Path.Combine(_app.Host.Paths.Root, "notify-offer.done");

    private bool NotifyOfferWanted() =>
        _app.Host.AskNotifications is not null && !Tour31Running && _app.Engine.Status.LastSync is not null
        && !File.Exists(NotifyOfferMarker) && _app.Host.NotificationsAllowed?.Invoke() != true;

    private Border NotifyOffer()
    {
        void Done()
        {
            try { File.WriteAllBytes(NotifyOfferMarker, []); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _screensView?.SetOffer(null);
        }
        return OfferCard("NotifyOffer", "Icon.bell", T.Get("nt.offerT"), T.Get("nt.offerB"), ("NotifyNo", T.Get("nt.offerNo")), ("NotifyYes", T.Get("nt.offerYes")),
            no: Done, yes: () =>
            {
                Done();
                _app.Host.NotificationsAnswered = granted => Avalonia.Threading.Dispatcher.UIThread.Post(() => AppLog.Info($"Notifications {(granted ? "allowed" : "refused")}."));
                _app.Host.AskNotifications?.Invoke();
            });
    }

    private Button Gear()
    {
        var gear = new Button { Name = "GearButton", Classes = { "ghost" }, Width = 44, Height = 44, Padding = default,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        var gearIcon = new LineIcon { Size = 24 };
        gearIcon[!LineIcon.DataProperty] = gear.GetResourceObservable("Icon.gear").ToBinding();
        gearIcon[!LineIcon.ForegroundProperty] = gear.GetResourceObservable("Text").ToBinding();
        gear.Content = gearIcon;
        Avalonia.Automation.AutomationProperties.SetName(gear, T.Get("gs.title"));
        gear.Click += (_, _) => ShowSettings();
        gear.IsVisible = !Tour31Running; // 0.3.1: no gear before the tour's end
        _gears.Add(gear);
        return gear;
    }

    // ---- "Wallpapers" -------------------------------------------------------------------------------------------

    private PhonePage WallpapersPage()
    {
        var view = new ScreensView(_app, ScreensOrThrow, MixesOrThrow);
        _screensView?.OnClosed();
        _screensView = view;
        view.SetDownloadBanner(NewStatusLine(NavTab.Wallpapers));
        view.ChangeRequested += ShowChangeSheet;
        view.PreviewRequested += ShowScreenPreview;
        view.AddMixRequested += () => { Shell.SwitchTab(NavTab.Mixes); ShowNewMix(null); };
        view.SignIn += () => ShowLogin(_app.Engine.SessionRevoked ? LoginBanner.Revoked : LoginBanner.None);
        view.ChannelsRequested += () => Shell.SwitchTab(NavTab.Channels);
        view.InstallRequested += () => _ = InstallUpdateAsync();
        view.ReleasePageRequested += version => _app.Host.OpenUrl(Twp.Core.Update.Updater.ReleasePage(version));
        view.CacheResetRequested += ResetCacheFolder;
        PhonePage? page = null;
        page = new PhonePage
        {
            Content = view,
            Title = () => T.Raw("app.name"),
            Brand = true,
            Actions = Gear(),
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                view.Update();
            },
            Reselected = view.ScrollToTop,
            Closed = () => { view.OnClosed(); if (_screensView == view) _screensView = null; },
        };
        return page;
    }

    // ---- "Channels" and "Mixes" (their own pages come with the next steps; for now a plain list) ------------------


    // ---- sheets -------------------------------------------------------------------------------------------------

    /// <summary>A bottom sheet: the handle, a title, the content (scrolled when it does not fit) and buttons kept at the bottom.</summary>
    private Border Sheet(string name, string title, Control content, Control footer, string? sub = null)
    {
        var handle = new Border { Width = 36, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 12), HorizontalAlignment = HorizontalAlignment.Center };
        handle[!Border.BackgroundProperty] = handle.GetResourceObservable("BorderStrong").ToBinding();
        // Windows 0.4.1: a dialog has no handle (21.1); the title starts at the dialog's own padding.
        if (_app.Host.WindowLayout) { handle.IsVisible = false; handle.Margin = new Thickness(0, 8, 0, 0); }
        var head = new StackPanel { Children = { handle, new TextBlock { Name = "SheetTitle", Text = title, FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap } } };
        if (sub is not null) head.Children.Add(new TextBlock { Text = sub, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Classes = { "muted" } });
        var scroll = new ScrollViewer { Name = "SheetScroll", Content = content, Margin = new Thickness(0, 12, 0, 0), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        footer.Margin = new Thickness(0, 12, 0, 0);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        Grid.SetRow(scroll, 1);
        Grid.SetRow(footer, 2);
        grid.Children.AddRange([head, scroll, footer]);
        var sheet = new Border { Name = name, Classes = { "sheet" }, CornerRadius = new CornerRadius(20, 20, 0, 0), Padding = new Thickness(16, 0, 16, 16),
            VerticalAlignment = VerticalAlignment.Bottom, Child = grid, Margin = new Thickness(0, 40, 0, 0) };
        sheet[!Border.BackgroundProperty] = sheet.GetResourceObservable("Surface").ToBinding();
        return sheet;
    }

    /// <summary>Two buttons in equal halves; when a label does not fit its half, one over the other (the action on top).</summary>
    private Grid TwoButtons(Button left, Button right)
    {
        left.HorizontalAlignment = right.HorizontalAlignment = HorizontalAlignment.Stretch;
        left.HorizontalContentAlignment = right.HorizontalContentAlignment = HorizontalAlignment.Center;
        left.MinHeight = right.MinHeight = 44;
        static double Need(object? content)
        {
            if (content is not string label) return 0;
            var t = new TextBlock { Text = label, FontSize = 14, FontWeight = FontWeight.Medium };
            t.Measure(Size.Infinity);
            return t.DesiredSize.Width + 36;
        }
        var half = (Math.Min(Shell.Bounds.Width > 0 ? Shell.Bounds.Width : 360, 600) - 32 - 12) / 2;
        if (Math.Max(Need(left.Content), Need(right.Content)) > half)
        {
            var stack = new Grid { RowDefinitions = new RowDefinitions("Auto,8,Auto") };
            Grid.SetRow(left, 2);
            stack.Children.AddRange([left, right]);
            return stack;
        }
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        Grid.SetColumn(right, 2);
        g.Children.AddRange([left, right]);
        return g;
    }

    private void CloseSheet() { Shell.ModalBack = null; Shell.CloseModal(); }

    private static TextBlock Label(string text, double top = 16) =>
        new() { Text = text, FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, top, 0, 6), Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };

    // ---- "Change" and the mixes' picker -------------------------------------------------

    /// <summary>0.3.1: the "Change" sheet open now and its draft (the tour's checklist); null when none.</summary>
    internal (ScreenKind Screen, ChangeDraft Draft)? ChangeOpen
    {
        get => SheetForTests?.Name == "ChangeSheet" && Shell.ModalOpen ? _changeOpen : null;
        set => _changeOpen = value;
    }
    private (ScreenKind Screen, ChangeDraft Draft)? _changeOpen;

    /// <summary>0.3.1: the tour's check of «Готово» in "Change" (false: nothing is saved).</summary>
    internal Func<ScreenKind, ScreenMode, IReadOnlyList<string>, QueueOrder, int, bool>? TourChangeCheck { get; set; }

    internal sealed class ChangeDraft
    {
        public ScreenMode Mode;
        public List<string> Mixes = [];
        public QueueOrder Order;
        public int Interval;
    }

    /// <summary>The sheet open now (tests).</summary>
    internal Border? SheetForTests { get; private set; }

    internal void ShowChangeSheet(ScreenKind s) => ShowChangeSheet(s, null);

    /// <summary>Tests: "Change" opened with a draft as if chosen by hand (the sheet is made from it).</summary>
    internal void ShowChangeSheetForTests(ScreenKind s, ScreenMode mode, IReadOnlyList<string> mixes, QueueOrder order, int interval) =>
        ShowChangeSheet(s, new ChangeDraft { Mode = mode, Mixes = [.. mixes], Order = order, Interval = interval });

    private void ShowChangeSheet(ScreenKind s, ChangeDraft? draft)
    {
        var screens = ScreensOrThrow;
        var plan = screens.PlanOf(s);
        draft ??= new ChangeDraft
        {
            Mode = plan.Mode is ScreenMode.None ? ScreenMode.Mixes : plan.Mode,
            // 0.3.1: no built-in mixes — a screen never set up starts with none chosen (the person picks one).
            Mixes = plan.Mode == ScreenMode.Mixes ? [.. plan.MixIds] : plan.MixIdsBefore is { Count: > 0 } before ? [.. before] : [],
            Order = plan.Order,
            Interval = plan.IntervalMinutes is var i && i >= Twp.Core.Settings.TwpSettings.ScreenMinInterval ? (plan.Mode == ScreenMode.None ? 180 : i) : 180,
        };
        draft.Mixes = [.. draft.Mixes.Where(id => MixesOrThrow.Find(id) is not null)];
        ChangeOpen = (s, draft);
        var content = new StackPanel();
        content.Children.Add(Label(T.Get("chg.what"), 0));
        var group = "what-" + Guid.NewGuid().ToString("N");
        var options = new List<(ScreenMode Mode, string Title, string Sub, bool Enabled)>
        {
            (ScreenMode.Mixes, T.Get("src.coll"), T.Get("src.collHelp"), true),
        };
        var hasPicture = screens.CurrentOf(s) is not null;
        options.Add((ScreenMode.Single, T.Get("src.one"), T.Get(hasPicture ? "src.oneHelp" : "src.oneNone"), hasPicture));
        if (s == ScreenKind.Lock) options.Add((ScreenMode.LikeHome, T.Get(_app.Host.WindowLayout ? "win.same" : "src.same"), T.Get(_app.Host.WindowLayout ? "win.sameHelp" : "src.sameHelp"), true)); // "Same as desktop"
        options.Add((ScreenMode.Off, T.Get("src.off"), T.Get("src.offHelp"), true));
        var collSection = new StackPanel { Name = "CollSection" };
        foreach (var (mode, title, sub, enabled) in options)
        {
            var subText = new TextBlock { Text = sub, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Classes = { "muted" } };
            var r = new RadioButton { Name = $"What_{mode}", GroupName = group, MinHeight = 52, IsEnabled = enabled, IsChecked = draft.Mode == mode,
                VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 0, 6),
                Content = new StackPanel { Children = { new TextBlock { Text = title, FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }, subText } } };
            r.IsCheckedChanged += (_, _) => { if (r.IsChecked == true) { draft.Mode = mode; collSection.IsVisible = mode == ScreenMode.Mixes; } };
            content.Children.Add(r);
        }
        collSection.IsVisible = draft.Mode == ScreenMode.Mixes;
        content.Children.Add(collSection);

        // 1. The mixes: covers, names, the total.
        var mixes = MixesOrThrow;
        var chosen = draft.Mixes.Select(mixes.Find).OfType<Mix>().ToList();
        collSection.Children.Add(Label(T.Get("chg.mix")));
        var covers = new Canvas { Width = 36 + 20 * Math.Max(0, Math.Min(3, chosen.Count) - 1), Height = 36, VerticalAlignment = VerticalAlignment.Center };
        for (var k = 0; k < Math.Min(3, chosen.Count); k++)
        {
            var first = screens.PicturesOf(chosen[k]).FirstOrDefault(p => _app.Engine.PathOf(p) is not null);
            var cover = new MiniPicture(36, 36, 8) { BorderThickness = new Thickness(2) };
            cover[!Border.BorderBrushProperty] = cover.GetResourceObservable("Surface").ToBinding();
            cover.Show(first is null ? null : _app.Engine.PathOf(first));
            Canvas.SetLeft(cover, k * 20);
            covers.Children.Add(cover);
        }
        var names = string.Join(", ", chosen.Select(ScreensView.NameOf));
        var namesText = new TextBlock { Text = names, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Classes = { "may-trim" } };
        var chevron = new LineIcon { Size = 20, VerticalAlignment = VerticalAlignment.Center };
        chevron[!LineIcon.DataProperty] = chevron.GetResourceObservable("Icon.chevDown").ToBinding();
        chevron[!LineIcon.ForegroundProperty] = chevron.GetResourceObservable("Muted").ToBinding();
        var fieldGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        Grid.SetColumn(namesText, 1);
        Grid.SetColumn(chevron, 2);
        fieldGrid.Children.AddRange([covers, namesText, chevron]);
        var field = new Button { Name = "MixesField", MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 6, 12, 6), Content = fieldGrid };
        Avalonia.Automation.AutomationProperties.SetName(field, T.Get("chg.mixesName", ("names", names)));
        field.Click += (_, _) => ShowMixPicker(s, draft);
        collSection.Children.Add(field);
        var total = chosen.SelectMany(screens.PicturesOf).Select(p => p.Key).Distinct().Count();
        collSection.Children.Add(new TextBlock { Name = "ChangeTotal", Text = T.Get("chg.total", ("count", T.Plural("mix.count", total))), FontSize = 12, LineHeight = 16,
            Margin = new Thickness(0, 6, 0, 0), Classes = { "muted" } });

        // 2. The order.
        collSection.Children.Add(Label(T.Get("chg.order")));
        var orderHelp = new TextBlock { Name = "OrderHelp", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Classes = { "muted" } };
        void OrderHelp() => orderHelp.Text = T.Get(draft.Order == QueueOrder.Newest ? "ord.newHelp" : "ord.randomHelp") + (draft.Mixes.Count >= 2 ? " " + T.Get("ord.turns") : "");
        var orderGroup = "order-" + Guid.NewGuid().ToString("N");
        var orderSegs = new EvenGrid { Rows = 1 };
        foreach (var (order, key) in new[] { (QueueOrder.Random, "ord.random"), (QueueOrder.Newest, "ord.new") })
        {
            var b = new RadioButton { Name = $"Order_{order}", Classes = { "seg" }, GroupName = orderGroup, Content = T.Get(key), IsChecked = draft.Order == order };
            if (orderSegs.Children.Count == 0) b.Classes.Add("first");
            b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true) { draft.Order = order; OrderHelp(); } };
            orderSegs.Children.Add(b);
        }
        OrderHelp();
        collSection.Children.Add(new Border { Classes = { "segs" }, Child = orderSegs });
        collSection.Children.Add(orderHelp);

        // 3. How often.
        collSection.Children.Add(Label(T.Get("chg.often")));
        var interval = new IntervalChooser(draft.Interval, "ChangeInterval");
        collSection.Children.Add(interval);
        if (_app.Host.WindowLayout)
        {
            // After a sleep the picture changes once (Windows' own words under the interval).
            var note = new TextBlock { Name = "ChangeSleepNote", Text = T.Get("win.intNote"), FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            note[!TextBlock.ForegroundProperty] = note.GetResourceObservable("Muted").ToBinding();
            collSection.Children.Add(note);
        }

        var cancel = new Button { Name = "ChangeCancel", Content = T.Get("set.cancel") };
        var done = new Button { Name = "ChangeDone", Content = T.Get("chg.done"), Classes = { "primary" } };
        void Refresh() => done.IsEnabled = draft.Mode != ScreenMode.Mixes || draft.Mixes.Count > 0 && interval.Minutes is not null;
        interval.Changed += () => { if (interval.Minutes is { } m) draft.Interval = m; Refresh(); };
        foreach (var r in content.Children.OfType<RadioButton>()) r.IsCheckedChanged += (_, _) => Refresh();
        Refresh();
        cancel.Click += (_, _) => CloseSheet();
        done.Click += async (_, _) =>
        {
            if (TourChangeCheck?.Invoke(s, draft.Mode, draft.Mixes, draft.Order, draft.Interval) == false) return;
            CloseSheet();
            await ApplyChangeAsync(s, draft);
        };
        var sheet = Sheet("ChangeSheet", T.Get(s == ScreenKind.Home ? _app.Host.WindowLayout ? "win.desk" : "scr.home" : "scr.lock"), content, TwoButtons(cancel, done));
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
    }

    private async Task ApplyChangeAsync(ScreenKind s, ChangeDraft draft)
    {
        var screens = ScreensOrThrow;
        var plan = screens.PlanOf(s);
        try
        {
            switch (draft.Mode)
            {
                case ScreenMode.Mixes:
                    var same = plan.Mode == ScreenMode.Mixes && plan.MixIds.SequenceEqual(draft.Mixes) && plan.Order == draft.Order;
                    if (same && plan.IntervalMinutes == draft.Interval) return;
                    if (same)
                    {
                        // Only the interval: the round and the picture stay.
                        screens.SetInterval(s, draft.Interval);
                        return;
                    }
                    screens.FollowMixes(s, draft.Mixes, draft.Interval, draft.Order);
                    await screens.NextAsync(s); // the new choice shows at once
                    break;
                case ScreenMode.Single:
                    if (plan.Mode == ScreenMode.Single || screens.CurrentOf(s) is not { } current) return;
                    var fit = (plan.Mode == ScreenMode.Mixes ? plan.MixIds.Select(MixesOrThrow.Find).OfType<Mix>().FirstOrDefault()?.Fit : null) ?? Twp.Core.Settings.WallpaperFit.Fill;
                    screens.KeepCurrent(s, fit);
                    break;
                case ScreenMode.LikeHome:
                    if (plan.Mode != ScreenMode.LikeHome) await screens.LikeHomeAsync();
                    break;
                case ScreenMode.Off:
                    if (plan.Mode != ScreenMode.Off) screens.SetMode(s, ScreenMode.Off);
                    break;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Screen not changed ({ex.GetType().Name})."); }
        _screensView?.Update();
    }

    /// <summary>the mixes of a screen, 1–5, in the order of the ticks.</summary>
    private void ShowMixPicker(ScreenKind s, ChangeDraft draft)
    {
        var screens = ScreensOrThrow;
        var picked = new List<string>(draft.Mixes);
        var rows = new StackPanel { Name = "PickerRows" };
        var done = new Button { Name = "PickerDone", Content = T.Get("chg.done"), Classes = { "primary" }, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center };
        var boxes = new List<(CheckBox Box, Mix Mix, Control Row)>();
        void Refresh()
        {
            done.IsEnabled = picked.Count > 0;
            foreach (var (box, mix, row) in boxes)
            {
                var on = picked.Contains(mix.Id);
                // The last tick cannot go — it stays ticked (Accent), not greyed; a sixth one is off.
                box.IsEnabled = on || picked.Count < ScreenPlan.MaxMixes;
                row.Opacity = !on && picked.Count >= ScreenPlan.MaxMixes ? 0.4 : 1;
            }
        }
        foreach (var mix in MixesOrThrow.All)
        {
            var pictures = screens.PicturesOf(mix);
            var cover = MixUi.Cover(pictures, _app.Engine, 36, 8);
            var name = new TextBlock { Text = ScreensView.NameOf(mix), FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-trim" } };
            var count = new TextBlock { Text = pictures.Count > 0 ? T.Plural("mix.count", pictures.Count) : T.Get("mix.empty"), FontSize = 12, LineHeight = 16, Classes = { "muted" } };
            var box = new CheckBox { Name = $"Pick_{mix.Id}", IsChecked = picked.Contains(mix.Id), MinWidth = 44, MinHeight = 44, VerticalAlignment = VerticalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(box, ScreensView.NameOf(mix));
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12, MinHeight = 56 };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, count } };
            Grid.SetColumn(text, 1);
            Grid.SetColumn(box, 2);
            grid.Children.AddRange([cover, text, box]);
            cover.VerticalAlignment = VerticalAlignment.Center;
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) { if (!picked.Contains(mix.Id)) picked.Add(mix.Id); }
                else if (picked.Count == 1 && picked[0] == mix.Id) { box.IsChecked = true; return; } // one at least
                else picked.Remove(mix.Id);
                Refresh();
            };
            boxes.Add((box, mix, grid));
            rows.Children.Add(grid);
        }
        Refresh();
        void Back() => ShowChangeSheet(s, draft);
        done.Click += (_, _) => { draft.Mixes = picked; Back(); };
        var sheet = Sheet("PickerSheet", T.Get("chg.pick"), rows, done, T.Get("chg.pickHelp"));
        SheetForTests = sheet;
        Shell.ModalBack = () => { Back(); return true; };
        Shell.ShowModal(sheet, Back);
    }

    // ---- self-update ---------------------------------------------------------------------------------

    private string? _pendingInstall;
    private bool _foregroundHooked;
    private bool _updaterHooked;

    /// <summary>A new check found a version again: a failed download's banner goes back to the offer (it can be tried again).</summary>
    private void HookUpdater()
    {
        if (_updaterHooked || _app.Host.Updater is not { } updater) return;
        _updaterHooked = true;
        updater.Changed += st => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (st.State is Twp.Core.Update.UpdateState.Available) _screensView?.SetSelfUpdate(null);
        });
    }

    private async Task InstallUpdateAsync()
    {
        if (_app.Host.Updater is not { } updater || updater.Status.Version is not { } version) return;
        if (_app.Host.WindowLayout)
        {
            // Windows: a downloaded version is put in place by a restart; otherwise the updater downloads it now
            // (its own zip, checked) and the banner turns into «Оновити й перезапустити».
            if (updater.Status.State == Twp.Core.Update.UpdateState.Ready) { _app.InstallUpdateAndRestart(); return; }
            try { await updater.CheckNowAsync(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Update check failed ({ex.GetType().Name})."); }
            return;
        }
        HookUpdater();
        _screensView?.SetSelfUpdate(new ScreensView.SelfUpdate(ScreensView.SelfUpdateState.Downloading, version));
        var progress = new Progress<double>(p => _screensView?.SetSelfUpdate(new ScreensView.SelfUpdate(ScreensView.SelfUpdateState.Downloading, version, p)));
        string? path = null;
        try { path = await updater.DownloadPackageAsync(progress); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Update not downloaded ({ex.GetType().Name})."); }
        if (path is null)
        {
            // A real failure says so (with the release page); anything else (no longer available) goes back to the offer.
            _screensView?.SetSelfUpdate(updater.Status.State == Twp.Core.Update.UpdateState.Error
                ? new ScreensView.SelfUpdate(ScreensView.SelfUpdateState.Failed, version) : null);
            return;
        }
        _screensView?.SetSelfUpdate(null);
        if (_app.Host.CanInstallPackages?.Invoke() == false) { ShowInstallPermission(path); return; }
        Install(path);
    }

    private async void Install(string path)
    {
        _pendingInstall = null;
        // The copy into the installer's session is a large file: not on the UI thread.
        try { await Task.Run(() => _app.Host.InstallPackage(path)); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Install not started ({ex.GetType().Name}).");
            if (_app.Host.Updater?.Status.Version is { } v) _screensView?.SetSelfUpdate(new ScreensView.SelfUpdate(ScreensView.SelfUpdateState.Failed, v));
        }
    }

    internal void ShowInstallPermissionForTests() => ShowInstallPermission("test.apk");

    /// <summary>Android asks once whether Laterna may install; after the person comes back with it, the install goes on (no new download).</summary>
    private void ShowInstallPermission(string path)
    {
        _pendingInstall = path;
        if (!_foregroundHooked)
        {
            _foregroundHooked = true;
            AppForeground.Changed += on => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (on && _pendingInstall is { } p && _app.Host.CanInstallPackages?.Invoke() == true) Install(p);
            });
        }
        var body = new TextBlock { Text = T.Get("selfupd.permB"), TextWrapping = TextWrapping.Wrap, Classes = { "muted" } };
        var later = new Button { Name = "PermLater", Content = T.Get("first.later") };
        var go = new Button { Name = "PermGo", Content = T.Get("selfupd.permGo"), Classes = { "primary" } };
        later.Click += (_, _) => { _pendingInstall = null; CloseSheet(); };
        go.Click += (_, _) => { CloseSheet(); _app.Host.OpenInstallPermission(); };
        var sheet = Sheet("PermissionSheet", T.Get("selfupd.permT"), body, TwoButtons(later, go));
        SheetForTests = sheet;
        Shell.ModalBack = () => { _pendingInstall = null; CloseSheet(); return true; };
        Shell.ShowModal(sheet, () => { _pendingInstall = null; CloseSheet(); });
    }
}

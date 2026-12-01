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
/// 0.3.0 (Д11б, Н + Ш; Android): three tabs — "Channels", "Wallpapers" (the start tab: the two screens), "Mixes" — under
/// the bottom bar, each with its own stack; the "Change" sheet (31g, 31g2), the first choice (C1, 31b) and the
/// self-update's permission sheet (31i).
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
        Shell.ResetToTabs(tab => tab switch
        {
            NavTab.Channels => ChannelsTabPage(),
            NavTab.Mixes => MixesTabPage(),
            _ => WallpapersPage(),
        });
        UpdateTabs();
    }

    private void UpdateTabs()
    {
        _screensView?.Update();
        _channelsView?.Update();
        Shell.SetChannelsBadge(_app.Engine.Status.ChannelProblems.Count > 0);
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
        return gear;
    }

    // ---- "Wallpapers" -------------------------------------------------------------------------------------------

    private PhonePage WallpapersPage()
    {
        var view = new ScreensView(_app, ScreensOrThrow, MixesOrThrow);
        _screensView?.OnClosed();
        _screensView = view;
        view.ChangeRequested += ShowChangeSheet;
        view.PreviewRequested += ShowScreenPreview;
        view.FirstChoiceRequested += auto =>
        {
            // By itself only over the tab's own page (not over the settings, a sheet, another tab).
            if (auto && (Shell.ModalOpen || Shell.Tab != NavTab.Wallpapers || Shell.Depth != 1)) return;
            if (auto) ScreensOrThrow.MarkFirstOffered(); // by itself once — only when it really opened
            ShowFirstChoice();
        };
        view.SignIn += () => ShowLogin(_app.Engine.SessionRevoked ? LoginBanner.Revoked : LoginBanner.None);
        view.ChannelsRequested += () => Shell.SwitchTab(NavTab.Channels);
        view.InstallRequested += () => _ = InstallUpdateAsync();
        view.ReleasePageRequested += version => _app.Host.OpenUrl(Twp.Core.Update.Updater.ReleasePage(version));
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
                // "Show tips again": the tour when "Wallpapers" is on screen next.
                if (_tabsTourPending && !ScreensOrThrow.NothingSetUp)
                {
                    _tabsTourPending = false;
                    Avalonia.Threading.Dispatcher.UIThread.Post(ShowTabsTourIfNew, Avalonia.Threading.DispatcherPriority.Background);
                }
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

    // ---- "Change" (31g, 31g4, 31g3) and the mixes' picker (31g2) -------------------------------------------------

    private sealed class ChangeDraft
    {
        public ScreenMode Mode;
        public List<string> Mixes = [];
        public QueueOrder Order;
        public int Interval;
    }

    /// <summary>The sheet open now (tests).</summary>
    internal Border? SheetForTests { get; private set; }

    internal void ShowChangeSheet(ScreenKind s) => ShowChangeSheet(s, null);

    private void ShowChangeSheet(ScreenKind s, ChangeDraft? draft)
    {
        var screens = ScreensOrThrow;
        var plan = screens.PlanOf(s);
        draft ??= new ChangeDraft
        {
            Mode = plan.Mode is ScreenMode.None ? ScreenMode.Mixes : plan.Mode,
            Mixes = plan.Mode == ScreenMode.Mixes ? [.. plan.MixIds] : plan.MixIdsBefore is { Count: > 0 } before ? [.. before]
                : [s == ScreenKind.Lock ? Screens.FirstLockMix : Screens.FirstHomeMix],
            Order = plan.Order,
            Interval = plan.IntervalMinutes is var i && i >= Twp.Core.Settings.TwpSettings.PlatformMinInterval ? (plan.Mode == ScreenMode.None ? 180 : i) : 180,
        };
        var content = new StackPanel();
        content.Children.Add(Label(T.Get("chg.what"), 0));
        var group = "what-" + Guid.NewGuid().ToString("N");
        var options = new List<(ScreenMode Mode, string Title, string Sub, bool Enabled)>
        {
            (ScreenMode.Mixes, T.Get("src.coll"), T.Get("src.collHelp"), true),
        };
        var hasPicture = screens.CurrentOf(s) is not null;
        options.Add((ScreenMode.Single, T.Get("src.one"), T.Get(hasPicture ? "src.oneHelp" : "src.oneNone"), hasPicture));
        if (s == ScreenKind.Lock) options.Add((ScreenMode.LikeHome, T.Get("src.same"), T.Get("src.sameHelp"), true));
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

        var cancel = new Button { Name = "ChangeCancel", Content = T.Get("set.cancel") };
        var done = new Button { Name = "ChangeDone", Content = T.Get("chg.done"), Classes = { "primary" } };
        void Refresh() => done.IsEnabled = draft.Mode != ScreenMode.Mixes || draft.Mixes.Count > 0 && interval.Minutes is not null;
        interval.Changed += () => { if (interval.Minutes is { } m) draft.Interval = m; Refresh(); };
        foreach (var r in content.Children.OfType<RadioButton>()) r.IsCheckedChanged += (_, _) => Refresh();
        Refresh();
        cancel.Click += (_, _) => CloseSheet();
        done.Click += async (_, _) =>
        {
            CloseSheet();
            await ApplyChangeAsync(s, draft);
        };
        var sheet = Sheet("ChangeSheet", T.Get(s == ScreenKind.Home ? "scr.home" : "scr.lock"), content, TwoButtons(cancel, done));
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

    /// <summary>31g2: the mixes of a screen, 1–5, in the order of the ticks.</summary>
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

    // ---- the first choice (C1, 31b) -----------------------------------------------------------------------------

    internal void ShowFirstChoice()
    {
        var screens = ScreensOrThrow;
        var mixes = MixesOrThrow;
        var withLock = _screensView?.FirstWithLock ?? true;
        var content = new StackPanel();
        var homeOn = new ToggleSwitch { Name = "FirstHome", IsChecked = true, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };
        var lockOn = new ToggleSwitch { Name = "FirstLock", IsChecked = withLock, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };
        Control Row(ScreenKind kind, string mixId, ToggleSwitch toggle)
        {
            var mix = mixes.Find(mixId);
            var icon = new LineIcon { Size = 24, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            icon[!LineIcon.DataProperty] = icon.GetResourceObservable(kind == ScreenKind.Home ? "Icon.phone" : "Icon.lock").ToBinding();
            icon[!LineIcon.ForegroundProperty] = icon.GetResourceObservable("Accent").ToBinding();
            var title = new TextBlock { Text = T.Get(kind == ScreenKind.Home ? "scr.home" : "scr.lock"), FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
            var sub = new TextBlock { Text = mix is null ? "" : ScreensView.NameOf(mix), FontSize = 12, LineHeight = 16, Classes = { "muted" } };
            var minis = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var p in (mix is null ? [] : screens.PicturesOf(mix)).Where(p => _app.Engine.PathOf(p) is not null).Take(4))
            {
                var m = new MiniPicture(22, 39, 4);
                m.Show(_app.Engine.PathOf(p));
                minis.Children.Add(m);
            }
            Avalonia.Automation.AutomationProperties.SetName(toggle, title.Text);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12, MinHeight = 72, Margin = new Thickness(0, 8) };
            var text = new StackPanel { Children = { title, sub, minis } };
            Grid.SetColumn(text, 1);
            Grid.SetColumn(toggle, 2);
            grid.Children.AddRange([icon, text, toggle]);
            return grid;
        }
        content.Children.Add(Row(ScreenKind.Home, Screens.FirstHomeMix, homeOn));
        if (withLock)
        {
            var line = new Border { Height = 1 };
            line[!Border.BackgroundProperty] = line.GetResourceObservable("Border").ToBinding();
            content.Children.Add(line);
            content.Children.Add(Row(ScreenKind.Lock, Screens.FirstLockMix, lockOn));
        }
        content.Children.Add(Label(T.Get("c1.often")));
        var interval = new IntervalChooser(180, "FirstInterval");
        content.Children.Add(interval);
        content.Children.Add(new TextBlock { Text = T.Get("c1.note"), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), Classes = { "muted" } });
        var later = new Button { Name = "FirstLater", Content = T.Get("c1.later") };
        var go = new Button { Name = "FirstGo", Content = T.Get("c1.go"), Classes = { "primary" } };
        void Refresh() => go.IsEnabled = (homeOn.IsChecked == true || withLock && lockOn.IsChecked == true) && interval.Minutes is not null;
        homeOn.IsCheckedChanged += (_, _) => Refresh();
        lockOn.IsCheckedChanged += (_, _) => Refresh();
        interval.Changed += Refresh;
        Refresh();
        later.Click += (_, _) => CloseSheet();
        go.Click += async (_, _) =>
        {
            var minutes = interval.Minutes ?? 180;
            var home = homeOn.IsChecked == true;
            var lockScreen = withLock && lockOn.IsChecked == true;
            CloseSheet();
            try
            {
                if (home) screens.FollowMixes(ScreenKind.Home, [Screens.FirstHomeMix], minutes, QueueOrder.Random);
                if (lockScreen) screens.FollowMixes(ScreenKind.Lock, [Screens.FirstLockMix], minutes, QueueOrder.Random);
                if (home) await screens.NextAsync(ScreenKind.Home);
                if (lockScreen) await screens.NextAsync(ScreenKind.Lock);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"First choice not applied ({ex.GetType().Name})."); }
            AppLog.Info($"First choice: home {(home ? "on" : "off")}, lock {(lockScreen ? "on" : "off")}, every {minutes} min.");
            _screensView?.Update();
            if (TabsTourAfterFirst) ShowTabsTourIfNew();
        };
        var sheet = Sheet("FirstSheet", T.Get("c1.titleN"), content, TwoButtons(later, go), T.Get("c1.lead"));
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
    }

    // ---- self-update (31f, 31i) ---------------------------------------------------------------------------------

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

    /// <summary>31i: Android asks once whether Laterna may install; after the person comes back with it, the install goes on (no new download).</summary>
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
        var later = new Button { Name = "PermLater", Content = T.Get("c1.later") };
        var go = new Button { Name = "PermGo", Content = T.Get("selfupd.permGo"), Classes = { "primary" } };
        later.Click += (_, _) => { _pendingInstall = null; CloseSheet(); };
        go.Click += (_, _) => { CloseSheet(); _app.Host.OpenInstallPermission(); };
        var sheet = Sheet("PermissionSheet", T.Get("selfupd.permT"), body, TwoButtons(later, go));
        SheetForTests = sheet;
        Shell.ModalBack = () => { _pendingInstall = null; CloseSheet(); return true; };
        Shell.ShowModal(sheet, () => { _pendingInstall = null; CloseSheet(); });
    }
}

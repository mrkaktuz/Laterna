using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.App.Views;

namespace Twp.App;

/// <summary>
/// The phone's pages: what the windows and the tray are on Windows. Before sign-in the root is
/// the sign-in page, after it the home page; "What to show", "About" and the sign-out card open over them.
/// </summary>
internal sealed partial class PhoneUi
{
    private readonly AppController _app;
    private PhonePage? _home;
    private PlayerHomeView? _homeView;
    private PhonePage? _settings;
    private SettingsView? _settingsView;
    private PhonePage? _about;
    private PhonePage? _gallery;
    private GalleryView? _galleryView;
    private PhonePage? _login;

    public PhoneUi(AppController app)
    {
        _app = app;
        Shell = new PhoneShell { Desktop = app.Host.WindowLayout };
        if (app.Host.WindowLayout) app.CacheMoveEnded += OnCacheMoveEnded; // one PhoneUi a process
        // Windows 0.4.4: the row of what is open beside the list is marked.
        Shell.SplitKeyChanged += key =>
        {
            _channelsView?.Highlight(key is { } k && k.StartsWith("channel:", StringComparison.Ordinal) ? k["channel:".Length..] : null);
            _mixesView?.Highlight(key is { } m && m.StartsWith("mix:", StringComparison.Ordinal) ? m["mix:".Length..] : null);
        };
    }

    public PhoneShell Shell { get; }

    internal PlayerHomeView? Home => _homeView;
    internal SettingsView? Settings => _settingsView;
    internal GalleryView? Gallery => _galleryView;

    /// <summary>The gallery over "What to show"; one at a time.</summary>
    public void ShowGallery()
    {
        if (_gallery is not null) { if (Shell.Top != _gallery) Shell.Push(_gallery); return; }
        var view = new GalleryView(_app, phone: true);
        _galleryView = view;
        view.ModalRequested += sheet =>
        {
            Shell.ModalBack = () => { view.CloseFilterSheet(); return true; };
            Shell.ShowModal(sheet, view.CloseFilterSheet);
        };
        view.ModalClosed += () => { Shell.ModalBack = null; Shell.CloseModal(); };
        view.BarChanged += Shell.RefreshBar;
        PhonePage? page = null;
        var opened = false;
        page = new PhonePage
        {
            Content = view,
            Title = () => T.Get("gal.title"),
            Actions = view.PhoneActions,
            BarHidden = () => view.PhoneViewerOpen,
            Dark = () => view.PhoneViewerOpen,
            Back = view.HandleBack,
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                if (opened) return;
                opened = true;
                view.CloseRequested += () => { if (page is not null && Shell.Top == page) Shell.Close(page); };
                view.OnOpened();
            },
            Closed = () =>
            {
                view.OnClosed();
                if (_gallery == page) { _gallery = null; _galleryView = null; }
                _settingsView?.UpdateGalleryLine(); // ticks changed
                _settingsView?.UpdateStatus();
                _homeView?.Update();
            },
        };
        _gallery = page;
        Shell.Push(page);
    }

    /// <summary>
    /// The sign-in (the root before sign-in). A session ended in Telegram keeps the home page with its 14i card instead:
    /// the rotation goes on and the settings can be changed without a session.
    /// </summary>
    public void ShowLogin(LoginBanner banner)
    {
        if (banner == LoginBanner.None && _app.Engine.SessionRevoked) { ShowHome(); return; }
        _home = null;
        _homeView = null;
        _settings = null;
        _settingsView = null;
        _tabsShown = false;
        _login = LoginPage(banner);
        Shell.ResetTo(_login);
    }

    /// <summary>The home page as the root (after sign-in, or with a saved session at start): the player.</summary>
    public void ShowHome()
    {
        if (_app.Host.UsesScreens) { ShowTabs(); return; } // 0.3.0: the three tabs
        if (_home is not null && Shell.Depth > 0 && Shell.Top == _home) { _homeView?.Update(); return; }
        _login = null;
        var view = new PlayerHomeView(_app);
        _homeView = view;
        view.SetFirstRequested += ShowFirstWallpaper;
        view.SignIn += () => ShowLogin(_app.Engine.SessionRevoked ? LoginBanner.Revoked : LoginBanner.None);
        view.ViewRequested += ShowViewer;
        view.ChannelRequested += ShowChannel;
        view.AddRequested += ShowAddChannel;
        // rc.10: "Don't show again" asks — the picture comes back only by a tick in "Selected".
        view.HideRequested += () => ShowConfirm(T.Get("player.hideTitle"), T.Get("player.hideBody"), T.Get("set.cancel"), T.Get("player.hide"), danger: true,
            () => _ = view.HideNowAsync());
        // The gear at the right of the bar opens the general settings.
        var gear = new Button { Name = "GearButton", Classes = { "ghost" }, Width = 44, Height = 44, Padding = default,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var gearIcon = new Twp.App.Controls.LineIcon { Size = 24 };
        gearIcon[!Twp.App.Controls.LineIcon.DataProperty] = gear.GetResourceObservable("Icon.gear").ToBinding();
        gearIcon[!Twp.App.Controls.LineIcon.ForegroundProperty] = gear.GetResourceObservable("Text").ToBinding();
        gear.Content = gearIcon;
        Avalonia.Automation.AutomationProperties.SetName(gear, T.Get("gs.title"));
        gear.Click += (_, _) => ShowSettings();
        _gearButton = gear;
        view.SetGear(gear);
        var initialized = false;
        _home = new PhonePage
        {
            Content = view,
            Title = () => T.Raw("app.name"),
            Brand = true,
            EdgeToEdge = true,
            TopInset = view.SetTopInset,
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                if (!initialized) { initialized = true; view.Init(); }
                view.Update();
                // rc.10: the home page's tour also when the home page just opens (an update from rc.9 has no first
                // wallpaper's question to come after); not while that question is still ahead.
                if (HomeTourOnShow && !_app.Engine.AwaitingFirstChoice)
                    Avalonia.Threading.Dispatcher.UIThread.Post(ShowTourIfNew, Avalonia.Threading.DispatcherPriority.Background);
            },
            Closed = view.OnClosed,
        };
        Shell.ResetTo(_home);
    }

    private Button? _gearButton;

    /// <summary>
    /// A picture on the whole screen; a tap anywhere or "Back" closes it. 0.4.3: it opens in the same frame
    /// as the tap — with the original when it is here, else with the best there is (the thumbnail) and a pill "Loading
    /// the photo…" while the original comes as the screen's request; leaving cancels it (never opened late).
    /// </summary>
    internal void ShowViewer(Twp.Core.ChannelImage image)
    {
        var label = T.Get("player.viewFrom", ("channel", image.Channel), ("post", image.MessageId));
        var avatar = _app.Engine.StoredAvatar(image.Channel);
        if (_app.Engine.PathOf(image) is { } path) { ShowViewer(path, label, avatar); return; }
        // 0.4.4: no thumbnail yet — the picture's blurred preview from the index (0.4.3: a black screen until the original).
        var thumb = _app.Engine.CachedThumb(image);
        var view = ShowViewer(thumb, label, avatar, thumb is null ? PreviewBlur.For(_app.Engine, image) : null);
        view.Loading(image.IsPhoto ? T.Get("view.photoLoadingNoSize") : T.Get("gal.viewLoading", ("done", Mb(0)), ("total", Mb(image.Size))));
        _ = LoadWholeAsync(image, view);
    }

    private static string Mb(long bytes) => (bytes / 1024.0 / 1024.0).ToString("0.0", T.Culture);

    /// <summary>The original for an open whole screen: the screen's request, cancelled when the view closes.</summary>
    private async Task LoadWholeAsync(Twp.Core.ChannelImage image, WholeView view)
    {
        var progress = new Progress<long>(done => view.Loading(image.IsPhoto && image.Size > 0
            ? T.Get("view.photoLoading", ("done", Mb(done)), ("total", Mb(image.Size)))
            : image.IsPhoto ? T.Get("view.photoLoadingNoSize") : T.Get("gal.viewLoading", ("done", Mb(done)), ("total", Mb(image.Size)))));
        try
        {
            string? path;
            using (Twp.Core.RequestPace.As(Twp.Core.RequestKind.Viewer)) path = await _app.Engine.GetOriginalAsync(image, progress, view.Closing); // 0.4.4: before the tiles
            if (view.Closing.IsCancellationRequested) return;
            if (path is null) { view.Failed(T.Get("view.fullFailed")); return; }
            view.Show(path);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Twp.Core.AppLog.Warn($"Original not loaded for the whole screen ({ex.GetType().Name}).");
            if (!view.Closing.IsCancellationRequested) view.Failed(T.Get("view.fullFailed"));
        }
    }

    /// <summary>An open whole-screen view: its picture swapped in, its pill, its closing.</summary>
    internal sealed class WholeView
    {
        public required CancellationToken Closing { get; init; }
        public required Action<string> Show { get; init; }
        public required Action<string> Loading { get; init; }
        public required Action<string> Failed { get; init; }
        /// <summary>Tests: the pill's text now (null — none).</summary>
        public required Func<string?> PillText { get; init; }
        /// <summary>0.4.4, tests: the blurred preview is shown (no thumbnail, the original not come yet).</summary>
        public required Func<bool> StandIn { get; init; }
    }

    /// <summary>The whole-screen view of a picture file with its "@channel · post N" line (renders use it directly).</summary>
    /// <param name="standIn">0.4.4: shown until a picture comes (a blurred preview, shared: never disposed here).</param>
    internal WholeView ShowViewer(string? path, string label, string? avatarFile = null, Avalonia.Media.IImage? standIn = null)
    {
        var picture = new Image { Stretch = Avalonia.Media.Stretch.UniformToFill, Source = standIn };
        IDisposable? Owned(object? source) => ReferenceEquals(source, standIn) ? null : source as IDisposable;
        var from = new TextBlock { Text = label, FontSize = 13, LineHeight = 18,
            Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#F2EFEA")), Margin = new Thickness(16, 12) };
        // The avatar (28) and "@channel · post N" on a gradient from the top edge (under the status bar too).
        var face = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), ClipToBounds = true, Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromArgb(60, 255, 255, 255)),
            Child = new TextBlock { Text = label.TrimStart('@')[..1].ToUpperInvariant(), FontSize = 13, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = Avalonia.Media.Brushes.White,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center } };
        Avalonia.Media.Imaging.Bitmap? faceBitmap = null;
        if (avatarFile is not null)
        {
            try { using var fs = File.OpenRead(avatarFile); faceBitmap = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(fs, 56); face.Child = new Image { Source = faceBitmap, Stretch = Avalonia.Media.Stretch.UniformToFill }; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Warn($"Avatar not shown ({ex.GetType().Name})."); }
        }
        from.Margin = new Thickness(10, 0, 0, 0);
        from.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        var fromRow = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Margin = new Thickness(16, 12, 16, 40), Children = { face, from } };
        var top = new Border { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, Child = fromRow, Background = new Avalonia.Media.LinearGradientBrush
        {
            StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative), EndPoint = new Avalonia.RelativePoint(0, 1, Avalonia.RelativeUnit.Relative),
            GradientStops = { new Avalonia.Media.GradientStop(Avalonia.Media.Color.FromArgb(140, 0, 0, 0), 0), new Avalonia.Media.GradientStop(Avalonia.Media.Colors.Transparent, 1) },
        } };
        var hint = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 8), Margin = new Thickness(0, 0, 0, 28),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromArgb(158, 0, 0, 0)),
            Child = new TextBlock { Text = T.Get("player.viewClose"), FontSize = 13, LineHeight = 18, Foreground = Avalonia.Media.Brushes.White } };
        // 0.4.3: the pill while the original comes — a ring and the text, over "Tap to close" (which stays above it).
        var pillText = new TextBlock { Name = "ViewerLoadingText", FontSize = 13, LineHeight = 18, Foreground = Avalonia.Media.Brushes.White, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var ring = MixUi.Icon("Icon.loader", 16, "Accent");
        var pill = new Border { Name = "ViewerLoading", CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 8), Margin = new Thickness(0, 0, 0, 28),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom, IsVisible = false,
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromArgb(184, 0, 0, 0)),
            Child = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { ring, pillText } } };
        var root = new Panel { Name = "Viewer", Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#0F0E0D")), Children = { picture, top, hint, pill } };
        PhonePage? page = null;
        var closed = false;
        var closing = new CancellationTokenSource();
        var bottom = 0.0;
        var originalShown = false;
        // "Tap to close" stands above the pill while it shows (never under it).
        void PlaceHint() => hint.Margin = new Thickness(0, 0, 0, (pill.IsVisible ? 76 : 28) + bottom);
        pill.PropertyChanged += (_, e) => { if (e.Property == Visual.IsVisibleProperty) PlaceHint(); };
        root.PointerReleased += (_, _) => { if (page is not null) Shell.Close(page); };
        var fade = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        fade.Tick += (_, _) => { fade.Stop(); hint.IsVisible = false; };
        page = new PhonePage
        {
            Content = root,
            Title = () => "",
            NoBar = true,
            EdgeToEdge = true,
            TopInset = inset => fromRow.Margin = new Thickness(16, 12 + inset, 16, 40),
            Dark = () => true,
            BottomInset = inset => { bottom = inset; PlaceHint(); pill.Margin = new Thickness(0, 0, 0, 28 + inset); },
            Shown = () => fade.Start(),
            Closed = () =>
            {
                closed = true;
                try { closing.Cancel(); } catch (ObjectDisposedException) { } // not disposed: the original's request may still hold its token
                faceBitmap?.Dispose();
                fade.Stop();
                var old = Owned(picture.Source);
                picture.Source = null;
                old?.Dispose();
                if (Viewer == page) Viewer = null;
            },
        };
        void Show(string file, bool fadeIn)
        {
            _ = Task.Run(() => { using var fs = File.OpenRead(file); return Avalonia.Media.Imaging.Bitmap.DecodeToWidth(fs, 1440); }).ContinueWith(t =>
            {
                if (t.Exception is { } ex) { Twp.Core.AppLog.Warn($"Picture not shown ({ex.InnerException?.GetType().Name})."); return; }
                if (closed || (!fadeIn && originalShown)) { t.Result.Dispose(); return; } // closed meanwhile, or the original is already in
                if (fadeIn) originalShown = true;
                var old = Owned(picture.Source);
                if (fadeIn && !Motion.Off)
                {
                    picture.Opacity = 0.6;
                    picture.Transitions = [new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty, Duration = Motion.Ms(180) }];
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => picture.Opacity = 1, Avalonia.Threading.DispatcherPriority.Render);
                }
                picture.Source = t.Result;
                old?.Dispose();
                if (fadeIn) pill.IsVisible = false; // the original came (the first picture leaves the pill as it is)
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        if (path is not null) Show(path, fadeIn: false);
        var view = new WholeView
        {
            Closing = closing.Token,
            Show = file => { if (!closed) Show(file, fadeIn: true); },
            Loading = text => { if (closed) return; pillText.Text = text; pill.IsVisible = true; },
            Failed = text =>
            {
                if (closed) return;
                pillText.Text = text;
                ring.IsVisible = false;
                pill.IsVisible = true;
                var off = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                off.Tick += (_, _) => { off.Stop(); pill.IsVisible = false; };
                off.Start();
            },
            PillText = () => pill.IsVisible ? pillText.Text : null,
            StandIn = () => standIn is not null && ReferenceEquals(picture.Source, standIn),
        };
        Viewer = page;
        LastWholeView = view;
        Shell.Push(page);
        return view;
    }

    /// <summary>Tests: the last whole-screen view opened.</summary>
    internal WholeView? LastWholeView { get; private set; }

    /// <summary>The whole-screen view, if one was opened (tests).</summary>
    internal PhonePage? Viewer { get; private set; }

    /// <summary>A channel's page — what to take from it and its gallery; Save keeps the page open.</summary>
    public void ShowChannel(string channel)
    {
        if (_app.Host.UsesScreens) { ShowChannelMix(channel); return; } // 0.3.0: the channel's gallery for mixes
        var view = new ChannelPageView(_app, channel);
        Channel = view;
        PhonePage? page = null;
        var gallery = view.Gallery;
        gallery.ModalRequested += sheet =>
        {
            Shell.ModalBack = () => { gallery.CloseFilterSheet(); return true; };
            Shell.ShowModal(sheet, gallery.CloseFilterSheet);
        };
        gallery.ModalClosed += () => { Shell.ModalBack = null; Shell.CloseModal(); };
        gallery.BarChanged += Shell.RefreshBar;
        gallery.AlbumChanged += Shell.RefreshBar;
        var opened = false;
        page = new PhonePage
        {
            Content = view,
            Title = () => view.Title,
            Leading = view.Avatar(),
            Actions = gallery.PhoneActions,
            BarHidden = () => gallery.PhoneViewerOpen,
            Dark = () => gallery.PhoneViewerOpen,
            // The gallery's own "Back" first (its view, a sheet); then 16h when the draft has changes.
            Back = () =>
            {
                if (gallery.HandleBack()) return true;
                view.ApplyPendingOnBack(); // rc.10: nothing to lose, no question
                return false;
            },
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                if (opened) return;
                opened = true;
                gallery.OnOpened();
                // rc.10: the channel page's tour the first time any channel is opened.
                if (ChannelTourEnabled && view.Problem is null) Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowChannelTourIfNew(view), Avalonia.Threading.DispatcherPriority.Background);
            },
            Closed = () => { view.Detach(); gallery.OnClosed(); if (Channel == view) Channel = null; _homeView?.Update(); },
        };
        view.Saved += () => _homeView?.Update();
        // rc.12: "Remove" is on the channel's page now; removed — back to the home page.
        view.DeleteRequested += c => ConfirmRemove(c, () => { if (Channel == view) Shell.GoBack(); });
        Shell.Push(page);
    }

    /// <summary>The home page's tour may show when the home page opens (tests turn it off unless they look at it).</summary>
    internal bool HomeTourOnShow { get; set; } = true;

    /// <summary>The channel page's tour may show (tests turn it off unless they look at it).</summary>
    internal bool ChannelTourEnabled { get; set; } = true;

    /// <summary>The open channel page (tests).</summary>
    internal ChannelPageView? Channel { get; private set; }

    /// <summary>
    /// "Remove @x?" — the channel leaves the list and the mix at once; 0.4.6: kept in the cache, or removed everywhere
    /// (<see cref="ShowRemoveChannel"/>).
    /// </summary>
    private void ConfirmRemove(string channel, Action? removed, string? body = null) =>
        ShowRemoveChannel(channel, body ?? T.Get("ch.delBody0"), async everywhere =>
        {
            // One change of the list at a time: each one starts from the settings the previous one saved. A channel page's
            // apply still running ends first (it reads the settings before it writes them).
            for (var i = 0; i < 100 && Channel is { ApplyPending: true }; i++) await Task.Delay(20);
            await _listGate.WaitAsync();
            try
            {
                var s = _app.Engine.Settings;
                var left = s.AllChannels.Where(c => !string.Equals(c, channel, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (left.Length == 0 || left.Length == s.AllChannels.Count) return;
                var problems = await Task.Run(() => _app.Engine.ApplySettings(s with { Channels = left, Channel = left[0] }));
                if (problems.Count > 0) { Twp.Core.AppLog.Warn($"Channel not removed ({problems[0].Error})."); return; }
                if (everywhere)
                {
                    _app.Host.Mixes?.ForgetChannel(channel);
                    _app.Host.Screens?.ForgetChannel(channel);
                    await Task.Run(() => _app.Engine.ForgetChannel(channel));
                }
            }
            finally { _listGate.Release(); }
            removed?.Invoke();
            _homeView?.Update();
            if (_tabsShown) UpdateTabs();
        });

    private readonly SemaphoreSlim _listGate = new(1, 1);

    /// <summary>A question card: a title, a text, "cancel" (= Back, focused) and the action.</summary>
    internal void ShowConfirm(string title, string body, string cancel, string ok, bool danger, Action confirmed, Action? declined = null)
    {
        var keep = new Button { Name = "QuestionCancel", Content = cancel, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center, MinHeight = 44 };
        var act = new Button { Name = "QuestionOk", Content = ok, Classes = { danger ? "danger" : "primary" }, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center, MinHeight = 44 };
        if (danger) act.Classes.Add("primary");
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*"), Margin = new Thickness(0, 8, 0, 0) };
        // Two equal halves when both labels fit; else, by their own width at the right in a row ("Cancel", then the
        // action); only when even that does not fit, one over the other with the action on top.
        var room = Math.Min(400, Shell.Bounds.Width - 32) - 40;
        static double Need(string label)
        {
            // The label's own width (the buttons are not styled yet) plus the button's padding.
            var t = new TextBlock { Text = label, FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Medium };
            t.Measure(Size.Infinity);
            return t.DesiredSize.Width + 36;
        }
        var (keepW, actW) = (Need(cancel), Need(ok));
        if (Math.Max(keepW, actW) <= (room - 8) / 2) Grid.SetColumn(act, 2);
        else if (keepW + 8 + actW <= room)
        {
            buttons.ColumnDefinitions = new ColumnDefinitions("*,Auto,8,Auto");
            keep.HorizontalAlignment = act.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
            Grid.SetColumn(keep, 1);
            Grid.SetColumn(act, 3);
        }
        else
        {
            buttons.ColumnDefinitions = new ColumnDefinitions("*");
            buttons.RowDefinitions = new RowDefinitions("Auto,8,Auto");
            Grid.SetRow(keep, 2);
        }
        buttons.Children.AddRange([keep, act]);
        var titleText = new TextBlock { Text = title, FontSize = 18, LineHeight = 24, FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var bodyText = new TextBlock { Text = body, Classes = { "muted" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var card = new Border { Name = "QuestionCard", CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), MaxWidth = 400, Margin = new Thickness(16, 24),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Padding = new Thickness(20),
            Child = new StackPanel { Spacing = 12, Children = { titleText, bodyText, buttons } } };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("ModalBorder").ToBinding();
        if (danger) act[!Button.BackgroundProperty] = act.GetResourceObservable("Danger").ToBinding();
        void Close() { Shell.ModalBack = null; Shell.CloseModal(); }
        keep.Click += (_, _) => { Close(); declined?.Invoke(); };
        act.Click += (_, _) => { Close(); confirmed(); };
        Shell.ModalBack = () => { Close(); declined?.Invoke(); return true; };
        Shell.ShowModal(card);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => keep.Focus());
    }

    /// <summary>
    /// "Add channel" — a sheet over the keyboard with the name field; the channel is checked and
    /// added at the end with the defaults (10 newest of the platform's orientation); the sync starts by itself.
    /// </summary>
    /// <summary>The pictures on the screens and the next three of each queue stay when the cache is cleared.</summary>
    private List<Twp.Core.ChannelImage> KeptForClear()
    {
        var keep = new List<Twp.Core.ChannelImage>();
        if (_app.Host.Screens is not { } screens) return keep;
        foreach (var s in new[] { Twp.Core.Mixes.ScreenKind.Home, Twp.Core.Mixes.ScreenKind.Lock })
        {
            if (screens.CurrentOf(s) is { } c) keep.Add(c);
            keep.AddRange(screens.Upcoming(s, 3));
        }
        return keep;
    }

    private static string SizeText(long b)
    {
        var uk = T.Culture.TwoLetterISOLanguageName == "uk";
        return b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.0", T.Culture) + "\u00a0" + (uk ? "ГБ" : "GB")
            : (b / 1048576.0).ToString("0.0", T.Culture) + "\u00a0" + (uk ? "МБ" : "MB");
    }

    /// <summary>0.3.1: the tour's check of the channel typed (null: fine; else the error shown under the field).</summary>
    internal Func<string, string?>? TourAddCheck { get; set; }

    internal void ShowAddChannel()
    {
        var box = new TextBox { Name = "AddChannelBox", PlaceholderText = T.Get("set.channelAddPh"), MinHeight = 44 };
        var prefix = new TextBlock { Text = "@", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        prefix[!TextBlock.ForegroundProperty] = prefix.GetResourceObservable("Muted").ToBinding();
        box.InnerLeftContent = prefix;
        box.Padding = new Thickness(4, 0, 12, 0); // "@" then 4 to the text
        var help = new TextBlock { Text = T.Get(_app.Host.WindowLayout ? "win.chAddHelp" : "ch.addHelp"), Classes = { "help" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 12, LineHeight = 16 };
        help[!TextBlock.ForegroundProperty] = help.GetResourceObservable("Muted").ToBinding();
        var err = new TextBlock { Name = "AddChannelErr", IsVisible = false };
        var errLine = new Views.ErrLine(err, help); // the error in place of the help, the field's frame Danger
        err.PropertyChanged += (_, e) =>
        {
            if (e.Property != Visual.IsVisibleProperty) return;
            if (err.IsVisible) box[!TextBox.BorderBrushProperty] = box.GetResourceObservable("Danger").ToBinding();
            else box.ClearValue(TextBox.BorderBrushProperty);
        };
        var cancel = new Button { Name = "AddChannelCancel", Content = T.Get("set.cancel"), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center, MinHeight = 48 };
        var add = new Button { Name = "AddChannelOk", Content = T.Get("set.channelAdd"), Classes = { "primary" }, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center, MinHeight = 48, IsEnabled = false };
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*"), Margin = new Thickness(0, 16, 0, 0) };
        Grid.SetColumn(add, 2);
        buttons.Children.AddRange([cancel, add]);
        var handle = new Border { Width = 36, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 12), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
        handle[!Border.BackgroundProperty] = handle.GetResourceObservable("BorderStrong").ToBinding();
        var title = new TextBlock { Text = T.Get("ch.add"), FontSize = 18, LineHeight = 24, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 12) };
        var sheet = new Border { Name = "AddChannelSheet", Classes = { "sheet" }, CornerRadius = new CornerRadius(20, 20, 0, 0), Padding = new Thickness(16, 0, 16, 16),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom, Child = new StackPanel { Children = { handle, title, box, help, errLine, buttons } } };
        sheet[!Border.BackgroundProperty] = sheet.GetResourceObservable("Surface").ToBinding();
        var checking = false;
        CancellationTokenSource? check = null;
        string? failedText = null;
        void Close() { Shell.ModalBack = null; Shell.CloseModal(); }
        void Refresh() => add.IsEnabled = !checking && !string.IsNullOrWhiteSpace(box.Text) && box.Text != failedText;
        void Error(string text) { err.Text = text; err.IsVisible = true; failedText = box.Text; Refresh(); }
        box.TextChanged += (_, _) => { err.IsVisible = false; Refresh(); };
        cancel.Click += (_, _) => Close();
        add.Click += async (_, _) =>
        {
            var s = _app.Engine.Settings;
            var raw = (box.Text ?? "").Trim();
            if (raw.Any(char.IsWhiteSpace) || !Twp.Core.TelegramNames.TryParseChannel(raw, out var name)) { Error(T.Get("set.channelInvalid")); return; }
            if (TourAddCheck?.Invoke(name) is { } tourError) { Error(tourError); return; } // 0.3.1: the tour's step 1 wants @vizualhub
            if (s.AllChannels.Contains(name, StringComparer.OrdinalIgnoreCase)) { Error(T.Get("set.channelDup", ("channel", name))); return; }
            if (s.AllChannels.Count >= Twp.Core.Settings.TwpSettings.MaxChannels) { Error(T.Get("set.channelsMax", ("n", Twp.Core.Settings.TwpSettings.MaxChannels))); return; }
            checking = true;
            box.IsEnabled = cancel.IsEnabled = false;
            add.Content = T.Get("set.channelChecking");
            Refresh();
            Twp.Core.Engine.ChannelCheck result;
            using var timeout = check = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { result = await _app.Engine.CheckChannelAsync(name, timeout.Token); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { result = Twp.Core.Engine.ChannelCheck.Unknown; }
            finally
            {
                checking = false;
                box.IsEnabled = cancel.IsEnabled = true;
                add.Content = T.Get("set.channelAdd");
            }
            if (!Shell.ModalOpen || TopLevel.GetTopLevel(sheet) is null) return; // closed by "Back" while checking
            switch (result)
            {
                case Twp.Core.Engine.ChannelCheck.NotFound: Error(T.Get("set.channelErr", ("channel", name))); return;
                case Twp.Core.Engine.ChannelCheck.Group: Error(T.Get(_app.Host.WindowLayout ? "win.chGroup" : "set.channelErr", ("channel", name))); return;
                case Twp.Core.Engine.ChannelCheck.Protected: Error(T.Get("set.channelProtected", ("channel", name))); return;
            }
            IReadOnlyList<Twp.Core.Settings.SettingsProblem> problems;
            await _listGate.WaitAsync(); // after a removal still being saved: start from its result
            try
            {
                var now = _app.Engine.Settings;
                if (now.AllChannels.Contains(name, StringComparer.OrdinalIgnoreCase)) problems = [];
                else if (now.AllChannels.Count >= Twp.Core.Settings.TwpSettings.MaxChannels) { Error(T.Get("set.channelsMax", ("n", Twp.Core.Settings.TwpSettings.MaxChannels))); return; }
                else
                {
                    // A new channel starts with its own "10 newest" of the platform's orientation, whatever the common values say.
                    var added = (now with { Channels = [.. now.AllChannels, name], Channel = now.AllChannels[0] })
                        .WithSource(name, new Twp.Core.Settings.ChannelSource { Mode = Twp.Core.Settings.SourceMode.Latest, LatestCount = 10, LatestOrientation = Twp.Core.Settings.TwpSettings.PlatformOrientation });
                    problems = await Task.Run(() => _app.Engine.ApplySettings(added));
                }
            }
            finally { _listGate.Release(); }
            _homeView?.Update();
            if (!Shell.ModalOpen || TopLevel.GetTopLevel(sheet) is null) return; // closed meanwhile: not someone else's card
            if (problems.Count > 0) { Error(T.Get("set.saveFailed")); return; }
            Close();
        };
        // "Back" (or a tap on the dimming) while checking cancels the check and closes the sheet.
        void Cancel() { try { check?.Cancel(); } catch (ObjectDisposedException) { } Close(); }
        Shell.ModalBack = () => { Cancel(); return true; };
        Shell.ShowModal(sheet, Cancel);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus());
    }

    /// <summary>"What to show", scrolled to a block when opened from a row of the home page.</summary>
    public void ShowSettings(SettingsBlock block = SettingsBlock.Top)
    {
        if (_settings is not null && _settingsView is not null)
        {
            if (Shell.Top != _settings) Shell.Push(_settings);
            _settingsView.ScrollTo(block);
            return;
        }
        var view = new SettingsView(_app, phone: true);
        _settingsView = view;
        // 16h over everything (the page bar and the system bars too), like the sign-out card.
        view.ModalRequested += card => { Shell.ModalBack = () => { view.DiscardDismissed(); return false; }; Shell.ShowModal(card); };
        view.ModalClosed += () => { Shell.ModalBack = null; Shell.CloseModal(); };
        PhonePage? page = null;
        var initialized = false;
        // rc.10: five taps on the title, each within 1 s of the previous one, show the hidden "Diagnostics".
        var taps = 0;
        var lastTap = DateTime.MinValue;
        view.SaveLogRequested += () => _ = SaveLogAsync();
        // 0.3.1: the tour again, and «Почати з нуля».
        view.TourRequested += () => ShowConfirm(T.Get("gs.tourT"), T.Get("gs.tourB"), T.Get("set.cancel"), T.Get("tr.start"), danger: false, () =>
        {
            Shell.SwitchTab(NavTab.Wallpapers);
            Shell.PopToRoot();
            RestartTour(1);
        });
        view.ClearCacheRequested += () =>
        {
            // what would go — the cache less the pictures on the screens and the next ones in their queues.
            var keep = KeptForClear();
            var size = Math.Max(0, _app.Engine.PicturesBytes() - keep.Sum(k => _app.Engine.PathOf(k) is { } p ? new FileInfo(p).Length : 0));
            ShowConfirm(T.Get("gs.clearT"), T.Get("gs.clearB", ("size", SizeText(size))), T.Get("set.cancel"), T.Get("gs.clearOk"), danger: false,
                () => _ = ClearCacheAsync([.. keep.Select(i => i.CacheFileName)]));
        };
        view.StartOverRequested += () => ShowConfirm(T.Get("gs.resetT"), T.Get(_app.Host.WindowLayout ? "win.resetB" : "gs.resetB"), T.Get("set.cancel"), T.Get("gs.reset"), danger: true, () => _ = StartOverAsync()); // No tour on Windows
        view.ToastRequested += Shell.ShowToast;
        view.BackupsRequested += ShowBackups; // 0.4.4
        view.MoveCacheRequested += ConfirmCacheMove;
        view.ResetCacheRequested += ResetCacheFolder;
        // Windows 0.4.1: the autostart and the updates switches say what they did (their result is not seen at once).
        view.AutostartApplied += on => Shell.ShowToast(T.Get(on switch { true => "win.autoOn", false => "win.autoOff", null => "win.autoFail" }));
        view.AutoUpdateApplied += on => { if (_app.Host.WindowLayout) Shell.ShowToast(T.Get(on switch { true => "win.updOn", false => "win.updOff", null => "win.setFail" })); };
        page = new PhonePage
        {
            Content = view,
            Title = () => view.PageTitle,
            Back = view.HandleBack,
            BottomInset = view.SetBottomInset,
            NoNav = true,
            TitleTapped = () =>
            {
                var now = DateTime.UtcNow;
                taps = now - lastTap <= TimeSpan.FromSeconds(1) ? taps + 1 : 1;
                lastTap = now;
                if (taps < 5 || view.DiagnosticsShown) return;
                view.ShowDiagnostics();
                Shell.ShowToast(T.Get("set.diagShown"));
            },
            Shown = () =>
            {
                if (!initialized)
                {
                    initialized = true;
                    view.Init(view);
                    view.CloseRequested += () => { if (page is not null) Shell.Close(page); };
                    view.PageTitleChanged += Shell.RefreshBar;
                    view.OnOpened();
                }
                view.ScrollTo(block);
            },
            Closed = () =>
            {
                view.OnClosed();
                if (_settings == page) { _settings = null; _settingsView = null; }
                _homeView?.Update(); // saved settings show in the rows
            },
        };
        _settings = page;
        Shell.Push(page);
    }

    /// <summary>
    /// rc.10 "Save log": the system's save dialog (Android: the storage access framework, no permission), then the log's
    /// two files as one text. Cancelling says nothing; a failed write says so.
    /// </summary>
    private async Task SaveLogAsync()
    {
        try
        {
            Stream? target;
            if (LogTargetForTests is { } forTests) target = await forTests();
            else
            {
                var storage = TopLevel.GetTopLevel(Shell)?.StorageProvider;
                if (storage is null || !storage.CanSave) { Shell.ShowToast(T.Get("set.logFail")); return; }
                var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
                {
                    SuggestedFileName = $"laterna-log-{DateTime.Now:yyyy-MM-dd}.txt",
                    DefaultExtension = "txt",
                    FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType("Text") { MimeTypes = ["text/plain"], Patterns = ["*.txt"] }],
                });
                if (file is null) return; // cancelled
                target = await file.OpenWriteAsync();
            }
            if (target is null) return;
            await using (target)
            {
                // 0.3.5: up to 50 MB — streamed, not read into memory as one text.
                await Task.Run(() => Twp.Core.AppLog.CopyToAsync(target));
            }
            Twp.Core.AppLog.Info("Log saved by the user.");
            Shell.ShowToast(T.Get("set.logSaved"));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Twp.Core.AppLog.Warn($"Log not saved ({ex.GetType().Name}).");
            Shell.ShowToast(T.Get("set.logFail"));
        }
    }

    /// <summary>Tests: where "Save log" writes instead of asking the system (null = cancelled).</summary>
    internal Func<Task<Stream?>>? LogTargetForTests { get; set; }

    /// <summary>"About": from "Advanced", and from the sign-in page's info button.</summary>
    public void ShowAbout()
    {
        if (_about is not null && Shell.Top == _about) return;
        var view = new AboutView(_app, phone: true);
        PhonePage? page = null;
        page = new PhonePage
        {
            Content = view,
            Title = () => view.PageTitle,
            Back = view.HandleBack,
            NoNav = true,
            Closed = () => { view.OnClosed(); if (_about == page) _about = null; },
        };
        view.PageTitleChanged += Shell.RefreshBar;
        _about = page;
        Shell.Push(page);
    }

    /// <summary>The sign-out confirmation as a modal card over the settings page; "Back" while signing out does nothing.</summary>
    public void ShowSignOut()
    {
        var view = new SignOutView(_app, phone: true);
        var card = new Border
        {
            Name = "SignOutCard",
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(16, 24),
            MaxWidth = 400,
            VerticalAlignment = VerticalAlignment.Center,
            Child = view,
        };
        Dyn(card, Border.BackgroundProperty, "Surface");
        Dyn(card, Border.BorderBrushProperty, "ModalBorder");
        view.CloseRequested += () => { Shell.ModalBack = null; Shell.CloseModal(); };
        Shell.ModalBack = () => view.Busy; // nothing; otherwise "Back" = Cancel (the card closes)
        Shell.ShowModal(card);
    }

    /// <summary>After a sign-out: back to the root (the sign-in page follows).</summary>
    public void CloseSettings()
    {
        if (_settings is { } p) Shell.Close(p);
    }

    /// <summary>The engine's status changed (UI thread).</summary>
    public void Update()
    {
        _first?.Update();
        _homeView?.Update();
        if (_tabsShown) UpdateTabs();
        _settingsView?.UpdateStatus();
        if (_tour31 is not null) TourTick(); // 0.3.1: the tour follows the engine's changes at once too (not only its timer)
    }

    /// <summary>New UI language: the pages are made again with the new texts.</summary>
    public void ApplyLanguage()
    {
        if (_login is not null) { ShowLogin(LoginBanner.None); return; }
        // rc.10: the language is chosen on the general settings page; it stays open (made again, at the same block).
        var settingsOpen = _settings is not null && Shell.Top == _settings;
        _home = null;
        _tabsShown = false;
        _settings = null;
        _settingsView = null;
        Shell.ApplyLanguage();
        ShowHome();
        if (settingsOpen) ShowSettings(SettingsBlock.Language);
    }

    /// <summary>The sign-in page's view (tests).</summary>
    internal PhoneLoginView? Login { get; private set; }

    /// <summary>Tests: the sign-in flow over a scripted Telegram instead of the real client.</summary>
    internal Func<PhoneLoginFlow>? FlowForTests { get; set; }

    /// <summary>The sign-in by phone number as the root before sign-in.</summary>
    private PhonePage LoginPage(LoginBanner banner)
    {
        var flow = FlowForTests?.Invoke() ?? new PhoneLoginFlow(
            async () => await _app.PrepareLoginSourceAsync(),
            login =>
            {
                _app.OnSignedIn((Twp.Telegram.WTelegramSource)login); // the home page becomes the root
                // 0.3.2: the phone's tabs have the tour and the screens' cards for the
                // first wallpaper — the old first-wallpaper page stayed in the "Wallpapers" tab under the tour.
                if (!_app.Host.UsesScreens) ShowFirstWallpaper();
                return Task.CompletedTask;
            },
            login => _app.AbandonLoginSourceAsync((Twp.Telegram.WTelegramSource)login));
        var view = new PhoneLoginView(flow, banner, Twp.Core.PhoneNumbers.PrefixFor(_app.Host.CountryIso()), _app.Host.LoginProbe);
        Login = view;
        view.OpenUrl = _app.Host.OpenUrl;
        view.AboutRequested += ShowAbout;
        view.PageChanged += Shell.RefreshBar;
        view.RetrySavedRequested += async () =>
        {
            view.RetryRunning = true;
            view.Update();
            try
            {
                switch (await _app.RetrySavedSessionAsync())
                {
                    case AppController.SavedSession.Resumed: ShowHome(); break;
                    case AppController.SavedSession.Gone: view.SetBanner(LoginBanner.None); break;
                    default: view.SavedRetryFailed(); break; // still not readable: the banner says so
                }
            }
            finally { view.RetryRunning = false; view.Update(); }
        };
        view.SecureCheck = _app.Host.SecureCheck;
        view.WireProbe();
        view.SensitiveChanged += on => { if (Login == view) _app.Host.SecureScreen(on); };
        view.ProbeRequested += () => _ = _app.ProbeTelegramLoginAsync(result => Twp.Core.AppLog.Info($"Probe result shown: {result}."));
        PhonePage? page = null;
        page = new PhonePage
        {
            Content = view,
            Title = () => view.PageTitle,
            BarHidden = () => view.BarHidden,
            BackOnRoot = () => !view.BarHidden, // from the code, the password and the other screens back to the number
            Back = view.HandleBack,
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                _app.Host.SecureScreen(view.Sensitive); // no "Recents" screenshot with a number or a code
                if (_app.Host.LoginProbe && !_loginSelfChecked)
                {
                    _loginSelfChecked = true;
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => _app.Host.DeviceLog($"Login self-check {view.SelfCheck()}"),
                        Avalonia.Threading.DispatcherPriority.Background);
                }
            },
            Closed = () => { _app.Host.SecureScreen(false); _ = flow.CancelAsync(); if (Login == view) Login = null; },
        };
        return page;
    }

    /// <summary>the first wallpaper after the sign-in, over the home page ("OK" and "Back" go home).</summary>
    private void ShowFirstWallpaper()
    {
        var view = new PhoneFirstView(_app);
        PhonePage? page = null;
        page = new PhonePage
        {
            Content = view,
            Title = () => view.PageTitle,
            BottomInset = view.SetBottomInset,
            Back = () => view.Busy,   // nothing while the wallpaper is being set
            Shown = view.Update,
            // back on the home page after "OK" or "Not now" — the first-run tour, once.
            Closed = () =>
            {
                view.OnClosed();
                if (_first == view) _first = null;
                Avalonia.Threading.Dispatcher.UIThread.Post(ShowTourIfNew, Avalonia.Threading.DispatcherPriority.Background);
            },
        };
        _first = view;
        view.PageTitleChanged += Shell.RefreshBar;
        view.Ok += () => { if (page is not null) Shell.Close(page); };
        view.Settings += () => { if (page is not null) Shell.Close(page); ShowSettings(); };
        Shell.Push(page);
    }

    private PhoneFirstView? _first;
    private bool _loginSelfChecked;

    /// <summary>A brush or icon from the app's resources that follows the theme (a theme change with the page open).</summary>
    private static void Dyn(Control c, AvaloniaProperty property, string key) => c[!property] = c.GetResourceObservable(key).ToBinding();
}

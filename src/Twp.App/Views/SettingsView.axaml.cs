using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// "What to show": status, channel, source, interval, switches, Advanced. The content of
/// <see cref="SettingsWindow"/> on Windows and of the phone page (phone parts in SettingsView.Phone.cs).
/// </summary>
public partial class SettingsView : UserControl
{
    private const int CustomInterval = -1; // Tag of the "Custom…" segment
    private readonly AppController _app;
    private readonly List<RadioButton> _intervalButtons = [];
    private TwpSettings _initial; // rc.10: the phone's general page moves it with every applied change
    private readonly CustomApiKeys _initialKeys;
    private bool _saving;
    private CancellationTokenSource? _saveCts;
    private string? _thumbKey;

    private readonly bool _phone;
    private readonly PhoneSettingsPage _phonePage;

    public SettingsView() { InitializeComponent(); _app = null!; _initial = new(); _initialKeys = CustomApiKeys.None; } // designer

    /// <param name="phone">The phone page: no status card, no Windows-only rows, "Where to set" instead.</param>
    /// <param name="page">The phone: the general settings or, until the channel page, the channels with
    /// one source for all.</param>
    public SettingsView(AppController app, bool phone = false, PhoneSettingsPage page = PhoneSettingsPage.General)
    {
        _app = app;
        _phone = phone;
        _phonePage = page;
        InitializeComponent();
        // The general page keeps every channel's own source as it is; the source pages edit one for all
        // (it shows the first channel's, Save clears their own).
        _initial = phone && page == PhoneSettingsPage.General ? app.Engine.Settings : app.Engine.Settings.WithCommonFromFirst();
        _initialKeys = app.CurrentKeys; // read once at start (no DPAPI on the UI thread here)
    }

    /// <summary>"Cancel", Esc or a finished "Save": the window closes, the phone page goes back.</summary>
    public event Action? CloseRequested;

    private void RequestClose() => CloseRequested?.Invoke();

    /// <summary>"Checking…" of Save is running (the window cannot be closed then).</summary>
    internal bool Saving => _saving;

    /// <summary>
    /// Fills the view and wires its keys to <paramref name="keyRoot"/> (the window, or the page): called once, after the
    /// view is in its window or page, so the app's resources (icons, brushes) are found.
    /// </summary>
    internal void Init(Avalonia.Input.InputElement keyRoot)
    {
        ApplyTexts();
        Fill();
        KeysSection.IsVisible = _app.Host.OwnKeysEnabled;
        // Without the keys block two 44 px links follow each other: pull "About" up so the gap matches the others (36 px).
        if (!KeysSection.IsVisible) AboutLink.Margin = new Avalonia.Thickness(-4, -12, 0, 0);

        ModeBox.SelectionChanged += (_, _) => { SourceErrRow.IsVisible = false; UpdateMode(); };
        ConfigureButton.Click += (_, _) => Configure();
        CfgDone.Click += (_, _) => FinishConfig();
        CfgCancel.Click += (_, _) => CloseConfig();
        // A click on the dimmed window (not on the card) = Cancel.
        CfgOverlay.PointerPressed += (_, e) => { if (e.Source == CfgOverlay) { e.Handled = true; CloseConfig(); } };
        foreach (var rb in new[] { CfgAll, CfgLand, CfgPort }) rb.IsCheckedChanged += (_, _) => UpdateOrientHelp();
        CfgCount.ValueChanged += (_, _) => { if (CfgCountErrRow.IsVisible) ShowCountError(null); };
        // TextChanged also comes late, with the text the error is about: that one keeps the error.
        CfgWords.TextChanged += (_, _) => { if (CfgWordErrRow.IsVisible && (CfgWords.Text ?? "") != _wordErrFor) ShowWordError(null); };
        // The dialog takes Enter (Done) and Esc (Cancel) before the window does (Save, close).
        keyRoot.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!CfgOverlay.IsVisible) return;
            // Enter on the card's own buttons presses that button ("Cancel" must cancel); anywhere else in the card
            // (the field, an orientation radio — a RadioButton is a Button too) it is "Done", never the window's Save.
            if (e.Key == Key.Enter && e.Source != CfgCancel && e.Source != CfgDone) { e.Handled = true; FinishConfig(); }
            else if (e.Key == Key.Escape) { e.Handled = true; CloseConfig(); }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        LangBox.SelectionChanged += (_, _) => LangRestart.IsVisible = !AutoApply && SelectedLanguage() != _initial.Language;
        NextButton.Click += async (_, _) =>
        {
            ShowNextBusy(true); // at once, before the engine starts (a double click must not queue two changes)
            try { await _app.Engine.NextAsync(); }
            catch (Exception ex) { Twp.Core.AppLog.Warn($"Next failed ({ex.GetType().Name})."); }
            finally { ShowNextBusy(false); UpdateStatus(); }
        };
        OpenFolder.Click += (_, _) => _app.OpenCacheFolder();
        AboutLink.Click += (_, _) => _app.ShowAbout();
        LogoutButton.Click += (_, _) => _app.ShowSignOut(TopLevel.GetTopLevel(this) as Window);
        ApiId.TextChanged += (_, _) => UpdateKeysWarn();
        ApiHash.TextChanged += (_, _) => UpdateKeysWarn();
        // While "Checking…": Cancel / Esc stop the check and keep the window (nothing is saved).
        CancelButton.Click += (_, _) => { if (_saving) _saveCts?.Cancel(); else RequestClose(); };
        // An emptied number box goes back to its previous value instead of being silently ignored on Save.
        CacheGb.ValueChanged += (_, e) => { if (e.NewValue is null) CacheGb.Value = e.OldValue ?? _initial.CacheLimitGb; else ShowCacheUsed(); };
        SaveButton.Click += async (_, _) => await SaveAsync();
        ChannelAddButton.Click += async (_, _) => await AddChannelAsync();
        // A changed text in the "add" field clears its error. TextChanged also comes late (after Add or Save, with the text
        // the error is about): that one keeps the error.
        ChannelBox.TextChanged += (_, _) =>
        {
            if (!ChannelErrRow.IsVisible || (ChannelBox.Text ?? "") == _channelErrFor) return;
            ChannelBox.Classes.Set("error", false);
            ChannelErrRow.IsVisible = false;
            ChannelHelp.IsVisible = true;
        };
        // Enter = Save; in a non-empty "add channel" field Enter = Add.
        keyRoot.KeyDown += async (_, e) =>
        {
            if (CfgOverlay.IsVisible || DiscardOpen) return; // the card handles its keys (and a button of it its own Enter)
            if (e.Key == Key.Enter && ChannelBox.IsFocused && !string.IsNullOrWhiteSpace(ChannelBox.Text) && !_saving) { e.Handled = true; await AddChannelAsync(); }
            else if (e.Key == Key.Enter && !_saving) { e.Handled = true; await SaveAsync(); }
            else if (e.Key == Key.Escape) { if (_saving) _saveCts?.Cancel(); else RequestClose(); }
        };
        // A focused radio button (interval segment, source choice) or switch would take Enter for itself: Enter still saves.
        keyRoot.AddHandler(KeyDownEvent, async (_, e) =>
        {
            // Not while the "Set up" card is open: there Enter is "Done" (its own handler; the order of tunnel handlers
            // is not something to rely on).
            if (CfgOverlay.IsVisible || DiscardOpen) return;
            if (e.Key == Key.Enter && e.Source is RadioButton or ToggleSwitch && !_saving) { e.Handled = true; await SaveAsync(); }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => Relayout();
        if (_phone) InitPhone(keyRoot);
    }

    /// <summary>The window or the page is shown.</summary>
    internal void OnOpened()
    {
        if (AutoApply && !_autoApplyHooked) { _autoApplyHooked = true; HookAutoApply(); }
        if (TopLevel.GetTopLevel(this)?.Screens is { } sc) sc.Changed += (_, _) => UpdateFitHelp();
        UpdateStatus();
        Relayout();
    }

    private bool _autoApplyHooked;

    /// <summary>The window or the page is gone: the last preview is not left to the finalizer.</summary>
    internal void OnClosed()
    {
        NextTipImage.Source = null;
        _preview.Forget();
    }

    private void ApplyTexts()
    {
        NextText.Text = T.Get("set.next");
        NextTipLoadingText.Text = T.Get("set.nextTipLoading");
        Avalonia.Automation.AutomationProperties.SetName(NextButton, T.Get("set.next"));
        ChannelLabel.Text = T.Get("set.channels");
        ChannelHelp.Text = T.Get("set.channelsHelp");
        ChannelBox.PlaceholderText = T.Get("set.channelAddPh");
        ChannelAddText.Text = T.Get("set.channelAdd");
        SourceLabel.Text = T.Get("set.source");
        Avalonia.Automation.AutomationProperties.SetName(ModeBox, T.Get("set.source"));
        ConfigureText.Text = T.Get("set.src.configure");
        GalleryUnsaved.Text = T.Get("set.src.galleryUnsaved");
        CfgCountLabel.Text = T.Get("set.cfg.count");
        CfgCountField.Text = T.Get("set.src.newField");
        CfgCountHelp.Text = T.Get("set.cfg.countHelp");
        CfgWordLabel.Text = T.Get("set.cfg.words");
        CfgWords.PlaceholderText = T.Get("set.src.wordPh");
        CfgOrientLabel.Text = T.Get("gal.f.orient");
        Avalonia.Automation.AutomationProperties.SetName(CfgOrients, T.Get("gal.f.orient"));
        CfgAll.Content = T.Get("gal.f.all");
        CfgLand.Content = T.Get("gal.f.land");
        CfgPort.Content = T.Get("gal.f.port");
        CfgCancel.Content = T.Get("set.cancel");
        CfgDone.Content = T.Get("set.cfg.done");
        IntervalLabel.Text = T.Get("set.interval");
        AutoUpdateText.Text = T.Get("upd.auto");
        AutoUpdateHelp.Text = T.Get("upd.autoHelp");
        Avalonia.Automation.AutomationProperties.SetName(AutoUpdate, T.Get("upd.auto"));
        AutostartText.Text = T.Get("set.autostart");
        MoreText.Text = T.Get("set.more");
        LangLabel.Text = T.Get("set.lang");
        LangRestart.Text = T.Get("set.lang.restart");
        CacheLabel.Text = T.Get("set.cache");
        CacheUnit.Text = T.Get("set.cacheUnit");
        OpenFolderText.Text = T.Get("set.openFolder");
        KeysLabel.Text = T.Get("set.keys");
        ApiId.PlaceholderText = T.Get("set.apiId");
        ApiHash.PlaceholderText = T.Get("set.apiHash");
        KeysHelp.Text = T.Get("set.keysHelp");
        KeysTerms.Text = T.Get("set.keysTerms");
        KeysWarn.Text = T.Get("set.keysReloginWarn");
        AboutText.Text = T.Get("set.about");
        LogoutText.Text = T.Get("set.logout");
        CancelButton.Content = T.Get("set.cancel");
        SaveText.Text = T.Get("set.save");
        foreach (var minutes in TwpSettings.IntervalPresets.Append(CustomInterval))
        {
            var text = minutes == CustomInterval ? T.Get("set.int.custom") : T.Get($"set.int.{minutes}");
            var b = new RadioButton { Classes = { "seg" }, GroupName = "interval", Content = text, Tag = minutes };
            if (_intervalButtons.Count == 0) b.Classes.Add("first");
            b.IsCheckedChanged += (_, _) => UpdateCustomRow();
            _intervalButtons.Add(b);
            Intervals.Children.Add(b);
        }
        CustomUnit.ItemsSource = new[] { T.Get("set.int.unitMin"), T.Get("set.int.unitHour") };
        FitText.Text = T.Get("set.fit");
        FitBox.ItemsSource = FitOrder.Select(f => T.Get($"set.fit.{FitKey(f)}")).ToArray();
        Avalonia.Automation.AutomationProperties.SetName(FitBox, T.Get("set.fit"));
        FitBox.SelectionChanged += (_, _) => UpdateFitHelp();
        IntervalHelp.Text = T.Get("set.int.help");
        LangBox.ItemsSource = new[] { T.Get("set.lang.system"), T.Get("set.lang.uk"), T.Get("set.lang.en") };
    }

    private void Fill()
    {
        var s = _initial;
        ChannelBox.Text = "";
        var problems = _app.Engine.Status.ChannelProblems;
        foreach (var name in s.AllChannels)
            AddRow(name, problems.TryGetValue(name, out var p) ? p switch
            {
                ChannelProblem.Protected => RowState.Protected,
                ChannelProblem.NotFound => RowState.NotFound,
                _ => RowState.Ok, // an unexpected error: retried later; no state of its own in the list (only the tray says it)
            } : RowState.Ok, isNew: false);
        UpdateChannelTexts();
        _count = s.LatestCount;
        _words = s.Keywords;
        _latestOrient = s.LatestOrientation;
        _wordOrient = s.KeywordOrientation;
        ModeBox.SelectedIndex = s.Mode switch { SourceMode.Posts => 1, SourceMode.Keywords => 2, _ => 0 };
        var preset = TwpSettings.IntervalPresets.Contains(s.IntervalMinutes);
        foreach (var b in _intervalButtons) b.IsChecked = preset ? (int)b.Tag! == s.IntervalMinutes : (int)b.Tag! == CustomInterval;
        ShowCustom(s.IntervalMinutes);
        AutoUpdate.IsChecked = s.AutoUpdate;
        FitBox.SelectedIndex = Array.IndexOf(FitOrder, s.Fit) is var i and >= 0 ? i : 0;
        try
        {
            Autostart.IsChecked = _app.Host.AutoStart.IsSupported && _app.Host.AutoStart.IsEnabled;
            Autostart.IsEnabled = _app.Host.AutoStart.IsSupported;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Autostart state unknown ({ex.GetType().Name}).");
            Autostart.IsChecked = false;
        }
        LangBox.SelectedIndex = s.Language switch { UiLanguage.Uk => 1, UiLanguage.En => 2, _ => 0 };
        CacheGb.Value = s.CacheLimitGb;
        ApiId.Text = _initialKeys.ApiId;
        ApiHash.Text = _initialKeys.ApiHash;
        LogoutButton.IsVisible = LogoutSeparator.IsVisible = _app.SignedIn;
        UpdateMode();
        UpdateCacheUsed();
    }

    private void UpdateKeysWarn() =>
        KeysWarnRow.IsVisible = new CustomApiKeys(ApiId.Text?.Trim() ?? "", ApiHash.Text?.Trim() ?? "") != _initialKeys;

    private string[] _modeTexts = [];

    /// <summary>The name of the chosen mode (the list's items are its texts, on a phone list items around them).</summary>
    private string ModeText() => ModeBox.SelectedIndex is var i and >= 0 && i < _modeTexts.Length ? _modeTexts[i] : "";

    private SourceMode SelectedMode() => ModeBox.SelectedIndex switch { 1 => SourceMode.Posts, 2 => SourceMode.Keywords, _ => SourceMode.Latest };

    private UiLanguage SelectedLanguage() => LangBox.SelectedIndex switch { 1 => UiLanguage.Uk, 2 => UiLanguage.En, _ => UiLanguage.System };

    // ---- what to take -------------------------------------------------------------------------
    // The values of every mode are a draft of this window: they live here until "Save", switching the mode keeps them.

    private int _count;
    private string _words = "";
    private ImageOrientation _latestOrient, _wordOrient;

    private void UpdateMode()
    {
        UpdateWordEmpty();
        UpdateGalleryLine();
    }

    private static string OrientText(ImageOrientation o) => T.Get(o switch
    {
        ImageOrientation.Portrait => "gal.f.port",
        ImageOrientation.All => "set.src.sumAll",
        _ => "gal.f.land",
    });

    /// <summary>The summary of "What to take" (also the home page's row): its text and whether it is Muted.</summary>
    internal static (string Text, bool Muted) SummaryOf(SourceMode mode, int count, string wordsText, ImageOrientation latestOrient,
        ImageOrientation wordOrient, int picked, bool manyChannels)
    {
        var words = KeywordMatcher.Parse(wordsText);
        return mode switch
        {
            SourceMode.Posts when picked > 0 => (T.Get("set.src.picked", ("n", picked)), false),
            SourceMode.Posts => (T.Get("set.src.pickedNone"), true),
            SourceMode.Keywords when words.Count > 0 => (T.Get("set.src.sumWord", ("orient", OrientText(wordOrient)), ("word", string.Join(", ", words))), true),
            SourceMode.Keywords => (T.Get("set.src.sumWordNone", ("orient", OrientText(wordOrient))), true),
            _ => (T.Get(manyChannels ? "set.src.sumNew" : "set.src.sumNewOne", ("orient", OrientText(latestOrient)), ("n", count)), true),
        };
    }

    /// <summary>
    /// The summary under the list and "Set up": inactive for "Selected" while the channel list differs
    /// from the saved one (the gallery has a tab per saved channel).
    /// </summary>
    internal void UpdateGalleryLine()
    {
        var mode = SelectedMode();
        (SourceSummary.Text, var muted) = SummaryOf(mode, _count, _words, _latestOrient, _wordOrient, _app.Engine.PickedCount, _rows.Count > 1);
        SourceSummary.Foreground = Res(muted ? "Muted" : "Text");
        ToolTip.SetTip(SourceSummary, SourceSummary.Text);
        var unsaved = mode == SourceMode.Posts && !_rows.Select(r => r.Name).SequenceEqual(_app.Engine.Settings.AllChannels, StringComparer.OrdinalIgnoreCase);
        ConfigureButton.IsEnabled = !unsaved;
        GalleryUnsaved.IsVisible = unsaved;
        var modeName = ModeText();
        Avalonia.Automation.AutomationProperties.SetName(ConfigureButton, T.Get("set.src.configureName", ("mode", modeName)));
        ToolTip.SetTip(ConfigureButton, unsaved ? T.Get("set.src.galleryUnsaved")
            : mode == SourceMode.Posts ? T.Get("set.src.configureGalleryTip")
            : ConfigureText.IsVisible ? null : T.Get("set.src.configure"));
    }

    private void Configure()
    {
        SourceErrRow.IsVisible = false;
        var mode = SelectedMode();
        if (mode == SourceMode.Posts) { _app.ShowGallery(); return; }
        var latest = mode == SourceMode.Latest;
        CfgTitle.Text = ModeText();
        Avalonia.Automation.AutomationProperties.SetName(CfgCard, CfgTitle.Text);
        CfgCountPanel.IsVisible = latest;
        CfgWordPanel.IsVisible = !latest;
        CfgCountUnit.Text = T.Get(_rows.Count > 1 ? "set.src.newEach" : "set.src.newUnit");
        CfgWordHelp.Text = _rows.Count > 1 ? T.Get("set.src.wordHelp") + " " + T.Get("set.src.wordAllChannels") : T.Get("set.src.wordHelp");
        CfgCount.Value = _count;
        CfgWords.Text = _words;
        var o = latest ? _latestOrient : _wordOrient;
        (o switch { ImageOrientation.All => CfgAll, ImageOrientation.Portrait => CfgPort, _ => CfgLand }).IsChecked = true;
        ShowCountError(null);
        ShowWordError(null);
        UpdateOrientHelp();
        CfgOverlay.IsVisible = true;
        // The first field, its text selected.
        Dispatcher.UIThread.Post(() =>
        {
            // A phone opens the keyboard for the words only (the number is seldom changed).
            if (latest) { if (!_phone) { CfgCount.Focus(); SelectAllIn(CfgCount); } }
            else { CfgWords.Focus(); CfgWords.SelectAll(); }
        }, DispatcherPriority.Input);
    }

    private static void SelectAllIn(NumericUpDown n) =>
        n.GetVisualDescendants().OfType<TextBox>().FirstOrDefault()?.SelectAll();

    private ImageOrientation ChosenOrientation() =>
        CfgAll.IsChecked == true ? ImageOrientation.All : CfgPort.IsChecked == true ? ImageOrientation.Portrait : ImageOrientation.Landscape;

    private void UpdateOrientHelp() => CfgOrientHelp.Text = T.Get(ChosenOrientation() switch
    {
        ImageOrientation.All => "set.cfg.allHelp",
        ImageOrientation.Portrait => _phone ? "set.cfg.portHelpPhone" : "set.cfg.portHelp",
        _ => _phone ? "set.cfg.landHelpPhone" : "set.cfg.landHelp",
    });

    /// <summary>"Done": the dialog's own checks (a number out of range is not cut silently); with an error it stays open.</summary>
    private void FinishConfig()
    {
        if (!CfgOverlay.IsVisible) return;
        if (CfgCountPanel.IsVisible)
        {
            if (CfgCount.Value is not { } v || v != decimal.Truncate(v) || v < TwpSettings.MinLatestCount || v > TwpSettings.MaxLatestCount)
            {
                ShowCountError(T.Get("set.cfg.countErr"));
                CfgCount.Focus();
                return;
            }
            _count = (int)v;
            _latestOrient = ChosenOrientation();
        }
        else
        {
            var text = CfgWords.Text ?? "";
            if (KeywordMatcher.Parse(text).Count == 0) { ShowWordError(T.Get("set.src.wordNone")); CfgWords.Focus(); return; }
            if (KeywordMatcher.FieldProblem(text) is { } problem) // 0.4.8: too many or too long
            {
                ShowWordError(T.Get(problem, ("n", KeywordMatcher.MaxKeywords)));
                CfgWords.Focus();
                return;
            }
            _words = text;
            _wordOrient = ChosenOrientation();
        }
        CloseConfig();
        UpdateMode();
    }

    /// <summary>Cancel, Esc, a click outside the card: the values stay as before the dialog.</summary>
    private void CloseConfig()
    {
        if (!CfgOverlay.IsVisible) return;
        CfgOverlay.IsVisible = false;
        ConfigureButton.Focus();
    }

    private void ShowCountError(string? text)
    {
        CfgCountErrRow.IsVisible = text is not null;
        CfgCountHelp.IsVisible = text is null;
        CfgCountErr.Text = text ?? "";
        CfgCountFrame.Classes.Set("error", text is not null);
        Avalonia.Automation.AutomationProperties.SetHelpText(CfgCount, text ?? T.Get("set.cfg.countHelp"));
    }

    private string? _wordErrFor;

    private void ShowWordError(string? text)
    {
        _wordErrFor = text is null ? null : CfgWords.Text ?? "";
        CfgWordErrRow.IsVisible = text is not null;
        CfgWordHelp.IsVisible = text is null;
        CfgWordErr.Text = text ?? "";
        CfgWords.Classes.Set("error", text is not null);
        Avalonia.Automation.AutomationProperties.SetHelpText(CfgWords, text ?? CfgWordHelp.Text);
    }

    private void UpdateWordEmpty()
    {
        var st = _app.Engine.Status;
        var s = _app.Engine.Settings;
        var show = SelectedMode() == SourceMode.Keywords && s.Mode == SourceMode.Keywords && st.NothingFound
                   && string.Equals(_words.Trim(), s.Keywords, StringComparison.Ordinal);
        WordEmpty.IsVisible = show;
        WordEmptyText.Text = T.Get("set.src.wordEmpty", ("word", s.Keywords));
        StatusCard.BorderBrush = show ? Res("Warn") : Res("Border");
    }

    private long _cacheBytes;
    private DateTime _cacheMeasured;
    private bool _measuring;

    /// <summary>
    /// 0.4.7: the cache was cleared (or else changed at once) — "x of y GB used" and the storage card measured again now,
    /// not when the page opens next.
    /// </summary>
    internal void CacheChanged()
    {
        _cacheMeasured = DateTime.MinValue;
        UpdateCacheUsed();
        RefreshStorageCard();
    }

    /// <summary>"x of y GB used": the folder is measured off the UI thread, at most every 10 s.</summary>
    private void UpdateCacheUsed()
    {
        ShowCacheUsed();
        if (_measuring || DateTime.UtcNow - _cacheMeasured < TimeSpan.FromSeconds(10)) return;
        _measuring = true;
        _ = Task.Run(() =>
        {
            long bytes;
            try { bytes = _app.Engine.CacheBytes(); } catch (Exception) { bytes = _cacheBytes; }
            Dispatcher.UIThread.Post(() =>
            {
                _cacheBytes = bytes;
                _cacheMeasured = DateTime.UtcNow;
                _measuring = false;
                ShowCacheUsed();
            });
        });
    }

    private void ShowCacheUsed()
    {
        var gb = _cacheBytes / (1024.0 * 1024 * 1024);
        CacheUsed.Text = T.Get("set.cacheUsed", ("used", gb.ToString("0.0", T.Culture)), ("limit", (int)(CacheGb.Value ?? _initial.CacheLimitGb)));
    }

    /// <summary>Engine status changes (UI thread).</summary>
    internal void UpdateStatus()
    {
        if (_rows.Count > 0) UpdateGalleryLine(); // ticks changed in the gallery
        var st = _app.Engine.Status;
        var s = _app.Engine.Settings;
        StatusSpinner.IsVisible = _app.Sync.Shown;
        if (_app.Sync.Shown)
        {
            // "Updating…" (at least 1 s); the count stays, none before the first wallpaper. Next stays usable.
            StatusTime.Text = T.Get("set.statusSync");
            StatusCount.Text = T.Plural("set.statusCount", st.ImageCount);
            StatusCount.IsVisible = st.ImageCount > 0;
        }
        else if (st.NothingFound && s.Mode == SourceMode.Keywords && !st.ProtectedChannel && !st.ChannelNotFound)
        {
            StatusTime.Text = TrayController.StatusText(st, s);
            StatusCount.Text = T.Get("set.src.wordEmpty", ("word", s.Keywords));
            StatusCount.IsVisible = true;
        }
        else if (st.ProtectedChannel || st.ChannelNotFound)
        {
            StatusTime.Text = TrayController.StatusText(st, s);
            StatusCount.IsVisible = false;
        }
        else
        {
            StatusTime.Text = st.LastSync is { } t ? T.Get("set.statusTime", ("time", T.Time(t))) : TrayController.StatusText(st, s);
            StatusCount.Text = T.Plural("set.statusCount", st.ImageCount);
            StatusCount.IsVisible = true;
        }
        ToolTip.SetTip(StatusTime, StatusTime.Text); // a long problem text is cut after two lines
        ShowNextBusy(_nextClicked);
        UpdateNextTip();
        LogoutButton.IsVisible = LogoutSeparator.IsVisible = _app.SignedIn;
        UpdateWordEmpty();
        UpdateCacheUsed();
        var path = _app.Engine.CurrentFilePath();
        ThumbMark.IsVisible = path is null && Thumb.Source is null;
        if (path is not null && path != _thumbKey)
        {
            _thumbKey = path;
            _ = LoadThumbAsync(path);
        }
    }

    private async Task LoadThumbAsync(string path)
    {
        Bitmap? bmp = null;
        try
        {
            bmp = await Task.Run(() => { using var fs = File.OpenRead(path); return Bitmap.DecodeToWidth(fs, 144); });
        }
        catch (Exception ex) { AppLog.Warn($"Thumbnail not shown ({ex.GetType().Name})."); }
        if (bmp is null) { ThumbMark.IsVisible = Thumb.Source is null; return; } // a damaged file: the mark, not an empty box
        if (_thumbKey != path) { bmp.Dispose(); return; }
        var old = Thumb.Source as IDisposable;
        Thumb.Source = bmp;
        ThumbMark.IsVisible = false;
        old?.Dispose();
    }

    // ---- channels -------------------------------------------------------------------------------------------

    private enum RowState { Ok, Checking, NotFound, Protected, Unchecked }

    private sealed class ChannelRow
    {
        public required string Name;
        public required bool IsNew;
        public RowState State;
        public required Grid Root;
        public required Border Stripe;
        public required Twp.App.Controls.LineIcon StateIcon;
        public required Twp.App.Controls.LineIcon StateSpinner;
        public required TextBlock StateText;
        public required Grid StateLine;
        public required Button Remove;
        public required Border Separator;
    }

    private readonly List<ChannelRow> _rows = [];

    /// <summary>For tests: the rows as shown (name, state, red stripe, the × button, the title line).</summary>
    internal IReadOnlyList<(string Name, string State, bool Stripe, Button Remove, string? Title)> ChannelRowsShown =>
        [.. _rows.Select(r => (r.Name, r.State.ToString(), r.Stripe.IsVisible, r.Remove,
            r.State == RowState.Ok && r.StateLine.IsVisible ? r.StateText.Text : null))];

    private static RowState StateOf(ChannelCheck c) => c switch
    {
        ChannelCheck.Ok => RowState.Ok,
        ChannelCheck.NotFound => RowState.NotFound,
        ChannelCheck.Protected => RowState.Protected,
        _ => RowState.Unchecked,
    };

    /// <summary>Adds a row: "@name", its state line under it, and × on the right (inactive for the last channel).</summary>
    private ChannelRow AddRow(string name, RowState state, bool isNew)
    {
        var stripe = new Border { Width = 3, Background = Res("Danger"), IsVisible = false, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var title = new TextBlock { Text = "@" + name, FontWeight = Avalonia.Media.FontWeight.Medium, TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, Classes = { "may-trim" } };
        var icon = new Twp.App.Controls.LineIcon { Size = 16, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var spinner = new Twp.App.Controls.LineIcon { Size = 16, Classes = { "spin" }, IsVisible = false, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        if (this.TryFindResource("Icon.loader", out var loader) && loader is Avalonia.Media.Geometry lg) spinner.Data = lg;
        var text = new TextBlock { Classes = { "small" }, Margin = new Avalonia.Thickness(6, 0, 0, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
        Grid.SetColumn(spinner, 1); Grid.SetColumn(text, 2);
        line.Children.Add(icon); line.Children.Add(spinner); line.Children.Add(text);
        var texts = new StackPanel { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Children = { title, line } };
        var xIcon = new Twp.App.Controls.LineIcon { Size = 20, Foreground = Res("Muted") };
        if (this.TryFindResource("Icon.x", out var x) && x is Avalonia.Media.Geometry xg) xIcon.Data = xg;
        var remove = new Button { Classes = { "ghost" }, Content = xIcon };
        ToolTip.SetTip(remove, T.Get("set.channelRemove", ("channel", name)));
        ToolTip.SetShowOnDisabled(remove, true);
        Avalonia.Automation.AutomationProperties.SetName(remove, T.Get("set.channelRemove", ("channel", name)));
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 56 };
        texts.Margin = new Avalonia.Thickness(16, 6, 8, 6);
        Grid.SetColumn(remove, 1);
        remove.Margin = new Avalonia.Thickness(0, 0, 4, 0);
        root.Children.Add(stripe); root.Children.Add(texts); root.Children.Add(remove);
        var separator = new Border { Height = 1, Background = Res("Border") };
        var row = new ChannelRow { Name = name, IsNew = isNew, Root = root, Stripe = stripe, StateIcon = icon, StateSpinner = spinner,
            StateText = text, StateLine = line, Remove = remove, Separator = separator };
        remove.Click += (_, _) => RemoveRow(row);
        if (_rows.Count > 0) ChannelRows.Children.Add(separator);
        ChannelRows.Children.Add(root);
        _rows.Add(row);
        SetRowState(row, state);
        UpdateRemoveButtons();
        return row;
    }

    private void RemoveRow(ChannelRow row)
    {
        if (_rows.Count <= 1) return;
        var i = _rows.IndexOf(row);
        _rows.RemoveAt(i);
        ChannelRows.Children.Remove(row.Root);
        // The separator above the row (or below, for the first one) goes with it.
        if (row.Separator.Parent is not null) ChannelRows.Children.Remove(row.Separator);
        else if (i == 0 && _rows.Count > 0) ChannelRows.Children.Remove(_rows[0].Separator);
        if (ChannelRows.Children.FirstOrDefault() is Border { Height: 1 } lead) ChannelRows.Children.Remove(lead);
        UpdateRemoveButtons();
        UpdateChannelTexts();
        if (!_rows.Any(r => r.Stripe.IsVisible)) FooterErr.IsVisible = false;
        UpdateGalleryLine();
    }

    private void UpdateRemoveButtons()
    {
        foreach (var r in _rows)
        {
            r.Remove.IsEnabled = _rows.Count > 1;
            ToolTip.SetTip(r.Remove, _rows.Count > 1 ? T.Get("set.channelRemove", ("channel", r.Name)) : T.Get("set.channelLast"));
        }
    }

    /// <summary>
    /// The state line of a row. "Ok" shows the channel's title from Telegram in Muted (one line
    /// only when the title is unknown); "Checking" has only the spinner in Accent, its text is Muted.
    /// </summary>
    private void SetRowState(ChannelRow row, RowState state)
    {
        row.State = state;
        var title = state == RowState.Ok ? _app.Engine.TitleOf(row.Name) : null;
        row.StateSpinner.IsVisible = state == RowState.Checking;
        row.StateIcon.IsVisible = state is RowState.NotFound or RowState.Protected or RowState.Unchecked;
        row.StateLine.IsVisible = state != RowState.Ok || title is not null;
        var (iconKey, brushKey, text) = state switch
        {
            RowState.Checking => ("Icon.loader", "Accent", T.Get("set.ch.checking")),
            RowState.NotFound => ("Icon.alert", "Danger", T.Get("set.ch.notFound")),
            RowState.Protected => ("Icon.alert", "Danger", T.Get("set.ch.protected")),
            RowState.Unchecked => ("Icon.wifiOff", "Warn", T.Get("set.ch.unchecked")),
            _ => ("Icon.check", "Muted", title ?? ""),
        };
        if (this.TryFindResource(iconKey, out var g) && g is Avalonia.Media.Geometry geometry) row.StateIcon.Data = geometry;
        row.StateIcon.Foreground = row.StateSpinner.Foreground = Res(brushKey);
        row.StateText.Foreground = Res(state == RowState.Checking ? "Muted" : brushKey);
        row.StateText.Text = text;
        // The title is the channel's own text: one line, cut with "…", the whole of it as a tooltip.
        row.StateText.TextWrapping = state == RowState.Ok ? Avalonia.Media.TextWrapping.NoWrap : Avalonia.Media.TextWrapping.Wrap;
        row.StateText.TextTrimming = state == RowState.Ok ? Avalonia.Media.TextTrimming.CharacterEllipsis : Avalonia.Media.TextTrimming.None;
        row.StateText.Classes.Set("may-trim", state == RowState.Ok);
        row.StateText.Margin = new Avalonia.Thickness(state == RowState.Ok ? 0 : 6, 0, 0, 0);
        ToolTip.SetTip(row.StateText, state == RowState.Ok ? title : null);
        if (state is RowState.Ok) row.Stripe.IsVisible = false;
    }

    /// <summary>The text of the "add" field on Save: an error text, or null (empty field, or added as a new unchecked row).</summary>
    private string? TakePendingChannel()
    {
        var text = ChannelBox.Text?.Trim() ?? "";
        if (text.Length == 0) return null;
        if (text.Any(char.IsWhiteSpace) || !TelegramNames.TryParseChannel(text, out var name)) return T.Get("set.channelInvalid");
        if (_rows.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return T.Get("set.channelDup", ("channel", name));
        if (_rows.Count >= TwpSettings.MaxChannels) return T.Get("set.channelsMax", ("n", TwpSettings.MaxChannels));
        ChannelBox.Text = "";
        AddRow(name, RowState.Unchecked, isNew: true); // checked with the others below
        UpdateChannelTexts();
        return null;
    }

    /// <summary>"Add": checks the name (invalid / duplicate / over 10) under the field, adds the row and checks it with Telegram.</summary>
    internal async Task AddChannelAsync()
    {
        // Not while saving (the row would not be saved) nor while the previous one is being checked.
        if (_saving || !ChannelAddButton.IsEnabled) return;
        var text = ChannelBox.Text?.Trim() ?? "";
        if (text.Length == 0) return;
        string? error = null;
        if (text.Any(char.IsWhiteSpace) || !TelegramNames.TryParseChannel(text, out var name)) { error = T.Get("set.channelInvalid"); name = ""; }
        else if (_rows.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) error = T.Get("set.channelDup", ("channel", name));
        else if (_rows.Count >= TwpSettings.MaxChannels) error = T.Get("set.channelsMax", ("n", TwpSettings.MaxChannels));
        if (error is not null)
        {
            ChannelError(error);
            ChannelBox.Focus();
            // The error is under the field, which may be at the bottom edge: show it (after the layout).
            Dispatcher.UIThread.Post(() => ChannelErrRow.BringIntoView(), DispatcherPriority.Background);
            return;
        }
        ChannelBox.Text = "";
        var row = AddRow(name, RowState.Checking, isNew: true);
        UpdateChannelTexts();
        // The new row pushes the field down: keep the field (and the row above it) in view.
        Dispatcher.UIThread.Post(() => ChannelBox.BringIntoView(), DispatcherPriority.Background);
        ChannelAddButton.IsEnabled = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var check = await _app.Engine.CheckChannelAsync(name, timeout.Token);
            if (_rows.Contains(row)) SetRowState(row, StateOf(check));
        }
        finally { ChannelAddButton.IsEnabled = true; }
    }

    /// <summary>Texts that depend on how many channels there are ("Modes with several channels").</summary>
    private void UpdateChannelTexts()
    {
        var many = _rows.Count > 1;
        var index = ModeBox.SelectedIndex;
        _modeTexts = [T.Get(many ? "set.src.newMulti" : "set.src.new"), T.Get("set.src.selected"), T.Get("set.src.word")];
        ModeBox.ItemsSource = _modeTexts; // "Selected" on the phone too (the gallery is there)
        ModeBox.SelectedIndex = index < 0 ? 0 : index; // a new list resets the choice
        if (_rows.Count > 0) UpdateGalleryLine();
    }

    // ---- interval ------------------------------------------------------------------------------------------------

    private bool CustomSelected => _intervalButtons.Any(b => b.IsChecked == true && (int)b.Tag! == CustomInterval);

    // ---- wallpaper position ---------------------------------------------------------------------------------------

    private static readonly WallpaperFit[] FitOrder =
        [WallpaperFit.Fill, WallpaperFit.Fit, WallpaperFit.Stretch, WallpaperFit.Tile, WallpaperFit.Center, WallpaperFit.Span];

    private static string FitKey(WallpaperFit f) => f.ToString().ToLowerInvariant();

    /// <summary>The line under "Wallpaper position" describes the chosen one; Span with one screen says it acts as Fill.</summary>
    private void UpdateFitHelp()
    {
        var fit = FitBox.SelectedIndex is var i and >= 0 and < 6 ? FitOrder[i] : WallpaperFit.Fill;
        var oneScreen = fit == WallpaperFit.Span && (TopLevel.GetTopLevel(this)?.Screens?.All.Count ?? 1) <= 1;
        FitHelp.Text = T.Get(oneScreen ? "set.fit.spanOneHelp" : $"set.fit.{FitKey(fit)}Help");
    }

    private int _lastInterval = 30; // the interval chosen so far: "Custom…" starts from it (30 → 30 min, 180 → 3 hours)

    /// <summary>Fills the "Custom…" row with <paramref name="minutes"/> (whole hours as hours: 180 → 3 hours).</summary>
    private void ShowCustom(int minutes)
    {
        _lastInterval = minutes;
        ShowCustomValues(minutes);
        UpdateCustomRow();
    }

    private void UpdateCustomRow()
    {
        var preset = _intervalButtons.FirstOrDefault(b => b.IsChecked == true && (int)b.Tag! != CustomInterval);
        if (preset is not null) _lastInterval = (int)preset.Tag!;
        var custom = CustomSelected;
        if (custom && !CustomRow.IsVisible) ShowCustomValues(_lastInterval);
        CustomRow.IsVisible = custom;
        IntervalHelp.IsVisible = custom && !IntervalErrRow.IsVisible;
        if (!custom) IntervalErrRow.IsVisible = false;
    }

    private void ShowCustomValues(int minutes)
    {
        var hours = minutes >= 60 && minutes % 60 == 0;
        CustomValue.Value = hours ? minutes / 60 : minutes;
        CustomUnit.SelectedIndex = hours ? 1 : 0;
    }

    /// <summary>The interval in minutes: a preset, or the "Custom…" value when it is valid; null if invalid.</summary>
    private int? SelectedInterval()
    {
        var b = _intervalButtons.FirstOrDefault(x => x.IsChecked == true);
        if (b is null) return null;
        if ((int)b.Tag! != CustomInterval) return (int)b.Tag!;
        if (CustomIntervalError() is not null || CustomValue.Value is not { } v) return null;
        return CustomUnit.SelectedIndex == 1 ? (int)v * 60 : (int)v;
    }

    /// <summary>empty / ≤ 0 / minutes > 59 / hours > 24; null when the custom value is fine (or not used).</summary>
    private string? CustomIntervalError()
    {
        if (!CustomSelected) return null;
        if (CustomValue.Value is not { } v) return T.Get("set.int.errEmpty");
        if (v < 1) return T.Get(_phone ? "set.int.errMinPhone" : "set.int.errMin");
        if (CustomUnit.SelectedIndex == 1) return v > 24 ? T.Get("set.int.errMax") : null;
        if (v < TwpSettings.PlatformMinInterval) return T.Get("set.int.errMinPhone"); // a phone: 15 min at least
        // A value from the file (e.g. 90 min, valid in settings.json) is kept as it is; typed minutes go up to 59.
        if (v == _initial.IntervalMinutes && TwpSettings.IsValidInterval((int)v)) return null;
        return v > 59 ? T.Get("set.int.errMinutes") : null;
    }

    private readonly NextPreview _preview = new();
    private string? _tipKey;

    /// <summary>
    /// The "Next" tooltip: the image the next change will set (decided in advance by the engine), its preview
    /// made off the UI thread, and its caption; only text when there is no next image.
    /// </summary>
    internal void UpdateNextTip()
    {
        var next = _app.Engine.PeekNext();
        ShowNextTip(next, next is null ? null : _app.Engine.PathOf(next));
    }

    /// <summary>The tooltip for this next image and its cached file (tests call it with their own image).</summary>
    internal Task ShowNextTip(ChannelImage? next, string? path)
    {
        if (next is null || path is null)
        {
            _tipKey = null;
            NextTipImage.Source = null; // stop showing it before the preview cache disposes it
            _preview.Forget();
            NextTipPic.IsVisible = false;
            NextTipText.Text = T.Get("set.nextTipNone");
            return Task.CompletedTask;
        }
        NextTipText.Text = NextPreview.Caption(next);
        if (_tipKey == next.Key) return Task.CompletedTask; // the same next image: its preview (or its failure) stays
        NextTipPic.IsVisible = true;
        _tipKey = next.Key;
        NextTipImage.Source = null;
        NextTipLoading.IsVisible = true;
        var key = next.Key;
        return ShowPreviewAsync(key, _preview.For(key, path));
    }

    private async Task ShowPreviewAsync(string key, Task<Avalonia.Media.Imaging.Bitmap?> preview)
    {
        var bitmap = await preview;
        if (_tipKey != key) return; // the queue changed meanwhile (NextPreview owns and disposes the bitmaps)
        NextTipImage.Source = bitmap;
        NextTipLoading.IsVisible = false;
        NextTipPic.IsVisible = bitmap is not null; // could not be made: the caption alone
    }

    private bool _nextClicked;

    /// <summary>"Next" is inactive with a spinner while a wallpaper is being set (by this button or the schedule).</summary>
    private void ShowNextBusy(bool clicked)
    {
        _nextClicked = clicked;
        var busy = clicked || _app.Engine.IsChanging;
        NextButton.IsEnabled = !busy && _app.Engine.Status.CanAdvance;
        NextIcon.IsVisible = !busy;
        NextSpinner.IsVisible = busy;
        if (busy) ToolTip.SetIsOpen(NextButton, false); // no preview while the change is running
    }

    private void Relayout()
    {
        // Narrow window: "Next" shows only its icon; the API key fields stack.
        var narrow = Bounds.Width < 440; // icon only near the minimum width
        // in a narrow window the position list goes under its text, full width.
        Grid.SetRow(FitBox, narrow ? 1 : 0);
        Grid.SetColumn(FitBox, narrow ? 0 : 1);
        Grid.SetColumnSpan(FitBox, narrow ? 2 : 1);
        FitBox.Width = narrow ? double.NaN : 148;
        FitBox.HorizontalAlignment = narrow ? Avalonia.Layout.HorizontalAlignment.Stretch : Avalonia.Layout.HorizontalAlignment.Right;
        FitBox.Margin = narrow ? new Avalonia.Thickness(0, 8, 0, 12) : new Avalonia.Thickness(12, 0, 0, 0);
        FitRow.Margin = narrow ? new Avalonia.Thickness(0, 12, 0, 0) : new Avalonia.Thickness(0, 6);
        NextText.IsVisible = !narrow;
        // "Set up" only as its icon, the text in the tooltip.
        ConfigureText.IsVisible = !narrow;
        ConfigureButton.Padding = narrow ? new Avalonia.Thickness(0) : new Avalonia.Thickness(16, 0);
        ConfigureButton.Width = narrow ? 44 : double.NaN;
        if (_rows.Count > 0) UpdateGalleryLine();
        NextButton.Padding = narrow ? new Avalonia.Thickness(0) : new Avalonia.Thickness(16, 10);
        NextButton.Width = narrow ? 44 : double.NaN;
        var stack = Bounds.Width < 470;
        Grid.SetColumn(ApiHash, stack ? 0 : 2);
        Grid.SetRow(ApiHash, stack ? 1 : 0);
        Grid.SetColumnSpan(ApiHash, stack ? 3 : 1);
        Grid.SetColumnSpan(ApiId, stack ? 3 : 1);
        ApiHash.Margin = stack ? new Avalonia.Thickness(0, 8, 0, 0) : default;
    }

    // ---- saving ---------------------------------------------------------------------------------------------

    private void ClearErrors()
    {
        foreach (var (box, row, help) in new (Control?, Control, Control?)[]
                 { (ChannelBox, ChannelErrRow, ChannelHelp), (null, SourceErrRow, null), (null, KeysErrRow, KeysHelp) })
        {
            row.IsVisible = false;
            if (help is not null) help.IsVisible = true;
            box?.Classes.Set("error", false);
        }
        FooterErr.IsVisible = false;
        IntervalErrRow.IsVisible = false;
        IntervalHelp.IsVisible = CustomSelected;
        CustomValueFrame.Classes.Set("error", false);
        ApiId.Classes.Set("error", false);
        ApiHash.Classes.Set("error", false);
    }

    private Control? ShowError(SettingsProblem p)
    {
        string N(string? d) => d ?? "";
        switch (p.Error)
        {
            case SettingsError.ChannelInvalid: return ChannelError(T.Get("set.channelInvalid"));
            case SettingsError.ChannelDuplicate: return ChannelError(T.Get("set.channelDup", ("channel", N(p.Detail))));
            case SettingsError.ChannelsTooMany: return ChannelError(T.Get("set.channelsMax", ("n", TwpSettings.MaxChannels)));
            case SettingsError.ChannelsEmpty: return ChannelError(T.Get("set.channelLast"));
            // under the summary, no frame on the list (the mode is right); the focus goes to "Set up", so the
            // next Enter/Space opens what needs fixing.
            case SettingsError.NothingPicked:
                Err(null, SourceErr, SourceErrRow, null, T.Get("set.src.postsEmpty"));
                return ConfigureButton;
            case SettingsError.KeywordsEmpty:
                Err(null, SourceErr, SourceErrRow, null, T.Get("set.src.wordNone"));
                return ConfigureButton;
            case SettingsError.KeywordsTooMany:
                Err(null, SourceErr, SourceErrRow, null, T.Get("set.src.wordTooMany", ("n", N(p.Detail))));
                return ConfigureButton;
            case SettingsError.ApiIdInvalid or SettingsError.ApiHashInvalid or SettingsError.ApiKeysIncomplete:
                More.IsExpanded = true;
                // Only the field with the problem turns red (incomplete: the empty one).
                var idBad = p.Error == SettingsError.ApiIdInvalid || (p.Error == SettingsError.ApiKeysIncomplete && string.IsNullOrWhiteSpace(ApiId.Text));
                var hashBad = p.Error == SettingsError.ApiHashInvalid || (p.Error == SettingsError.ApiKeysIncomplete && string.IsNullOrWhiteSpace(ApiHash.Text));
                if (idBad) ApiId.Classes.Set("error", true);
                if (hashBad) ApiHash.Classes.Set("error", true);
                Err(null, KeysErr, KeysErrRow, KeysHelp, T.Get("set.keysErr"));
                return idBad ? ApiId : ApiHash;
            default: // SaveFailed; ranges are enforced by the controls
                FooterErr.Text = T.Get("set.saveFailed");
                FooterErr.IsVisible = true;
                return null;
        }
    }

    /// <summary>The error replaces the help line under the field (icon circle-alert 16).</summary>
    private string? _channelErrFor; // the "add" field text the shown error is about

    private Control? ChannelError(string text)
    {
        _channelErrFor = ChannelBox.Text ?? "";
        return Err(ChannelBox, ChannelErr, ChannelErrRow, ChannelHelp, text);
    }

    private static Control? Err(Control? box, TextBlock err, Control row, Control? help, string text)
    {
        err.Text = text;
        row.IsVisible = true;
        if (help is not null) help.IsVisible = false;
        if (box is not null)
        {
            box.Classes.Set("error", true);
            Avalonia.Automation.AutomationProperties.SetHelpText(box, text);
        }
        return box;
    }

    private void SetSaving(bool saving)
    {
        _saving = saving;
        SaveSpinner.IsVisible = saving;
        SaveText.Text = T.Get(saving ? "set.saving" : "set.save");
        SaveButton.IsEnabled = !saving; // Cancel stays enabled: it stops the check
    }

    /// <summary>The settings as the view shows them now (the "Save" candidate, the phone's "Back" compares it).</summary>
    private TwpSettings Draft() =>
        new()
        {
            Channel = _rows.Count > 0 ? _rows[0].Name : _initial.Channel,
            Channels = [.. _rows.Select(r => r.Name)],
            Mode = SelectedMode(),
            LatestCount = _count,
            Keywords = _words,
            LatestOrientation = _latestOrient,
            KeywordOrientation = _wordOrient,
            AutoUpdate = AutoUpdate.IsChecked != false,
            NotifyNew = _initial.NotifyNew,
            NotifyUpdates = _initial.NotifyUpdates,
            IntervalMinutes = SelectedInterval() ?? _initial.IntervalMinutes,
            CacheLimitGb = (int)(CacheGb.Value ?? _initial.CacheLimitGb),
            Language = SelectedLanguage(),
            Fit = _phone ? SelectedFitP() : FitBox.SelectedIndex is var f and >= 0 and < 6 ? FitOrder[f] : _initial.Fit,
            Target = _phone ? SelectedTarget() : _initial.Target,
            SyncNetwork = _phone ? SelectedNetwork() : _initial.SyncNetwork,
            SyncHours = _phone ? SelectedSyncHours() : _initial.SyncHours,
            Theme = _phone ? SelectedTheme() : _initial.Theme,
            // The general page keeps the channels' own sources (the source pages write one for all).
            Sources = _phone && _phonePage == PhoneSettingsPage.General ? _initial.Sources : null,
        };

    private async Task SaveAsync()
    {
        if (_saving) return;
        ClearErrors();
        // A name left in the "add" field counts as "Add": a bad one is an error under the field, a good one is a new row.
        var addError = TakePendingChannel();
        var settings = Draft();
        var keys = _app.Host.OwnKeysEnabled ? new CustomApiKeys(ApiId.Text?.Trim() ?? "", ApiHash.Text?.Trim() ?? "") : _initialKeys;

        // 1) Local checks: every problem under its field; focus the first one; nothing is applied.
        var (valid, problems) = SettingsValidator.Validate(settings, hasPicked: _app.Engine.HasPickedIn(settings.AllChannels));
        var all = problems.Concat(SettingsValidator.ValidateApiKeys(keys)).ToList();
        var intervalError = CustomIntervalError();
        if (all.Count > 0 || intervalError is not null || addError is not null)
        {
            Control? first = null;
            foreach (var p in all.Where(p => !(p.Error == SettingsError.IntervalInvalid && intervalError is not null)))
            {
                var c = ShowError(p); // every problem under its field
                first ??= c;
            }
            if (addError is not null)
            {
                var c = ChannelError(addError); // always shown, not only when first
                first ??= c;
            }
            if (intervalError is not null)
            {
                var c = Err(CustomValueFrame, IntervalErr, IntervalErrRow, IntervalHelp, intervalError);
                if (first is null) { first = c; Dispatcher.UIThread.Post(() => IntervalErrRow.BringIntoView(), DispatcherPriority.Background); }
            }
            first?.Focus();
            first?.BringIntoView();
            return;
        }

        SetSaving(true);
        using var cts = new CancellationTokenSource();
        _saveCts = cts;
        try
        {
            // 2) New channels not checked yet are checked now (when signed in and online, ≤ 15 s in all). A new channel
            //    that is not found or restricts saving blocks saving; one that broke after it was saved does not.
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                foreach (var row in _rows.Where(r => r.IsNew && r.State is RowState.Unchecked or RowState.Checking).ToList())
                {
                    SetRowState(row, RowState.Checking);
                    var check = await _app.Engine.CheckChannelAsync(row.Name, timeout.Token);
                    if (cts.IsCancellationRequested) { SetRowState(row, RowState.Unchecked); return; } // cancelled: nothing saved
                    SetRowState(row, StateOf(check));
                }
            }
            var broken = _rows.FirstOrDefault(r => r.IsNew && r.State is RowState.NotFound or RowState.Protected);
            if (broken is not null)
            {
                foreach (var r in _rows) r.Stripe.IsVisible = r.IsNew && r.State is RowState.NotFound or RowState.Protected;
                FooterErr.Text = T.Get("set.channelsFix");
                FooterErr.IsVisible = true;
                broken.Remove.Focus();
                broken.Remove.BringIntoView();
                return;
            }

            // 4) Apply.
            var applied = _app.Engine.ApplySettings(valid!.Settings);
            if (applied.Count > 0)
            {

                (ShowError(applied[0]) ?? FooterErr).BringIntoView();
                return;
            }
            if (_app.Host.AutoStart.IsSupported)
            {
                try
                {
                    // On: always (re)write — also replaces an entry of a moved/older exe. Off: remove any entry.
                    if (Autostart.IsChecked == true) _app.Host.AutoStart.SetEnabled(true);
                    else if (_app.Host.AutoStart.IsEnabled) _app.Host.AutoStart.SetEnabled(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    AppLog.Warn($"Autostart not changed ({ex.GetType().Name}).");
                    ShowError(new SettingsProblem(SettingsError.SaveFailed));
                    return; // other settings are applied; the window stays so the user sees the problem
                }
            }

            // 5) Own API keys last (still while the window is open, so a failure can be shown here).
            var keysChanged = keys != _initialKeys;
            if (keysChanged)
            {
                try { _app.Keys.Save(keys); _app.CurrentKeys = keys; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    AppLog.Warn($"API keys not saved ({ex.GetType().Name}).");
                    ShowError(new SettingsProblem(SettingsError.SaveFailed));
                    return;
                }
            }


            var languageChanged = valid.Settings.Language != _initial.Language;
            _saving = false;
            RequestClose();
            if (languageChanged) _app.ApplyLanguage(valid.Settings.Language);
            if (keysChanged) await _app.ApplyApiKeysAsync(keys);
        }
        finally
        {
            _saveCts = null;
            if (_saving) SetSaving(false);
        }
    }

    private Avalonia.Media.IBrush Res(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is Avalonia.Media.IBrush b ? b : Avalonia.Media.Brushes.Transparent;
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// Stage 4 (HANDOFF 11, П4): one channel's page — what to take from it (Latest N with an orientation, the ticked images,
/// or words with an orientation) on top, the channel's own gallery under it, Save in the footer.
/// </summary>
public sealed class ChannelPageView : UserControl
{
    private readonly AppController _app;
    private readonly string _channel;
    private ChannelRule _saved;
    private readonly List<RadioButton> _modes = [], _latestOrient = [], _wordOrient = [];
    private readonly NumericUpDown _count = new() { Name = "ChannelCount", Minimum = TwpSettings.MinLatestCount, Maximum = TwpSettings.MaxLatestCount, Increment = 10, FormatString = "0", Width = 120, MinHeight = 44 };
    private readonly TextBox _words = new() { Name = "ChannelWords", MinHeight = 44 };
    private readonly TextBlock _countErr = Err(), _wordErr = Err(), _pickedErr = Err();
    private readonly TextBlock _latestHelp, _wordOrientHelp, _pickedLine = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _latest, _picked, _keywords;
    private readonly TextBlock _sub = new() { FontSize = 13, LineHeight = 18, Margin = new Thickness(16, 0, 16, 8) };
    private readonly Button _save = new() { Name = "ChannelSave", Classes = { "primary" }, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Border _footer;
    private bool _saving;
    private readonly StackPanel _takenRow;
    private readonly LineIcon _takenIcon;
    private readonly Control _albumRow;
    private readonly Button _albumChip;
    private readonly TextBlock _albumPost = new() { FontSize = 12, LineHeight = 16, VerticalAlignment = VerticalAlignment.Center };

    private void UpdateAlbumRow()
    {
        if (_footer is null) return; // still in the constructor (Albums = true)
        var album = Gallery.OpenAlbumImages;
        // 22b: the open album is a page of its own — no settings, no Save, no "⋮"; "Back" closes it.
        _settings.IsVisible = _footer.IsVisible = album is null;
        _viewRow.IsVisible = album is null;
        if (album is not null) _takenRow.IsVisible = false; else UpdateMarks();
        if (Gallery.PhoneActions is { } more) more.IsVisible = album is null && Mode == SourceMode.Posts;
        Gallery.SetBottomInset(album is null ? 0 : _inset);
        _albumRow.IsVisible = album is not null && Mode == SourceMode.Posts;
        if (album is null) return;
        _albumPost.Text = T.Get("gal.viewPost", ("post", album[0].MessageId), ("date", album[0].Date.ToLocalTime().ToString("d", T.Culture)));
        var n = album.Count(_app.Engine.IsPicked);
        var chip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children =
        {
            ChipMark(n == album.Count ? 2 : n > 0 ? 1 : 0),
            new TextBlock { Text = T.Get("alb.pickAll"), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Medium },
        } };
        if (n > 0 && n < album.Count)
        {
            var part = new TextBlock { Text = T.Get("alb.partialShort", ("m", n), ("n", album.Count)), FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            part[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            chip.Children.Add(part);
        }
        _albumChip.Content = chip;
    }
    private readonly StackPanel _settings;
    private double _inset;
    private readonly Grid _viewRow;
    private readonly Border _takenBox;

    /// <summary>The marks line; 21e — a WarnSoft banner instead of the grid when no post has the words.</summary>
    private void TakenStyle(bool none)
    {
        if (none) _takenBox[!Border.BackgroundProperty] = this.GetResourceObservable("WarnSoft").ToBinding();
        else { _takenBox.ClearValue(Border.BackgroundProperty); _takenBox.Background = null; }
        _takenBox.CornerRadius = new CornerRadius(none ? 12 : 0);
        _takenBox.Padding = none ? new Thickness(12, 10) : default;
        _takenText.FontSize = none ? 13 : 12;
        _takenText.LineHeight = none ? 18 : 16;
        _takenIcon.VerticalAlignment = none ? VerticalAlignment.Top : VerticalAlignment.Center;
        _viewRow.IsVisible = !Gallery.AlbumOpen; // 21e: the banner comes under "Albums / Each" and the filter
        Gallery.GridHidden = none;
    }
    private readonly TextBlock _takenText = new() { Name = "ChannelTaken", FontSize = 12, LineHeight = 16, VerticalAlignment = VerticalAlignment.Center };
    private CancellationTokenSource? _marks;

    public ChannelPageView(AppController app, string channel)
    {
        _app = app;
        _channel = channel;
        Name = "ChannelPage";
        _saved = app.Engine.Settings.RuleOf(channel);
        _latestHelp = Help();
        _wordOrientHelp = Help();
        Gallery = new GalleryView(app, phone: true, onlyChannel: channel);

        // What to take: three segments, the chosen mode's settings under them.
        var modeGrid = new EvenGrid { Name = "ChannelModes", Columns = 3 };
        foreach (var (mode, key) in new[] { (SourceMode.Latest, "chp.mode.new"), (SourceMode.Posts, "chp.mode.picked"), (SourceMode.Keywords, "chp.mode.word") })
            modeGrid.Children.Add(Seg(_modes, "mode", T.Get(key), mode, _saved.Mode == mode, Refresh));
        Avalonia.Automation.AutomationProperties.SetName(modeGrid, T.Get("set.source"));

        _count.Value = _saved.LatestCount;
        _count.ValueChanged += (_, _) => Refresh();
        _latest = new StackPanel { Spacing = 0, Children =
        {
            Label("set.cfg.count"),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _count, new TextBlock { Text = T.Get("chp.newCount"), VerticalAlignment = VerticalAlignment.Center } } },
            Help(T.Get("set.cfg.countHelp")), new ErrLine(_countErr),
            Label("gal.f.orient", top: 16), Segs("ChannelLatestOrient", _latestOrient, "lo", _saved.LatestOrientation), _latestHelp,
        } };

        var pickedRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Icon("Icon.check", "Accent"), _pickedLine } };
        _picked = new StackPanel { Spacing = 8, Children =
        {
            new TextBlock { Text = T.Get("chp.pickedHelp"), TextWrapping = TextWrapping.Wrap },
            pickedRow,
            new ErrLine(_pickedErr, pickedRow), // 21c: the error in place of the count
        } };

        _words.Text = _saved.Keywords;
        _words.TextChanged += (_, _) => { _wordsTyped = true; Refresh(); };
        _keywords = new StackPanel { Children =
        {
            Label("set.cfg.words"), _words, Help(T.Get("set.src.wordHelp") + " " + T.Get("chp.wordHere")), new ErrLine(_wordErr),
            Label("gal.f.orient", top: 16), Segs("ChannelWordOrient", _wordOrient, "ko", _saved.KeywordOrientation), _wordOrientHelp,
        } };

        var editor = new StackPanel { Margin = new Thickness(16, 8, 16, 0), Spacing = 20, Children =
        {
            new StackPanel { Children = { Label("set.source"), new Border { Classes = { "segs" }, Child = modeGrid } } },
            _latest, _picked, _keywords,
        } };
        var galleryLabel = Label("chp.gallery");
        galleryLabel.Margin = new Thickness(16, 24, 16, 8);
        // Variant B: "Marked what I take: N" over the grid (by the draft, over the whole channel).
        _takenIcon = Icon("Icon.check", "Muted");
        _takenText.TextWrapping = TextWrapping.Wrap;
        var takenGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(_takenText, 1);
        _takenText.Margin = new Thickness(6, 0, 0, 0);
        takenGrid.Children.AddRange([_takenIcon, _takenText]);
        _takenBox = new Border { Child = takenGrid };
        _takenRow = new StackPanel { Margin = new Thickness(16, 4, 16, 6), Children = { _takenBox } };
        // 22b: an open album — "Post N" and the chip "Select all" (all / part "m/n" / none).
        _albumChip = new Button { Name = "AlbumPickAll", MinHeight = 36, Padding = new Thickness(10, 0), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
        _albumChip[!Button.BorderBrushProperty] = this.GetResourceObservable("BorderStrong").ToBinding();
        _albumChip.Click += (_, _) => { if (Gallery.OpenAlbumImages is { } a) { Gallery.ToggleAlbum(a); UpdateAlbumRow(); } };
        _albumPost[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var albumGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 0, 16, 6) };
        Grid.SetColumn(_albumChip, 1);
        albumGrid.Children.AddRange([_albumPost, _albumChip]);
        _albumRow = albumGrid;
        _albumRow.IsVisible = false;
        Gallery.AlbumChanged += UpdateAlbumRow;
        _takenText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        // П5: "Albums / Each" over the grid; albums by default (not kept after leaving the page).
        var view = new EvenGrid { Name = "AlbumModes", Columns = 2 };
        var viewButtons = new List<RadioButton>();
        view.Children.Add(Seg(viewButtons, "albums", T.Get("alb.albums"), true, true, () => Gallery.Albums = true));
        view.Children.Add(Seg(viewButtons, "albums", T.Get("alb.each"), false, false, () => Gallery.Albums = false));
        var viewSegs = new Border { Classes = { "segs" }, Child = view };
        var viewRow = _viewRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto"), Margin = new Thickness(16, 0, 16, 4) };
        viewRow.Children.Add(viewSegs);
        if (Gallery.FilterButton is { } filter)
        {
            Grid.SetColumn(filter, 2);
            viewRow.Children.Add(filter);
        }
        Gallery.Albums = true;
        // The settings are the gallery's first row: they scroll away with the grid (design check).
        _settings = new StackPanel { Children = { _sub, editor, galleryLabel } };
        var head = new StackPanel { Name = "ChannelHead", Margin = new Thickness(0, 8, 0, 0), Children = { _settings, viewRow, _takenRow, _albumRow } };

        _save.Content = T.Get("set.save");
        _save.Click += async (_, _) => await SaveAsync();
        _footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 12), Child = _save };
        _footer[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
        _footer[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();

        var grid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        Grid.SetRow(_footer, 1);
        grid.Children.AddRange([Gallery, _footer]);
        Gallery.Header = head;
        Content = grid;
        this[!BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        _app.Engine.StatusChanged += OnStatus;
        Refresh();
        UpdateCounts();
        PlayerHomeView.RegisterNames(this, modeGrid, _count, _words, _save, view);
    }

    private void OnStatus(Twp.Core.Engine.EngineStatus st) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        UpdateCounts();
        // A sync that ended brought new posts: the marks follow (the draft may take some of them).
        if (st.LastSync != _lastSync) { _lastSync = st.LastSync; if (Mode != SourceMode.Posts) UpdateMarks(); }
    });

    private DateTimeOffset? _lastSync;

    /// <summary>The page is gone: no more updates from the engine.</summary>
    public void Detach()
    {
        _detached = true;
        _app.Engine.StatusChanged -= OnStatus;
        _marks?.Cancel();
        _avatar?.Dispose();
        _avatar = null;
    }

    /// <summary>The channel's own gallery (its "Selected" ticks are saved at once, as in stage 2–3).</summary>
    public GalleryView Gallery { get; }

    /// <summary>П4: the channel's avatar (28) before the title: its photo or its first letter.</summary>
    public Control Avatar()
    {
        var title = _app.Engine.TitleOf(_channel);
        var a = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), ClipToBounds = true };
        a[!Border.BackgroundProperty] = this.GetResourceObservable("AccentSoft").ToBinding();
        var letter = new TextBlock { Text = System.Globalization.StringInfo.GetNextTextElement(string.IsNullOrWhiteSpace(title) ? _channel : title).ToUpperInvariant(),
            FontSize = 13, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        letter[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
        a.Child = letter;
        if (_app.Engine.StoredAvatar(_channel) is { } file)
            _ = Task.Run(() => { using var fs = File.OpenRead(file); return Avalonia.Media.Imaging.Bitmap.DecodeToWidth(fs, 56); }).ContinueWith(t =>
            {
                if (t.Exception is { } ex) { Twp.Core.AppLog.Warn($"Avatar not shown ({ex.InnerException?.GetType().Name})."); return; }
                if (_detached) { t.Result.Dispose(); return; } // the page closed while decoding
                _avatar?.Dispose();
                _avatar = t.Result;
                a.Child = new Image { Source = t.Result, Stretch = Stretch.UniformToFill };
            }, TaskScheduler.FromCurrentSynchronizationContext());
        return a;
    }

    private Avalonia.Media.Imaging.Bitmap? _avatar;
    private bool _detached;

    /// <summary>The page bar's title: the channel's name, else @username.</summary>
    public string Title => Gallery.OpenAlbumImages is { } album ? T.Get("alb.title", ("n", album.Count)) : _app.Engine.TitleOf(_channel) is { Length: > 0 } t ? t : "@" + _channel;

    public void SetBottomInset(double inset)
    {
        _inset = inset;
        _footer.Padding = new Thickness(16, 12, 16, 12 + inset);
        Gallery.SetBottomInset(Gallery.AlbumOpen ? inset : 0);
    }

    /// <summary>Saved (the page closes it itself? no: it stays, П4), or nothing to save.</summary>
    public event Action? Saved;

    // The chosen values, set by the button that became checked (the group's previous one is still checked then).
    private readonly Dictionary<List<RadioButton>, object> _chosen = [];
    private SourceMode Mode => _chosen.TryGetValue(_modes, out var m) ? (SourceMode)m : _saved.Mode;
    private ImageOrientation Chosen(List<RadioButton> group, ImageOrientation fallback) =>
        _chosen.TryGetValue(group, out var o) ? (ImageOrientation)o : fallback;

    /// <summary>The draft of this channel's source.</summary>
    internal ChannelSource Draft() => new()
    {
        Mode = Mode,
        LatestCount = (int)(_count.Value ?? _saved.LatestCount),
        LatestOrientation = Chosen(_latestOrient, _saved.LatestOrientation),
        Keywords = _words.Text ?? "",
        KeywordOrientation = Chosen(_wordOrient, _saved.KeywordOrientation),
    };

    /// <summary>"Back" asks (16h) when the draft differs from what is saved (the ticks are saved already).</summary>
    public bool HasChanges()
    {
        var d = Draft();
        return d.Mode != _saved.Mode || d.LatestCount != _saved.LatestCount || d.LatestOrientation != _saved.LatestOrientation
            || (d.Keywords ?? "") != _saved.Keywords || d.KeywordOrientation != _saved.KeywordOrientation;
    }

    private void Refresh()
    {
        var mode = Mode;
        if (Gallery.PhoneActions is { } more) more.IsVisible = mode == SourceMode.Posts; // "⋮" (select all…) only in "Selected"
        _latest.IsVisible = mode == SourceMode.Latest;
        _picked.IsVisible = mode == SourceMode.Posts;
        _keywords.IsVisible = mode == SourceMode.Keywords;
        _latestHelp.Text = OrientHelp(Chosen(_latestOrient, _saved.LatestOrientation));
        _wordOrientHelp.Text = OrientHelp(Chosen(_wordOrient, _saved.KeywordOrientation));
        _countErr.IsVisible = false;
        _wordErr.IsVisible = false;
        if (_app.Engine.PickedCountIn(_channel) > 0) _pickedErr.IsVisible = false;
        UpdateCounts();
        UpdateMarks();
    }

    /// <summary>
    /// Variant B: in "Latest" and "By word" the gallery marks what the draft would take (the words 300 ms after the last
    /// key); "Selected" shows the ticks. Counted off the UI thread.
    /// </summary>
    private void UpdateMarks()
    {
        _marks?.Cancel();
        if (Mode == SourceMode.Posts)
        {
            _takenRow.IsVisible = false;
            TakenStyle(false);
            if (Gallery.TakenMarks is not null) { Gallery.TakenMarks = null; Gallery.RefreshMarks(); }
            return;
        }
        var cts = _marks = new CancellationTokenSource();
        var draft = Draft();
        // 21i: until the counting is done — a spinner and "I'll mark them once the pictures are loaded".
        _takenRow.IsVisible = !Gallery.AlbumOpen;
        TakenStyle(false);
        _takenIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        _takenText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        _takenIcon.Classes.Set("spin", !Motion.Off);
        _takenIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.loader").ToBinding();
        _takenText.Text = T.Get("chp.takenLoading");
        var delay = Mode == SourceMode.Keywords && _wordsTyped ? MarksDelay : TimeSpan.Zero;
        _wordsTyped = false;
        _ = Task.Run(async () =>
        {
            if (delay > TimeSpan.Zero) await Task.Delay(delay, cts.Token);
            return _app.Engine.WouldTake(_channel, draft);
        }, cts.Token).ContinueWith(t =>
        {
            if (cts.IsCancellationRequested || !t.IsCompletedSuccessfully) return;
            var taken = t.Result;
            Taken = taken;
            _takenRow.IsVisible = !Gallery.AlbumOpen;
            _takenIcon.Classes.Set("spin", false);
            // 21e: "By word" with nothing in the channel — a WarnSoft banner instead of a count of 0 and the grid.
            var none = Mode == SourceMode.Keywords && taken.Count == 0;
            TakenStyle(none);
            _takenIcon[!LineIcon.DataProperty] = this.GetResourceObservable(none ? "Icon.warn" : "Icon.check").ToBinding();
            _takenIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(none ? "Warn" : "Muted").ToBinding();
            _takenText[!TextBlock.ForegroundProperty] = this.GetResourceObservable(none ? "Warn" : "Muted").ToBinding();
            _takenText.Text = none ? T.Get("chp.wordEmpty") : T.Get("chp.taken", ("n", taken.Count));
            Gallery.TakenMarks = i => taken.Contains(i.Key);
            Gallery.RefreshMarks();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private bool _wordsTyped;
    internal static TimeSpan MarksDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>What the draft takes now (tests).</summary>
    internal IReadOnlySet<string>? Taken { get; private set; }

    private void UpdateCounts()
    {
        var saved = _app.Engine.CountsByChannel().GetValueOrDefault(_channel);
        _sub.Inlines?.Clear();
        _sub.Inlines ??= [];
        var at = new Avalonia.Controls.Documents.Run("@" + _channel + " · ");
        at[!Avalonia.Controls.Documents.TextElement.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        _sub.Inlines.Add(at);
        _sub.Inlines.Add(new Avalonia.Controls.Documents.Run(T.Get("ch.count", ("n", saved))) { FontWeight = FontWeight.SemiBold });
        var picked = _app.Engine.PickedCountIn(_channel);
        _pickedLine.Text = T.Get("gal.picked", ("n", picked));
        if (picked > 0 && _pickedErr.Text == T.Get("chp.pickedNone")) _pickedErr.IsVisible = false; // the first tick takes the error away
    }

    private static string OrientHelp(ImageOrientation o) => T.Get(o switch
    {
        ImageOrientation.Landscape => "set.cfg.landHelpPhone",
        ImageOrientation.Portrait => "set.cfg.portHelpPhone",
        _ => "set.cfg.allHelp",
    });

    private async Task SaveAsync()
    {
        if (_saving) return;
        _saving = true;
        _save.IsEnabled = false;
        _save.Content = T.Get("set.saving");
        try
        {
            var settings = _app.Engine.Settings.WithSource(_channel, Draft());
            var problems = await Task.Run(() => _app.Engine.ApplySettings(settings));
            var mine = problems.FirstOrDefault(p => p.Channel is null || string.Equals(p.Channel, _channel, StringComparison.OrdinalIgnoreCase));
            Control? show = null; // the error to bring into view (the settings may be scrolled away with the grid)
            switch (mine?.Error)
            {
                case null when problems.Count == 0:
                    _saved = _app.Engine.Settings.RuleOf(_channel); // the page stays: its draft is what is saved now
                    if (_saved.Mode == SourceMode.Keywords) _words.Text = _saved.Keywords; // as saved (normalized words)
                    Saved?.Invoke();
                    break;
                case SettingsError.NothingPicked:
                    _pickedErr.Text = T.Get("chp.pickedNone");
                    _pickedErr.IsVisible = true;
                    show = _pickedErr;
                    break;
                case SettingsError.KeywordsEmpty or SettingsError.KeywordsTooMany:
                    _wordErr.Text = mine.Error == SettingsError.KeywordsEmpty ? T.Get("set.src.wordNone") : T.Get("set.src.wordTooMany", ("n", KeywordMatcher.MaxKeywords));
                    _wordErr.IsVisible = true;
                    show = _words;
                    break;
                case SettingsError.LatestCountOutOfRange:
                    _countErr.Text = T.Get("set.cfg.countErr");
                    _countErr.IsVisible = true;
                    show = _count;
                    break;
                default:
                    _pickedErr.Text = T.Get("set.saveFailed");
                    _pickedErr.IsVisible = true;
                    show = _pickedErr;
                    break;
            }
            if (show is not null)
            {
                // The settings are the gallery's first row: scrolled down, it is not in the tree. Back to the top first,
                // then the error (and the words' field gets the focus) once the row is laid out again.
                Gallery.ScrollToHeader();
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    show.BringIntoView();
                    if (show == _words) _words.Focus();
                }, Avalonia.Threading.DispatcherPriority.Loaded);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Channel settings not saved ({ex.GetType().Name})."); }
        finally
        {
            _saving = false;
            _save.IsEnabled = true;
            _save.Content = T.Get("set.save");
            UpdateCounts();
        }
    }

    // ---- small builders ----

    private RadioButton Seg(List<RadioButton> group, string name, string text, object tag, bool isChecked, Action changed)
    {
        var b = new RadioButton { Classes = { "seg" }, GroupName = $"{name}_{_channel}", Content = text, Tag = tag, IsChecked = isChecked };
        if (group.Count == 0) b.Classes.Add("first");
        if (isChecked) _chosen[group] = tag;
        b.IsCheckedChanged += (_, _) =>
        {
            if (b.IsChecked != true) return;
            // The others by hand too: the settings are a list row, taken out of the tree and put back, and the
            // radio group can lose track of its buttons then (design check: both "Albums" and "Each" filled).
            foreach (var o in group) if (o != b && o.IsChecked == true) o.IsChecked = false;
            _chosen[group] = tag;
            changed();
        };
        group.Add(b);
        return b;
    }

    private Border Segs(string name, List<RadioButton> group, string key, ImageOrientation saved)
    {
        var grid = new EvenGrid { Name = name, Columns = 3 };
        foreach (var (o, text) in new[] { (ImageOrientation.All, "gal.f.all"), (ImageOrientation.Landscape, "gal.f.land"), (ImageOrientation.Portrait, "gal.f.port") })
            grid.Children.Add(Seg(group, key, T.Get(text), o, saved == o, Refresh));
        foreach (var b in group) { b.FontSize = 13; b.FontWeight = FontWeight.Medium; }
        return new Border { Classes = { "segs" }, Child = grid };
    }

    private static TextBlock Label(string key, double top = 0) => new() { Text = T.Get(key), Classes = { "label" }, FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, top, 0, 8) };
    private TextBlock Help(string text = "")
    {
        var t = new TextBlock { Text = text, Classes = { "help" }, TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 16, Margin = new Thickness(0, 6, 0, 0) };
        t[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        return t;
    }
    private static TextBlock Err() => new() { Classes = { "errtext" }, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 6, 0, 0) };

    /// <summary>The chip's box (design check): empty; part — a soft square with the check; all — the accent square, white check.</summary>
    private Control ChipMark(int state)
    {
        var box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center };
        if (state < 2)
        {
            box.BorderThickness = new Thickness(1.5);
            box[!Border.BorderBrushProperty] = this.GetResourceObservable("Accent").ToBinding();
            if (state == 0) return box;
        }
        box[!Border.BackgroundProperty] = this.GetResourceObservable(state == 2 ? "Accent" : "AccentSoft").ToBinding();
        var check = Icon("Icon.check", state == 2 ? "OnAccent" : "Accent");
        check.Size = state == 2 ? 14 : 12;
        check.HorizontalAlignment = HorizontalAlignment.Center;
        box.Child = check;
        return box;
    }

    private LineIcon Icon(string key, string brush)
    {
        var i = new LineIcon { Size = 16, VerticalAlignment = VerticalAlignment.Center };
        i[!LineIcon.DataProperty] = this.GetResourceObservable(key).ToBinding();
        i[!LineIcon.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
        return i;
    }
}

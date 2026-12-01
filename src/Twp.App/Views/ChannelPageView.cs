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
    private readonly NumericUpDown _count = new() { Name = "ChannelCount", Minimum = TwpSettings.MinLatestCount, Maximum = TwpSettings.MaxLatestCount, Increment = 10, FormatString = "0", Width = 140, MinHeight = 44, Classes = { "phone" } };
    private readonly TextBox _words = new() { Name = "ChannelWords", MinHeight = 44 };
    private readonly TextBlock _countErr = Err(), _wordErr = Err(), _pickedErr = Err();
    private readonly TextBlock _latestHelp, _wordOrientHelp, _pickedLine = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _latest, _picked, _keywords;
    // rc.12 (Д9а, Д9б): under the bar — @username (when the channel has a name), "N in the mix · K hidden", "Remove".
    private readonly TextBlock _subAt = new() { Name = "ChannelAt", FontSize = 13, LineHeight = 18, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _sub = new() { Name = "ChannelSub", FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap };
    private readonly Button _delete;
    private readonly TextBlock _delText;
    private readonly LineIcon _delIcon;
    private readonly TextBlock _deleteLast;
    private readonly Control _subBlock;
    // rc.12 (Д9в): "Take from this channel".
    private readonly ToggleSwitch _on = new() { Name = "ChannelOn", OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _offHelp;
    private readonly Control _onRow;
    // rc.12 (Д9г): state 3 "matches are ticked", a channel without captions; the problem banner (27f).
    private readonly Control _wordsFound, _noCaptions;
    private readonly Border _problem = new() { Name = "ChannelProblem", CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10), Margin = new Thickness(16, 0, 16, 12), IsVisible = false };
    private readonly Control _galleryLabel;
    private readonly Panel _filtersHolder = new();

    /// <summary>"Remove" on the page (Д9б): the shell asks and removes.</summary>
    public event Action<string>? DeleteRequested;

    /// <summary>The channel is not found / restricts saving: the page has the numbers, "Remove" and a banner only (27f).</summary>
    internal Twp.Core.Engine.ChannelProblem? Problem => _app.Engine.Status.ChannelProblems.TryGetValue(_channel, out var p) && p != Twp.Core.Engine.ChannelProblem.Failed ? p : null;

    private bool Off => _on.IsChecked == false;
    private readonly StackPanel _takenRow;
    private readonly LineIcon _takenIcon;
    private readonly Control _albumRow;
    private readonly Button _albumChip;
    private readonly TextBlock _albumPost = new() { FontSize = 12, LineHeight = 16, VerticalAlignment = VerticalAlignment.Center };

    private void UpdateAlbumRow()
    {
        if (_settings is null) return; // still in the constructor (Albums = true)
        var album = Gallery.OpenAlbumImages;
        // 22b: the open album is a page of its own — no settings, no Save, no "⋮"; "Back" closes it.
        _settings.IsVisible = album is null;
        _viewRow.IsVisible = album is null;
        if (album is not null) _takenRow.IsVisible = false; else UpdateMarks();
        if (Gallery.PhoneActions is { } more) more.IsVisible = album is null && Mode == SourceMode.Posts;
        _albumRow.IsVisible = album is not null && Mode == SourceMode.Posts;
        if (album is null) return;
        _albumPost.Text = T.Get("gal.viewPost", ("post", album[0].MessageId), ("date", album[0].Date.ToLocalTime().ToString("d", T.Culture)));
        // Hidden pictures are never ticked (as the album's own tick): "all" is all of the others.
        var takeable = album.Where(i => !_app.Engine.IsHidden(i)).ToList();
        var n = takeable.Count(_app.Engine.IsPicked);
        var total = takeable.Count;
        var chip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children =
        {
            ChipMark(total > 0 && n == total ? 2 : n > 0 ? 1 : 0),
            new TextBlock { Text = T.Get("alb.pickAll"), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Medium },
        } };
        if (n > 0 && n < total)
        {
            var part = new TextBlock { Text = T.Get("alb.partialShort", ("m", n), ("n", total)), FontSize = 12, LineHeight = 16, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            part[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            chip.Children.Add(part);
        }
        _albumChip.Content = chip;
        AlbumChipStateForTests = total > 0 && n == total ? 2 : n > 0 ? 1 : 0;
    }

    /// <summary>Tests: the open album's "Select the whole album" — 0 none, 1 part, 2 all.</summary>
    internal int AlbumChipStateForTests { get; private set; }
    private readonly StackPanel _settings;

    // ---- rc.10 (п. 17): hints of this channel's words and tags under the words' field ----

    // Д8и: one row under the field (4 below it, 44 high), scrolled sideways to the page's edges, no bar.
    private readonly StackPanel _hints = new() { Name = "WordHints", Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 0) };
    private ScrollViewer? _hintsScroll;
    private Control _hintsRow => _hintsScroll ??= MakeHintsRow();

    private ScrollViewer MakeHintsRow()
    {
        var sv = new ScrollViewer { Content = _hints, Height = 44, Margin = new Thickness(-16, 4, -16, 0), IsVisible = false,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Avalonia.Automation.AutomationProperties.SetName(sv, T.Get("chp.suggestList"));
        return sv;
    }
    private int _hintsGen;

    /// <summary>The field's last word (after the last comma): what the hints complete.</summary>
    private string LastWord() => (_words.Text ?? "").Split([',', ';', '\n']).LastOrDefault()?.Trim() ?? "";

    /// <summary>
    /// rc.12 (Д9г): the row is there in "By word" with or without the focus — in the field: completing the word typed (Д8и);
    /// without it: the most frequent ones not in the field yet.
    /// </summary>
    private void UpdateHintsSoon()
    {
        if (_detached || Mode != SourceMode.Keywords || Off || Problem is not null) { _hintsGen++; _hintsRow.IsVisible = false; return; }
        var gen = ++_hintsGen;
        var focused = _words.IsFocused;
        var prefix = focused ? LastWord() : "";
        var taken = KeywordMatcher.Parse(_words.Text).ToList();
        _ = Task.Run(async () =>
        {
            await Task.Delay(MarksDelay);
            // The dictionary is read off the UI thread (review rc.12), "no captions" with it.
            return (Hints: _app.Engine.WordHints(_channel, prefix, taken), NoCaptions: _app.Engine.HasNoCaptions(_channel));
        }).ContinueWith(t =>
        {
            if (gen != _hintsGen || _detached || !t.IsCompletedSuccessfully) return;
            if (_noCaptionsKnown != t.Result.NoCaptions) { _noCaptionsKnown = t.Result.NoCaptions; UpdateCounts(); }
            ShowHints(t.Result.Hints, focused);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void ShowHints(IReadOnlyList<Twp.Core.Engine.WordHint> hints, bool focused)
    {
        _hints.Children.Clear();
        var typed = focused ? KeywordMatcher.Tokens(LastWord()).FirstOrDefault() ?? "" : ""; // no bold part without the focus
        foreach (var h in hints)
        {
            // The typed part SemiBold ("#" with it), the rest Regular; 14/20 Text; at most 200 wide.
            var text = new TextBlock { FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 176 };
            text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
            var lead = (h.IsTag ? 1 : 0) + Math.Min(typed.Length, h.Text.Length - (h.IsTag ? 1 : 0));
            text.Inlines = [];
            if (typed.Length > 0) text.Inlines.Add(new Avalonia.Controls.Documents.Run(h.Text[..lead]) { FontWeight = FontWeight.SemiBold });
            text.Inlines.Add(new Avalonia.Controls.Documents.Run(typed.Length > 0 ? h.Text[lead..] : h.Text) { FontWeight = FontWeight.Normal });
            // Д8и: a 44 touch zone, the visible pill 36 in its middle (radius 18, Surface, Border).
            var pill = new Border { Height = 36, MinWidth = 44, MaxWidth = 200, Padding = new Thickness(12, 0), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center, Child = text };
            pill[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
            pill[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var chip = new Button
            {
                Content = pill, Focusable = false, IsTabStop = false, Height = 44, Padding = default, Background = Brushes.Transparent, BorderThickness = default,
                VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
                Classes = { "free-content", "chip" },
            };
            chip.Tag = h.Text;
            Avalonia.Automation.AutomationProperties.SetName(chip, T.Get("chp.suggestAdd", ("word", h.Text)));
            var word = h.Text;
            chip.Click += (_, _) => TakeHint(word);
            _hints.Children.Add(chip);
        }
        _hintsScroll!.Offset = default; // a new list starts at its beginning
        _hintsRow.IsVisible = _hints.Children.Count > 0 && Mode == SourceMode.Keywords && !Off;
    }

    /// <summary>
    /// A hint tapped. In the field: it takes the place of the word being typed, the field keeps the focus (and the
    /// keyboard). Without the focus (Д9г): it is added at the end ("a, b, "), a field with no word in it ("#", commas) is
    /// replaced; the focus does not go to the field and no keyboard opens.
    /// </summary>
    private void TakeHint(string hint)
    {
        var text = _words.Text ?? "";
        if (!_words.IsFocused)
        {
            var kept = KeywordMatcher.Parse(text).Count == 0 ? "" : text.TrimEnd(' ', ',', ';', '\n') + ", ";
            _words.Text = kept + hint + ", ";
            UpdateHintsSoon();
            return;
        }
        var cut = text.LastIndexOfAny([',', ';', '\n']);
        var head = cut < 0 ? "" : text[..(cut + 1)].TrimEnd() + " ";
        _words.Text = head + hint + ", ";
        _words.CaretIndex = _words.Text.Length;
        _words.Focus(); // the field keeps the focus (and the phone its keyboard)
        UpdateHintsSoon();
    }

    /// <summary>The hints now shown (tests).</summary>
    internal IReadOnlyList<string> HintsForTests => _hintsRow.IsVisible ? [.. _hints.Children.OfType<Button>().Select(b => b.Tag as string ?? "")] : [];
    private readonly StackPanel _modeSection;

    /// <summary>
    /// rc.10 (Д8з): the targets of the channel page's tour — "What to take", the ⋮ in "Selected" (else the "Selected"
    /// segment), "Albums / Each" with the filter, the first row of the grid.
    /// </summary>
    internal Control TourTarget(int step) => step switch
    {
        0 => _modeSection,
        1 => TourRound ? Gallery.PhoneActions! : _modes[1],
        2 => _viewRow,
        _ => Gallery.FirstRow ?? (Control)Gallery,
    };

    /// <summary>The second step's hole is the ⋮ (a circle) — only in "Selected", where it is shown.</summary>
    internal bool TourRound => Mode == SourceMode.Posts && Gallery.PhoneActions is { IsVisible: true };
    private readonly LineIcon _pickedIcon = new() { Size = 16, VerticalAlignment = VerticalAlignment.Center };
    private readonly Control _wordsNone;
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
        _viewRow.IsVisible = !Gallery.AlbumOpen && Problem is null; // 21e: the banner comes under "Albums / Each" and the filter
        Gallery.GridHidden = none || Problem is not null;           // 27f: a broken channel has no gallery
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
            modeGrid.Children.Add(Seg(_modes, "mode", T.Get(key), mode, _saved.Mode == mode, () => { Refresh(); ApplySoon(now: true); }));
        Avalonia.Automation.AutomationProperties.SetName(modeGrid, T.Get("set.source"));

        _count.Value = _saved.LatestCount;
        _count.ValueChanged += (_, _) => { Refresh(); ApplySoon(now: false); };
        _count.LostFocus += (_, _) => { if (_applyWaiting) ApplySoon(now: true); };
        _latest = new StackPanel { Spacing = 0, Children =
        {
            Label("set.cfg.count"),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _count, new TextBlock { Text = T.Get("chp.newCount"), VerticalAlignment = VerticalAlignment.Center } } },
            Help(T.Get("set.cfg.countHelp")), new ErrLine(_countErr),
            Label("gal.f.orient", top: 16), Segs("ChannelLatestOrient", _latestOrient, "lo", _saved.LatestOrientation), _latestHelp,
        } };

        var pickedRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        _pickedLine.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_pickedLine, 1);
        pickedRow.Children.AddRange([_pickedIcon, _pickedLine]);
        _pickedLine.TextWrapping = TextWrapping.Wrap;
        _picked = new StackPanel { Spacing = 8, Children =
        {
            new TextBlock { Text = T.Get("chp.pickedHelp"), TextWrapping = TextWrapping.Wrap },
            pickedRow,
            new ErrLine(_pickedErr, pickedRow), // 21c: the error in place of the count
        } };

        // Д8е: an empty field — info 16 + chp.wordNone 13/18 Muted (not an error).
        var noneText = new TextBlock { Text = T.Get("chp.wordNone"), FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 0, 0, 0) };
        noneText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var noneIcon = Icon("Icon.info", "Muted");
        noneIcon.VerticalAlignment = VerticalAlignment.Top;
        var noneGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 8, 0, 0), IsVisible = false };
        Grid.SetColumn(noneText, 1);
        noneGrid.Children.AddRange([noneIcon, noneText]);
        _wordsNone = noneGrid;
        _wordsFound = InfoLine("Icon.check", "Accent", T.Get("chp.wordFound"));   // Д9г state 3
        _noCaptions = InfoLine("Icon.info", "Muted", T.Get("chp.noCaptions"));    // 27m
        _words.Text = _saved.Keywords;
        _words.TextChanged += (_, _) => { _wordsTyped = true; Refresh(); ApplySoon(now: false); UpdateHintsSoon(); };
        _words.GotFocus += (_, _) => UpdateHintsSoon();
        _words.LostFocus += (_, _) => UpdateHintsSoon(); // rc.12 (Д9г): the most frequent ones again
        _words.LostFocus += (_, _) => { if (_applyWaiting) ApplySoon(now: true); };
        _keywords = new StackPanel { Children =
        {
            Label("set.cfg.words"), _words, _hintsRow, Help(T.Get("set.src.wordHelp") + " " + T.Get("chp.wordHere")), new ErrLine(_wordErr), _wordsNone, _wordsFound, _noCaptions,
            Label("gal.f.orient", top: 16), Segs("ChannelWordOrient", _wordOrient, "ko", _saved.KeywordOrientation), _wordOrientHelp,
        } };

        _modeSection = new StackPanel { Children = { Label("set.source"), new Border { Classes = { "segs" }, Child = modeGrid } } };

        // rc.12 (Д9в): "Take from this channel" over "What to take"; off — the help under it, the modes stay visible.
        _on.IsChecked = !_saved.Off;
        Avalonia.Automation.AutomationProperties.SetName(_on, T.Get("chp.on"));
        var onText = new TextBlock { Text = T.Get("chp.on"), FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap };
        _offHelp = new TextBlock { Text = T.Get("chp.offHelp"), FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        _offHelp[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var onCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), Background = Brushes.Transparent, Children = { onText, _offHelp } };
        onCol.Tapped += (_, _) => _on.IsChecked = _on.IsChecked != true; // a tap on the whole row turns it
        var onGrid = new Grid { Name = "ChannelOnRow", ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 56 };
        Grid.SetColumn(_on, 1);
        onGrid.Children.AddRange([onCol, _on]);
        _onRow = onGrid;
        _on.IsCheckedChanged += (_, _) => { Refresh(); ApplySoon(now: true); };

        var editor = new StackPanel { Margin = new Thickness(16, 0, 16, 0), Spacing = 20, Children =
        {
            _onRow,
            _modeSection,
            _latest, _picked, _keywords,
        } };
        var galleryLabel = Label("chp.gallery");
        galleryLabel.Margin = new Thickness(16, 24, 16, 8);
        _galleryLabel = galleryLabel;

        // rc.12 (Д9а, Д9б): the numbers and "Remove" under the bar.
        _subAt[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var delText = _delText = new TextBlock { Text = T.Get("chp.delete"), FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        delText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Danger").ToBinding();
        _delIcon = Icon("Icon.trash", "Danger");
        _delete = new Button { Name = "ChannelDelete", Classes = { "danger-ghost" }, Margin = new Thickness(8, 0, -12, 0), VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _delIcon, delText } } };
        Avalonia.Automation.AutomationProperties.SetName(_delete, T.Get("ch.removeName", ("channel", channel)));
        _delete.Click += (_, _) =>
        {
            // Review rc.12: a change still waiting for its pause is applied now (not lost if "Cancel"); the removal waits
            // for it (ConfirmRemove), so it cannot put the channel back afterwards.
            ApplyPendingOnBack();
            DeleteRequested?.Invoke(_channel);
        };
        var subCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _subAt, _sub } };
        var subGrid = new Grid { Name = "ChannelNumbers", ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 44, Margin = new Thickness(16, 0, 16, 12) };
        Grid.SetColumn(_delete, 1);
        subGrid.Children.AddRange([subCol, _delete]);
        _subBlock = subGrid;
        _deleteLast = new TextBlock { Name = "ChannelDeleteLast", Text = T.Get("chp.deleteLast"), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, -8, 16, 12) };
        _deleteLast[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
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
        Gallery.PicksChanged += UpdateAlbumRow;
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
        _settings = new StackPanel { Children = { _subBlock, _deleteLast, _problem, editor, galleryLabel } };
        var head = new StackPanel { Name = "ChannelHead", Margin = new Thickness(0, 8, 0, 0), Children = { _settings, viewRow, _takenRow, _albumRow } };
        // The filters that are on: under "Albums / Each" and the filter button, over the grid (П4; rc.9 had it on top).
        if (Gallery.FilterRow is { } filters)
        {
            (filters.Parent as Panel)?.Children.Remove(filters);
            _filtersHolder.Children.Add(filters); // a holder of its own: hidden on a broken channel's page (27f)
            head.Children.Insert(head.Children.IndexOf(viewRow) + 1, _filtersHolder);
        }

        // rc.10 (Д8д): no "Save" and no footer — every change applies itself.
        var grid = new Grid();
        grid.Children.Add(Gallery);
        Gallery.Header = head;
        Content = grid;
        this[!BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding();
        _app.Engine.StatusChanged += OnStatus;
        Refresh();
        UpdateCounts();
        ShowProblem();
        PlayerHomeView.RegisterNames(this, modeGrid, _count, _words, view);
    }

    private void OnStatus(Twp.Core.Engine.EngineStatus st) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        UpdateCounts();
        ShowProblem();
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
        if (Problem is not null)
        {
            // 27f: a DangerSoft circle with the alert instead of the photo.
            a[!Border.BackgroundProperty] = this.GetResourceObservable("DangerSoft").ToBinding();
            var alert = Icon("Icon.alert", "Danger");
            alert.HorizontalAlignment = HorizontalAlignment.Center;
            a.Child = alert;
            return a;
        }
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
    public string Title => Gallery.OpenAlbumImages is { } album ? T.Get("alb.title", ("n", album.Count))
        : Problem is null && _app.Engine.TitleOf(_channel) is { Length: > 0 } t ? t : "@" + _channel; // 27f: @username on a broken channel

    public void SetBottomInset(double inset)
    {
        _inset = inset;
        Gallery.SetBottomInset(inset); // no footer: the grid's last row stays above the navigation bar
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
        Off = Off ? true : null,
    };

    /// <summary>The draft differs from what is applied (a field waiting for its pause; tests).</summary>
    public bool HasChanges()
    {
        var d = Draft();
        return d.Mode != _saved.Mode || d.LatestCount != _saved.LatestCount || d.LatestOrientation != _saved.LatestOrientation
            || KeywordMatcher.Parse(d.Keywords) is var w && string.Join(", ", w) != _saved.Keywords || d.KeywordOrientation != _saved.KeywordOrientation
            || (d.Off == true) != _saved.Off;
    }

    private void Refresh()
    {
        var mode = Mode;
        var off = Off;
        // "⋮" (select all…) only in "Selected", and not while the channel is off (its ticks do not change then).
        if (Gallery.PhoneActions is { } more) more.IsVisible = mode == SourceMode.Posts && !off && Problem is null;
        // Д9в: off — the help under the switch; the modes greyed out (the chosen one stays marked), their settings hidden.
        _offHelp.IsVisible = off;
        _modeSection.Opacity = off ? 0.45 : 1;
        _modeSection.IsEnabled = !off;
        _latest.IsVisible = mode == SourceMode.Latest && !off;
        _picked.IsVisible = mode == SourceMode.Posts && !off;
        _keywords.IsVisible = mode == SourceMode.Keywords && !off;
        if (mode == SourceMode.Keywords) UpdateHintsSoon(); else _hintsRow.IsVisible = false;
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
        _wordsFound.IsVisible = false;
        // Д9в (off) and Д9г state 1 ("By word" with no word in the field): plain tiles — no ticks, marks or dimming.
        if (Off || Mode == SourceMode.Keywords && KeywordMatcher.Parse(_words.Text).Count == 0)
        {
            _takenRow.IsVisible = false;
            TakenStyle(false);
            Taken = null;
            if (!Gallery.Plain || Gallery.TakenMarks is null) { Gallery.Plain = true; Gallery.TakenMarks = _ => false; Gallery.RefreshMarks(); }
            return;
        }
        if (Gallery.Plain) Gallery.Plain = false;
        if (Mode == SourceMode.Posts)
        {
            _takenRow.IsVisible = false;
            TakenStyle(false);
            if (Gallery.TakenMarks is not null) { Gallery.TakenMarks = null; Gallery.RefreshMarks(); }
            return;
        }
        var cts = _marks = new CancellationTokenSource();
        var draft = Draft();
        Taken = null; // counting: the pending line waits for the new count (ShowPending)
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
            _takenIcon.Classes.Set("spin", false);
            // 21e: "By word" with nothing in the channel — a WarnSoft banner instead of a count of 0 and the grid.
            // 21e: words that nothing has (an empty field is the info line, not this banner).
            var none = Mode == SourceMode.Keywords && taken.Count == 0 && KeywordMatcher.Parse(_words.Text).Count > 0;
            TakenStyle(none);
            _takenIcon[!LineIcon.DataProperty] = this.GetResourceObservable(none ? "Icon.warn" : "Icon.check").ToBinding();
            _takenIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(none ? "Warn" : "Muted").ToBinding();
            _takenText[!TextBlock.ForegroundProperty] = this.GetResourceObservable(none ? "Warn" : "Muted").ToBinding();
            _takenNone = none;
            if (none) _takenText.Text = T.Get("chp.wordEmpty");
            ShowPending();
            _wordsFound.IsVisible = Mode == SourceMode.Keywords && taken.Count > 0 && !_noCaptions.IsVisible; // Д9г state 3
            Gallery.TakenMarks = i => taken.Contains(i.Key);
            Gallery.RefreshMarks();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private bool _wordsTyped;
    private bool _takenNone;

    /// <summary>
    /// Д9а: the count is said once, under the bar; over the grid only "taking M, K not downloaded yet" when M > N — again
    /// whenever the number in the mix changes (QA 27c: it stayed at "K = M" from before the pictures came).
    /// </summary>
    private void ShowPending()
    {
        if (Taken is not { } taken || Mode == SourceMode.Posts || Off || Problem is not null) return;
        var inMix = _app.Engine.CountsByChannel().GetValueOrDefault(_channel);
        var pending = !_takenNone && taken.Count > inMix;
        if (pending)
        {
            _takenIcon[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.download").ToBinding();
            _takenText.Text = T.Get("chp.takenPending", ("m", taken.Count), ("n", taken.Count - inMix));
        }
        _takenRow.IsVisible = !Gallery.AlbumOpen && (_takenNone || pending);
    }
    internal static TimeSpan MarksDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>What the draft takes now (tests).</summary>
    internal IReadOnlySet<string>? Taken { get; private set; }

    private void UpdateCounts()
    {
        var saved = _app.Engine.CountsByChannel().GetValueOrDefault(_channel);
        // Д9а: "@username" (only when the bar shows the channel's name), then "N in the mix · K hidden".
        _subAt.Text = "@" + _channel;
        _subAt.IsVisible = Problem is null && _app.Engine.TitleOf(_channel) is { Length: > 0 };
        _sub.Inlines?.Clear();
        _sub.Inlines ??= [];
        _sub.Inlines.Add(new Avalonia.Controls.Documents.Run(T.Get("ch.count", ("n", saved))) { FontWeight = FontWeight.SemiBold });
        var hidden = _app.Engine.HiddenCountIn(_channel);
        if (hidden > 0 && Problem is null)
        {
            var h = new Avalonia.Controls.Documents.Run(" · " + T.Get("chp.hiddenCount", ("n", hidden))) { FontWeight = FontWeight.Normal };
            h[!Avalonia.Controls.Documents.TextElement.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            _sub.Inlines.Add(h);
        }
        // Д9б: the only channel cannot go — "Remove" disabled, the reason under the numbers.
        var only = _app.Engine.Settings.AllChannels.Count <= 1;
        _delete.IsEnabled = !only;
        _delete.Focusable = !only;
        _delete.Opacity = only ? 0.55 : 1;
        // 27e: off — Muted (not a pale red that looks tappable).
        _delText[!TextBlock.ForegroundProperty] = this.GetResourceObservable(only ? "Muted" : "Danger").ToBinding();
        _delIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(only ? "Muted" : "Danger").ToBinding();
        _deleteLast.IsVisible = only;

        var picked = _app.Engine.PickedCountIn(_channel);
        // rc.10 (Д8е): 0 ticks is allowed — an info line (the channel gives nothing). Д9а: "Selected: N" is gone (the
        // number is under the bar); only "M selected, K not downloaded yet" when some are not downloaded.
        var pending = picked > saved;
        _pickedLine.Text = picked == 0 ? T.Get("chp.pickedZero") : pending ? T.Get("chp.pickedPending", ("m", picked), ("n", picked - saved)) : "";
        ((Control)_pickedLine.Parent!).IsVisible = picked == 0 || pending;
        _pickedLine.FontWeight = FontWeight.Normal;
        _pickedLine.FontSize = 13;
        _pickedLine[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        _pickedIcon[!LineIcon.DataProperty] = this.GetResourceObservable(picked == 0 ? "Icon.info" : "Icon.download").ToBinding();
        _pickedIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        // Д9г: a channel without captions says so (instead of the state's line); state 1 — no word in the field.
        var keywords = Mode == SourceMode.Keywords;
        _noCaptions.IsVisible = keywords && _noCaptionsKnown;
        _wordsNone.IsVisible = keywords && !_noCaptions.IsVisible && KeywordMatcher.Parse(_words.Text).Count == 0;
        if (_noCaptions.IsVisible) _wordsFound.IsVisible = false;
        ShowPending();
    }

    /// <summary>27f / 27f2: a channel not found or restricting saving — the numbers, "Remove" and a banner, nothing else.</summary>
    private void ShowProblem()
    {
        var problem = Problem;
        var broken = problem is not null;
        _problem.IsVisible = broken;
        foreach (var c in _settings.Children) if (c != _subBlock && c != _deleteLast && c != _problem) c.IsVisible = !broken;
        _viewRow.IsVisible = !broken && !Gallery.AlbumOpen;
        _filtersHolder.IsVisible = !broken;
        if (broken) { _takenRow.IsVisible = false; Gallery.GridHidden = true; }
        if (Gallery.PhoneActions is { } more && broken) more.IsVisible = false;
        if (!broken) { if (_wasBroken) { Gallery.GridHidden = false; Refresh(); } _wasBroken = false; return; }
        _wasBroken = true;
        var bad = problem == Twp.Core.Engine.ChannelProblem.NotFound;
        var brush = bad ? "Danger" : "Warn";
        _problem[!Border.BackgroundProperty] = this.GetResourceObservable(bad ? "DangerSoft" : "WarnSoft").ToBinding();
        var text = new TextBlock { Text = T.Get(bad ? "chp.notFoundBody" : "chp.protectedBody"), FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 0) };
        text[!TextBlock.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
        var icon = Icon(bad ? "Icon.alert" : "Icon.warn", brush);
        icon.Size = 20;
        icon.VerticalAlignment = VerticalAlignment.Top;
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(text, 1);
        g.Children.AddRange([icon, text]);
        _problem.Child = g;
    }
    private bool _wasBroken;
    private bool _noCaptionsKnown;

    /// <summary>An icon 16 and a Muted 13/18 line under a field (Д8е, Д9г).</summary>
    private Control InfoLine(string icon, string iconBrush, string text)
    {
        var t = new TextBlock { Text = text, FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 0, 0, 0) };
        t[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        var i = Icon(icon, iconBrush);
        i.VerticalAlignment = VerticalAlignment.Top;
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 8, 0, 0), IsVisible = false };
        Grid.SetColumn(t, 1);
        g.Children.AddRange([i, t]);
        return g;
    }

    private static string OrientHelp(ImageOrientation o) => T.Get(o switch
    {
        ImageOrientation.Landscape => "set.cfg.landHelpPhone",
        ImageOrientation.Portrait => "set.cfg.portHelpPhone",
        _ => "set.cfg.allHelp",
    });

    // ---- rc.10 (Д8д): applied as it changes ----------------------------------------------------------------------

    /// <summary>The pause after the last key / ▲▼ before a field is applied (tests shorten it).</summary>
    internal static TimeSpan ApplyDelay { get; set; } = TimeSpan.FromSeconds(1);

    private int _applyGen;
    private bool _applyWaiting, _applying, _applyAgain;

    /// <summary>A tap applies now; a field after the pause of typing (one apply and one sync for a word, not per letter).</summary>
    private void ApplySoon(bool now)
    {
        if (_detached) return;
        var gen = ++_applyGen;
        if (now)
        {
            _applyWaiting = false;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = ApplyNowAsync(), Avalonia.Threading.DispatcherPriority.Background);
            return;
        }
        _applyWaiting = true;
        _ = Task.Delay(ApplyDelay).ContinueWith(_ =>
        {
            if (gen != _applyGen || !_applyWaiting || _detached) return;
            _applyWaiting = false;
            _ = ApplyNowAsync();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Something is waiting to be applied, or being applied (tests).</summary>
    internal bool ApplyPending => _applyWaiting || _applying;

    /// <summary>"Back": a field waiting for its pause is applied now (if it passes); the page goes at once.</summary>
    public void ApplyPendingOnBack()
    {
        if (!_applyWaiting) return;
        _applyGen++;
        _applyWaiting = false;
        _ = ApplyNowAsync();
    }

    /// <summary>
    /// The draft over the settings in effect: a part that does not pass (N out of range, too many words) shows its error at
    /// the field and the last good value stays; "Selected" with no tick and "By word" with no words are fine (0).
    /// </summary>
    internal async Task ApplyNowAsync()
    {
        if (_applying) { _applyAgain = true; return; }
        _applying = true;
        try
        {
            do
            {
                _applyAgain = false;
                var d = Draft();
                var countBad = _count.Value is not { } n || n < TwpSettings.MinLatestCount || n > TwpSettings.MaxLatestCount;
                var wordsBad = KeywordMatcher.CountRaw(d.Keywords) > KeywordMatcher.MaxKeywords;
                _countErr.Text = T.Get("set.cfg.countErr");
                _countErr.IsVisible = countBad && Mode == SourceMode.Latest;
                _wordErr.Text = T.Get("set.src.wordTooMany", ("n", KeywordMatcher.MaxKeywords));
                _wordErr.IsVisible = wordsBad && Mode == SourceMode.Keywords;
                var source = d with
                {
                    LatestCount = countBad ? _saved.LatestCount : d.LatestCount,
                    Keywords = wordsBad ? _saved.Keywords : d.Keywords,
                };
                var now = _app.Engine.Settings;
                var settings = now.WithSource(_channel, source);
                if (settings.RuleOf(_channel) == now.RuleOf(_channel)) continue;
                var problems = await Task.Run(() => _app.Engine.ApplySettings(settings));
                if (problems.Count > 0)
                {
                    AppLog.Warn($"Channel settings not applied ({problems[0].Error}).");
                    _pickedErr.Text = T.Get("set.saveFailed");
                    _pickedErr.IsVisible = Mode == SourceMode.Posts;
                    continue;
                }
                _saved = _app.Engine.Settings.RuleOf(_channel);
                Saved?.Invoke();
            }
            while (_applyAgain && !_detached);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Channel settings not applied ({ex.GetType().Name})."); }
        finally
        {
            _applying = false;
            if (!_detached) UpdateCounts();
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
            grid.Children.Add(Seg(group, key, T.Get(text), o, saved == o, () => { Refresh(); ApplySoon(now: true); }));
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

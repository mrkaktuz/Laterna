using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;

namespace Twp.App;

/// <summary>
/// 0.3.1 (32l–32l4, RC031 1.4): the most frequent words and tags under a "By word" field — pills 26t (a tap adds the word
/// without the keyboard; in the field it completes the word being typed), from the whole index of the channels given
/// (several: counts added up). «Слова ще збираються» while no channel's index has a post, «Немає підписів» when none has
/// a caption.
/// </summary>
internal sealed class WordHintsRow : StackPanel
{
    private readonly AppController _app;
    private readonly TextBox _words;
    private readonly Func<IReadOnlyList<string>> _channels;
    private readonly string _noCaptionsKey;
    private readonly StackPanel _pills = new() { Name = "WordHints", Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 0) };
    private readonly ScrollViewer _scroll;
    private readonly Grid _state = new() { Name = "WordHintsState", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(0, 8, 0, 0), IsVisible = false };
    private readonly LineIcon _stateIcon = new() { Size = 16, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _stateText = new() { FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Classes = { "muted", "may-wrap" }, VerticalAlignment = VerticalAlignment.Center };
    private int _gen;
    private bool _detached;

    /// <param name="noCaptionsKey">rule.noCaptions (a rule) or chp.noCaptions (one channel).</param>
    public WordHintsRow(AppController app, TextBox words, Func<IReadOnlyList<string>> channels, string listName, string noCaptionsKey)
    {
        _app = app;
        _words = words;
        _channels = channels;
        _noCaptionsKey = noCaptionsKey;
        _scroll = new ScrollViewer { Content = _pills, Height = 44, Margin = new Thickness(-16, 4, -16, 0), IsVisible = false,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Avalonia.Automation.AutomationProperties.SetName(_scroll, listName);
        Grid.SetColumn(_stateText, 1);
        _state.Children.AddRange([_stateIcon, _stateText]);
        Children.AddRange([_scroll, _state]);
        words.TextChanged += (_, _) => Update();
        words.GotFocus += (_, _) => Update();
        words.LostFocus += (_, _) => Update();
        AttachedToVisualTree += (_, _) => { _detached = false; Update(); };
        DetachedFromVisualTree += (_, _) => _detached = true;
    }

    /// <summary>The field's last word (after the last comma): what the hints complete.</summary>
    private string LastWord() => (_words.Text ?? "").Split([',', ';', '\n']).LastOrDefault()?.Trim() ?? "";

    /// <summary>Reads the hints off the UI thread (debounced) and shows them.</summary>
    public void Update()
    {
        if (_detached) return;
        var gen = ++_gen;
        var focused = _words.IsFocused;
        var prefix = focused ? LastWord() : "";
        var taken = KeywordMatcher.Parse(_words.Text).ToList();
        var channels = _channels();
        _ = Task.Run(async () =>
        {
            await Task.Delay(150);
            var e = _app.Engine;
            return (Hints: e.WordHints(channels, prefix, taken), Pending: e.WordsPending(channels), NoCaptions: e.HasNoCaptions(channels));
        }).ContinueWith(t =>
        {
            if (gen != _gen || _detached || !t.IsCompletedSuccessfully) return;
            Show(t.Result.Hints, focused, t.Result.Pending, t.Result.NoCaptions);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void Show(IReadOnlyList<Twp.Core.Engine.WordHint> hints, bool focused, bool pending, bool noCaptions)
    {
        _pills.Children.Clear();
        if (pending || (noCaptions && hints.Count == 0))
        {
            _scroll.IsVisible = false;
            _stateIcon[!LineIcon.DataProperty] = this.GetResourceObservable(pending ? "Icon.loader" : "Icon.info").ToBinding();
            _stateIcon[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            _stateIcon.Classes.Set("spin", pending);
            _stateText.Text = T.Get(pending ? "rule.wordsWait" : _noCaptionsKey);
            _state.IsVisible = true;
            return;
        }
        _state.IsVisible = false;
        var typed = focused ? KeywordMatcher.Tokens(LastWord()).FirstOrDefault() ?? "" : "";
        foreach (var h in hints)
        {
            var text = new TextBlock { FontSize = 14, LineHeight = 20, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 176,
                HorizontalAlignment = HorizontalAlignment.Center };
            text[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
            var lead = (h.IsTag ? 1 : 0) + Math.Min(typed.Length, h.Text.Length - (h.IsTag ? 1 : 0));
            text.Inlines = [];
            if (typed.Length > 0) text.Inlines.Add(new Avalonia.Controls.Documents.Run(h.Text[..lead]) { FontWeight = FontWeight.SemiBold });
            text.Inlines.Add(new Avalonia.Controls.Documents.Run(typed.Length > 0 ? h.Text[lead..] : h.Text) { FontWeight = FontWeight.Normal });
            var pill = new Border { Height = 36, MinWidth = 44, MaxWidth = 200, Padding = new Thickness(12, 0), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center, Child = text };
            pill[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding();
            pill[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
            var chip = new Button
            {
                Content = pill, Focusable = false, IsTabStop = false, Height = 44, Padding = default, Background = Brushes.Transparent, BorderThickness = default,
                VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
                Classes = { "free-content", "chip" }, Tag = h.Text,
            };
            Avalonia.Automation.AutomationProperties.SetName(chip, T.Get("chp.suggestAdd", ("word", h.Text)));
            var word = h.Text;
            chip.Click += (_, _) => Take(word);
            _pills.Children.Add(chip);
        }
        _scroll.Offset = default;
        _scroll.IsVisible = _pills.Children.Count > 0;
    }

    /// <summary>In the field: the hint takes the place of the word being typed (the keyboard stays). Without the focus: added at the end, no keyboard.</summary>
    private void Take(string hint)
    {
        var text = _words.Text ?? "";
        if (!_words.IsFocused)
        {
            var kept = KeywordMatcher.Parse(text).Count == 0 ? "" : text.TrimEnd(' ', ',', ';', '\n') + ", ";
            _words.Text = kept + hint + ", ";
            return;
        }
        var cut = text.LastIndexOfAny([',', ';', '\n']);
        var head = cut < 0 ? "" : text[..(cut + 1)].TrimEnd() + " ";
        _words.Text = head + hint + ", ";
        _words.CaretIndex = _words.Text.Length;
        _words.Focus();
    }

    /// <summary>The hints shown now (tests).</summary>
    internal IReadOnlyList<string> ShownForTests => _scroll.IsVisible ? [.. _pills.Children.OfType<Button>().Select(b => b.Tag as string ?? "")] : [];

    /// <summary>The state line shown now (tests): wait / no captions text, or null.</summary>
    internal string? StateForTests => _state.IsVisible ? _stateText.Text : null;
}

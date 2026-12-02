using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.Core;

namespace Twp.App.Views;

/// <summary>
/// The gallery on the phone (stage 3, I4; HANDOFF 9, П. 5, 17a–17l): the same engine, states and texts as on Windows,
/// laid out for touch — the filter and "⋮" buttons in the page bar, a row saying which filters are on, square tiles in
/// three columns, a long press to select, filters in a bottom sheet, the view full screen with swipes.
/// </summary>
public partial class GalleryView
{
    internal const double PhoneGap = 4;
    internal const int PhoneColumns = 3;
    /// <summary>A horizontal swipe in the view this long turns the image (and longer than it is high).</summary>
    private const double SwipeMin = 48;
    /// <summary>A swipe down on the sheet's handle this long closes it.</summary>
    private const double SheetCloseSwipe = 32;

    /// <summary>A bottom sheet over the page (the phone's modal layer): the filters (17c).</summary>
    internal event Action<Control>? ModalRequested;
    internal event Action? ModalClosed;
    /// <summary>The view opened or closed: the page bar hides and turns dark (17h).</summary>
    internal event Action? BarChanged;

    /// <summary>The filter and "⋮" buttons for the page bar (17a).</summary>
    internal Control? PhoneActions { get; private set; }

    private Button? _filterButton;

    /// <summary>The filter button (a channel's page puts it next to "Albums / Each").</summary>
    internal Button? FilterButton => _filterButton;

    /// <summary>The line of the filters that are on, with "Reset" (a channel's page puts it under "Albums / Each").</summary>
    internal Border? FilterRow => _filterRow;
    private Ellipse? _filterDot;
    private Button? _moreButton;
    private Border? _filterRow;
    private TextBlock? _filterRowText;
    private LineIcon? _viewHiddenIcon;
    private Control? _sheet;
    private Point? _swipeStart;
    private Flyout? _menu;
    private StackPanel? _viewBottom;

    /// <summary>The navigation bar's room at the bottom (18a): under the footer and under the view's select button.</summary>
    internal void SetBottomInset(double inset)
    {
        Footer.Padding = new Thickness(16, 12, 16, 12 + inset);
        if (_viewBottom is not null) _viewBottom.Margin = new Thickness(16, 8, 16, 16 + inset);
        // A channel's page has no footer (rc.10): the grid itself stops above the navigation bar.
        if (_onlyChannel is not null) Rows.Margin = new Thickness(0, 0, 0, inset);
    }

    private void InitPhone()
    {
        FilterPanel.IsVisible = false;
        Rows.Padding = new Thickness(16, 12, 16, 8);
        TabBar[!Border.BackgroundProperty] = this.GetResourceObservable("Bg").ToBinding(); // 17a: the tabs on the page's background
        ScrollViewer.SetVerticalScrollBarVisibility(Rows, Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden); // scrolls, no bar (Н3)

        // 17d: which filters are on, with "Reset" — only while one is on.
        _filterRowText = new TextBlock { FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, Classes = { "may-trim" }, Margin = new Thickness(8, 0) };
        var reset = new Button { Name = "PhoneFilterReset", Classes = { "link" }, Content = T.Get("gal.filterReset"), VerticalAlignment = VerticalAlignment.Center };
        reset.Click += (_, _) => ResetFilters();
        var rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        rowGrid.Children.Add(Bound(new LineIcon { Size = 16, VerticalAlignment = VerticalAlignment.Center }, "Icon.filter", "Muted"));
        Grid.SetColumn(_filterRowText, 1);
        rowGrid.Children.Add(_filterRowText);
        Grid.SetColumn(reset, 2);
        rowGrid.Children.Add(reset);
        _filterRow = new Border { Name = "PhoneFilterRow", Height = 44, Padding = new Thickness(16, 0), BorderThickness = new Thickness(0, 0, 0, 1),
            Child = rowGrid, IsVisible = false };
        _filterRow[!Border.BorderBrushProperty] = this.GetResourceObservable("Border").ToBinding();
        Grid.SetRow(_filterRow, 1);
        Root.Children.Insert(Root.Children.IndexOf(FilterPanel) + 1, _filterRow);

        // The page bar's buttons: filters (an Accent dot while one is on) and the selection menu (17f).
        // Resources by binding: the view is not in the tree yet (and the theme may change while it is open).
        var filterIcon = Bound(new LineIcon { Size = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, "Icon.filter", null);
        _filterDot = new Ellipse { Width = 8, Height = 8, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0), IsVisible = false };
        _filterDot[!Shape.FillProperty] = this.GetResourceObservable("Accent").ToBinding();
        _filterButton = new Button { Name = "PhoneFilters", Classes = { "ghost", "free-content" }, Width = 44, Height = 44, Padding = default,
            Content = new Grid { Width = 44, Height = 44, Children = { filterIcon, _filterDot } } };
        _filterButton.Click += (_, _) => ShowFilterSheet();
        _moreButton = new Button { Name = "PhoneMore", Classes = { "ghost" }, Width = 44, Height = 44, Padding = default,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = Bound(new LineIcon { Size = 24 }, "Icon.dots", null) };
        AutomationProperties.SetName(_moreButton, T.Get("gal.selMenuName"));
        _moreButton.Click += (_, _) =>
        {
            // Д9ґ: 8 from the screen's right edge (the ⋮ button itself sits 4 from it).
            _menu = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight, HorizontalOffset = -4, Content = BuildMenu() };
            _menu.FlyoutPresenterClasses.Add("menu-card"); // App.axaml: Surface, 1 px Border, radius 12, padding 0
            _menu.ShowAt(_moreButton);
        };
        // Stage 4 (П4): a channel's page has the filter next to "Albums / Each" (framed) and "⋮" alone in the bar.
        if (_onlyChannel is not null)
        {
            _filterButton.Classes.Remove("ghost");
            _filterButton.BorderThickness = new Thickness(1);
            _filterButton.CornerRadius = new CornerRadius(10);
            _filterButton[!Button.BorderBrushProperty] = this.GetResourceObservable("BorderStrong").ToBinding();
            _filterButton.Background = Brushes.Transparent;
            PhoneActions = _moreButton;
        }
        else PhoneActions = new StackPanel { Orientation = Orientation.Horizontal, Children = { _filterButton, _moreButton } };

        // The view (17h–17j): back arrow and the post line on top; caption and a full-width select button at the bottom;
        // swipes instead of arrows.
        ViewBackText.IsVisible = false;
        ViewImage.Margin = new Thickness(16, 0);
        ViewTop.Children.Remove(ViewPick);
        Viewer.Children.Remove(ViewCaption);
        ViewCaption.Margin = default;
        ViewCaption.TextAlignment = TextAlignment.Center;
        ViewCaption.Foreground = new SolidColorBrush(Color.Parse("#CFC9BF")); // 17h: the post's caption 13/18
        ViewPick.Height = 48;
        ViewPick.HorizontalAlignment = HorizontalAlignment.Stretch;
        ViewPick.HorizontalContentAlignment = HorizontalAlignment.Center;
        ViewPick.VerticalContentAlignment = VerticalAlignment.Center;
        _viewHiddenIcon = Bound(new LineIcon { Size = 16, Foreground = new SolidColorBrush(Color.Parse("#CFC9BF")),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 6, 0), IsVisible = false }, "Icon.eyeOff", null);
        // 17a: "Selected: N" at the left of the footer, "Done" at the right (no mass-action buttons there).
        Grid.SetColumn(PickedText, 0);
        // A grid, not a horizontal stack: the caption wraps to its 2 lines (design review I4-2).
        var caption = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), HorizontalAlignment = HorizontalAlignment.Center, Children = { _viewHiddenIcon, ViewCaption } };
        Grid.SetColumn(ViewCaption, 1);
        var bottom = _viewBottom = new StackPanel { Name = "ViewBottom", Spacing = 8, Margin = new Thickness(16, 8, 16, 16), Children = { caption, ViewPick } };
        Grid.SetRow(bottom, 2);
        Viewer.Children.Add(bottom);
        ViewStage.PointerPressed += (_, e) => _swipeStart = e.GetPosition(ViewStage);
        ViewStage.PointerReleased += (_, e) =>
        {
            if (_swipeStart is not { } start) return;
            _swipeStart = null;
            var end = e.GetPosition(ViewStage);
            var dx = end.X - start.X;
            if (Math.Abs(dx) < SwipeMin || Math.Abs(dx) < Math.Abs(end.Y - start.Y)) return;
            Step(dx < 0 ? +1 : -1); // to the left: the next one
        };
        UpdatePhoneFilters();
    }

    private LineIcon Bound(LineIcon icon, string geometry, string? brush)
    {
        icon[!LineIcon.DataProperty] = this.GetResourceObservable(geometry).ToBinding();
        if (brush is not null) icon[!LineIcon.ForegroundProperty] = this.GetResourceObservable(brush).ToBinding();
        return icon;
    }

    /// <summary>The view's phone parts for this image: no arrows, the hidden line instead of the caption (17j).</summary>
    private void ShowViewedPhone(ChannelImage image)
    {
        ViewPrev.IsVisible = ViewNext.IsVisible = false;
        var hidden = _app.Engine.IsHidden(image);
        _viewHiddenIcon!.IsVisible = hidden;
        // 17j: the hidden line 12/16 instead of the caption 13/18.
        ViewCaption.FontSize = hidden ? 12 : 13;
        ViewCaption.LineHeight = hidden ? 16 : 18;
        ViewCaption.TextAlignment = hidden ? TextAlignment.Left : TextAlignment.Center;
        if (hidden)
        {
            ViewCaption.Text = T.Get("gal.hiddenPhone");
            ViewCaption.IsVisible = true;
        }
    }

    /// <summary>"Back" on the page: the confirmation, then the view close first; else the page goes.</summary>
    internal bool HandleBack()
    {
        if (ConfirmOverlay.IsVisible) { HideConfirm(); return true; }
        if (Viewer.IsVisible) { CloseViewer(); return true; }
        if (CloseAlbum()) return true; // stage 4: an open album goes back to the grid
        return false;
    }

    /// <summary>The view is open: the page bar is hidden and dark (17h).</summary>
    internal bool PhoneViewerOpen => _phone && Viewer.IsVisible;

    private bool FiltersOn => _filter.IsActive || OnlyPicked.IsChecked == true;

    private void UpdatePhoneFilters()
    {
        if (_filterRow is null || _filterDot is null || _filterButton is null || _filterRowText is null) return;
        var on = FiltersOn;
        _filterDot.IsVisible = on;
        AutomationProperties.SetName(_filterButton, T.Get(on ? "gal.filtersOn" : "gal.filters"));
        var parts = new List<string>();
        if (_filter.Orientation != ImageOrientation.All) parts.Add(T.Get(OrientItems.First(i => i.Value == _filter.Orientation).Key));
        if (_filter.Size != MinSize.Any) parts.Add(T.Get(SizeItems.First(i => i.Value == _filter.Size).Key));
        if (OnlyPicked.IsChecked == true) parts.Add(T.Get("gal.onlyPicked"));
        _filterRowText.Text = string.Join(" · ", parts);
        _filterRow.IsVisible = on && !HasStrip;
    }

    /// <summary>
    /// 0.3.2 (owner's note 0.3.1-dev п. 12): the page shows its filters in its own strip (FilterStrip) — the gallery's
    /// summary row would say the same twice.
    /// </summary>
    internal bool HasStrip { get; init; }

    /// <summary>All filters off (the row's link, the sheet's button and the centre's 10w/10y button).</summary>
    private void ResetFilters() => FilterReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // ---- 17c: the filters as a bottom sheet ------------------------------------------------------------------------

    private void ShowFilterSheet()
    {
        _sheet = BuildFilterSheet();
        ModalRequested?.Invoke(_sheet);
    }

    internal void CloseFilterSheet()
    {
        if (_sheet is null) return;
        _sheet = null;
        ModalClosed?.Invoke();
    }

    /// <summary>The sheet is open (tests).</summary>
    internal bool FilterSheetOpen => _sheet is not null;

    private Control BuildFilterSheet()
    {
        var content = new StackPanel { Spacing = 0 };
        // The handle: a swipe down closes the sheet.
        var grip = new Border { Width = 32, Height = 4, CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        grip[!Border.BackgroundProperty] = this.GetResourceObservable("BorderStrong").ToBinding();
        var handle = new Border { Height = 24, Background = Brushes.Transparent, Name = "SheetHandle", Child = grip };
        Point? down = null;
        handle.PointerPressed += (_, e) => down = e.GetPosition(handle);
        handle.PointerReleased += (_, e) =>
        {
            if (down is { } d && e.GetPosition(handle).Y - d.Y > SheetCloseSwipe) CloseFilterSheet();
            down = null;
        };
        content.Children.Add(handle);
        content.Children.Add(new TextBlock { Text = T.Get("gal.filters"), FontSize = 20, LineHeight = 28, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 12) });

        content.Children.Add(SectionTitle(T.Get("gal.f.orient")));
        foreach (var (value, key, _) in OrientItems)
        {
            var b = Radio("sheetOrient", T.Get(key), null, _filter.Orientation == value);
            b.IsCheckedChanged += (_, _) =>
            {
                if (b.IsChecked != true) return;
                if (_orientButtons.FirstOrDefault(o => (ImageOrientation)o.Tag! == value) is { } o) o.IsChecked = true; // the shared state
            };
            content.Children.Add(b);
        }
        content.Children.Add(SectionTitle(T.Get("gal.size")));
        for (var i = 0; i < SizeItems.Length; i++)
        {
            var index = i;
            var (value, key, px) = SizeItems[i];
            var b = Radio("sheetSize", T.Get(key), px.Length > 0 ? px : null, _filter.Size == value);
            b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true) SizeBox.SelectedIndex = index; };
            content.Children.Add(b);
        }
        content.Children.Add(Line(new Thickness(0, 8)));
        var onlyPicked = new ToggleSwitch { Name = "SheetOnlyPicked", IsChecked = OnlyPicked.IsChecked == true, OnContent = null, OffContent = null,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(onlyPicked, T.Get("gal.onlyPicked"));
        onlyPicked.IsCheckedChanged += (_, _) => OnlyPicked.IsChecked = onlyPicked.IsChecked == true;
        var pickedRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 48 };
        pickedRow.Children.Add(new TextBlock { Text = T.Get("gal.onlyPicked"), VerticalAlignment = VerticalAlignment.Center, Classes = { "may-wrap" }, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(onlyPicked, 1);
        pickedRow.Children.Add(onlyPicked);
        content.Children.Add(pickedRow);

        var resetAll = new Button { Name = "SheetReset", Content = T.Get("gal.filterReset"), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 48 };
        resetAll.Click += (_, _) => { ResetFilters(); CloseFilterSheet(); };
        var done = new Button { Name = "SheetDone", Classes = { "primary" }, Content = T.Get("gal.done"), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 48 };
        done.Click += (_, _) => CloseFilterSheet();
        // Two equal halves with 12 between them (design review I4-5).
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*"), Margin = new Thickness(0, 16, 0, 0), Children = { resetAll, done } };
        Grid.SetColumn(done, 2);
        content.Children.Add(buttons);

        var sheet = new Border
        {
            Name = "FilterSheet",
            Classes = { "sheet" }, // to the bottom edge, its content above the navigation bar (the shell pads it)
            CornerRadius = new CornerRadius(20, 20, 0, 0),
            Padding = new Thickness(16, 0, 16, 16),
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
        };
        sheet[!Border.BackgroundProperty] = this.GetResourceObservable("Surface").ToBinding(); // follows a theme change
        return sheet;
    }

    private Border Line(Thickness margin)
    {
        var line = new Border { Height = 1, Margin = margin };
        line[!Border.BackgroundProperty] = this.GetResourceObservable("Border").ToBinding();
        return line;
    }

    private TextBlock SectionTitle(string text) => new()
    {
        Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 4),
    };

    private RadioButton Radio(string group, string text, string? px, bool isChecked)
    {
        var label = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        label.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        if (px is not null)
        {
            var size = new TextBlock { Text = px, FontSize = 12, LineHeight = 16, VerticalAlignment = VerticalAlignment.Center,
                FontFeatures = FontFeatureCollection.Parse("tnum") };
            size[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
            Grid.SetColumn(size, 1);
            label.Children.Add(size);
        }
        var radio = new RadioButton { GroupName = group, Content = label, IsChecked = isChecked, MinHeight = 44,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        radio[!TemplatedControl.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding(); // Н1: not Fluent's black/white
        return radio;
    }

    // ---- 17f: the "⋮" menu -----------------------------------------------------------------------------------------

    private Control BuildMenu()
    {
        UpdateSelection();
        // rc.12 (Д9ґ): 280 wide (never wider than the window − 32); the note wraps.
        var window = TopLevel.GetTopLevel(this)?.ClientSize.Width ?? 360;
        var list = new StackPanel { Width = Math.Min(280, Math.Max(200, window - 32)), Margin = new Thickness(0, 4) };
        foreach (var (source, key, act) in new (Button, string, Action)[] { (SelAll, "gal.selAll", SelectAll), (SelNone, "gal.selNone", ClearAll), (SelInvert, "gal.selInvert", Invert) })
        {
            // Not "ghost" (a 44 px icon button): a full-width row 48, the text 14/20 Normal (design review I4-1).
            var item = new Button { Classes = { "menu-row" }, Content = T.Get(key), MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(16, 0), IsEnabled = source.IsEnabled, FontWeight = FontWeight.Normal, FontSize = 14,
                Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default,
                Name = "Menu" + key[(key.IndexOf('.') + 1)..] };
            item[!TemplatedControl.ForegroundProperty] = this.GetResourceObservable("Text").ToBinding();
            item.Click += (_, _) => { _menu?.Hide(); act(); };
            list.Children.Add(item);
        }
        list.Children.Add(Line(new Thickness(0, 4)));
        list.Children.Add(new TextBlock { Name = "MenuNote", Text = T.Get("chp.menuNote"), Classes = { "small", "muted", "may-wrap" }, TextWrapping = TextWrapping.Wrap,
            FontSize = 12, LineHeight = 16, Margin = new Thickness(12, 8, 12, 8) });
        return list;
    }

    /// <summary>Closes the open "⋮" menu (tests).</summary>
    internal void CloseMenuForTests() => _menu?.Hide();

    /// <summary>The menu's content as it would open now (tests).</summary>
    internal Control MenuForTests() => BuildMenu();
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.App;

/// <summary>
/// 0.3.0: the "Channels" tab — the list with "N pictures in M mixes", a channel's page with its
/// gallery: a picture's menu (view, Set…, to a mix, save, hide), choosing several and adding them to mixes, deleting the
/// channel with what its mixes lose.
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>The channel page opened last (its index line is updated with the tabs).</summary>
    private ChannelMixPageView? _channelPage;

    private ChannelsView? _channelsView;

    internal ChannelsView? ChannelsTab => _channelsView;
    internal ChannelMixPageView? ChannelMix { get; private set; }

    /// <summary>"Add from channels" of a static mix: the next channel page opens choosing, with this mix ticked in the sheet.</summary>
    private string? _addTarget;

    private PhonePage ChannelsTabPage()
    {
        var view = new ChannelsView(_app, ScreensOrThrow, MixesOrThrow);
        _channelsView = view;
        // 0.4.6: «Канали» has the status line instead of the download banner.
        view.SetDownloadBanner(NewUpdateHint(NavTab.Channels));
        view.ChannelRequested += ShowChannel;
        view.AddRequested += ShowAddChannel;
        return new PhonePage
        {
            Content = view,
            Title = () => T.Get("nav.chans"),
            Actions = Gear(),
            BottomInset = view.SetBottomInset,
            Shown = view.Update,
            Reselected = view.ScrollToTop,
            Closed = () => { view.OnClosed(); if (_channelsView == view) _channelsView = null; },
        };
    }

    /// <summary>"Add from channels" (a static mix's page): the channel's page choosing for that mix.</summary>
    private void AddFromChannels(Mix mix)
    {
        _addTarget = mix.Id;
        Shell.SwitchTab(NavTab.Channels);
        Shell.PopToRoot();
        var channels = _app.Engine.Settings.AllChannels;
        if (channels.Count == 1) ShowChannel(channels[0]);
        else Shell.ShowToast(T.Get("chl.title"));
    }

    private void ShowChannelMix(string channel)
    {
        var screens = ScreensOrThrow;
        var mixes = MixesOrThrow;
        var view = new ChannelMixPageView(_app, screens, mixes, channel, hint: true /* 0.3.5: the tips stay */);
        _channelPage = view; // 0.3.1: its «Індексую…» line follows the engine
        ChannelMix = view;
        var gallery = view.Gallery;
        gallery.ModalRequested += sheet =>
        {
            Shell.ModalBack = () => { gallery.CloseFilterSheet(); return true; };
            Shell.ShowModal(sheet, gallery.CloseFilterSheet);
        };
        gallery.ModalClosed += () => { Shell.ModalBack = null; Shell.CloseModal(); };
        gallery.BarChanged += Shell.RefreshBar;
        gallery.AlbumChanged += Shell.RefreshBar;
        gallery.AlbumChanged += () => view.Strip.ShowViewToggle(!gallery.AlbumOpen);
        gallery.TileTapped += (image, tile) => ShowPictureMenu(view, image, tile);
        gallery.TileOpened += image => ViewInChannel(view, image); // A click on a desktop
        view.SelectionChanged += on =>
        {
            Shell.RefreshBar();
            if (!on) _addTarget = null; // "Add from channels" ends with the choice (added or left)
        };
        view.SelectionMenuRequested += anchor => ShowSelectionMenu(view, anchor);
        view.Strip.ColorsRequested += () => ShowColorSheet(view.Strip.Colors, view.Strip.SetColors);
        view.Strip.OrientationMenuRequested += anchor => ShowOrientationMenu(view.Strip, anchor);
        view.AddRequested += chosen => ShowAddChosen(view, chosen);
        view.DeleteRequested += c =>
        {
            var (n, m) = ChannelsView.InMixes(screens, mixes, c);
            var body = n == 0 ? T.Get("ch.delBody0") : T.Plural("ch.delBodyN", n, ("mixes", T.Plural("ch.mixesGen", m)));
            ConfirmRemove(c, () => { if (ChannelMix == view) Shell.PopToRoot(); }, body);
        };
        // ⋮ of the page: "Select several" (the same as a long press).
        var dots = new Button { Name = "ChannelMenu", Classes = { "ghost" }, Width = 48, Height = 48, Padding = default, Content = MixUi.Icon("Icon.dots", 24, "Text") };
        ((LineIcon)dots.Content).HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(dots, T.Get("sel.start"));
        dots.Click += (_, _) =>
        {
            var items = new StackPanel { Width = 300 };
            items.Children.Add(MenuItem("ChannelSelect", "Icon.check", T.Get("sel.start"), "Text", () => { CloseMenu(); gallery.StartSelecting(null); }));
            // 0.4.2: «Брати стиснені фото» — a switch; a click turns it and closes the menu (the grid follows at once).
            var photosOn = _app.Engine.TakesPhotos(channel);
            var toggle = new ToggleSwitch { IsChecked = photosOn, OnContent = "", OffContent = "", IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            var photoLabel = new TextBlock { Text = T.Get("chp.photos"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            var photoRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
            var shrink = MixUi.Icon("Icon.shrink", 16, "Muted");
            Grid.SetColumn(photoLabel, 1);
            Grid.SetColumn(toggle, 2);
            photoRow.Children.AddRange([shrink, photoLabel, toggle]);
            var help = MixUi.Muted(T.Get("chp.photosHelp"));
            help.Margin = new Thickness(44, 0, 16, 8); // under the switch's row (its explanation, not its label)
            var photos = new Button { Name = "ChannelPhotos", MinHeight = 44, Padding = new Thickness(16, 6, 16, 6), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default,
                Content = photoRow };
            Avalonia.Automation.AutomationProperties.SetName(photos, T.Get("chp.photos"));
            Avalonia.Automation.AutomationProperties.SetHelpText(photos, T.Get("chp.photosHelp"));
            photos.Click += (_, _) => { CloseMenu(); _app.Engine.ChoosePhotos(channel, !photosOn); view.Update(); };
            items.Children.Add(photos);
            items.Children.Add(help);
            var delete = MenuItem("ChannelDeleteItem", "Icon.trash", T.Get("ch.removeName", ("channel", channel)), "Danger", () => { CloseMenu(); view.RequestDelete(); });
            delete.IsEnabled = view.CanDelete;
            items.Children.Add(delete);
            if (!view.CanDelete)
            {
                var why = MixUi.Muted(T.Get("chp.deleteLast"));
                why.Margin = new Thickness(16, 0, 16, 12);
                items.Children.Add(why);
            }
            ShowMenu(dots, items, 300, highlight: false, "ChannelMenuCard");
            MixMenuForTests = items;
        };
        bool AlbumInHeader() => !_app.Host.WindowLayout || !Shell.SplitShown;
        view.AlbumInHeader = AlbumInHeader;
        var opened = false;
        PhonePage? page = null;
        page = new PhonePage
        {
            Detail = true, // beside its list on a wide window
            Key = "channel:" + channel,
            Content = view,
            // 0.4.1: an open album names the header in a narrow window and on the phone (its «←» closes it).
            Title = () => gallery.OpenAlbumImages is { Count: > 0 } album && AlbumInHeader() ? T.Get("alb.title", ("n", album.Count))
                : _app.Engine.TitleOf(channel) is { Length: > 0 } t ? t : "@" + channel,
            Actions = dots,
            // While choosing: the page's bar is the choice's own (and the tabs give way to "Add to mix…").
            BarHidden = () => gallery.PhoneViewerOpen || view.Selecting,
            Dark = () => gallery.PhoneViewerOpen,
            Back = () =>
            {
                if (gallery.HandleBack()) return true;
                if (view.Selecting) { gallery.StopSelecting(); return true; }
                return false;
            },
            BottomInset = view.SetBottomInset,
            Shown = () =>
            {
                view.Update();
                if (opened) return;
                opened = true;
                gallery.OnOpened();
                if (_addTarget is not null)
                {
                    gallery.KeepSelecting = true;
                    gallery.StartSelecting(null);
                }
            },
            Closed = () => { view.OnClosed(); gallery.OnClosed(); if (ChannelMix == view) ChannelMix = null; },
        };
        Shell.Push(page);
    }

    private static Button MenuItem(string name, string? icon, string text, string brush, Action click)
    {
        // One line; a long mix's name in «Прибрати з «…»» ends with "…", the whole text in the tooltip.
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-trim" } };
        label[!TextBlock.ForegroundProperty] = label.GetResourceObservable(brush).ToBinding();
        var b = new Button { Name = name, MinHeight = 48, Padding = new Thickness(16, 0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default,
            Content = icon is null ? label : IconAndLabel(icon, brush, label) };
        ToolTip.SetTip(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>The icon and a one-line text that ends with "…" within the menu (a long mix's name in «Прибрати з «…»»).</summary>
    private static Grid IconAndLabel(string icon, string brush, TextBlock label)
    {
        var line = MixUi.Icon(icon, 16, brush);
        line.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        Grid.SetColumn(label, 1);
        grid.Children.AddRange([line, label]);
        return grid;
    }

    /// <summary>a picture's menu by its tile — view, Set…, to a mix, save, hide.</summary>
    private void ShowPictureMenu(ChannelMixPageView view, ChannelImage image, Control tile)
    {
        var items = new StackPanel { Width = 248, Name = "PictureMenu" };
        Avalonia.Automation.AutomationProperties.SetName(items, T.Get("ctx.name"));
        void Add(string name, string icon, string text, string brush, Action click) =>
            items.Children.Add(MenuItem(name, icon, text, brush, () => { CloseMenu(); click(); }));
        // The same view as a mix's: through the channel's pictures as shown (filters included).
        Add("CtxView", "Icon.image", T.Get("ctx.view"), "Text", () => ViewInChannel(view, image));
        Add("CtxSet", "Icon.wallpaper", T.Get("view.set"), "Text", () => ShowPut(image, WallpaperFit.Fill, T.Get("put.fitHelpCh"), null));
        Add("CtxToMix", "Icon.listPlus", T.Get("ctx.toMix"), "Text", () => ShowToMix(image));
        Add("CtxSave", "Icon.imageDown", T.Get(_app.Host.SaveAs is not null ? "win.save" : "view.saveName"), "Text", () => _ = SaveOriginalAsync(image));
        Add("CtxHide", "Icon.eyeOff", T.Get("player.hide"), "Danger", () =>
            ShowConfirm(T.Get("player.hideTitle"), T.Get("hide.body"), T.Get("set.cancel"), T.Get("player.hide"), danger: true, async () =>
            {
                if (!await _app.Engine.HideAsync(image.Key)) { Shell.ShowToast(T.Get("put.fail")); return; }
                await ScreensOrThrow.PictureHiddenAsync(image.Key);
                AppLog.Info("Picture hidden from a channel's page.");
                view.Gallery.RefreshMarks();
            }));
        ShowMenu(tile, items, 248, highlight: true, "PictureMenuCard");
        PictureMenuForTests = items;
    }

    internal StackPanel? PictureMenuForTests { get; private set; }

    /// <summary>The view of a channel's pictures as shown (filters included), from this one (the menu's «Переглянути», a click on Windows).</summary>
    private void ViewInChannel(ChannelMixPageView view, ChannelImage image)
    {
        var shown = view.Gallery.ShownImages;
        var at = shown.ToList().FindIndex(i => i.Key == image.Key);
        ShowMixViewer(null, at >= 0 ? shown : [image], Math.Max(0, at), _app.Engine.TitleOf(view.Channel) is { Length: > 0 } t ? t : "@" + view.Channel);
    }

    /// <summary>31t12: all / none / invert while choosing, with the note under them.</summary>
    private void ShowSelectionMenu(ChannelMixPageView view, Control anchor)
    {
        var items = new StackPanel { Width = 288 };
        // No icons: these are actions, not states (a check would read as "already on").
        void Add(string name, string key, Action click) => items.Children.Add(MenuItem(name, null, T.Get(key), "Text", () => { CloseMenu(); click(); }));
        Add("SelAll", "gal.selAll", () => view.Gallery.SelectAllForPhone());
        Add("SelNone", "gal.selNone", () => view.Gallery.ClearAllForPhone());
        Add("SelInvert", "gal.selInvert", () => view.Gallery.InvertForPhone());
        var line = new Border { Height = 1 };
        line[!Border.BackgroundProperty] = line.GetResourceObservable("Border").ToBinding();
        var note = MixUi.Muted(T.Get("sel.menuNote"));
        note.Margin = new Thickness(16, 8, 16, 12);
        items.Children.AddRange([line, note]);
        ShowMenu(anchor, items, 288, highlight: false, "SelectionMenuCard");
        MixMenuForTests = items;
    }

    /// <summary>where to add the chosen ones (several mixes at once); then a toast with "Undo".</summary>
    private void ShowAddChosen(ChannelMixPageView view, IReadOnlyList<ChannelImage> chosen)
    {
        var mixes = MixesOrThrow;
        var screens = ScreensOrThrow;
        var ticked = new HashSet<string>(StringComparer.Ordinal);
        if (_addTarget is { } target && mixes.Find(target) is not null) ticked.Add(target);
        var rows = new StackPanel { Name = "AddChosenRows" };
        var add = new Button { Name = "AddChosenGo", Content = T.Get("sel.add"), Classes = { "primary" } };
        void Refresh() => add.IsEnabled = ticked.Count > 0;
        foreach (var mix in mixes.All)
        {
            var pictures = screens.PicturesOf(mix);
            var keys = pictures.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
            var already = chosen.Count(i => keys.Contains(i.Key));
            var sub = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4 };
            var subText = MixUi.Muted((pictures.Count > 0 ? T.Plural("mix.count", pictures.Count) : T.Get("mix.empty")) + (already > 0 ? " · " + T.Get("sel.alreadyN", ("n", already)) : ""));
            Grid.SetColumn(subText, 1);
            sub.Children.AddRange([MixUi.Icon(mix.Auto ? "Icon.wand" : "Icon.pin", 16, "Muted"), subText]);
            var name = new TextBlock { Text = MixUi.NameOf(mix), FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-trim" } };
            var box = new CheckBox { Name = $"AddTo_{mix.Id}", MinWidth = 44, MinHeight = 44, VerticalAlignment = VerticalAlignment.Center, IsChecked = ticked.Contains(mix.Id) };
            Avalonia.Automation.AutomationProperties.SetName(box, MixUi.NameOf(mix));
            box.IsCheckedChanged += (_, _) => { if (box.IsChecked == true) ticked.Add(mix.Id); else ticked.Remove(mix.Id); Refresh(); };
            var cover = MixUi.Cover(pictures, _app.Engine, 36, 8);
            cover.VerticalAlignment = VerticalAlignment.Center;
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, sub } };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12, MinHeight = 56 };
            Grid.SetColumn(text, 1);
            Grid.SetColumn(box, 2);
            grid.Children.AddRange([cover, text, box]);
            rows.Children.Add(grid);
        }
        var newMix = new Button { Name = "AddChosenNew", MinHeight = 56, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent, BorderThickness = default, Padding = new Thickness(4, 0), IsEnabled = mixes.All.Count(m => m.Kind == MixKind.Custom) < Mix.MaxCustom };
        var newText = new TextBlock { Text = T.Get("toMix.new"), VerticalAlignment = VerticalAlignment.Center };
        newText[!TextBlock.ForegroundProperty] = newText.GetResourceObservable("Accent").ToBinding();
        newMix.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { MixUi.Icon("Icon.plus", 24, "Accent"), newText } };
        newMix.Click += (_, _) => { CloseSheet(); ShowNewMixFor(chosen, view); };
        rows.Children.Add(newMix);
        var cancel = new Button { Name = "AddChosenCancel", Content = T.Get("set.cancel") };
        cancel.Click += (_, _) => CloseSheet();
        Refresh();
        add.Click += (_, _) =>
        {
            CloseSheet();
            AddChosen(view, chosen, [.. ticked]);
        };
        var sheet = Sheet("AddChosenSheet", T.Get("sel.pickT", ("n", chosen.Count)), rows, TwoButtons(cancel, add));
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
    }

    private void AddChosen(ChannelMixPageView view, IReadOnlyList<ChannelImage> chosen, IReadOnlyList<string> mixIds)
    {
        var mixes = MixesOrThrow;
        var screens = ScreensOrThrow;
        var done = new List<(string Id, IReadOnlyList<ChannelImage> Added)>();
        var full = false;
        foreach (var id in mixIds)
        {
            if (mixes.Find(id) is not { } mix) continue;
            var inMix = screens.PicturesOf(mix).Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
            var (error, added, left) = mixes.AddUpTo(id, chosen, i => inMix.Contains(i.Key));
            done.Add((id, added));
            if (error == MixError.ManualFull) { full = true; Shell.ShowToast(T.Get("sel.full", ("name", MixUi.NameOf(mix)), ("n", left))); }
        }
        AppLog.Info($"Pictures added to mixes: {chosen.Count} into {mixIds.Count}.");
        _addTarget = null;
        view.Gallery.StopSelecting();
        if (done.Any(d => mixes.Find(d.Id) is not null) && done.All(d => d.Added.Count == 0) && full) return; // only "did not fit": that toast stays
        var text = done.Count == 1 && mixes.Find(done[0].Id) is { } one ? T.Get("sel.added", ("name", MixUi.NameOf(one))) : T.Get("sel.addedN", ("n", done.Count));
        Shell.ShowToast(text, T.Get("view.undo"), () =>
        {
            foreach (var (id, added) in done) mixes.Unadd(id, added.Select(i => i.Key).ToHashSet(StringComparer.Ordinal));
        });
    }

    /// <summary>"New mix…" from the choice: a new mix made with the chosen ones.</summary>
    private void ShowNewMixFor(IReadOnlyList<ChannelImage> chosen, ChannelMixPageView view)
    {
        ShowNewMix(chosen.Count > 0 ? chosen[0] : null, chosen);
        view.Gallery.StopSelecting();
    }
}

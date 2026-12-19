using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Screens = Twp.Core.Mixes.Screens;

namespace Twp.App;

/// <summary>
/// 0.3.0 (Д + П): the "Mixes" tab — the list, a new mix, the rule, a mix's page, its way of placing,
/// rename and remove, and the view of a mix with "Set…" (and its warnings), "To mix", "Save" and "More".
/// </summary>
internal sealed partial class PhoneUi
{
    private MixesView? _mixesView;

    /// <summary>The views open now (tests).</summary>
    internal MixesView? MixesTab => _mixesView;
    internal MixPageView? MixPage { get; private set; }
    internal RuleView? RulePage { get; private set; }
    internal MixViewer? MixView { get; private set; }

    private PhonePage MixesTabPage()
    {
        var view = new MixesView(_app, ScreensOrThrow, MixesOrThrow);
        _mixesView = view;
        view.SetDownloadBanner(NewStatusLine(NavTab.Mixes)); // 0.4.7: the status line, as on «Канали»
        view.SetDownloadBanner(NewUpdateHint(NavTab.Mixes));
        view.MixRequested += ShowMix;
        view.AddRequested += ShowNewMixChoice; // 0.4.6: «Створити нову» / «Імпортувати»
        return new PhonePage
        {
            Content = view,
            Title = () => T.Get("nav.mixes"),
            Actions = Gear(),
            BottomInset = view.SetBottomInset,
            Shown = view.Update,
            Reselected = view.ScrollToTop,
            Closed = () => { view.OnClosed(); if (_mixesView == view) _mixesView = null; },
        };
    }

    // ---- a mix's page -------------------------------------------------------------------------------------

    internal void ShowMix(string id)
    {
        var mixes = MixesOrThrow;
        if (mixes.Find(id) is not { } mix) return;
        var view = new MixPageView(_app, ScreensOrThrow, mixes, id);
        MixPage = view;
        view.RuleRequested += m => ShowRule(m, null);
        view.FitRequested += ShowFitSheet;
        view.AddFromRequested += AddFromChannels;
        view.Strip.ColorsRequested += () => ShowColorSheet(view.Strip.Colors, view.Strip.SetColors);
        view.Strip.OrientationMenuRequested += anchor => ShowOrientationMenu(view.Strip, anchor);
        view.ViewRequested += (m, pictures, index) => ShowMixViewer(m, pictures, index);
        view.TileMenuRequested += (m, image, tile) => ShowMixTileMenu(view, m, image, tile);
        view.RemoveRequested += (m, image) => RemoveFromMix(m, image, view.UpdateFromEngine);
        Control? actions = null;
        // 0.4.4: ⋮ on every mix — «Поділитись» first (the built-in ones have only it).
        {
            var dots = new Button { Name = "MixMenu", Classes = { "ghost" }, Width = 44, Height = 44, Padding = default, Content = MixUi.Icon("Icon.dots", 24, "Text") };
            ((LineIcon)dots.Content).HorizontalAlignment = HorizontalAlignment.Center;
            Avalonia.Automation.AutomationProperties.SetName(dots, T.Get("mix.menu"));
            dots.Click += (_, _) => ShowMixMenu(dots, id);
            actions = dots;
        }
        PhonePage? page = null;
        page = new PhonePage
        {
            Detail = true, // beside its list on a wide window
            Key = "mix:" + id,
            Content = view,
            Title = () => mixes.Find(id) is { } m ? MixUi.NameOf(m) : "",
            Actions = actions,
            BottomInset = view.SetBottomInset,
            Shown = () => { view.Update(); Shell.RefreshBar(); },
            Closed = () => { view.OnClosed(); if (MixPage == view) MixPage = null; },
        };
        Shell.Push(page);
    }

    private void ShowMixMenu(Control anchor, string id)
    {
        if (MixesOrThrow.Find(id) is not { } mix) return;
        var items = new StackPanel { Width = 240 };
        Button Item(string name, string icon, string text, string brush, Action click)
        {
            var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
            label[!TextBlock.ForegroundProperty] = label.GetResourceObservable(brush).ToBinding();
            var b = new Button { Name = name, MinHeight = 48, Padding = new Thickness(16, 0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { MixUi.Icon(icon, 16, brush), label } } };
            b.Click += (_, _) => { CloseMenu(); click(); };
            return b;
        }
        var share = Item("MixShare", "Icon.share2", T.Get("mix.share"), "Text", () => ShowShare(id));
        if (ScreensOrThrow.PicturesOf(mix).Count == 0) { share.IsEnabled = false; share.Opacity = 0.4; Avalonia.Controls.ToolTip.SetTip(share, T.Get("mix.shareEmpty")); }
        items.Children.Add(share);
        if (mix.Renamable) items.Children.Add(Item("MixRename", "Icon.pencil", T.Get("mix.rename"), "Text", () => ShowRename(id)));
        if (mix.Removable) items.Children.Add(Item("MixDelete", "Icon.trash", T.Get("mix.delete"), "Danger", () => ShowDeleteMix(id)));
        ShowMenu(anchor, items, 240, highlight: false, "MixMenuCard");
        MixMenuForTests = items;
    }

    internal StackPanel? MixMenuForTests { get; private set; }

    // ---- new mix -----------------------------------------------------------------------------------

    /// <summary>0.3.1: the tour's preset of the "New mix" sheet (its name, and "Pick" or "Newest").</summary>
    internal (string Name, bool Pick)? TourNewMix { get; set; }

    /// <summary>
    /// 0.4.6: «Нова добірка» asks what — «Створити нову» (the new mix's sheet) or «Імпортувати» (a shared mix's link or QR).
    /// The tour has no choice: its step opens «Створити» at once.
    /// </summary>
    internal void ShowNewMixChoice()
    {
        if (_tour31 is not null || TourNewMix is not null) { ShowNewMix(null); return; }
        Button Row(string name, string icon, string title, string body, Action go)
        {
            var circle = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Child = MixUi.Icon(icon, 20, "Accent") };
            ((Control)circle.Child!).HorizontalAlignment = HorizontalAlignment.Center;
            circle[!Border.BackgroundProperty] = circle.GetResourceObservable("AccentSoft").ToBinding();
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children =
            {
                new TextBlock { Text = title, FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap, Classes = { "may-wrap" } },
                new TextBlock { Text = body, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Classes = { "muted", "may-wrap" } },
            } };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
            Grid.SetColumn(texts, 1);
            grid.Children.AddRange([circle, texts]);
            var row = new Button { Name = name, Classes = { "row" }, MinHeight = 72, Padding = new Thickness(12, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default, Content = grid };
            row.Click += (_, _) => { Shell.CloseModal(); go(); };
            return row;
        }
        var create = Row("MixCreate", "Icon.plus", T.Get("mix.create"), T.Get("mix.createB"), () => ShowNewMix(null));
        var import = Row("MixImport", "Icon.importIn", T.Get("mix.import"), T.Get(_app.Host.ScanQr is null ? "mix.importBWin" : "mix.importB"), ShowGetMix);
        var cancel = new Button { Name = "MixChoiceCancel", Content = T.Get("set.cancel"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 44 };
        cancel.Click += (_, _) => Shell.CloseModal();
        var sheet = Sheet("MixChoiceSheet", T.Get("mix.add"), new StackPanel { Children = { create, import } }, cancel);
        if (_app.Host.WindowLayout) sheet.MaxWidth = 400;
        Shell.ShowModal(sheet, Shell.CloseModal);
    }

    /// <summary>0.3.1: the tour's check of «Далі» (true: go on); the argument — "Pick" chosen.</summary>
    internal Func<bool, bool>? TourNewMixCheck { get; set; }

    /// <summary>0.3.1: the tour's check of «Створити» on a new mix's rule (false: nothing is made).</summary>
    internal Func<MixRule, bool>? TourRuleCheck { get; set; }

    /// <param name="with">A picture the new mix starts with ("To mix" → "New mix…").</param>
    /// <param name="many">Several chosen on a channel's page ("Add to mix…" → "New mix…").</param>
    internal void ShowNewMix(ChannelImage? with, IReadOnlyList<ChannelImage>? many = null)
    {
        IReadOnlyList<ChannelImage>? start = many ?? (with is null ? null : [with]);
        var mixes = MixesOrThrow;
        var box = new TextBox { Name = "NewMixName", PlaceholderText = T.Get("new.namePh"), MaxLength = 60, MinHeight = 44 };
        var err = new TextBlock { Name = "NewMixError", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        err[!TextBlock.ForegroundProperty] = err.GetResourceObservable("Danger").ToBinding();
        var errRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(0, 6, 0, 0), IsVisible = false };
        Grid.SetColumn(err, 1);
        errRow.Children.AddRange([MixUi.Icon("Icon.alert", 16, "Danger"), err]);
        var auto = new ToggleSwitch { Name = "NewMixAuto", IsChecked = true, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };
        var group = "newmix-" + Guid.NewGuid().ToString("N");
        // 0.3.1: what to take — the newest / by word (a rule, then the rule's page) / pick (static, the "Pick" page).
        var takeNew = new RadioButton { Name = "NewMixRule", GroupName = group, IsChecked = true, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 0, 6) };
        var takeWord = new RadioButton { Name = "NewMixWord", GroupName = group, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 0, 6) };
        var empty = new RadioButton { Name = "NewMixEmpty", GroupName = group, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 0, 6) };
        var byRule = takeNew;
        Control Choice(RadioButton r, string title, string help, Control? extra)
        {
            var helpText = MixUi.Muted(help);
            helpText.Classes.Add("may-wrap");
            var content = new StackPanel { Children = { new TextBlock { Text = title, FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Classes = { "may-wrap" } }, helpText } };
            r.Content = content;
            var inner = new StackPanel { Children = { r } };
            if (extra is not null) inner.Children.Add(extra);
            var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(8, 4, 12, 8), Child = inner };
            card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
            void Paint()
            {
                card.BorderThickness = new Thickness(r.IsChecked == true ? 2 : 1);
                card[!Border.BorderBrushProperty] = card.GetResourceObservable(r.IsChecked == true ? "Accent" : "Border").ToBinding();
            }
            r.IsCheckedChanged += (_, _) => Paint();
            Paint();
            return card;
        }
        var autoRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Margin = new Thickness(0, 12, 0, 0) };
        var autoText = new StackPanel { Children = { new TextBlock { Text = T.Get("new.auto"), FontSize = 13, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap }, MixUi.Muted(T.Get("new.autoHelp")) } };
        Grid.SetColumn(auto, 1);
        autoRow.Children.AddRange([autoText, auto]);
        Avalonia.Automation.AutomationProperties.SetName(auto, T.Get("new.auto"));
        var how = new StackPanel { Spacing = 8, Children =
        {
            new TextBlock { Text = T.Get("rule.take"), FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 16, 0, 0) },
            Choice(takeNew, T.Get("new.takeNew"), T.Get("new.takeNewHelp"), null),
            Choice(takeWord, T.Get("new.takeWord"), T.Get("new.takeWordHelp"), null),
            Choice(empty, T.Get("new.takePick"), T.Get("new.takePickHelp"), null),
            autoRow, // «Оновлювати автоматично» — only for the newest / by word
        } };
        var content = new StackPanel { Children = { new TextBlock { Text = T.Get("new.name"), FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) }, box, errRow, how } };
        var cancel = new Button { Name = "NewMixCancel", Content = T.Get("set.cancel") };
        var go = new Button { Name = "NewMixGo", Classes = { "primary" } };
        string? Error()
        {
            var name = (box.Text ?? "").Trim();
            if (name.Length == 0) return T.Get("new.errEmpty");
            if (name.Length > Mix.MaxName) return T.Get("new.errLong");
            // A built-in mix's name as people see it is taken too (two «Чорно-білі» in the list would mislead).
            if (mixes.All.Any(m => string.Equals(MixUi.NameOf(m).Trim(), name, StringComparison.CurrentCultureIgnoreCase))) return T.Get("new.errDup");
            return null;
        }
        var typed = false;
        void Refresh()
        {
            go.Content = T.Get(empty.IsChecked == true ? "new.pickGo" : "new.next");
            autoRow.IsVisible = empty.IsChecked != true;
            var e = Error();
            err.Text = e;
            errRow.IsVisible = e is not null && typed;
            box.Classes.Set("error", errRow.IsVisible); // the frame Danger also while focused
            go.IsEnabled = e is null;
        }
        box.TextChanged += (_, _) => { typed = true; Refresh(); };
        foreach (var r in new[] { takeNew, takeWord, empty }) r.IsCheckedChanged += (_, _) => Refresh();
        // 0.3.1: the tour fills the name in and picks the way (it can still be changed; the tour checks it on «Далі»).
        if (TourNewMix is { } preset)
        {
            box.Text = preset.Name;
            (preset.Pick ? empty : takeNew).IsChecked = true;
        }
        Refresh();
        cancel.Click += (_, _) => CloseSheet();
        go.Click += (_, _) =>
        {
            if (Error() is not null) return;
            if (TourNewMixCheck?.Invoke(empty.IsChecked == true) == false) return;
            var name = (box.Text ?? "").Trim();
            CloseSheet();
            if (empty.IsChecked != true)
            {
                ShowRule(null, (name, auto.IsChecked == true, start), takeWord.IsChecked == true ? MixTake.Keywords : MixTake.Latest);
                return;
            }
            ShowPick(name, start); // «Вибрати»: pictures ticked in the channels' galleries; «Готово» with none — an empty static mix
        };
        // The buttons are laid out for the longest label «Далі» can become («Вибрати картинки»).
        var label = go.Content;
        go.Content = T.Get("new.pickGo");
        var foot = TwoButtons(cancel, go);
        go.Content = label;
        var sheet = Sheet("NewMixSheet", T.Get("new.title"), content, foot);
        SheetForTests = sheet;
        // 0.3.5: the choices no longer go while the keyboard is open (31k3 hid them — it
        // looked as if the sheet had no settings). The sheet stands above the keyboard; what does not fit scrolls.
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
        // 0.3.2: in the tour the name is filled in — no keyboard over «Що брати».
        if (TourNewMix is null) Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus());
        NewMixNameForTests = box;
    }

    /// <summary>The new mix sheet's name box (tests: focused or not).</summary>
    internal TextBox? NewMixNameForTests { get; private set; }

    // ---- «Вибрати» (0.3.1) ---------------------------------------------------------------------------------

    /// <summary>The "Pick" page open now (tests, the tour).</summary>
    internal PickView? PickPage { get; private set; }

    /// <summary>
    /// A new static mix of pictures ticked in the channels' galleries; «Готово» with none makes an empty one. Leaving
    /// with ticks asks first.
    /// </summary>
    internal void ShowPick(string name, IReadOnlyList<ChannelImage>? start)
    {
        var mixes = MixesOrThrow;
        var view = new PickView(_app, start);
        PickPage = view;
        PhonePage? page = null;
        view.Strip.ColorsRequested += () => ShowColorSheet(view.Strip.Colors, view.Strip.SetColors);
        view.Strip.OrientationMenuRequested += anchor => ShowOrientationMenu(view.Strip, anchor);
        view.DoneRequested += pictures =>
        {
            if (PickDone is { } check && !check(view)) return; // the tour checks before anything is made
            var (error, created) = mixes.Create(name, null, auto: false, pictures);
            if (created is null) { AppLog.Warn($"Mix not created ({error})."); return; }
            AppLog.Info($"Mix created (picked, {pictures.Count}).");
            if (page is not null) Shell.Close(page);
            ShowMix(created.Id);
        };
        page = new PhonePage
        {
            Content = view,
            Title = () => T.Get("rule.title", ("name", name)),
            NoNav = true,
            BottomInset = view.SetBottomInset,
            Back = () =>
            {
                if (view.Gallery?.HandleBack() == true) return true;
                if (!view.Dirty) return false;
                ShowConfirm(T.Get("new.discardT"), T.Get("pick.discardB"), T.Get("new.discardKeep"), T.Get("new.discardOk"), danger: true, () => { if (page is not null) Shell.Close(page); });
                return true;
            },
            Closed = () => { view.OnClosed(); if (PickPage == view) PickPage = null; },
        };
        Shell.Push(page);
    }

    /// <summary>The tour's check of «Готово» on the "Pick" page (false: nothing is made).</summary>
    internal Func<PickView, bool>? PickDone { get; set; }

    // ---- the rule -----------------------------------------------------------------------------------------

    /// <param name="mix">The mix whose rule is edited (changes apply at once); null with <paramref name="creating"/>.</param>
    private void ShowRule(Mix? mix, (string Name, bool Auto, IReadOnlyList<ChannelImage>? With)? creating, MixTake take = MixTake.Latest)
    {
        var mixes = MixesOrThrow;
        // A new rule takes the platform's orientation (a phone portrait, a tablet landscape); a stored rule
        // keeps its own (the class's default stays portrait: what the stored files and Core's own rules were made with).
        var rule = mix?.Rule ?? new MixRule { Take = take, Orientation = Twp.Core.Settings.TwpSettings.PlatformOrientation };
        var view = new RuleView(_app, ScreensOrThrow, rule, creating is not null);
        RulePage = view;
        PhonePage? page = null;
        view.Changed += r => { if (mix is not null) mixes.SetRule(mix.Id, r); };
        view.CreateRequested += r =>
        {
            if (TourRuleCheck?.Invoke(r) == false) return;
            var c = creating!.Value;
            var snapshot = c.Auto ? null : ScreensOrThrow.PicturesOf(new Mix { Auto = true, Rule = r }).Take(Mix.MaxManual).ToList();
            IReadOnlyList<ChannelImage>? pictures = snapshot is null ? c.With : [.. snapshot.Concat(c.With ?? []).DistinctBy(i => i.Key).Take(Mix.MaxManual)];
            var (error, created) = c.Auto ? mixes.Create(c.Name, r, auto: true, pictures) : mixes.Create(c.Name, r, auto: false, pictures);
            if (created is null) { AppLog.Warn($"Mix not created ({error})."); return; }
            AppLog.Info($"Mix created ({(c.Auto ? "automatic" : "snapshot")}).");
            if (page is not null) Shell.Close(page);
            ShowMix(created.Id);
        };
        view.PerChannelRequested += (channel, own) => ShowPerChannel(view, channel, own, rule);
        page = new PhonePage
        {
            Content = view,
            Title = () => T.Get("rule.title", ("name", creating?.Name ?? (mix is null ? "" : MixUi.NameOf(mix)))),
            NoNav = true,
            BottomInset = view.SetBottomInset,
            // A new mix's rule before "Create": "Back" asks (new.discardT).
            Back = () =>
            {
                if (creating is null || !view.Dirty) return false;
                ShowConfirm(T.Get("new.discardT"), T.Get("new.discardB"), T.Get("new.discardKeep"), T.Get("new.discardOk"), danger: true, () => { if (page is not null) Shell.Close(page); });
                return true;
            },
            Closed = () => { if (RulePage == view) RulePage = null; },
        };
        Shell.Push(page);
    }

    /// <summary>The word hints of the "Per channel" sheet open now (tests).</summary>
    internal WordHintsRow? PerHintsForTests { get; private set; }

    /// <summary>What to take from one channel of a rule: as all / the newest N / by word / not this one.</summary>
    private void ShowPerChannel(RuleView view, string channel, ChannelSource? own, MixRule rule)
    {
        var group = "per-" + Guid.NewGuid().ToString("N");
        var same = new RadioButton { Name = "PerSame", GroupName = group, Content = T.Get("rule.perSame"), MinHeight = 44, IsChecked = own is null };
        var newest = new RadioButton { Name = "PerNewest", GroupName = group, Content = T.Get("rule.newest"), MinHeight = 44, IsChecked = own is { Off: not true, Mode: not SourceMode.Keywords } };
        var words = new RadioButton { Name = "PerWords", GroupName = group, Content = T.Get("rule.word"), MinHeight = 44, IsChecked = own is { Off: not true, Mode: SourceMode.Keywords } };
        var off = new RadioButton { Name = "PerOff", GroupName = group, Content = T.Get("rule.perOff"), MinHeight = 44, IsChecked = own?.Off == true };
        var count = new NumericUpDown { Name = "PerCount", Minimum = 1, Maximum = 100, Value = own?.LatestCount ?? rule.Count, FormatString = "0", MinHeight = 44, Width = 140,
            Margin = new Thickness(32, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left };
        var text = new TextBox { Name = "PerWordsText", Text = own?.Keywords ?? "", MinHeight = 44, Margin = new Thickness(32, 0, 0, 8) };
        var textErr = new TextBlock { Name = "PerWordsErr", Classes = { "errtext" }, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(32, 0, 0, 8) };
        // 0.3.1: this channel's words under the field.
        var hints = new WordHintsRow(_app, text, () => [channel], T.Get("chp.suggestList"), "chp.noCaptions") { Name = "PerHints", Margin = new Thickness(32, 0, 0, 8) };
        PerHintsForTests = hints;
        // 0.4.8: words the field does not take (too many, too long for a shared link) — said under it, «Done» waits.
        string? Problem() => words.IsChecked == true ? KeywordMatcher.FieldProblem(text.Text) : null;
        void Refresh()
        {
            count.IsVisible = newest.IsChecked == true;
            text.IsVisible = hints.IsVisible = words.IsChecked == true;
            var p = Problem();
            textErr.Text = p is null ? "" : T.Get(p, ("n", KeywordMatcher.MaxKeywords));
            textErr.IsVisible = p is not null;
        }
        text.TextChanged += (_, _) => Refresh();
        foreach (var r in new[] { same, newest, words, off }) r.IsCheckedChanged += (_, _) => Refresh();
        Refresh();
        var content = new StackPanel { Children = { same, newest, count, words, text, textErr, hints, off } };
        var cancel = new Button { Name = "PerCancel", Content = T.Get("set.cancel") };
        var done = new Button { Name = "PerDone", Content = T.Get("chg.done"), Classes = { "primary" } };
        cancel.Click += (_, _) => CloseSheet();
        done.Click += (_, _) =>
        {
            if (Problem() is not null) { Refresh(); text.Focus(); return; }
            ChannelSource? result = same.IsChecked == true ? null
                : off.IsChecked == true ? new ChannelSource { Off = true }
                : words.IsChecked == true ? new ChannelSource { Mode = SourceMode.Keywords, Keywords = text.Text ?? "" }
                : new ChannelSource { Mode = SourceMode.Latest, LatestCount = (int)(count.Value ?? rule.Count) };
            CloseSheet();
            view.SetPerChannel(channel, result);
        };
        var sheet = Sheet("PerChannelSheet", "@" + channel, content, TwoButtons(cancel, done));
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
    }

    // ---- the way of placing ------------------------------------------------------------------------------

    private void ShowFitSheet(Mix mix)
    {
        var mixes = MixesOrThrow;
        var desk = _app.Host.WindowLayout;
        var help = MixUi.Muted("");
        help.Margin = new Thickness(0, 8, 0, 0);
        var chosen = mix.Fit;
        var caption = "";
        FitPreview? preview = desk ? MixPreview(mix, out caption) : null;
        var segs = FitSegments(mix.Fit, "MixFit", fit =>
        {
            if (desk) { chosen = fit; preview!.Fit = fit; return; } // Windows 0.4.1: on «Готово», the preview shows it first
            mixes.SetFit(mix.Id, fit);
            _ = ScreensOrThrow.FitChangedAsync(mix.Id); // the picture a screen took from it is put again now
        }, help, desk);
        var note = MixUi.Muted(T.Get("fit.note"));
        note.Margin = new Thickness(0, 0, 0, 12);
        var content = new StackPanel { Children = { note } };
        if (preview is not null)
        {
            var cap = MixUi.Muted(caption);
            cap.Name = "FitCaption";
            cap.HorizontalAlignment = HorizontalAlignment.Center;
            cap.Margin = new Thickness(0, 6, 0, 16);
            content.Children.AddRange([preview, cap]);
        }
        content.Children.AddRange([segs, help]);
        var done = new Button { Name = "FitDone", Content = T.Get("chg.done"), Classes = { "primary" }, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center };
        Control footer = done;
        if (desk)
        {
            done.HorizontalAlignment = HorizontalAlignment.Right;
            done.Click += (_, _) =>
            {
                CloseSheet();
                if (chosen == mix.Fit) return;
                mixes.SetFit(mix.Id, chosen);
                _ = ScreensOrThrow.FitChangedAsync(mix.Id);
            };
            var cancel = new Button { Name = "FitCancel", Content = T.Get("set.cancel"), MinHeight = 44, HorizontalContentAlignment = HorizontalAlignment.Center };
            cancel.Click += (_, _) => CloseSheet();
            footer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, done } };
        }
        else done.Click += (_, _) => CloseSheet();
        var sheet = Sheet("FitSheet", T.Get("set.fitP"), content, footer);
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; }; // Esc = «Скасувати»
        Shell.ShowModal(sheet, CloseSheet);
    }

    /// <summary>
    /// The mix's preview (Windows): the current wallpaper if it came from this mix (desktop, then lock screen), else its
    /// first picture, else the diagram — with the caption that says which.
    /// </summary>
    private FitPreview MixPreview(Mix mix, out string caption)
    {
        var screens = ScreensOrThrow;
        ChannelImage? image = null;
        caption = T.Get("fit.exScheme");
        var lockOnly = screens.MixIdsOf(ScreenKind.Lock).Contains(mix.Id) && !screens.MixIdsOf(ScreenKind.Home).Contains(mix.Id);
        if (screens.CurrentMixOf(ScreenKind.Home) == mix.Id && screens.CurrentOf(ScreenKind.Home) is { } h) { image = h; caption = T.Get("fit.exCur"); }
        else if (screens.CurrentMixOf(ScreenKind.Lock) == mix.Id && screens.CurrentOf(ScreenKind.Lock) is { } l) { image = l; caption = T.Get("fit.exCurLock"); lockOnly = true; }
        else if (screens.PicturesOf(mix).FirstOrDefault(i => _app.Engine.PathOf(i) is not null) is { } f) { image = f; caption = T.Get("fit.exFirst"); }
        var path = image is null ? null : _app.Engine.PathOf(image);
        if (path is null) caption = T.Get("fit.exScheme");
        return Preview(path is null ? null : image, path, lockOnly, mix.Fit);
    }

    /// <summary>The preview at the main monitor's proportions; 224 wide in a window lower than 720.</summary>
    private FitPreview Preview(ChannelImage? image, string? path, bool lockOnly, WallpaperFit fit)
    {
        var ratio = _app.Host.DesktopRatio?.Invoke() is > 0.5 and < 4 and var r ? r : 16.0 / 9;
        var monitor = _app.Host.DesktopPixels?.Invoke() ?? (0, 0);
        var small = (TopLevel.GetTopLevel(Shell)?.ClientSize.Height ?? Shell.Bounds.Height) is > 0 and < 720;
        (int, int)? size = image is { Width: > 0 and var w, Height: > 0 and var h, SizeIsExact: true } ? (w, h) : null;
        return new FitPreview(ratio, monitor, small, path, size, lockOnly, fit);
    }

    /// <summary>Fill / Fit / Stretch (+ Tile / Center on Windows, 0.4.1) with the help line under them.</summary>
    private static Border FitSegments(WallpaperFit current, string name, Action<WallpaperFit> chosen, TextBlock help, bool desk = false)
    {
        var segs = new EvenGrid { Rows = 1, Name = name };
        var group = name + "-" + Guid.NewGuid().ToString("N");
        WallpaperFit[] ways = desk ? [WallpaperFit.Fill, WallpaperFit.Fit, WallpaperFit.Stretch, WallpaperFit.Tile, WallpaperFit.Center]
            : [WallpaperFit.Fill, WallpaperFit.Fit, WallpaperFit.Stretch];
        var shown = ways.Contains(current) ? current : WallpaperFit.Fill;
        void Help(WallpaperFit f) => help.Text = T.Get($"set.fitP.{MixPageView.FitKey(f)}Help");
        foreach (var f in ways)
        {
            var b = new RadioButton { Name = $"{name}_{MixPageView.FitKey(f)}", Classes = { "seg" }, GroupName = group, Content = T.Get($"set.fitP.{MixPageView.FitKey(f)}"),
                IsChecked = shown == f };
            if (desk) { b.FontSize = 13; b.Padding = new Thickness(4, 0); b.MinHeight = 44; }
            if (segs.Children.Count == 0) b.Classes.Add("first");
            b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true) { Help(f); chosen(f); } };
            segs.Children.Add(b);
        }
        Help(shown);
        return new Border { Classes = { "segs" }, Child = segs };
    }

    // ---- rename, remove (31m11) --------------------------------------------------------------------

    private void ShowRename(string id)
    {
        var mixes = MixesOrThrow;
        if (mixes.Find(id) is not { } mix) return;
        var box = new TextBox { Name = "RenameBox", Text = mix.Name, MaxLength = 60, MinHeight = 44 };
        var err = new TextBlock { Name = "RenameError", FontSize = 12, LineHeight = 16, IsVisible = false, TextWrapping = TextWrapping.Wrap };
        err[!TextBlock.ForegroundProperty] = err.GetResourceObservable("Danger").ToBinding();
        var keep = new Button { Name = "RenameCancel", Content = T.Get("set.cancel") };
        var ok = new Button { Name = "RenameOk", Content = T.Get("rename.ok"), Classes = { "primary" } };
        string? Error()
        {
            var n = (box.Text ?? "").Trim();
            if (n.Length == 0) return T.Get("new.errEmpty");
            if (n.Length > Mix.MaxName) return T.Get("new.errLong");
            if (mixes.All.Any(m => m.Id != id && string.Equals(MixUi.NameOf(m).Trim(), n, StringComparison.CurrentCultureIgnoreCase))) return T.Get("new.errDup");
            return null;
        }
        void Refresh() { var e = Error(); err.Text = e; err.IsVisible = e is not null; box.Classes.Set("error", e is not null); ok.IsEnabled = e is null; }
        box.TextChanged += (_, _) => Refresh();
        Refresh();
        void Close() { Shell.ModalBack = null; Shell.CloseModal(); }
        keep.Click += (_, _) => Close();
        ok.Click += (_, _) =>
        {
            if (mixes.Rename(id, box.Text ?? "") is var e and not MixError.None) { AppLog.Warn($"Mix not renamed ({e})."); return; }
            Close();
            Shell.RefreshBar();
        };
        var card = new Border { Name = "RenameCard", CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), MaxWidth = 400, Margin = new Thickness(16, 24),
            VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(24),
            Child = new StackPanel { Spacing = 12, Children = { new TextBlock { Text = T.Get("rename.title"), FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold }, box, err, TwoButtons(keep, ok) } } };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("ModalBorder").ToBinding();
        Shell.ModalBack = () => { Close(); return true; };
        Shell.ShowModal(card);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { box.Focus(); box.SelectAll(); });
    }

    private void ShowDeleteMix(string id)
    {
        var mixes = MixesOrThrow;
        var screens = ScreensOrThrow;
        if (mixes.Find(id) is not { } mix) return;
        var body = new List<string> { T.Get("mix.delBody") };
        var (home, lockScreen) = screens.Using(id);
        var homeOnly = home && screens.MixIdsOf(ScreenKind.Home).Count == 1;
        var lockOnly = lockScreen && screens.PlanOf(ScreenKind.Lock).Mode == ScreenMode.Mixes && screens.MixIdsOf(ScreenKind.Lock).Count == 1;
        if (homeOnly && lockOnly) body.Add(T.Get("mix.delOnBoth"));
        else
        {
            if (homeOnly) body.Add(T.Get(_app.Host.WindowLayout ? "win.delOnDesk" : "mix.delOnHome"));
            else if (home) body.Add(T.Get("mix.delShared", ("screen", T.Get("scr.homeS"))));
            if (lockOnly) body.Add(T.Get("mix.delOnLock"));
            else if (lockScreen && screens.PlanOf(ScreenKind.Lock).Mode == ScreenMode.Mixes) body.Add(T.Get("mix.delShared", ("screen", T.Get("scr.lockS"))));
        }
        ShowConfirm(T.Get("mix.delTitle", ("name", MixUi.NameOf(mix))), string.Join("\n\n", body), T.Get("set.cancel"), T.Get("mix.delOk"), danger: true, () =>
        {
            if (mixes.Remove(id) is var e and not MixError.None) { AppLog.Warn($"Mix not removed ({e})."); return; }
            screens.MixRemoved(id, mix.Fit);
            AppLog.Info("Mix removed.");
            Shell.PopToRoot();
        });
    }

    // ---- the colour sheet of a gallery -------------------------------------------------------------------

    private void ShowColorSheet(IReadOnlyCollection<ColorTag> current, Action<IEnumerable<ColorTag>> set)
    {
        var chips = new ColorChips(current, any: false, "SheetColors");
        var reset = new Button { Name = "ColorReset", Content = T.Get("col.reset") };
        var done = new Button { Name = "ColorDone", Content = T.Get("chg.done"), Classes = { "primary" } };
        void Refresh() => reset.IsEnabled = chips.Chosen.Count > 0;
        chips.Changed += () => { set(chips.Chosen); Refresh(); };
        Refresh();
        reset.Click += (_, _) => chips.Clear();
        done.Click += (_, _) => CloseSheet();
        var help = MixUi.Muted(T.Get("col.help"));
        help.Margin = new Thickness(0, 0, 0, 12);
        var sheet = Sheet("ColorSheet", T.Get("col.title"), new StackPanel { Children = { help, chips } }, TwoButtons(reset, done));
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
    }

    // ---- the view of a mix --------------------------------------------------------------------------------

    internal void ShowMixViewer(Mix? mix, IReadOnlyList<ChannelImage> pictures, int index, string? title = null)
    {
        var view = new MixViewer(_app, mix, pictures, index) { HintShown = true } /* 0.3.5: the tips stay */;
        MixView = view;
        view.SetRequested += image => ShowPut(image, view.Mix?.Fit ?? WallpaperFit.Fill,
            view.Mix is { } m ? T.Get("put.fitHelp", ("name", MixUi.NameOf(m))) : T.Get("put.fitHelpCh"), view);
        view.ToMixRequested += image => ShowToMix(image);
        view.SaveRequested += image => _ = SaveOriginalAsync(image);
        view.MoreRequested += image => ShowMore(view, image);
        view.WholeScreenRequested += image => _ = ShowWholeScreenAsync(image);
        Shell.Push(new PhonePage
        {
            Content = view,
            Title = () => title ?? (mix is null ? "" : MixUi.NameOf(mix)),
            BottomInset = view.SetBottomInset,
            Closed = () => { if (MixView == view) MixView = null; },
        });
    }

    /// <summary>From a screen card's picture: the view of the mix that gave it, at it (or the picture alone).</summary>
    private void ShowScreenPreview(ScreenKind s)
    {
        var screens = ScreensOrThrow;
        var from = screens.PlanOf(s).Mode == ScreenMode.LikeHome ? ScreenKind.Home : s;
        var image = screens.CurrentOf(from);
        if (image is null) return;
        if (screens.CurrentMixOf(from) is { } id && MixesOrThrow.Find(id) is { } mix)
        {
            var pictures = screens.PicturesOf(mix);
            var at = pictures.ToList().FindIndex(i => i.Key == image.Key);
            if (at >= 0) { ShowMixViewer(mix, pictures, at); return; }
        }
        ShowViewer(image);
    }

    // ---- "Set…" and its warning --------------------------------------------------------------

    /// <param name="view">The mix's view it came from ("Setting…" there); null from a channel's page.</param>
    internal void ShowPut(ChannelImage image, WallpaperFit fit, string fitHelp, MixViewer? view)
    {
        var screens = ScreensOrThrow;
        var help = MixUi.Muted("");
        var desk = _app.Host.WindowLayout;
        // Windows 0.4.1: the picture itself in the preview (no caption) over the same 5 ways.
        var preview = desk ? Preview(image, _app.Engine.PathOf(image), false, fit) : null;
        var segs = FitSegments(fit, "PutFit", f => { fit = f; if (preview is not null) preview.Fit = f; }, help, desk);
        help.Text = fitHelp;
        var content = new StackPanel { Children = { new TextBlock { Text = T.Get("set.fitP"), FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) }, segs, help } };
        if (preview is not null) { preview.Margin = new Thickness(0, 0, 0, 16); content.Children.Insert(0, preview); }
        help.Margin = new Thickness(0, 6, 0, 12);
        string Now(ScreenKind s)
        {
            var plan = screens.PlanOf(s);
            return plan.Mode switch
            {
                ScreenMode.Mixes => $"{_screensView?.NamesOf(plan.MixIds) ?? ""} · {T.Every(plan.IntervalMinutes)}",
                ScreenMode.Single => T.Get("src.one"),
                ScreenMode.LikeHome => T.Get(_app.Host.WindowLayout ? "win.same" : "src.same"),
                ScreenMode.Off => T.Get("src.off"),
                _ => T.Get("src.notSet"),
            };
        }
        Button Row(string name, string icon, string title, string? sub, ScreenKind[] targets)
        {
            var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = title, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap } } };
            if (sub is not null) col.Children.Add(MixUi.Muted(sub));
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
            Grid.SetColumn(col, 1);
            grid.Children.AddRange([MixUi.Icon(icon, 24, "Text"), col]);
            var b = new Button { Name = name, Classes = { "free-content" }, MinHeight = 56, Padding = new Thickness(4, 6), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, Content = grid };
            b.Click += (_, _) => { CloseSheet(); Put(view, image, targets, fit); };
            return b;
        }
        content.Children.Add(Row("PutHome", _app.Host.WindowLayout ? "Icon.monitor" : "Icon.phone", T.Get(_app.Host.WindowLayout ? "win.putDesk" : "put.home"), Now(ScreenKind.Home), [ScreenKind.Home]));
        content.Children.Add(Row("PutLock", "Icon.lock", T.Get("put.lock"), Now(ScreenKind.Lock), [ScreenKind.Lock]));
        content.Children.Add(Row("PutBoth", "Icon.layers", T.Get("put.both"), null, [ScreenKind.Home, ScreenKind.Lock]));
        var cancel = new Button { Name = "PutCancel", Content = T.Get("set.cancel"), MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Click += (_, _) => CloseSheet();
        var sheet = Sheet("PutSheet", T.Get("put.title"), content, cancel);
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
    }

    /// <summary>The screens that would lose their mixes: a warning first (each time), then one picture on them.</summary>
    private void Put(MixViewer? view, ChannelImage image, ScreenKind[] targets, WallpaperFit fit)
    {
        var screens = ScreensOrThrow;
        // The lock screen "like home" follows the home screen: only the home screen is warned about.
        var lose = targets.Where(s => screens.PlanOf(s).Mode == ScreenMode.Mixes).ToList();
        if (lose.Count == 0) { _ = PutNowAsync(view, image, targets, fit); return; }
        string Every(ScreenKind s) => T.Every(screens.PlanOf(s).IntervalMinutes);
        string FirstName(ScreenKind s) => MixesOrThrow.Find(screens.MixIdsOf(s)[0]) is { } m ? MixUi.NameOf(m) : "";
        int More(ScreenKind s) => screens.MixIdsOf(s).Count - 1;
        string title, body;
        if (lose.Count == 2)
        {
            title = T.Get("warn.titleBoth");
            string Row(ScreenKind s, string one, string many) => More(s) > 0
                ? T.Get(many, ("name", FirstName(s)), ("n", More(s)), ("every", Every(s)))
                : T.Get(one, ("name", FirstName(s)), ("every", Every(s)));
            body = $"{Row(ScreenKind.Home, _app.Host.WindowLayout ? "win.warnRowDesk" : "warn.rowHome", _app.Host.WindowLayout ? "win.warnRowDeskN" : "warn.rowHomeN")}\n{Row(ScreenKind.Lock, "warn.rowLock", "warn.rowLockN")}\n\n{T.Get("warn.body")}";
        }
        else
        {
            var s = lose[0];
            title = T.Get(s == ScreenKind.Home ? _app.Host.WindowLayout ? "win.warnDesk" : "warn.titleHome" : "warn.titleLock");
            var now = More(s) > 0 ? T.Get("warn.nowN", ("name", FirstName(s)), ("n", More(s)), ("every", Every(s))) : T.Get("warn.now", ("name", FirstName(s)), ("every", Every(s)));
            body = $"{now} {T.Get(_app.Host.WindowLayout ? "win.warnBody" : "warn.body")}";
        }
        ShowConfirm(title, body, T.Get("set.cancel"), T.Get("warn.ok"), danger: false, () => _ = PutNowAsync(view, image, targets, fit));
    }

    private async Task PutNowAsync(MixViewer? view, ChannelImage image, ScreenKind[] targets, WallpaperFit fit)
    {
        view?.Setting(true);
        var ok = false;
        try
        {
            // Not downloaded yet: the original first ("Setting…" meanwhile).
            if (_app.Engine.PathOf(image) is null) await _app.Engine.GetOriginalAsync(image);
            ok = _app.Engine.PathOf(image) is not null && await ScreensOrThrow.SetSingleAsync(targets, image, fit);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Picture not set from the view ({ex.GetType().Name})."); }
        finally { view?.Setting(false); }
        if (!ok) { Shell.ShowToast(T.Get("put.fail")); return; }
        AppLog.Info($"Picture set from a mix's view ({string.Join(" + ", targets).ToLowerInvariant()}).");
        Shell.ShowToast(T.Get(targets.Length == 2 ? "put.doneBoth" : targets[0] == ScreenKind.Home ? _app.Host.WindowLayout ? "win.putDoneDesk" : "put.doneHome" : "put.doneLock"));
        _screensView?.Update();
    }

    // ---- "To mix" -----------------------------------------------------------------------------------------

    internal void ShowToMix(ChannelImage image)
    {
        var mixes = MixesOrThrow;
        var screens = ScreensOrThrow;
        var rows = new StackPanel { Name = "ToMixRows" };
        foreach (var mix in mixes.All)
        {
            var pictures = screens.PicturesOf(mix);
            var count = new TextBlock { FontSize = 12, LineHeight = 16, Classes = { "muted" } };
            var box = new CheckBox { Name = $"ToMix_{mix.Id}", MinWidth = 44, MinHeight = 44, VerticalAlignment = VerticalAlignment.Center };
            var byRule = mix.Auto && MixSelector.Select(new Mix { Auto = true, Rule = mix.Rule }, _app.Engine.Settings.AllChannels, _app.Engine.KnownImages, _app.Engine.IsHiddenKey,
                i => _app.Engine.ColorOf(i)?.Tag).Any(i => i.Key == image.Key);
            void Paint()
            {
                var n = screens.PicturesOf(mixes.Find(mix.Id) ?? mix).Count;
                count.Text = (n > 0 ? T.Plural("mix.count", n) : T.Get("mix.empty")) + (byRule ? " · " + T.Get("toMix.byRule") : "");
                box.IsChecked = screens.PicturesOf(mixes.Find(mix.Id) ?? mix).Any(i => i.Key == image.Key);
            }
            Paint();
            var painting = false;
            box.IsCheckedChanged += (_, _) =>
            {
                if (painting) return;
                var on = box.IsChecked == true;
                var result = on ? mixes.Add(mix.Id, [image]) : mixes.Take(mix.Id, [image]);
                if (result == MixError.ManualFull) Shell.ShowToast(T.Get("toMix.full", ("name", MixUi.NameOf(mix))));
                painting = true;
                Paint();
                painting = false;
            };
            Avalonia.Automation.AutomationProperties.SetName(box, MixUi.NameOf(mix));
            var name = new TextBlock { Text = MixUi.NameOf(mix), FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "may-trim" } };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12, MinHeight = 56 };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, count } };
            var cover = MixUi.Cover(pictures, _app.Engine, 36, 8);
            cover.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(text, 1);
            Grid.SetColumn(box, 2);
            grid.Children.AddRange([cover, text, box]);
            rows.Children.Add(grid);
        }
        var add = new Button { Name = "ToMixNew", MinHeight = 56, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent, BorderThickness = default, Padding = new Thickness(4, 0),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { MixUi.Icon("Icon.plus", 24, "Accent"), new TextBlock { Text = T.Get("toMix.new"), VerticalAlignment = VerticalAlignment.Center } } } };
        ((TextBlock)((StackPanel)add.Content).Children[1])[!TextBlock.ForegroundProperty] = add.GetResourceObservable("Accent").ToBinding();
        add.IsEnabled = mixes.All.Count(m => m.Kind == MixKind.Custom) < Mix.MaxCustom;
        add.Click += (_, _) => { CloseSheet(); ShowNewMix(image); };
        rows.Children.Add(add);
        var done = new Button { Name = "ToMixDone", Content = T.Get("chg.done"), Classes = { "primary" }, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center };
        done.Click += (_, _) => CloseSheet();
        var sheet = Sheet("ToMixSheet", T.Get("toMix.title"), rows, done);
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
    }

    // ---- "More" -------------------------------------------------------------------------------------------

    private void ShowMore(MixViewer view, ChannelImage image)
    {
        var mixes = MixesOrThrow;
        var mix = view.Mix;
        Button Row(string name, string icon, string title, string? sub, string brush, Action click)
        {
            var t = new TextBlock { Text = title, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap };
            t[!TextBlock.ForegroundProperty] = t.GetResourceObservable(brush).ToBinding();
            var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { t } };
            if (sub is not null)
            {
                var subText = MixUi.Muted(sub);
                if (brush == "Danger") subText[!TextBlock.ForegroundProperty] = subText.GetResourceObservable("Danger").ToBinding();
                col.Children.Add(subText);
            }
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
            Grid.SetColumn(col, 1);
            grid.Children.AddRange([MixUi.Icon(icon, 24, brush), col]);
            var b = new Button { Name = name, Classes = { "free-content" }, MinHeight = 56, Padding = new Thickness(4, 6), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, Content = grid };
            b.Click += (_, _) => { CloseSheet(); click(); };
            return b;
        }
        var content = new StackPanel();
        // A mix's view: "Remove from «X»"; a channel's view has no mix to remove it from.
        if (mix is not null)
            content.Children.Add(Row("MoreRemove", "Icon.minusCircle", T.Get("more.remove", ("name", MixUi.NameOf(mix))), mix.Auto ? T.Get("more.removeRule") : null, "Text", () =>
                RemoveFromMix(mix, image, () => view.Replace(ScreensOrThrow.PicturesOf(mixes.Find(mix.Id) ?? mix)))));
        content.Children.Add(Row("MoreHide", "Icon.eyeOff", T.Get("player.hide"), T.Get("more.hideHelp"), "Danger", () =>
            ShowConfirm(T.Get("player.hideTitle"), T.Get("hide.body"), T.Get("set.cancel"), T.Get("player.hide"), danger: true, () => _ = HideAsync(view, image))));
        var sheet = Sheet("MoreSheet", T.Get("view.more"), content, new Border());
        SheetForTests = sheet;
        Shell.ModalBack = () => { CloseSheet(); return true; };
        Shell.ShowModal(sheet, CloseSheet);
    }

    /// <summary>«Прибрати з «X»» with «Скасувати» in the toast (a view's «Ще», a tile's menu on Windows, Delete).</summary>
    private void RemoveFromMix(Mix mix, ChannelImage image, Action refresh)
    {
        var mixes = MixesOrThrow;
        var wasManual = mixes.Find(mix.Id)?.Manual.Any(i => i.Key == image.Key) == true;
        mixes.Take(mix.Id, [image]);
        refresh();
        _ = ScreensOrThrow.PictureLeftMixAsync(mix.Id, image.Key); // 0.3.5: not the wallpaper, not in "Back" any more
        Shell.ShowToast(T.Get("view.removed", ("name", MixUi.NameOf(mix))), T.Get("view.undo"), () =>
        {
            // Back as it was: added by hand again, or given by the rule again (not added by hand).
            if (wasManual) mixes.Add(mix.Id, [image]);
            else mixes.Unexclude(mix.Id, [image.Key]);
            refresh();
        });
    }

    /// <summary>Windows: the menu of a mix's picture — view, set, to a mix, remove (Del), save as, don't show.</summary>
    private void ShowMixTileMenu(MixPageView page, Mix mix, ChannelImage image, Control tile)
    {
        var items = new StackPanel { Width = _app.Host.WindowLayout ? 296 : 264, Name = "MixTileMenu" };
        Avalonia.Automation.AutomationProperties.SetName(items, T.Get("ctx.name"));
        void Add(string name, string icon, string text, string brush, Action click) =>
            items.Children.Add(MenuItem(name, icon, text, brush, () => { CloseMenu(); click(); }));
        var pictures = ScreensOrThrow.PicturesOf(MixesOrThrow.Find(mix.Id) ?? mix);
        Add("MtView", "Icon.image", T.Get("ctx.view"), "Text", () => ShowMixViewer(mix, pictures, Math.Max(0, pictures.ToList().FindIndex(i => i.Key == image.Key))));
        Add("MtSet", "Icon.wallpaper", T.Get("view.set"), "Text", () => ShowPut(image, mix.Fit, T.Get("put.fitHelp", ("name", MixUi.NameOf(mix))), null));
        Add("MtToMix", "Icon.listPlus", T.Get("ctx.toMix"), "Text", () => ShowToMix(image));
        Add("MtRemove", "Icon.minusCircle", T.Get("more.remove", ("name", MixUi.NameOf(mix))), "Text", () => RemoveFromMix(mix, image, page.UpdateFromEngine));
        Add("MtSave", "Icon.imageDown", T.Get(_app.Host.SaveAs is not null ? "win.save" : "view.saveName"), "Text", () => _ = SaveOriginalAsync(image));
        Add("MtHide", "Icon.eyeOff", T.Get("player.hide"), "Danger", () =>
            ShowConfirm(T.Get("player.hideTitle"), T.Get("hide.body"), T.Get("set.cancel"), T.Get("player.hide"), danger: true, async () =>
            {
                if (!await _app.Engine.HideAsync(image.Key)) { Shell.ShowToast(T.Get("put.fail")); return; }
                await ScreensOrThrow.PictureHiddenAsync(image.Key);
                page.UpdateFromEngine();
            }));
        ShowMenu(tile, items, items.Width, highlight: true, "MixTileMenuCard");
        MixTileMenuForTests = items;
    }

    internal StackPanel? MixTileMenuForTests { get; private set; }

    private async Task HideAsync(MixViewer view, ChannelImage image)
    {
        if (!await _app.Engine.HideAsync(image.Key)) { Shell.ShowToast(T.Get("put.fail")); return; }
        await ScreensOrThrow.PictureHiddenAsync(image.Key);
        AppLog.Info("Picture hidden from a view.");
        view.Replace(view.Mix is { } m ? ScreensOrThrow.PicturesOf(MixesOrThrow.Find(m.Id) ?? m) : [.. view.Pictures.Where(i => i.Key != image.Key)]);
    }

    /// <summary>
    /// The whole screen — from the view's middle picture, in the same frame as the tap (0.4.3: it never waited for the
    /// original before opening any more: a late open after leaving trapped the person; the original comes inside it).
    /// </summary>
    private Task ShowWholeScreenAsync(ChannelImage image)
    {
        ShowViewer(image);
        return Task.CompletedTask;
    }

    // ---- "Save" --------------------------------------------------------------------------------------------

    private async Task SaveOriginalAsync(ChannelImage image)
    {
        // Windows asks where (the system's "Save as"); a cancel says nothing.
        var cancelled = false;
        Func<string, string, string, Task<bool>>? save = _app.Host.SaveAs is { } saveAs
            ? async (p, n, m) => { var r = await saveAs(p, n, m); if (r is null) cancelled = true; return r != false; }
            : _app.Host.SaveToGallery;
        if (save is null) { Shell.ShowToast(T.Get("save.fail")); return; }
        // A name of its own each time (never over an older copy); no paths, nothing personal.
        var name = $"laterna-{image.Channel}-{image.MessageId}-{DateTime.Now:yyyyMMdd-HHmmss}{Twp.Core.MimeTypes.ToExtension(image.MimeType)}";
        try
        {
            // 0.3.1: a master copy in the cache is not what Telegram has — the original is downloaded again for it.
            var here = _app.Engine.PathOf(image) is not null && !_app.Engine.IsMaster(image);
            IProgress<long>? progress = null;
            if (!here)
            {
                if (_app.Engine.Status.State == Twp.Core.Engine.EngineState.Offline) { Shell.ShowToast(T.Get("save.offline")); return; }
                if (_app.Engine.Status.State == Twp.Core.Engine.EngineState.Login) { Shell.ShowToast(T.Get("save.login")); return; }
                var total = Math.Max(1, image.Size);
                string Mb(long b) => (b / 1048576.0).ToString("0.0", T.Culture);
                Shell.ShowToast(T.Get("save.dl", ("done", Mb(0)), ("total", Mb(total))), null, null, 0);
                progress = new Progress<long>(b => Shell.SetToastProgress(T.Get("save.dl", ("done", Mb(b)), ("total", Mb(total))), Math.Min(0.99, (double)b / total)));
            }
            var ok = await _app.Engine.SaveOriginalAsync(image, path => save(path, name, image.MimeType), progress);
            if (ok is null) { Shell.ShowToast(T.Get("save.gone")); return; }
            if (cancelled) { Shell.CloseToast(); return; }
            Shell.ShowToast(T.Get(ok == true ? _app.Host.SaveAs is not null ? "win.saved" : "save.done" : "save.fail"));
            AppLog.Info(ok == true ? "Original saved to the pictures." : "Original not saved.");
        }
        catch (Twp.Core.Engine.GalleryUnavailableException) { Shell.ShowToast(T.Get(_app.Engine.Status.State == Twp.Core.Engine.EngineState.Login ? "save.login" : "save.offline")); }
        catch (ContentProtectedException) { Shell.ShowToast(T.Get("save.protected", ("channel", image.Channel))); } // the reason, not "try again"
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Original not saved ({ex.GetType().Name})."); Shell.ShowToast(T.Get("save.fail")); }
    }
}

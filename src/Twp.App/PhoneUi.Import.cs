using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Backups;
using Twp.Core.Mixes;
using Twp.Core.Sharing;

namespace Twp.App;

/// <summary>
/// 0.4.4: «Імпортувати добірку» (0.4.6; was «Отримати добірку») — a link pasted (a message with it inside will do), then the import
/// page: what will be added (channels new to the list, the ones there, the ones over the limit, the skipped ones with
/// their pictures) — nothing changes before «Додати». A link opened from outside (laterna://) comes here too.
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>Tests: the import page's plan once it is known, and its «Додати».</summary>
    internal (ImportPlan? Plan, Button? Add) ImportForTests { get; private set; }

    /// <summary>Tests: the clipboard (read only by «Вставити»); null — the system's.</summary>
    internal Func<Task<string?>>? ClipboardForTests { get; set; }

    /// <summary>Tests: how many times the clipboard was read.</summary>
    internal int ClipboardReads { get; private set; }

    private async Task<string?> ReadClipboardAsync()
    {
        ClipboardReads++;
        if (ClipboardForTests is { } fake) return await fake();
        return TopLevel.GetTopLevel(Shell)?.Clipboard is { } cb ? await cb.TryGetTextAsync() : null;
    }

    /// <summary>
    /// 0.4.6: «Імпортувати добірку» — a link pasted by «Вставити» in the field (the clipboard read only then: a system camera
    /// that read a QR puts the link there) or typed; a phone also scans a QR.
    /// </summary>
    internal void ShowGetMix()
    {
        var box = new TextBox { Name = "GetMixBox", PlaceholderText = T.Get("get.ph"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 88, MaxHeight = 120 };
        var help = Views.MixUi.Muted(T.Get("get.help") + (_app.Host.WindowLayout ? " " + T.Get("get.pasteWin") : ""));
        var bad = new TextBlock { Name = "GetMixBad", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        bad[!TextBlock.ForegroundProperty] = bad.GetResourceObservable("Danger").ToBinding();
        var content = new StackPanel { Spacing = 8, Children = { box, help, bad } };
        if (_app.Host.ScanQr is not null) content.Children.Insert(2, Views.MixUi.Muted(T.Get("get.camHint")));
        if (_app.Host.ScanQr is { } scan)
        {
            var scanButton = new Button { Name = "GetMixScan", Classes = { "primary" }, Content = T.Get("get.scan"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 48 };
            scanButton.Click += (_, _) => { Shell.CloseModal(); scan(); };
            content.Children.Insert(0, scanButton);
            content.Children.Insert(1, Views.MixUi.Muted(T.Get("get.or")));
        }
        // «Вставити» inside the field (top right); with text there — × that clears it.
        var paste = new Button { Name = "GetMixPaste", Classes = { "soft" }, MinHeight = 36, Padding = new Thickness(10, 0), Margin = new Thickness(0, 6, 6, 0), VerticalAlignment = VerticalAlignment.Top,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Views.MixUi.Icon("Icon.clipPaste", 16, "Accent"), new TextBlock { Text = T.Get("get.paste"), FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center } } } };
        ((TextBlock)((StackPanel)paste.Content).Children[1])[!TextBlock.ForegroundProperty] = paste.GetResourceObservable("Accent").ToBinding();
        paste[!Button.BackgroundProperty] = paste.GetResourceObservable("AccentSoft").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(paste, T.Get("get.pasteName"));
        var clear = new Button { Name = "GetMixClear", Classes = { "ghost" }, Width = 36, Height = 36, Padding = default, Margin = new Thickness(0, 6, 6, 0), VerticalAlignment = VerticalAlignment.Top,
            Content = Views.MixUi.Icon("Icon.x", 16, "Muted"), IsVisible = false };
        ((Control)clear.Content).HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(clear, T.Get("get.clear"));
        box.InnerRightContent = new Panel { Children = { paste, clear } };
        var cancel = new Button { Name = "GetMixCancel", Content = T.Get("set.cancel") };
        var open = new Button { Name = "GetMixOpen", Classes = { "primary" }, Content = T.Get("get.open") };
        cancel.Click += (_, _) => Shell.CloseModal();
        void Bad(string text) { bad.Text = text; bad.IsVisible = true; help.IsVisible = false; }
        box.TextChanged += (_, _) =>
        {
            bad.IsVisible = false; help.IsVisible = true;
            var any = !string.IsNullOrWhiteSpace(box.Text);
            open.IsEnabled = any;
            paste.IsVisible = !any;
            clear.IsVisible = any;
        };
        open.IsEnabled = false;
        clear.Click += (_, _) => { box.Text = ""; box.Focus(); };
        void Open()
        {
            if (MixLink.Decode(box.Text) is not { } share)
            {
                Bad(T.Get("get.bad"));
                open.IsEnabled = false;
                return;
            }
            Shell.CloseModal();
            ShowImport(share);
        }
        paste.Click += async (_, _) =>
        {
            string? text;
            try { text = await ReadClipboardAsync(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Info($"Clipboard not read ({ex.GetType().Name})."); text = null; }
            if (string.IsNullOrWhiteSpace(text)) { Bad(T.Get("get.pasteNone")); return; }
            if (MixLink.Decode(text) is { } share) { Shell.CloseModal(); ShowImport(share); return; } // a link: the import at once
            box.Text = text.Length > MixLink.MaxChars * 4 ? text[..(MixLink.MaxChars * 4)] : text; // a huge clipboard does not stall the field
            Bad(T.Get("get.bad"));
            open.IsEnabled = false;
        };
        open.Click += (_, _) => Open();
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter && _app.Host.WindowLayout && open.IsEnabled) { e.Handled = true; Open(); } };
        Shell.ShowModal(Sheet("GetMixSheet", T.Get("get.title"), content, TwoButtons(cancel, open)), Shell.CloseModal);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus(), Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>A link from outside (laterna://…, a QR): the import page, or why not.</summary>
    internal void OpenLink(string text)
    {
        if (MixLink.Decode(text) is { } share) ShowImport(share);
        else Shell.ShowToast(T.Get("get.bad"));
    }

    internal void ShowImport(MixShare share)
    {
        var mixes = MixesOrThrow;
        if (mixes.All.Count(m => m.Kind == MixKind.Custom) >= Mix.MaxCustom) { Shell.ShowToast(T.Get("imp.fullT") + " " + T.Get("imp.fullB")); return; }
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(16), MaxWidth = 672 };
        var status = Views.MixUi.Muted(T.Get("imp.checking", ("done", 0), ("total", share.Channels.Count)));
        // 0.4.6: «2 канали» (nominative); a mix with a rule «Поповнюється сама · N каналів».
        var channelCount = share.Channels.Concat(share.Rule?.Channels ?? []).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        body.Children.Add(new TextBlock { Name = "ImportSub", FontSize = 13, Classes = { "muted" }, TextWrapping = TextWrapping.Wrap,
            Text = share.Rule is not null ? T.Get("imp.subRule", ("channels", T.Plural("bk.nCh", channelCount)))
                : T.Get("imp.sub", ("pics", T.Plural("bk.nPic", share.Pictures.Count)), ("channels", T.Plural("bk.nCh", channelCount))) });
        body.Children.Add(status);
        var add = new Button { Name = "ImportAdd", Classes = { "primary" }, Content = T.Get("imp.go"), IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 48 };
        var cancel = new Button { Name = "ImportCancel", Content = T.Get("set.cancel"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 48 };
        // 0.4.6: the bottom kept in place — «Скасувати» · «Додати», within the body's width (on Windows not the window's).
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*"), MaxWidth = _app.Host.WindowLayout ? 560 : 672, Margin = new Thickness(16, 8, 16, 16) };
        Grid.SetColumn(add, 2);
        buttons.Children.AddRange([cancel, add]);
        var bottom = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = buttons };
        bottom[!Border.BorderBrushProperty] = bottom.GetResourceObservable("Border").ToBinding();
        if (_app.Host.WindowLayout) body.MaxWidth = 560;
        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = body });
        ImportForTests = (null, add);
        PhonePage? page = null;
        page = new PhonePage { Content = root, Title = () => T.Get("imp.title", ("name", share.Name)), NoNav = true, Closed = () => ImportForTests = default,
            BottomInset = inset => buttons.Margin = new Thickness(16, 8, 16, 16 + inset) };
        cancel.Click += (_, _) => Shell.Close(page);
        Shell.Push(page);
        _ = PrepareImportAsync(share, body, status, add, page);
    }

    private async Task PrepareImportAsync(MixShare share, StackPanel body, TextBlock status, Button add, PhonePage page)
    {
        if (_app.Engine.SignedInSource is not { } source) { status.Text = T.Get("imp.signInT") + " " + T.Get("imp.signInB"); return; }
        ImportPlan plan;
        try { plan = await Task.Run(() => MixImport.PrepareAsync(share, source, _app.Engine.Settings.AllChannels)); }
        catch (FloodWaitException ex) { status.Text = T.Get("imp.flood", ("time", DateTimeOffset.Now.AddSeconds(ex.Seconds).ToString("t", T.Culture))); return; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"A shared mix not looked up ({ex.GetType().Name})."); status.Text = T.Get(NetworkErrors.IsNetwork(ex) ? "imp.offline" : "imp.fail"); return; }
        ImportForTests = (plan, add);
        status.IsVisible = false;
        void Section(string label, IReadOnlyList<(string Channel, int Pictures)> list, string? second = null, string brush = "Text")
        {
            if (list.Count == 0) return;
            var t = new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
            t[!TextBlock.ForegroundProperty] = t.GetResourceObservable(brush).ToBinding();
            body.Children.Add(t);
            foreach (var (c, n) in list)
            {
                // A rule's channel has no pictures yet: no number (0.4.6).
                var sub = n == 0 && plan.Rule is not null ? second : T.Plural("bk.nPic", n) + (second is null ? "" : " · " + second);
                var line = new StackPanel { Children = { new TextBlock { Text = "@" + c, FontWeight = FontWeight.Medium } } };
                if (sub is not null) line.Children.Add(Views.MixUi.Muted(sub));
                body.Children.Add(line);
            }
        }
        CheckBox? turn = null;
        var turnTo = ImageOrientation.All;
        if (plan.Rule is { } rule)
        {
            // What it takes (the same words as the mix page's rule row), and the pictures added by hand beside it.
            var summary = Views.MixPageView.RuleSummary(new Mix { Auto = true, Rule = rule });
            var ruleCard = new StackPanel { Name = "ImportRule", Spacing = 2, Children = { new TextBlock { Text = T.Get("imp.rule"), FontSize = 14, FontWeight = FontWeight.SemiBold }, Views.MixUi.Muted(summary) } };
            if (plan.Pictures.Count > 0) ruleCard.Children.Add(Views.MixUi.Muted(T.Plural("imp.manual", plan.Pictures.Count)));
            body.Children.Add(ruleCard);
            // 0.4.8: a rule made for the other kind of screen — its orientation turned for this one (offered, ticked).
            if (MixImport.OtherScreen(rule, _app.Host.WindowLayout) is { } better)
            {
                turn = new CheckBox
                {
                    Name = "ImportTurn", IsChecked = true, MinHeight = 44,
                    Content = new TextBlock { Text = T.Get(better == ImageOrientation.Landscape ? "imp.turnLand" : "imp.turnPort"), TextWrapping = TextWrapping.Wrap },
                };
                body.Children.Add(turn);
                turnTo = better;
            }
        }
        if (plan.Pictures.Count == 0 && plan.Rule is null)
        {
            body.Children.Add(new TextBlock { Text = T.Get("imp.allSkipT"), FontSize = 16, FontWeight = FontWeight.SemiBold });
            body.Children.Add(Views.MixUi.Muted(T.Get("imp.allSkipB")));
            Section(T.Get("imp.skip"), plan.Skipped, T.Get("imp.private"), "Warn");
            return;
        }
        Section(T.Get("imp.willAdd"), plan.ChannelsToAdd);
        Section(T.Get("imp.have"), plan.ChannelsThere);
        Section(T.Get("imp.noFit"), plan.OverLimit, null, "Warn");
        Section(T.Get("imp.skip"), plan.Skipped, T.Get("imp.private"), "Warn");
        if (plan.Rule is not null && plan.Skipped.Count > 0) body.Children.Add(Views.MixUi.Muted(T.Get("imp.ruleSkipB")));
        if (plan.Rule is null && (plan.Skipped.Count > 0 || plan.OverLimit.Count > 0))
            body.Children.Add(new TextBlock { Text = T.Get("imp.result", ("m", plan.Pictures.Count), ("n", share.Pictures.Count)), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
        add.IsEnabled = true;
        add.Click += (_, _) =>
        {
            add.IsEnabled = false;
            var engine = _app.Engine;
            if (plan.ChannelsToAdd.Count > 0)
            {
                var s = engine.Settings;
                var problems = engine.ApplySettings(s with { Channels = [.. s.AllChannels, .. plan.ChannelsToAdd.Select(c => c.Channel)] });
                if (problems.Count > 0) { Shell.ShowToast(T.Get("imp.fail")); add.IsEnabled = true; return; }
            }
            var mixes = MixesOrThrow;
            var name = BackupMerge.FreeName(Backup.CleanName(plan.Name.Length > 0 ? plan.Name : Backup.UnnamedMix), mixes.All);
            // 0.4.6: a rule comes as a rule (it fills itself here); the channels over the limit are not in it.
            var rule = plan.Rule;
            if (rule is not null && turn?.IsChecked == true) rule = MixImport.Turned(rule, turnTo);
            if (rule is not null && plan.OverLimit.Count > 0)
                rule.Channels = [.. rule.Channels.Where(c => !plan.OverLimit.Any(o => string.Equals(o.Channel, c, StringComparison.OrdinalIgnoreCase)))];
            var (error, mix) = mixes.Create(name, rule, auto: rule is not null, plan.Pictures, plan.Fit);
            if (error != MixError.None || mix is null) { Shell.ShowToast(T.Get("imp.fail")); add.IsEnabled = true; return; }
            AppLog.Info($"A shared mix added: {(rule is null ? "" : $"a rule of {rule.Channels.Count} channels, ")}{plan.Pictures.Count} pictures, {plan.ChannelsToAdd.Count} channels added, {plan.Skipped.Count} skipped.");
            Shell.Close(page);
            Shell.ShowToast(T.Get("imp.added", ("name", name)));
            ShowMix(mix.Id);
        };
    }
}

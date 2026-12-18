using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Backups;
using Twp.Core.Mixes;
using Twp.Core.Sharing;

namespace Twp.App;

/// <summary>
/// 0.4.4: «Отримати добірку» — a link pasted (a message with it inside will do), then the import
/// page: what will be added (channels new to the list, the ones there, the ones over the limit, the skipped ones with
/// their pictures) — nothing changes before «Додати». A link opened from outside (laterna://) comes here too.
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>Tests: the import page's plan once it is known, and its «Додати».</summary>
    internal (ImportPlan? Plan, Button? Add) ImportForTests { get; private set; }

    internal void ShowGetMix()
    {
        var box = new TextBox { Name = "GetMixBox", PlaceholderText = T.Get("get.ph"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 72, MaxHeight = 120 };
        var help = Views.MixUi.Muted(T.Get("get.help") + (_app.Host.WindowLayout ? " " + T.Get("get.pasteWin") : ""));
        var bad = new TextBlock { FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        bad[!TextBlock.ForegroundProperty] = bad.GetResourceObservable("Danger").ToBinding();
        var content = new StackPanel { Spacing = 8, Children = { box, help, bad } };
        if (_app.Host.ScanQr is { } scan)
        {
            var scanButton = new Button { Name = "GetMixScan", Classes = { "accent" }, Content = T.Get("get.scan"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 48 };
            scanButton.Click += (_, _) => { Shell.CloseModal(); scan(); };
            content.Children.Insert(0, scanButton);
            content.Children.Insert(1, Views.MixUi.Muted(T.Get("get.or")));
        }
        var cancel = new Button { Name = "GetMixCancel", Content = T.Get("set.cancel") };
        var open = new Button { Name = "GetMixOpen", Classes = { "accent" }, Content = T.Get("get.open") };
        cancel.Click += (_, _) => Shell.CloseModal();
        box.TextChanged += (_, _) => { bad.IsVisible = false; help.IsVisible = true; open.IsEnabled = !string.IsNullOrWhiteSpace(box.Text); };
        open.IsEnabled = false;
        void Open()
        {
            if (MixLink.Decode(box.Text) is not { } share)
            {
                bad.Text = T.Get("get.bad");
                bad.IsVisible = true;
                help.IsVisible = false;
                open.IsEnabled = false;
                return;
            }
            Shell.CloseModal();
            ShowImport(share);
        }
        open.Click += (_, _) => Open();
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter && _app.Host.WindowLayout && open.IsEnabled) { e.Handled = true; Open(); } };
        Shell.ShowModal(Sheet("GetMixSheet", T.Get("mix.get"), content, TwoButtons(cancel, open)), Shell.CloseModal);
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
        body.Children.Add(new TextBlock { Text = T.Plural("mix.count", share.Pictures.Count) + " · " + T.Plural("sh.nCh", share.Channels.Count), FontSize = 13, Classes = { "muted" } });
        body.Children.Add(status);
        var add = new Button { Name = "ImportAdd", Classes = { "accent" }, Content = T.Get("imp.go"), IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 48, Margin = new Thickness(16, 8, 16, 16) };
        var root = new DockPanel();
        DockPanel.SetDock(add, Dock.Bottom);
        root.Children.Add(add);
        root.Children.Add(new ScrollViewer { Content = body });
        ImportForTests = (null, add);
        PhonePage? page = null;
        page = new PhonePage { Content = root, Title = () => T.Get("imp.title", ("name", share.Name)), NoNav = true, Closed = () => ImportForTests = default,
            BottomInset = inset => add.Margin = new Thickness(16, 8, 16, 16 + inset) };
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
                var line = new StackPanel { Children = { new TextBlock { Text = "@" + c, FontWeight = FontWeight.Medium }, Views.MixUi.Muted(T.Plural("bk.nPic", n) + (second is null ? "" : " · " + second)) } };
                body.Children.Add(line);
            }
        }
        if (plan.Pictures.Count == 0)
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
        if (plan.Skipped.Count > 0 || plan.OverLimit.Count > 0)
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
            var name = BackupMerge.FreeName(Backup.CleanName(plan.Name.Length > 0 ? plan.Name : T.Get("mix.get")), mixes.All);
            var (error, mix) = mixes.Create(name, null, auto: false, plan.Pictures, plan.Fit);
            if (error != MixError.None || mix is null) { Shell.ShowToast(T.Get("imp.fail")); add.IsEnabled = true; return; }
            AppLog.Info($"A shared mix added: {plan.Pictures.Count} pictures, {plan.ChannelsToAdd.Count} channels added, {plan.Skipped.Count} skipped.");
            Shell.Close(page);
            Shell.ShowToast(T.Get("imp.added", ("name", name)));
            ShowMix(mix.Id);
        };
    }
}

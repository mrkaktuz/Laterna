using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.App.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Backups;

namespace Twp.App;

/// <summary>
/// 0.4.4: the page of backups in «Збережене» (every device's, the newest first) and the way back from
/// one — «Додати до наявного» (by default) or «Замінити все», each with what it changes said before the choice.
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>Tests: the backups' page now (null — not open).</summary>
    internal StackPanel? BackupsListForTests { get; private set; }

    internal void ShowBackups()
    {
        var rows = new StackPanel { Name = "BackupRows" };
        var state = new StackPanel { Name = "BackupsState", Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16, 32) };
        var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true, Child = rows, IsVisible = false };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("Border").ToBinding();
        var content = new StackPanel { Spacing = 12, Margin = new Thickness(16), MaxWidth = 672, Children = { state, card, MixUi.Hint("BackupsFind", T.Get("bk.find"), default) } };
        BackupsListForTests = rows;
        PhonePage? page = null;
        page = new PhonePage { Content = new ScrollViewer { Content = content }, Title = () => T.Get("bk.listT"), NoNav = true, Closed = () => BackupsListForTests = null };
        Shell.Push(page);
        _ = LoadBackupsAsync(rows, state, card);
    }

    private async Task LoadBackupsAsync(StackPanel rows, StackPanel state, Border card)
    {
        void State(string icon, string title, string? body, Action? retry = null)
        {
            state.Children.Clear();
            state.Children.Add(MixUi.Icon(icon, 48, "Muted"));
            state.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            if (body is not null) state.Children.Add(new TextBlock { Text = body, FontSize = 13, LineHeight = 18, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Classes = { "muted" } });
            if (retry is not null)
            {
                var b = new Button { Name = "BackupsRetry", Content = T.Get("login.retry"), HorizontalAlignment = HorizontalAlignment.Center };
                b.Click += (_, _) => _ = LoadBackupsAsync(rows, state, card);
                state.Children.Add(b);
            }
            state.IsVisible = true;
        }
        card.IsVisible = false;
        State("Icon.loader", T.Get("bk.loading"), null);
        IReadOnlyList<SavedFile> list;
        try { list = await Task.Run(() => _app.Host.Backups.ListAsync()); }
        catch (FloodWaitException ex) { State("Icon.hourglass", T.Get("bk.errT"), T.Get("bk.waitList", ("time", DateTimeOffset.Now.AddSeconds(ex.Seconds).ToString("t", T.Culture))), null); return; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Backups not listed ({ex.GetType().Name}).");
            State("Icon.wifiOff", T.Get("bk.errT"), T.Get("bk.errB"), () => { });
            return;
        }
        if (list.Count == 0) { State("Icon.archive", T.Get("bk.emptyT"), T.Get("bk.emptyB")); return; }
        state.IsVisible = false;
        rows.Children.Clear();
        foreach (var f in list)
        {
            if (rows.Children.Count > 0) { var l = new Border { Height = 1 }; l[!Border.BackgroundProperty] = l.GetResourceObservable("Border").ToBinding(); rows.Children.Add(l); }
            rows.Children.Add(BackupRow(f));
        }
        card.IsVisible = true;
    }

    private Button BackupRow(SavedFile f)
    {
        var device = DeviceOf(f.Caption);
        var title = new TextBlock { Text = device, FontSize = 14, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap };
        var sub = MixUi.Muted(SettingsView.When(f.Date));
        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, sub } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        var face = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Child = MixUi.Icon(device.StartsWith("Windows", StringComparison.Ordinal) ? "Icon.monitor" : "Icon.phone", 20, "Accent") };
        ((Control)face.Child!).HorizontalAlignment = HorizontalAlignment.Center;
        face[!Border.BackgroundProperty] = face.GetResourceObservable("AccentSoft").ToBinding();
        var chev = MixUi.Icon("Icon.right", 20, "Muted");
        Grid.SetColumn(col, 1);
        Grid.SetColumn(chev, 2);
        grid.Children.AddRange([face, col, chev]);
        var row = new Button { Name = $"Backup_{f.MessageId}", Classes = { "free-content" }, MinHeight = 76, Padding = new Thickness(14, 10), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default, Content = grid };
        Avalonia.Automation.AutomationProperties.SetName(row, $"{device}, {sub.Text}");
        row.Click += (_, _) => _ = OpenBackupAsync(f);
        return row;
    }

    /// <summary>The device line of a backup's caption (the second line, after its label); the file's name otherwise.</summary>
    internal static string DeviceOf(string caption)
    {
        var lines = caption.Split('\n');
        if (lines.Length > 1 && lines[1].IndexOf(':') is var at and > 0 && at < lines[1].Length - 1) return lines[1][(at + 1)..].Trim();
        return T.Get("bk.winBare");
    }

    private async Task OpenBackupAsync(SavedFile f)
    {
        Shell.ShowToast(T.Get("bk.openLoading"));
        BackupData? data;
        BackupProblem problem;
        try { (data, problem) = await Task.Run(() => _app.Host.Backups.OpenAsync(f)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Backup not opened ({ex.GetType().Name})."); Shell.ShowToast(T.Get("bk.failOther")); return; }
        if (data is null) { Shell.ShowToast(T.Get(problem == BackupProblem.Newer ? "bk.newer" : "bk.bad")); return; }
        Shell.CloseToast(); // «Відкриваю копію…» never stays over the sheet
        ShowRestore(f, data);
    }

    /// <summary>Tests: the open restore sheet's ways (Add, Replace) and its main button.</summary>
    internal (RadioButton Add, RadioButton Replace, Button Go)? RestoreForTests { get; private set; }

    private void ShowRestore(SavedFile f, BackupData backup)
    {
        var host = _app.Host;
        var now = host.BackupNow(_app.Engine);
        var (_, report) = BackupMerge.Add(now, backup);
        var replaced = BackupMerge.Replace(now, backup);
        static string Names(IEnumerable<string> names, bool channels)
        {
            var list = names.Select(n => channels ? "@" + n : $"«{n}»").ToList();
            return list.Count <= 3 ? string.Join(", ", list) : string.Join(", ", list.Take(3)) + " " + T.Get("bk.more", ("n", list.Count - 3));
        }
        TextBlock Line(string text, string brush = "Text") { var t = new TextBlock { Text = text, FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap }; t[!TextBlock.ForegroundProperty] = t.GetResourceObservable(brush).ToBinding(); return t; }
        var addSum = new StackPanel { Spacing = 4, Margin = new Thickness(28, 4, 0, 0) };
        if (report.ChannelsAdded.Count > 0) addSum.Children.Add(Line(T.Get("bk.sChAdd", ("names", Names(report.ChannelsAdded, true)))));
        if (report.MixesAdded.Count > 0) addSum.Children.Add(Line(T.Get("bk.sMxAdd", ("names", Names(report.MixesAdded, false)))));
        if (report.HiddenAdded > 0) addSum.Children.Add(Line(T.Get("bk.sHide", ("n", report.HiddenAdded))));
        if (report.ChannelsOverLimit.Count > 0) addSum.Children.Add(Line(T.Get("bk.sNoFit", ("names", Names(report.ChannelsOverLimit, true))), "Warn"));
        if (report.MixesOverLimit.Count > 0) addSum.Children.Add(Line(T.Get("bk.sMxNoFit", ("names", Names(report.MixesOverLimit, false))), "Warn"));
        if (addSum.Children.Count == 0) addSum.Children.Add(Line(T.Get("bk.sNothing"), "Muted"));
        var gone = now.Channels.Where(c => !replaced.Channels.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        var goneMixes = now.Mixes.Where(m => m.Kind == Twp.Core.Mixes.MixKind.Custom && !replaced.Mixes.Any(x => x.Id == m.Id)).Select(m => m.Name).ToList();
        var repSum = new StackPanel { Spacing = 4, Margin = new Thickness(28, 4, 0, 0) };
        if (gone.Count > 0) repSum.Children.Add(Line(T.Get("bk.sChGone", ("names", Names(gone, true)))));
        if (goneMixes.Count > 0) repSum.Children.Add(Line(T.Get("bk.sMxGone", ("names", Names(goneMixes, false)))));
        repSum.Children.Add(Line(T.Get("bk.sKeep"), "Muted"));
        var add = new RadioButton { Name = "RestoreAdd", GroupName = "restore", IsChecked = true, Content = T.Get("bk.add"), FontWeight = FontWeight.Medium };
        var rep = new RadioButton { Name = "RestoreReplace", GroupName = "restore", Content = T.Get("bk.replace"), FontWeight = FontWeight.Medium };
        TextBlock Help(string key) { var h = MixUi.Muted(T.Get(key)); h.Margin = new Thickness(0, -4, 0, 2); return h; }
        addSum.Children.Insert(0, Help("bk.addHelp"));
        repSum.Children.Insert(0, Help("bk.replaceHelp"));
        var problem = new TextBlock { FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        problem[!TextBlock.ForegroundProperty] = problem.GetResourceObservable("Danger").ToBinding();
        var content = new StackPanel { Spacing = 12, Children = { add, addSum, rep, repSum, problem } };
        var cancel = new Button { Name = "RestoreCancel", Content = T.Get("set.cancel") };
        var go = new Button { Name = "RestoreGo", Classes = { "primary" }, Content = T.Get("bk.goAdd") };
        add.IsCheckedChanged += (_, _) => go.Content = T.Get(add.IsChecked == true ? "bk.goAdd" : "bk.replace");
        cancel.Click += (_, _) => Shell.CloseModal();
        go.Click += async (_, _) =>
        {
            var replace = rep.IsChecked == true;
            go.IsEnabled = cancel.IsEnabled = add.IsEnabled = rep.IsEnabled = false;
            problem.IsVisible = false;
            if (replace) go.Content = T.Get("bk.preCopy");
            try
            {
                var result = await Task.Run(() => host.Backups.RestoreAsync(backup, replace, ApplyBackup));
                Shell.CloseModal();
                Shell.ShowToast(replace ? T.Get("bk.replaced")
                    : T.Get("bk.added", ("what", string.Join(", ", new[] { report.ChannelsAdded.Count > 0 ? T.Plural("bk.nCh", report.ChannelsAdded.Count) : null,
                        report.MixesAdded.Count > 0 ? T.Plural("bk.nMx", report.MixesAdded.Count) : null }.Where(x => x is not null)))));
                Update();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                AppLog.Warn($"Backup not restored ({ex.GetType().Name}).");
                problem.Text = T.Get(replace ? "bk.preFail" : "bk.failRestore");
                problem.IsVisible = true;
                go.IsEnabled = cancel.IsEnabled = add.IsEnabled = rep.IsEnabled = true;
                go.Content = T.Get(replace ? "bk.replace" : "bk.goAdd");
            }
        };
        RestoreForTests = (add, rep, go);
        Shell.ShowModal(Sheet("RestoreSheet", T.Get("bk.restore"), content, TwoButtons(cancel, go), sub: $"{DeviceOf(f.Caption)} · {SettingsView.When(f.Date)}"), Shell.CloseModal);
    }

    /// <summary>A backup's way back written to the stores: the channels, the mixes, «Не показувати», the photo choices.</summary>
    internal void ApplyBackup(BackupData r)
    {
        var engine = _app.Engine;
        var s = engine.Settings;
        var problems = engine.ApplySettings(s with { Channels = [.. r.Channels], Channel = r.Channels.FirstOrDefault() ?? s.Channel, Sources = r.Sources });
        if (problems.Count > 0) throw new InvalidOperationException($"The backup's channels not taken ({problems[0].Error}).");
        _app.Host.Mixes?.ReplaceAll(r.Mixes);
        engine.SetHidden(r.Hidden);
        foreach (var (channel, on) in r.Photos ?? []) engine.ChoosePhotos(channel, on);
        AppLog.Info($"A backup restored: {r.Channels.Count} channels, {r.Mixes.Count} mixes.");
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Twp.App.Controls;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Mixes;
using Screens = Twp.Core.Mixes.Screens;

namespace Twp.App.Views;

/// <summary>
/// 0.3.0: the "Channels" tab — the sync's state and "Update", the channels with "N pictures in M
/// mixes" (or their problem), "Add channel".
/// </summary>
public sealed class ChannelsView : UserControl
{
    private readonly AppController _app;
    private readonly Screens _screens;
    private readonly MixStore _mixes;
    private readonly StackPanel _rows = new() { Name = "ChannelRows" };
    private readonly StackPanel _body;
    private readonly Grid _bgHint = MixUi.Hint("ChannelsBgHint", "", new Thickness(4, 12, 4, 0));
    private readonly ScrollViewer _scroll;
    private readonly TextBlock _status = new() { Name = "ChannelsStatus", FontSize = 13, LineHeight = 18, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly LineIcon _spinner = new() { Size = 16, VerticalAlignment = VerticalAlignment.Center, Classes = { "spin" } };
    private readonly Button _refresh = new() { Name = "RefreshButton", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, Padding = new Thickness(12, 0) };
    private readonly Dictionary<string, Bitmap?> _avatars = new(StringComparer.OrdinalIgnoreCase);
    private readonly StatusLine _statusLine;

    /// <summary>The status line (tests).</summary>
    internal StatusLine StatusLineForTests => _statusLine;

    /// <summary>A long @name in the status line: cut in the middle (a narrow phone — shorter).</summary>
    private int NameMax => Bounds.Width is > 0 and < 380 ? 14 : 22;
    private string _key = "";
    private readonly Dictionary<string, ContentControl> _indexHosts = new(StringComparer.OrdinalIgnoreCase);

    public ChannelsView(AppController app, Screens screens, MixStore mixes)
    {
        _app = app;
        _screens = screens;
        _mixes = mixes;
        Name = "ChannelsView";
        _status[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Muted").ToBinding();
        _spinner[!LineIcon.DataProperty] = this.GetResourceObservable("Icon.loader").ToBinding();
        _spinner[!LineIcon.ForegroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        var refreshText = new TextBlock { Text = T.Get("home.refresh"), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Medium };
        _refresh.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { MixUi.Icon("Icon.refresh", 16, "Accent"), refreshText } };
        refreshText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("Accent").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(_refresh, T.Get("home.refreshName"));
        _refresh.Click += async (_, _) =>
        {
            try { await _app.Engine.SyncNowAsync(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Sync not started ({ex.GetType().Name})."); }
        };
        var statusRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6, MinHeight = 48 };
        Grid.SetColumn(_status, 1);
        Grid.SetColumn(_refresh, 2);
        statusRow.Children.AddRange([_spinner, _status, _refresh]);
        var card = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), ClipToBounds = true, Child = _rows };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("Border").ToBinding();
        // 0.4.6: the status line in the row's place (the row is under it, shown when nothing works).
        _statusLine = new StatusLine(statusRow,
            () => StatusNow.Of(_app.Engine.Activity, _app.Engine.Fill, _app.Host.BackupSending, _app.Engine.Settings.CacheLimitGb, NameMax),
            () => _app.Engine.Status.LastSync, () => DateTimeOffset.UtcNow);
        if (_app.Host.NotificationsAllowed is { } allowed && _app.Host.AskNotifications is { } ask)
        {
            var marker = Path.Combine(_app.Host.Paths.Root, "shade-offer.done");
            _statusLine.OfferShade(() => !allowed() && !File.Exists(marker), ask, () =>
            {
                try { File.WriteAllText(marker, ""); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            });
        }
        _body = new StackPanel { Margin = new Thickness(16, 0, 16, 16), Children = { _statusLine, card, _bgHint } };
        _scroll = new ScrollViewer { Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Content = _scroll;
        _mixes.Changed += OnChanged;
        _screens.Changed += OnChanged;
        _app.Host.BackupSendingChanged += OnBackup;
    }

    private void OnBackup() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (!_closed) _statusLine.Update(); });

    public event Action<string>? ChannelRequested;
    public event Action? AddRequested;

    private void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { _key = ""; Update(); });

    private bool _closed;

    public void OnClosed()
    {
        _closed = true;
        _avatarsCts.Cancel();
        _mixes.Changed -= OnChanged;
        _screens.Changed -= OnChanged;
        _app.Host.BackupSendingChanged -= OnBackup;
        foreach (var b in _avatars.Values) b?.Dispose();
        _avatars.Clear();
    }

    /// <summary>0.3.2: the background download's banner at the top.</summary>
    internal void SetDownloadBanner(Control banner)
    {
        banner.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Insert(0, banner);
    }

    public void SetBottomInset(double inset) => _body.Margin = new Thickness(16, 0, 16, 16 + inset);

    public void ScrollToTop() => _scroll.Offset = default;

    internal bool? SyncForTests { get; set; }

    /// <summary>"N pictures in M mixes" of a channel: its pictures in at least one mix (not downloaded ones too, no hidden ones) and the mixes that have one.</summary>
    internal static (int Pictures, int Mixes) InMixes(Screens screens, MixStore mixes, string channel) =>
        AllInMixes(screens, mixes, [channel]).GetValueOrDefault(channel);

    /// <summary>
    /// 0.3.2: the same for every channel with each mix's pictures worked out once (it was
    /// once per channel and mix — the list did it on every change of the engine).
    /// </summary>
    internal static Dictionary<string, (int Pictures, int Mixes)> AllInMixes(Screens screens, MixStore mixes, IEnumerable<string> channels)
    {
        var keys = channels.ToDictionary(c => c, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.OrdinalIgnoreCase);
        var counts = keys.Keys.ToDictionary(c => c, _ => 0, StringComparer.OrdinalIgnoreCase);
        foreach (var mix in mixes.All)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in screens.PicturesOf(mix))
            {
                if (!keys.TryGetValue(i.Channel, out var set)) continue;
                set.Add(i.Key);
                if (seen.Add(i.Channel)) counts[i.Channel]++;
            }
        }
        return keys.ToDictionary(kv => kv.Key, kv => (kv.Value.Count, counts[kv.Key]), StringComparer.OrdinalIgnoreCase);
    }

    internal static string InMixesText(int n, int m) =>
        n == 0 ? T.Get("ch.inMixes0") : T.Plural("ch.inMixes", n, ("mixes", T.Plural("ch.mixesLoc", m)));

    private bool _fetchingAvatars;
    private DateTimeOffset? _avatarsFor;
    private readonly CancellationTokenSource _avatarsCts = new();

    /// <summary>
    /// The channels' photos: downloaded once (and again after a sync that may have learned a new version) — the list
    /// shows them without the channel's page being opened first.
    /// </summary>
    private async Task FetchAvatarsAsync()
    {
        if (_fetchingAvatars) return;
        _fetchingAvatars = true;
        var changed = false;
        try
        {
            foreach (var channel in _app.Engine.Settings.AllChannels.ToList())
            {
                if (_closed || _avatarsCts.IsCancellationRequested) return;
                try
                {
                    var before = _app.Engine.StoredAvatar(channel);
                    var path = await _app.Engine.GetAvatarAsync(channel, _avatarsCts.Token);
                    if (path is not null && path != before) changed = true;
                }
                catch (OperationCanceledException) { return; }
                catch (FloodWaitException) { return; }
                catch (Twp.Core.Engine.GalleryUnavailableException) { return; }
                catch (Exception ex) when (ex is IOException or TimeoutException) { AppLog.Warn($"Channel avatars not loaded ({ex.GetType().Name})."); return; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Channel avatar not loaded ({ex.GetType().Name})."); }
            }
        }
        finally
        {
            _fetchingAvatars = false;
            if (changed && !_closed) { _key = ""; Update(); }
        }
    }

    public void Update()
    {
        if (_closed) return; // a change posted before the page went: nothing to show, no avatars to decode
        var st = _app.Engine.Status;
        var avatarsKey = st.LastSync ?? DateTimeOffset.MinValue;
        if (SyncForTests is null && avatarsKey != _avatarsFor && !_fetchingAvatars)
        {
            _avatarsFor = avatarsKey;
            _ = FetchAvatarsAsync();
        }
        var sync = SyncForTests ?? _app.Sync.Shown;
        _spinner.IsVisible = false;                                                         // 0.4.6: the status line says it
        _status.Text = st.LastSync is { } ls ? T.Get("set.statusTime", ("time", T.Time(ls))) : "";
        _statusLine.Update();
        _refresh.IsEnabled = !sync && st.State is EngineState.Ok or EngineState.Empty or EngineState.Sync;
        var channels = _app.Engine.Settings.AllChannels;
        // 0.3.5: the channels update by themselves (no need to tap «Оновити» every time).
        var set = _app.Engine.Settings;
        _bgHint.IsVisible = channels.Count > 0;
        if (_bgHint.Children[1] is TextBlock bg)
            bg.Text = T.Get(set.SyncNetwork == Twp.Core.Settings.SyncNetwork.WifiOnly && !_app.Host.WindowLayout ? "ch.bgHint" : "ch.bgHintAny", ("h", set.SyncHours));
        var counts = AllInMixes(_screens, _mixes, channels);
        // 0.3.2: the index line changes with every page of the deep index — it is updated
        // in its row; the rows are made again only when something else changed (a new row had no place yet, and the
        // tour's card pointing at it jumped to the corner).
        foreach (var c in channels)
            if (_indexHosts.TryGetValue(c, out var host) && host.Tag as string != MixUi.IndexKey(_app.Engine, c))
            {
                host.Tag = MixUi.IndexKey(_app.Engine, c);
                host.Content = st.ChannelProblems.ContainsKey(c) ? null : MixUi.IndexLine(_app.Engine, c);
            }
        var key = string.Join("|", channels.Select(c => $"{c}:{counts[c]}:{_app.Engine.TitleOf(c)}:{(st.ChannelProblems.TryGetValue(c, out var p) ? p.ToString() : "-")}:{_app.Engine.StoredAvatar(c)}"));
        if (key == _key) return;
        _key = key;
        _rows.Children.Clear();
        _rowsBy.Clear();
        _indexHosts.Clear();
        foreach (var c in channels)
        {
            if (_rows.Children.Count > 0) _rows.Children.Add(Line());
            _rows.Children.Add(Row(c, counts[c], st.ChannelProblems.TryGetValue(c, out var problem) ? problem : null));
        }
        if (_rows.Children.Count > 0) _rows.Children.Add(Line());
        var full = channels.Count >= Twp.Core.Settings.TwpSettings.MaxChannels;
        var text = new TextBlock { Text = T.Get("ch.add"), FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        text[!TextBlock.ForegroundProperty] = text.GetResourceObservable(full ? "Muted" : "Accent").ToBinding();
        var plus = MixUi.Icon("Icon.plus", 24, full ? "Muted" : "Accent");
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("40,*"), ColumnSpacing = 12 };
        Grid.SetColumn(text, 1);
        g.Children.AddRange([plus, text]);
        var add = new Button { Name = "ChannelAdd", Classes = { "free-content" }, MinHeight = 56, Padding = new Thickness(14, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default, Content = g, IsEnabled = !full };
        add.Click += (_, _) => AddRequested?.Invoke();
        _rows.Children.Add(add);
    }

    private static Border Line()
    {
        var l = new Border { Height = 1 };
        l[!Border.BackgroundProperty] = l.GetResourceObservable("Border").ToBinding();
        return l;
    }

    private string? _open;
    private readonly Dictionary<string, Button> _rowsBy = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Windows 0.4.4: the channel open beside the list (null: none) — its row marked, also after the list is built again.</summary>
    internal void Highlight(string? channel)
    {
        _open = channel;
        foreach (var (c, row) in _rowsBy) MixUi.MarkOpen(row, string.Equals(c, channel, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Tests: the channels whose rows are marked open.</summary>
    internal IReadOnlyList<string> OpenRowsForTests => [.. _rowsBy.Where(r => r.Value.Classes.Contains("open")).Select(r => r.Key)];

    private Button Row(string channel, (int Pictures, int Mixes) count, ChannelProblem? problem)
    {
        var title = _app.Engine.TitleOf(channel);
        var broken = problem is ChannelProblem.NotFound or ChannelProblem.Protected;
        var avatar = Avatar(channel, title, broken, 40);
        var titled = !broken && !string.IsNullOrWhiteSpace(title);
        var name = new TextBlock { Text = titled ? title : "@" + channel, FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis,
            Classes = { "may-trim" } };
        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (titled) col.Children.Add(new TextBlock { Text = "@" + channel, FontSize = 12, LineHeight = 16, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "muted", "may-trim" } });
        var (n, m) = count;
        var counter = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4, Margin = new Thickness(0, 2, 0, 0) };
        var counterText = new TextBlock { Name = "InMixes", Text = InMixesText(n, m), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Classes = { "may-wrap" } };
        counterText[!TextBlock.ForegroundProperty] = counterText.GetResourceObservable(n > 0 ? "Text" : "Muted").ToBinding();
        Grid.SetColumn(counterText, 1);
        counter.Children.AddRange([MixUi.Icon("Icon.layers", 16, n > 0 ? "Accent" : "Muted"), counterText]);
        col.Children.Add(counter);
        var indexHost = new ContentControl { Tag = MixUi.IndexKey(_app.Engine, channel), Content = problem is null ? MixUi.IndexLine(_app.Engine, channel) : null };
        _indexHosts[channel] = indexHost;
        col.Children.Add(indexHost);
        if (problem is { } p)
        {
            var pr = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4, Margin = new Thickness(0, 2, 0, 0) };
            // 0.3.2: a failure of one sync is not "not found" (it is tried again).
            var failed = p == ChannelProblem.Failed;
            var prText = new TextBlock { Text = T.Get(p == ChannelProblem.Protected ? "ch.protected" : failed ? "ch.failed" : "ch.notFound"), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Classes = { "may-wrap" } };
            prText[!TextBlock.ForegroundProperty] = prText.GetResourceObservable(failed ? "Warn" : "Danger").ToBinding();
            Grid.SetColumn(prText, 1);
            pr.Children.AddRange([MixUi.Icon("Icon.alert", 16, failed ? "Warn" : "Danger"), prText]);
            col.Children.Add(pr);
        }
        var chev = MixUi.Icon("Icon.right", 20, "Muted");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        Grid.SetColumn(col, 1);
        Grid.SetColumn(chev, 2);
        grid.Children.AddRange([avatar, col, chev]);
        var row = new Button { Name = $"Channel_{channel}", Classes = { "free-content" }, MinHeight = 72, Padding = new Thickness(14, 10, 10, 10), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = default, CornerRadius = default, Content = grid };
        Avalonia.Automation.AutomationProperties.SetName(row, $"{(titled ? title + ", " : "")}@{channel}. {counterText.Text}");
        row.Click += (_, _) => ChannelRequested?.Invoke(channel);
        _rowsBy[channel] = row;
        if (string.Equals(channel, _open, StringComparison.OrdinalIgnoreCase)) MixUi.MarkOpen(row, true);
        return row;
    }

    /// <summary>A channel's photo (from the cache) or its first letter; a broken channel — the alert sign.</summary>
    internal Border Avatar(string channel, string? title, bool problem, double size)
    {
        var avatar = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
        avatar[!Border.BackgroundProperty] = avatar.GetResourceObservable(problem ? "DangerSoft" : "AccentSoft").ToBinding();
        if (problem) { var a = MixUi.Icon("Icon.alert", 20, "Danger"); a.HorizontalAlignment = HorizontalAlignment.Center; avatar.Child = a; return avatar; }
        avatar.Child = new TextBlock { Text = System.Globalization.StringInfo.GetNextTextElement(string.IsNullOrWhiteSpace(title) ? channel : title).ToUpperInvariant(), FontSize = size * 0.4,
            FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (_app.Engine.StoredAvatar(channel) is { } file)
        {
            if (!_avatars.TryGetValue(file, out var bitmap))
            {
                try { using var fs = File.OpenRead(file); bitmap = Bitmap.DecodeToWidth(fs, (int)(size * 2)); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Avatar not shown ({ex.GetType().Name})."); bitmap = null; }
                _avatars[file] = bitmap;
            }
            if (bitmap is not null) avatar.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        }
        return avatar;
    }
}

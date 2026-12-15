using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Twp.Core.Engine;

namespace Twp.App.Views;

/// <summary>
/// Windows 0.4.1: «Тека кешу» in the disk card — the folder (the default one marked), «Перенести…»,
/// the refusals under the row, the move's progress with «Зупинити», what is left after it; the banner of a gone drive at
/// the top of the page.
/// </summary>
public partial class SettingsView
{
    /// <summary>The folder can take the cache: the page asks first (target, the cache's size).</summary>
    public event Action<string, long>? MoveCacheRequested;

    /// <summary>«Повернути типову теку» on the banner of a gone drive.</summary>
    public event Action? ResetCacheRequested;

    /// <summary>Tests: the folder «picked» (null — the picker was closed).</summary>
    internal static Func<string?>? PickFolderForTests { get; set; }

    private TextBlock? _cacheDirValue;
    private Button? _cacheMove, _cacheStop, _clearCache;
    private ProgressBar? _cacheBar;
    private TextBlock? _cacheHint;
    private Border? _cacheNote;
    private (string Kind, string Text)? _cacheRefusal;
    private ContentControl? _goneSlot;

    /// <summary>The row under «Місце на диску».</summary>
    private Control CacheFolderRow(Button clear)
    {
        _clearCache = clear;
        var title = new TextBlock { Text = T.Get("win.cacheDir"), FontSize = 14, FontWeight = FontWeight.Medium };
        _cacheDirValue = new TextBlock { Name = "CacheDirValue", FontSize = 12, LineHeight = 16, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        _cacheBar = new ProgressBar { Name = "CacheMoveBar", Height = 4, MinHeight = 4, MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Stretch, Minimum = 0, Maximum = 1,
            Margin = new Thickness(0, 6, 0, 0), IsVisible = false };
        _cacheBar[!ProgressBar.ForegroundProperty] = _cacheBar.GetResourceObservable("Accent").ToBinding();
        _cacheHint = new TextBlock { Name = "CacheMoveHint", Text = T.Get("win.cacheMoveHint"), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0), IsVisible = false };
        _cacheHint[!TextBlock.ForegroundProperty] = _cacheHint.GetResourceObservable("Muted").ToBinding();
        _cacheMove = new Button { Name = "CacheMove", MinHeight = 44, Classes = { "outline" }, VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { MixUi.Icon("Icon.folder", 16, "Text"), new TextBlock { Text = T.Get("win.cacheMove"), VerticalAlignment = VerticalAlignment.Center } } } };
        _cacheMove.Click += (_, _) => _ = PickCacheFolderAsync();
        _cacheStop = new Button { Name = "CacheStop", MinHeight = 44, Classes = { "outline" }, VerticalAlignment = VerticalAlignment.Center, Content = T.Get("win.cacheStop"), IsVisible = false };
        _cacheStop.Click += (_, _) => _app.StopCacheMove();
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { title, _cacheDirValue, _cacheBar, _cacheHint } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        var buttons = new Panel { Children = { _cacheMove, _cacheStop } };
        Grid.SetColumn(buttons, 1);
        grid.Children.AddRange([texts, buttons]);
        _cacheNote = new Border { Name = "CacheNote", IsVisible = false };
        _app.CacheMoveChanged += ShowCacheFolder;
        DetachedFromVisualTree += (_, _) => _app.CacheMoveChanged -= ShowCacheFolder;
        AttachedToVisualTree += (_, _) => { _app.CacheMoveChanged -= ShowCacheFolder; _app.CacheMoveChanged += ShowCacheFolder; ShowCacheFolder(); };
        var line = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 4) };
        line[!Border.BackgroundProperty] = line.GetResourceObservable("Border").ToBinding();
        ShowCacheFolder();
        return new StackPanel { Name = "CacheFolderSection", Spacing = 6, Children = { line, grid, _cacheNote } };
    }

    /// <summary>The banner of a gone drive at the top of the page (empty otherwise).</summary>
    private Control CacheGoneSlot()
    {
        _goneSlot = new ContentControl { Name = "CacheGoneSlot", Margin = new Thickness(0, 0, 0, 0) };
        return _goneSlot;
    }

    private void ShowCacheFolder()
    {
        if (_cacheDirValue is null) return;
        var paths = _app.Host.Paths;
        var moving = _app.CacheMoving;
        if (moving is { } stage)
        {
            var (done, total) = _app.CacheMoveDone;
            _cacheDirValue.Text = stage switch
            {
                CacheMoveStage.Copying => T.Get("win.cacheMoving", ("done", TrayController.Gb(done)), ("total", TrayController.Gb(total))),
                CacheMoveStage.Checking => T.Get("win.cacheChecking"),
                _ => T.Get("win.cacheCleaning"),
            };
            _cacheDirValue[!TextBlock.ForegroundProperty] = _cacheDirValue.GetResourceObservable("Text").ToBinding();
            ToolTip.SetTip(_cacheDirValue, null);
            _cacheBar!.IsVisible = true;
            _cacheBar.IsIndeterminate = stage != CacheMoveStage.Copying;
            _cacheBar.Value = total > 0 ? Math.Clamp(done / (double)total, 0, 1) : 0;
            _cacheHint!.IsVisible = true;
            _cacheMove!.IsVisible = false;
            _cacheStop!.IsVisible = stage == CacheMoveStage.Copying;
            _cacheRefusal = null;
        }
        else
        {
            var dir = paths.CacheDir;
            _cacheDirValue.Text = paths.CacheMoved ? dir : T.Get("win.cacheDirDef", ("path", dir));
            _cacheDirValue[!TextBlock.ForegroundProperty] = _cacheDirValue.GetResourceObservable("Muted").ToBinding();
            ToolTip.SetTip(_cacheDirValue, dir);
            _cacheBar!.IsVisible = false;
            _cacheHint!.IsVisible = false;
            _cacheMove!.IsVisible = true;
            _cacheMove.IsEnabled = !_app.CacheGone;
            _cacheStop!.IsVisible = false;
        }
        // While moving: «Очистити кеш» and the limit wait.
        if (_clearCache is not null) _clearCache.IsEnabled = moving is null;
        CacheGb.IsEnabled = moving is null;
        ShowCacheNote();
        if (_goneSlot is not null)
        {
            var gone = _app.CacheGone;
            if (gone && _goneSlot.Content is null) { _goneSlot.Content = CacheGoneBanner.Build(_app, () => ResetCacheRequested?.Invoke()); _goneSlot.Margin = new Thickness(0, 0, 0, 16); }
            else if (!gone && _goneSlot.Content is not null) { _goneSlot.Content = null; _goneSlot.Margin = default; }
        }
    }

    /// <summary>One note under the row: a refusal of the folder picked, or how the last move ended.</summary>
    private void ShowCacheNote()
    {
        if (_cacheNote is null) return;
        (string Icon, string Brush, string Text, bool Close)? note = null;
        if (_cacheRefusal is { } r) note = r.Kind == "same" ? ("Icon.info", "Muted", r.Text, false) : ("Icon.alert", "Danger", r.Text, false);
        else if (_app.CacheMoving is null && _app.CacheMoveProblem is { } p)
            note = p.Kind switch
            {
                "oldLeft" => ("Icon.warn", "Warn", T.Get("win.cacheOldLeft", ("path", p.Arg)), true),
                "failSpace" => ("Icon.alert", "Danger", T.Get("win.cacheFailSpace", ("disk", p.Arg)), false),
                _ => ("Icon.alert", "Danger", T.Get("win.cacheFail"), false),
            };
        if (note is not { } n) { _cacheNote.IsVisible = false; _cacheNote.Child = null; return; }
        var text = new TextBlock { Name = "CacheNoteText", Text = n.Text, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        text[!TextBlock.ForegroundProperty] = text.GetResourceObservable(n.Brush).ToBinding();
        var icon = MixUi.Icon(n.Icon, 16, n.Brush);
        icon.VerticalAlignment = VerticalAlignment.Top;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6 };
        Grid.SetColumn(text, 1);
        grid.Children.AddRange([icon, text]);
        if (n.Close)
        {
            var close = new Button { Name = "CacheNoteClose", Width = 32, Height = 32, Padding = default, Classes = { "free-content" }, Background = Brushes.Transparent, BorderThickness = default,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = MixUi.Icon("Icon.x", 16, "Muted") };
            Avalonia.Automation.AutomationProperties.SetName(close, T.Get("set.cancel"));
            close.Click += (_, _) => _app.DismissCacheMoveProblem();
            Grid.SetColumn(close, 2);
            grid.Children.Add(close);
        }
        Avalonia.Automation.AutomationProperties.SetLiveSetting(text, Avalonia.Automation.AutomationLiveSetting.Polite);
        _cacheNote.Child = grid;
        _cacheNote.IsVisible = true;
    }

    /// <summary>The system's folder picker («Куди перенести кеш Laterna»), then the checks; a folder that fits — the question.</summary>
    private async Task PickCacheFolderAsync()
    {
        string? picked;
        if (PickFolderForTests is { } test) picked = test();
        else
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = T.Get("win.cachePick"), AllowMultiple = false });
            picked = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        }
        if (picked is null) return;
        var (refusal, target, need, free) = _app.CheckCacheFolder(picked);
        var disk = AppController.DiskOf(target);
        _cacheRefusal = refusal switch
        {
            CacheMoveRefusal.ReadOnly => ("ro", T.Get("win.cacheErrRO")),
            CacheMoveRefusal.Space => ("space", T.Get("win.cacheErrSpace", ("disk", disk), ("free", TrayController.Gb(free)), ("need", TrayController.Gb(need)))),
            CacheMoveRefusal.Nested => ("nested", T.Get("win.cacheErrNested")),
            CacheMoveRefusal.Same => ("same", T.Get("win.cacheErrSame")),
            CacheMoveRefusal.Network => ("net", T.Get("win.cacheErrNet")),
            CacheMoveRefusal.Link => ("link", T.Get("win.cacheErrLink")),
            _ => null,
        };
        ShowCacheNote();
        if (refusal == CacheMoveRefusal.None) MoveCacheRequested?.Invoke(target, _app.Engine.CacheBytes());
    }
}

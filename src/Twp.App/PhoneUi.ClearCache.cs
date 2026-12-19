using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Twp.Core;

namespace Twp.App;

/// <summary>
/// 0.4.6: clearing the cache — a sheet over everything (no handle, no buttons; «Назад», a tap outside and Esc do nothing)
/// with the files and the bytes done, until the end; then the toast of what was freed.
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>Tests: the clearing sheet while it is open.</summary>
    internal Border? ClearSheetForTests { get; private set; }

    /// <summary>Tests: awaited before the clearing starts (the sheet is up meanwhile).</summary>
    internal Func<Task>? ClearHoldForTests { get; set; }

    private async Task ClearCacheAsync(IReadOnlyList<string> keep)
    {
        var title = new TextBlock { Text = T.Get("cc.title"), FontSize = 18, LineHeight = 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var bar = new ProgressBar { Name = "ClearBar", Minimum = 0, Maximum = 1, IsIndeterminate = true, Height = 6, MinHeight = 6, CornerRadius = new CornerRadius(3) };
        var prog = new TextBlock { Name = "ClearProgress", Text = T.Get("cc.counting"), FontSize = 13, LineHeight = 18, FontFeatures = FontFeatureCollection.Parse("tnum") };
        var note = new TextBlock { Text = T.Get("cc.note"), Classes = { "muted" }, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
        var sheet = new Border
        {
            Name = "ClearCacheSheet", BorderThickness = new Thickness(1), Padding = new Thickness(24, 24, 24, 24),
            CornerRadius = _app.Host.WindowLayout ? new CornerRadius(12) : new CornerRadius(20, 20, 0, 0),
            MaxWidth = _app.Host.WindowLayout ? 480 : double.PositiveInfinity,
            VerticalAlignment = _app.Host.WindowLayout ? VerticalAlignment.Center : VerticalAlignment.Bottom,
            Margin = _app.Host.WindowLayout ? new Thickness(16) : default,
            Child = new StackPanel { Spacing = 12, Children = { title, bar, prog, note } },
        };
        sheet[!Border.BackgroundProperty] = sheet.GetResourceObservable("Surface").ToBinding();
        sheet[!Border.BorderBrushProperty] = sheet.GetResourceObservable("ModalBorder").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(sheet, T.Get("cc.title"));
        Shell.ModalBack = () => true;                                                   // nothing closes it but the end
        Shell.ShowModal(sheet, scrimTapped: () => { });
        ClearSheetForTests = sheet;
        var progress = new Progress<Twp.Core.Engine.WallpaperEngine.ClearProgress>(p =>
        {
            if (p.TotalFiles == 0) return;
            bar.IsIndeterminate = false;
            bar.Value = p.TotalBytes > 0 ? (double)p.Bytes / p.TotalBytes : (double)p.Files / p.TotalFiles;
            prog.Text = T.Get("cc.prog", ("n", p.Files), ("total", p.TotalFiles), ("done", SizeText(p.Bytes)), ("size", SizeText(p.TotalBytes)));
            Avalonia.Automation.AutomationProperties.SetName(sheet, T.Get("cc.name", ("done", SizeText(p.Bytes)), ("size", SizeText(p.TotalBytes))));
        });
        (long Freed, int Left) result;
        try
        {
            if (ClearHoldForTests is { } hold) await hold();
            result = await Task.Run(() => _app.Engine.ClearCache(keep, progress));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Cache not cleared ({ex.GetType().Name}).");
            result = (-1, 0);
        }
        finally
        {
            ClearSheetForTests = null;
            Shell.ModalBack = null;
            Shell.CloseModal();
        }
        if (result.Freed < 0) { Shell.ShowToast(T.Get("gs.clearFail")); ShowSettings(); return; }
        Shell.ShowToast(T.Get(result.Left > 0 ? "gs.clearedPart" : "gs.cleared", ("size", SizeText(result.Freed))));
        ShowSettings();
        _settingsView?.CacheChanged(); // 0.4.7: the sizes on the open page measured again now
    }
}

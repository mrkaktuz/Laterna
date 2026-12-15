using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Engine;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>Windows 0.4.1 (W9e–W9j): «Тека кешу» — refusals, the question, the move, the gone drive and the default folder again.</summary>
public class DesktopCacheMoveTests
{
    private static void OnDesktop(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-cachemove");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var orient = TwpSettings.PlatformOrientation;
                TwpSettings.PlatformOrientation = ImageOrientation.Landscape;
                try { Localization.Apply(UiLanguage.En); body(dir.FullName); }
                finally { TwpSettings.PlatformOrientation = orient; SettingsView.PickFolderForTests = null; }
            });
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }

    private static string Note(PhoneUi ui) => Find<TextBlock>(ui.Settings!, "CacheNoteText").Text ?? "";

    [Fact]
    public void RefusedFoldersAreSaidAndAGoodOneIsAskedThenMoved() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        var oldDir = app.Host.Paths.CacheDir;
        File.WriteAllBytes(Path.Combine(oldDir, "vizualhub_1_101.jpg"), [1, 2, 3]);
        app.ShowSettings();
        Settle();
        Assert.Equal($"{oldDir} · default", Find<TextBlock>(ui.Settings!, "CacheDirValue").Text);
        // inside the current folder
        SettingsView.PickFolderForTests = () => oldDir;
        Click(Find<Button>(ui.Settings!, "CacheMove"));
        Settle();
        Assert.Equal(T.Get("win.cacheErrNested"), Note(ui));
        Assert.False(ui.Shell.ModalOpen);                                               // nothing started
        // a folder that fits: the question, then the move
        var other = Path.Combine(dir, "D");
        Directory.CreateDirectory(other);
        app.FreeOfForTests = _ => 100L << 30;
        SettingsView.PickFolderForTests = () => other;
        Click(Find<Button>(ui.Settings!, "CacheMove"));
        Settle();
        Assert.False(Find<Border>(ui.Settings!, "CacheNote").IsVisible);
        var question = Find<Border>(ui.Shell, "QuestionCard");
        Assert.Contains(question.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("win.cacheMoveT"));
        Click(Find<Button>(question, "QuestionOk"));
        var target = Path.Combine(other, CacheMover.FolderName);
        Wait.Until(() => { Settle(1); return app.CacheMoving is null && app.Host.Paths.CacheMoved; }, 20);
        Settle();
        Assert.Equal(target, app.Engine.Cache.Dir);
        Assert.True(File.Exists(Path.Combine(target, "vizualhub_1_101.jpg")));
        Assert.False(File.Exists(Path.Combine(oldDir, "vizualhub_1_101.jpg")));
        Assert.Equal(target, Find<TextBlock>(ui.Settings!, "CacheDirValue").Text);    // no "default" now
        Assert.Equal(target, new AppPaths(dir).CacheDir);                               // the next start too
        Stop(app, win);
    });

    [Fact]
    public void AGoneDriveShowsTheBannerAndTheDefaultComesBack() => OnDesktop(dir =>
    {
        // A folder that cannot be there (a file stands where its parent should be) — as a drive unplugged.
        File.WriteAllText(Path.Combine(dir, "blocker"), "");
        File.WriteAllText(Path.Combine(dir, "cache-location.txt"), Path.Combine(dir, "blocker", CacheMover.FolderName));
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        Settle();
        Assert.True(app.CacheGone);
        Wait.Until(() => { Settle(1); return ui.Shell.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "CacheGoneBanner"); }, 10); // on «Шпалери»
        app.ShowSettings();
        Settle();
        var banner = ui.Settings!.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CacheGoneBanner");
        Assert.False(Find<Button>(ui.Settings!, "CacheMove").IsEnabled);
        Click(Find<Button>(banner, "CacheReset"));
        Settle();
        Assert.False(app.Host.Paths.CacheMoved);
        Assert.False(app.CacheGone);
        Assert.False(File.Exists(Path.Combine(dir, "cache-location.txt")));
        Assert.DoesNotContain(ui.Settings!.GetVisualDescendants().OfType<Border>(), b => b.Name == "CacheGoneBanner");
        Stop(app, win);
    });

    [Fact]
    public void AMoveCutByTheProcessEndLeavesTheCacheWhereItWas() => OnDesktop(dir =>
    {
        var to = Path.Combine(dir, "D", CacheMover.FolderName);
        Directory.CreateDirectory(to);
        File.WriteAllBytes(Path.Combine(to, "vizualhub_1_101.jpg"), [1]);
        File.WriteAllText(Path.Combine(dir, "cache-move.json"), System.Text.Json.JsonSerializer.Serialize(new { From = Path.Combine(dir, "cache"), To = to }));
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        app.FinishInterruptedCacheMove(); // at start (StartAsync)
        Settle();
        Assert.False(Directory.Exists(to));                                             // what was copied went
        Assert.False(File.Exists(Path.Combine(dir, "cache-move.json")));
        app.ShowSettings();
        Settle();
        Assert.Equal(T.Get("win.cacheFail"), Note(ui));
        Stop(app, win);
    });

    [Fact] // the pictures on the screens are put again from the new folder before the old one goes
    public void TheScreensPicturesComeFromTheNewFolder() => OnDesktop(dir =>
    {
        var (app, ui, win) = DesktopW2RenderTests.Desktop(dir, 1280, 688);
        StartScreens(app, ui);
        Settle();
        var current = app.Host.Screens!.CurrentOf(Twp.Core.Mixes.ScreenKind.Home);
        Assert.NotNull(current);
        var other = Path.Combine(dir, "D");
        Directory.CreateDirectory(other);
        app.FreeOfForTests = _ => 100L << 30;
        var (refusal, target, _, _) = app.CheckCacheFolder(other);
        Assert.Equal(CacheMoveRefusal.None, refusal);
        lock (Fakes.SetPaths) Fakes.SetPaths.Clear();
        var move = app.MoveCacheAsync(target);
        Wait.Until(() => { Settle(1); return move.IsCompleted; }, 30);
        Assert.Equal(CacheMoveResult.Moved, move.Result);
        lock (Fakes.SetPaths)
            Assert.Contains(Fakes.SetPaths, p => p.Path.StartsWith(target, StringComparison.Ordinal) && p.Screen != Twp.Core.Abstractions.WallpaperScreen.Lock);
        Assert.True(File.Exists(app.Engine.PathOf(current!)!));
        Stop(app, win);
    });
}

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia;
using Avalonia.VisualTree;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// 0.4.3 on the phone: the whole screen opens at once and never late (the original comes inside it, leaving cancels it),
/// it always closes; a channel read for the first time says so; the photos' switch lists from the index at once; a
/// long title never covers ⋮ — with renders, uk/en, light/dark, 360 and 412.
/// </summary>
public class Phone043Tests
{
    private static (AppController App, PhoneUi Ui, Window Win, GalleryTelegram Tg) Ready(string dir, int width = 412, int height = 915,
        Action<GalleryTelegram>? channels = null, string[]? list = null, bool holdOriginals = false, bool holdPages = false)
    {
        GalleryTelegram.MakeImage();
        var app = Fakes.Controller(dir, screens: true);
        var tg = new GalleryTelegram
        {
            HoldOriginals = holdOriginals ? new TaskCompletionSource() : null, // nothing downloaded ahead meanwhile
            HoldPages = holdPages ? new TaskCompletionSource() : null,         // not even the first sync
        };
        tg.Channels["vizualhub"] = new() { Count = 30 };
        channels?.Invoke(tg);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = list ?? ["vizualhub"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
        app.Engine.SetSource(tg);
        var (_, ui, win) = PhoneStateTests.Phone(dir, width, height, controller: app);
        ui.ShowHome();
        return (app, ui, win, tg);
    }

    private static void OnPhone(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-p043");
        var orient = TwpSettings.PlatformOrientation;
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                try { Ui.Theme("light"); Localization.Apply(UiLanguage.Uk); T.DeviceKey = "app.deviceAndroid"; body(dir.FullName); }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
        }
        finally { for (var i = 0; i < 5; i++) { try { dir.Delete(true); break; } catch (IOException) { Thread.Sleep(100); } } }
    }

    [Fact] // the original not here: the whole screen opens at once with what there is and the pill; the original comes in
    public void TheWholeScreenOpensAtOnceAndTheOriginalComesIn() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, holdOriginals: true);
        ui.ShowChannel("vizualhub");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
        // A picture whose original waits among the downloads ahead: the view asks for it as the screen.
        Wait.Until(() => { lock (tg.OriginalKinds) return tg.OriginalKinds.Any(o => o.Kind == RequestKind.Ahead); }, 10);
        string? queued;
        lock (tg.OriginalKinds) queued = tg.OriginalKinds.FirstOrDefault(o => o.Kind == RequestKind.Ahead).Key;
        var image = page.Gallery.ShownImages.FirstOrDefault(i => i.Key == queued) ?? page.Gallery.ShownImages.First(i => app.Engine.PathOf(i) is null);
        ui.ShowViewer(image);
        Settle();
        Assert.NotNull(ui.Viewer);                                                        // opened in the same frame
        // "Tap to close" stands above the pill, never under it.
        var viewer = win.GetVisualDescendants().OfType<Panel>().First(p => p.Name == "Viewer");
        var pill = viewer.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ViewerLoading");
        var hint = viewer.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == T.Get("player.viewClose"));
        var pillBox = new Rect(pill.TranslatePoint(default, win)!.Value, pill.Bounds.Size);
        var hintBox = new Rect(hint.TranslatePoint(default, win)!.Value, hint.Bounds.Size);
        Assert.False(pillBox.Intersects(hintBox), $"the hint {hintBox} under the pill {pillBox}");
        Assert.Equal(ui.Viewer, ui.Shell.Top);
        Assert.NotNull(ui.LastWholeView!.PillText());                                     // "Loading…" while it comes
        Wait.Until(() => { lock (tg.OriginalKinds) return tg.OriginalKinds.Any(o => o.Key == image.Key); }, 5);
        lock (tg.OriginalKinds) Assert.Contains((image.Key, RequestKind.Viewer), tg.OriginalKinds); // 0.4.4: the screen's first, not behind the tiles or the background
        tg.HoldOriginals!.SetResult();
        Wait.Until(() => { Settle(); return ui.LastWholeView!.PillText() is null; }, 20);
        Assert.Null(ui.LastWholeView!.PillText());                                        // came: the pill is gone
        ui.Shell.GoBack();
        Settle();
        Assert.Null(ui.Viewer);                                                           // closes
        Stop(app, win);
    });

    [Fact] // 0.4.4: no thumbnail yet — the whole screen and a viewer's card show the blurred preview at once, not black or grey
    public void NoThumbnailYetShowsTheBlurredPreview() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, holdOriginals: true, channels: t => t.Channels["vizualhub"] = new() { Count = 30, TinyPreviews = true });
        tg.HoldThumbs = new TaskCompletionSource();                                      // the thumbnails wait (the minute is busy)
        ui.ShowChannel("vizualhub");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.ShownImages.Count > 0; }, 20);
        var image = page.Gallery.ShownImages.First(i => app.Engine.CachedThumb(i) is null && app.Engine.PathOf(i) is null);
        Assert.NotNull(app.Engine.PreviewOf(image));                                     // the index has its tiny preview
        ui.ShowViewer(image);
        Settle();
        Assert.True(ui.LastWholeView!.StandIn(), "the whole screen is black: no blurred preview");
        Assert.NotNull(ui.LastWholeView!.PillText());
        ui.Shell.GoBack();
        Settle();
        var card = new Twp.App.Controls.MiniPicture(200, 300, 12);
        win.Content = card;                                                               // a viewer's card
        card.ShowImage(image, app.Engine);
        Settle();
        Assert.True(card.ShowsStandIn, "the viewer's card is grey: no blurred preview");
        Assert.False(card.HasPicture);                                                    // not the thumbnail yet
        tg.HoldThumbs.SetResult();
        Wait.Until(() => { Settle(); return card.HasPicture; }, 10);
        Assert.False(card.ShowsStandIn);                                                  // the thumbnail replaced it
        tg.HoldOriginals!.SetResult();
        Stop(app, win);
    });

    [Fact] // 0.4.4: «Зробити копію зараз» sends a backup to «Збережене»; the backups' page lists it; «Додати до наявного»
    // brings back a channel removed meanwhile; «Замінити все» backs the present state up first
    public void ABackupGoesToSavedAndComesBack() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, channels: t => t.Channels["second_pics"] = new() { Count = 10 }, list: ["vizualhub", "second_pics"]);
        ui.ShowSettings();
        Settle();
        var now = Find<Button>(ui.Settings!, "BackupNow");
        Click(now);
        Wait.Until(() => { Settle(); lock (tg.Saved) return tg.Saved.Count == 1; }, 10);
        lock (tg.Saved) Assert.Contains(Twp.Core.Backups.BackupService.Tag, tg.Saved[0].File.Caption);
        Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub"] })); // removed meanwhile
        ui.ShowBackups();
        Wait.Until(() => { Settle(); return ui.BackupsListForTests?.Children.OfType<Button>().Any() == true; }, 10);
        Click(ui.BackupsListForTests!.Children.OfType<Button>().First());
        Wait.Until(() => { Settle(); return ui.RestoreForTests is not null; }, 10);
        Click(ui.RestoreForTests!.Value.Go);                                               // «Додати до наявного»
        Wait.Until(() => { Settle(); return app.Engine.Settings.AllChannels.Contains("second_pics"); }, 10);
        Assert.Equal(["vizualhub", "second_pics"], app.Engine.Settings.AllChannels);
        Stop(app, win);
    });

    [Fact] // 0.4.4: the backups' card once — «Увімкнути» agrees, the first backup goes, the card never comes back;
    // automatic backups are off until then
    public void TheBackupsOfferAgreesOnce() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, channels: t => { t.Channels["second_pics"] = new() { Count = 10 }; t.Channels["third_pics"] = new() { Count = 10 }; },
            list: ["vizualhub", "second_pics", "third_pics"]);
        Assert.False(app.Host.Backups.State.Auto);
        Wait.Until(() => { Settle(); ui.Update(); return ui.BackupOfferForTests is not null; }, 30);
        var card = ui.BackupOfferForTests!;
        Click(Find<Button>(card, "BackupOfferYes"));
        Wait.Until(() => { Settle(); lock (tg.Saved) return tg.Saved.Count == 1; }, 10);
        Assert.True(app.Host.Backups.State.Auto);
        lock (tg.Saved) Assert.Single(tg.Saved);
        ui.Update();
        Settle();
        Assert.False(card.IsEffectivelyVisible && card.GetVisualAncestors().Any());               // gone, never again
        Stop(app, win);
    });

    [Fact] // 0.4.4: a shared mix's link — the import page says what will be added (a channel new to the list, a skipped
    // one) and nothing changes before «Додати»; then the mix is there with its pictures and the channel in the list
    public void ASharedMixComesInByItsLink() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, channels: t => t.Channels["second_pics"] = new() { Count = 20 });
        var share = new Twp.Core.Sharing.MixShare("Від друга", WallpaperFit.Fill, [("second_pics", 3), ("second_pics", 5), ("vizualhub", 7), ("closed_one", 9)]);
        var link = Twp.Core.Sharing.MixLink.Encode(share);
        var before = app.Host.Mixes!.All.Count;
        ui.OpenLink($"Добірка «Від друга» для Laterna: {link}");
        Wait.Until(() => { Settle(); return ui.ImportForTests.Plan is not null; }, 10);
        var plan = ui.ImportForTests.Plan!;
        Assert.Equal(["second_pics"], plan.ChannelsToAdd.Select(c => c.Channel));
        Assert.Equal(["closed_one"], plan.Skipped.Select(c => c.Channel));
        Assert.Equal(3, plan.Pictures.Count);
        Assert.Equal(before, app.Host.Mixes!.All.Count);                                  // nothing yet
        Assert.DoesNotContain("second_pics", app.Engine.Settings.AllChannels);
        Click(ui.ImportForTests.Add!);
        Settle();
        var mix = Assert.Single(app.Host.Mixes!.All, m => m.Name == "Від друга");
        Assert.Equal(3, mix.Manual.Count);
        Assert.Contains("second_pics", app.Engine.Settings.AllChannels);
        Stop(app, win);
    });

    [Fact] // 0.4.4: a channel of photos only opened while it is read the first time — never the offer
    // to take its photos before Laterna looked (it takes them itself); «Читаю…» meanwhile, then its pictures
    public void NoPhotosOfferBeforeTheLook() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, channels: t => { t.Channels["photos"] = new() { Count = 20, Photos = [.. Enumerable.Range(1, 20)] }; t.HoldLook = new TaskCompletionSource(); t.HoldLookChannel = "photos"; },
            list: ["vizualhub", "photos"]);
        ui.ShowChannel("photos");
        var page = ui.ChannelMix!;
        var seen = new List<string>();
        Wait.For(1500);                                                                 // its page read; the look waits
        Settle();
        Assert.False(app.Engine.PhotosOf("photos").Checked);
        Assert.False(page.Gallery.PhotosStateForTests.Offer, page.Gallery.StateForTests);
        Assert.True(page.Gallery.PhotosStateForTests.FirstReading, page.Gallery.StateForTests);
        tg.HoldLook!.SetResult();
        Wait.Until(() =>
        {
            Settle();
            var (offer, reading) = page.Gallery.PhotosStateForTests;
            var looked = app.Engine.PhotosOf("photos").Checked;
            var state = $"{(looked ? "looked" : "not looked")}{(offer ? " offer" : "")}{(reading ? " reading" : "")}";
            if (seen.Count == 0 || seen[^1] != state) seen.Add(state);
            return looked && page.Gallery.LoadedCount > 0;
        }, 30);
        Assert.DoesNotContain(seen, s => s.StartsWith("not looked offer", StringComparison.Ordinal));
        Assert.DoesNotContain(seen, s => s.Contains("offer", StringComparison.Ordinal));  // it takes them itself: never offered
        Assert.True(app.Engine.TakesPhotos("photos"), string.Join(" → ", seen));
        Stop(app, win);
    });

    [Fact] // 0.4.4: the page opened while the channel is read the first time — Laterna's note about
    // compressed photos, shown later, wraps whole on a phone (0.4.3: cut to one line)
    public void ThePhotosNoteShownLaterWrapsWhole() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, 360, 800, channels: t => t.Channels["photos"] = new() { Count = 20, Photos = [.. Enumerable.Range(1, 20)] },
            list: ["vizualhub", "photos"]);
        ui.ShowChannel("photos");                                                       // before its photos were decided
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.PhotosAutoShown; }, 30);
        Settle();
        var note = page.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == T.Get("chp.photosAuto"));
        var lines = note.TextLayout.TextLines.Count;
        Assert.True(lines >= 2 && note.Bounds.Height >= note.TextLayout.Height - 0.5, $"the note: {lines} line(s), {note.Bounds.Height:0} of {note.TextLayout.Height:0} high");
        Stop(app, win);
    });

    [Fact] // leaving before the original comes: it is cancelled and nothing opens later (0.4.2: a late whole screen trapped the person)
    public void LeavingCancelsTheWholeScreenForGood() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, holdOriginals: true);
        ui.ShowChannel("vizualhub");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
        var image = page.Gallery.ShownImages.First(i => app.Engine.PathOf(i) is null);
        ui.ShowViewer(image);
        Settle();
        var view = ui.LastWholeView!;
        ui.Shell.GoBack();                                                                // closed while the original comes
        Settle();
        Assert.True(view.Closing.IsCancellationRequested);
        ui.Shell.GoBack();                                                                // and the page left too
        Settle();
        tg.HoldOriginals!.SetResult();                                                     // the original would come now
        Wait.For(500);
        Settle();
        Assert.Null(ui.Viewer);
        Assert.DoesNotContain(win.GetVisualDescendants().OfType<Panel>(), p => p.Name == "Viewer");
        Stop(app, win);
    });

    [Fact] // the original fails: the pill says so and goes; the whole screen still closes with a tap
    public void AFailedOriginalStillCloses() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, holdOriginals: true);
        ui.ShowChannel("vizualhub");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
        var image = page.Gallery.ShownImages.First(i => app.Engine.PathOf(i) is null);
        tg.OriginalError = new TelegramRequestException(400, "FILE_ID_INVALID");
        ui.ShowViewer(image);
        tg.HoldOriginals!.SetResult();
        var seen = new List<string>();
        Wait.Until(() => { Settle(); var p = ui.LastWholeView!.PillText() ?? "-"; if (seen.Count == 0 || seen[^1] != p) seen.Add(p); return p == T.Get("view.fullFailed"); }, 8);
        Assert.True(seen.Contains(T.Get("view.fullFailed")), string.Join(" | ", seen));

        var viewer = win.GetVisualDescendants().OfType<Panel>().First(p => p.Name == "Viewer");
        viewer.RaiseEvent(new Avalonia.Input.PointerReleasedEventArgs(viewer, null!, viewer, default, 0, default, default, Avalonia.Input.MouseButton.Left));
        Settle();
        Assert.Null(ui.Viewer);                                                           // a tap closes it
        Stop(app, win);
    });

    [Fact] // a channel's page before its first page: «Reading @channel…», not grey tiles; the list never says «0 of 0»
    public void AChannelReadForTheFirstTimeSaysSo() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, channels: t => t.Channels["new_pics"] = new() { Count = 30 }, list: ["vizualhub", "new_pics"], holdPages: true);
        Settle();
        ui.ShowChannel("new_pics");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.firstReadT", ("channel", "new_pics")) && t.IsEffectivelyVisible); }, 20);
        Assert.True(page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.firstReadT", ("channel", "new_pics")) && t.IsEffectivelyVisible),
            string.Join(" | ", page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text)) + $" | tiles {page.Gallery.LiveTiles.Count} loaded {page.Gallery.LoadedCount} | {page.Gallery.StateForTests}");
        Assert.DoesNotContain(page.Gallery.LiveTiles, t => t.Image is null && t.IsEffectivelyVisible);  // no grey tiles
        Assert.DoesNotContain(win.GetVisualDescendants().OfType<TextBlock>(), t => (t.Text ?? "").Contains("0 з 0", StringComparison.Ordinal));
        tg.HoldPages!.SetResult();
        tg.HoldPages = null;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
        Assert.True(page.Gallery.LoadedCount > 0);
        Stop(app, win);
    });

    [Fact] // the photos turned off on a channel of photos only: the offer from the index at once — no request
    public void ThePhotosOffferComesFromTheIndexAtOnce() => OnPhone(dir =>
    {
        var (app, ui, win, tg) = Ready(dir, channels: t => t.Channels["only_photos"] = new() { Count = 30, Photos = [.. Enumerable.Range(1, 30)] }, list: ["vizualhub", "only_photos"]);
        Wait.Until(() => { Settle(); return app.Engine.PhotosOf("only_photos").Checked; }, 20);
        ui.ShowChannel("only_photos");
        var page = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
        int pages;
        lock (tg.Pages) pages = tg.Pages.Count;
        var asked = DateTime.UtcNow;
        app.Engine.ChoosePhotos("only_photos", false);
        Wait.Until(() => { Settle(); return page.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "PhotosOn" && b.IsEffectivelyVisible); }, 5);
        Assert.True(DateTime.UtcNow - asked < TimeSpan.FromSeconds(1.5), "the offer took too long");
        Assert.Contains(page.GetVisualDescendants().OfType<Button>(), b => b.Name == "PhotosOn" && b.IsEffectivelyVisible);
        lock (tg.Pages) Assert.Equal(pages, tg.Pages.Count);                               // no request for it
        // Switched in place = opened in that state: the same title, text and button, in the same places.
        var inPlace = Places(page);
        ui.Shell.GoBack();
        Settle();
        ui.ShowChannel("only_photos");
        var fresh = ui.ChannelMix!;
        Wait.Until(() => { Settle(); return fresh.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "PhotosOn" && b.IsEffectivelyVisible); }, 5);
        Wait.For(200);
        Settle();
        Assert.Equal(Places(fresh), inPlace);
        Stop(app, win);
    });

    /// <summary>Where the centred state's title, text and button are (rounded to a pixel).</summary>
    private static List<string> Places(Control page)
    {
        var win = TopLevel.GetTopLevel(page)!;
        return [.. new[] { "CenterText", "CenterEnd", "PhotosOn" }
            .Select(n => page.GetVisualDescendants().OfType<Control>().First(c => c.Name == n && c.IsEffectivelyVisible))
            .Select(c => c.TranslatePoint(default, win) is { } p ? $"{c.Name} {p.X:0},{p.Y:0} {c.Bounds.Width:0}×{c.Bounds.Height:0}" : c.Name!)];
    }

    public static IEnumerable<object[]> Variants() =>
        from lang in new[] { "uk", "en" }
        from theme in new[] { "light", "dark" }
        from size in new[] { (360, 800), (412, 915) }
        select new object[] { lang, theme, size.Item1, size.Item2 };

    [Theory] // renders: a long title with emoji under ⋮ (cut, ⋮ takes its taps), the first reading, the whole screen's pill
    [MemberData(nameof(Variants))]
    public void TheNewStatesPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-p043r");
        var orient = TwpSettings.PlatformOrientation;
        try
        {
            HeadlessApp.OnUi(() =>
            {
                TwpSettings.PlatformOrientation = ImageOrientation.Portrait;
                try
                {
                    Ui.Theme(theme);
                    Localization.Apply(lang == "uk" ? UiLanguage.Uk : UiLanguage.En);
                    T.DeviceKey = "app.deviceAndroid";
                    const string longTitle = "Естетика 🌸 🦋 🌄 | Картинки, фото - заставки та шпалери | Pictures Wallpaper";
                    var (app, ui, win, tg) = Ready(dir.FullName, width, height, t =>
                    {
                        t.Channels["esthetic_foryou"] = new() { Count = 30, Title = longTitle };
                        t.Channels["new_pics"] = new() { Count = 30 };
                    }, ["vizualhub", "esthetic_foryou"], holdOriginals: true);                // nothing downloaded: the whole screen loads
                    var prefix = $"p043-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    Wait.Until(() => { Settle(); return app.Engine.TitleOf("esthetic_foryou") is { Length: > 0 }; }, 20);
                    ui.ShowChannel("esthetic_foryou");
                    var page = ui.ChannelMix!;
                    Wait.Until(() => { Settle(); return page.Gallery.LoadedCount > 0; }, 20);
                    Check("long-title");
                    // ⋮ takes a tap at its centre (the title is cut before it).
                    var menu = PhoneScreensTests.Find<Button>(ui.Shell, "ChannelMenu");
                    Assert.True(menu.Bounds.Width >= 48 && menu.Bounds.Height >= 48, $"⋮ is {menu.Bounds.Width}×{menu.Bounds.Height}");
                    var centre = menu.TranslatePoint(new Avalonia.Point(menu.Bounds.Width / 2, menu.Bounds.Height / 2), win)!.Value;
                    var hit = win.InputHitTest(centre) as Avalonia.Visual;
                    Assert.True(hit == menu || hit?.GetVisualAncestors().Contains(menu) == true, $"⋮'s centre is taken by {hit?.GetType().Name}");
                    ui.Shell.GoBack();
                    Settle();
                    // A channel added now, its first reading held: the page says so.
                    tg.HoldPages = new TaskCompletionSource();
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = [.. app.Engine.Settings.AllChannels, "new_pics"] }));
                    ui.ShowChannel("new_pics");
                    Wait.Until(() => { Settle(); return ui.ChannelMix!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T.Get("chp.firstReadT", ("channel", "new_pics")) && t.IsEffectivelyVisible); }, 5);
                    Assert.Contains(ui.ChannelMix!.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == T.Get("chp.firstReadT", ("channel", "new_pics")) && t.IsEffectivelyVisible);
                    Check("first-reading");
                    tg.HoldPages.SetResult();
                    tg.HoldPages = null;
                    ui.Shell.GoBack();
                    Settle();
                    ui.ShowChannel("vizualhub");
                    var viz = ui.ChannelMix!;
                    Wait.Until(() => { Settle(); return viz.Gallery.LoadedCount > 0; }, 20);
                    var image = viz.Gallery.ShownImages.First(i => app.Engine.PathOf(i) is null);
                    ui.ShowViewer(image);
                    Assert.NotNull(ui.LastWholeView!.PillText());
                    Check("whole-loading");
                    ui.Shell.GoBack();
                    tg.HoldOriginals!.SetResult();
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
        }
        finally { for (var i = 0; i < 5; i++) { try { dir.Delete(true); break; } catch (IOException) { Thread.Sleep(100); } } }
        Assert.True(issues.Count == 0, string.Join("\n", issues.Distinct().Take(60)));
    }
}

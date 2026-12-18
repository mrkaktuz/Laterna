using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Sharing;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// 0.4.6 on the phone: «Нова добірка» asks what, «Вставити» reads the clipboard only when tapped, «Копіювати» in the
/// link's field copies exactly the link, the whole-screen QR closes back to «Поділитись», a mix with a rule is shared
/// as its rule and comes back as one; the status line, the remove and clear sheets pass the layout checks.
/// </summary>
public class Phone046Tests
{
    private static void On(Action<AppController, PhoneUi, Window, GalleryTelegram> body, string lang = "uk", string theme = "light", int width = 412, int height = 915,
        List<string>? issues = null, bool holdPages = false)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-p046");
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
                    GalleryTelegram.MakeImage();
                    var app = Fakes.Controller(dir.FullName, screens: true, notificationsAllowed: () => false, askNotifications: () => { });
                    var tg = new GalleryTelegram { HoldPages = holdPages ? new TaskCompletionSource() : null };
                    tg.Channels["vizualhub"] = new() { Count = 30 };
                    tg.Channels["second_pics"] = new() { Count = 20 };
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "second_pics"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
                    app.Engine.SetSource(tg);
                    var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, width, height, controller: app);
                    ui.ShowHome();
                    Settle();
                    body(app, ui, win, tg);
                    Stop(app, win);
                }
                finally { TwpSettings.PlatformOrientation = orient; }
            });
        }
        finally
        {
            for (var i = 0; i < 5; i++)
            {
                try { dir.Delete(true); break; }
                catch (IOException) { Thread.Sleep(100); }
            }
        }
    }

    [Fact] // «Нова добірка» → «Створити нову» / «Імпортувати»; no «Отримати добірку» row
    public void NewMixAsksWhat() => On((app, ui, win, _) =>
    {
        ui.Shell.SwitchTab(NavTab.Mixes);
        Settle();
        Assert.DoesNotContain(ui.Shell.GetVisualDescendants().OfType<Button>(), b => b.Name == "MixGet");
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Settle();
        Assert.NotNull(Find<Button>(ui.Shell, "MixCreate"));
        Click(Find<Button>(ui.Shell, "MixImport"));
        Settle();
        Assert.NotNull(Find<TextBox>(ui.Shell, "GetMixBox"));
        Assert.Equal(0, ui.ClipboardReads);                                               // opening the sheet reads nothing
        ui.Shell.CloseModal();
        Click(Find<Button>(ui.Shell, "MixAdd"));
        Settle();
        Click(Find<Button>(ui.Shell, "MixCreate"));
        Settle();
        Assert.NotNull(Find<TextBox>(ui.Shell, "NewMixName"));
    });

    [Fact] // «Вставити»: empty — «немає посилання»; other text — «не добірка»; a message with a link — the import at once
    public void PasteReadsTheClipboardOnlyWhenTapped() => On((app, ui, win, _) =>
    {
        string? clip = null;
        ui.ClipboardForTests = () => Task.FromResult(clip);
        ui.ShowGetMix();
        Settle();
        Find<TextBox>(ui.Shell, "GetMixBox").Focus();
        Settle();
        Assert.Equal(0, ui.ClipboardReads);
        Click(Find<Button>(ui.Shell, "GetMixPaste"));
        Settle();
        Assert.Equal(1, ui.ClipboardReads);
        Assert.Equal(T.Get("get.pasteNone"), Find<TextBlock>(ui.Shell, "GetMixBad").Text);
        clip = "hello";
        Click(Find<Button>(ui.Shell, "GetMixPaste"));
        Settle();
        Assert.Equal(T.Get("get.bad"), Find<TextBlock>(ui.Shell, "GetMixBad").Text);
        Assert.True(Find<Button>(ui.Shell, "GetMixClear").IsVisible);                     // text there: × instead of «Вставити»
        Click(Find<Button>(ui.Shell, "GetMixClear"));
        Settle();
        var link = MixLink.Encode(new MixShare("Море", WallpaperFit.Fill, [("vizualhub", 3)]));
        clip = PhoneUi.SendText("Море", link);                                            // the whole «Надіслати» message
        Click(Find<Button>(ui.Shell, "GetMixPaste"));
        Wait.Until(() => { Settle(); return ui.ImportForTests.Plan is not null; }, 10);
        Assert.Equal("Море", ui.ImportForTests.Plan!.Name);
        Assert.Contains(ui.ImportForTests.Add!.Classes, c => c == "primary");
    });

    [Fact] // «Надіслати»: the link on a line of its own, nothing else on it; the message reads back as the same mix
    public void TheSentTextHasTheLinkOnItsOwnLine() => On((app, ui, win, _) =>
    {
        foreach (var lang in new[] { UiLanguage.Uk, UiLanguage.En })
        {
            Localization.Apply(lang);
            var link = MixLink.Encode(new MixShare("Sea", WallpaperFit.Fill, [("vizualhub", 3), ("second_pics", 9)]));
            var text = PhoneUi.SendText("Sea", link);
            Assert.Contains(link, text.Split('\n'));
            Assert.Equal(MixLink.Decode(link)!.Pictures, MixLink.Decode(text)!.Pictures);
        }
    });

    [Fact] // a mix with a rule: shared as its rule with the sender's channels; «Копіювати» copies the link; the whole QR goes back
    public void ARuleIsSharedAndComesBack() => On((app, ui, win, _) =>
    {
        ui.Shell.SwitchTab(NavTab.Mixes);
        var (_, mix) = app.Host.Mixes!.Create("Нове", new MixRule { AllChannels = true, Count = 5 }, auto: true);
        Settle();
        var share = ui.ShareOf(app.Host.Mixes.Find(mix!.Id)!)!;
        Assert.Equal(["vizualhub", "second_pics"], share.Rule!.Channels);                  // «all of mine» named
        string? copied = null;
        ui.ClipboardWriteForTests = t => copied = t;
        ui.ShowShare(mix.Id);
        Settle();
        Assert.NotNull(Find<Control>(ui.Shell, "ShareRule"));
        Click(Find<Button>(ui.Shell, "ShareCopy"));
        Settle();
        Assert.Equal(ui.LastShareForTests!.Value.Link, copied);
        var plate = Find<Border>(ui.Shell, "SharePlate");
        ui.ShowWholeQrForTests(plate);
        Settle();
        Assert.True(ui.WholeQrForTests);
        Assert.True(ui.Shell.GoBack());
        Settle();
        Assert.False(ui.WholeQrForTests);
        Assert.NotNull(Find<Border>(ui.Shell, "ShareSheet"));                               // back at «Поділитись»
        ui.Shell.CloseModal();
        // it comes back as a rule
        ui.OpenLink(copied!);
        Wait.Until(() => { Settle(); return ui.ImportForTests.Plan is not null; }, 10);
        Assert.NotNull(ui.ImportForTests.Plan!.Rule);
        Assert.NotNull(Find<Control>(ui.Shell, "ImportRule"));
        Click(ui.ImportForTests.Add!);
        Settle();
        Assert.Contains(app.Host.Mixes.All, m => m.Auto && m.Rule is { AllChannels: false } r && r.Channels.Count == 2 && m.Id != mix.Id);
    });

    [Fact] // a rule with very many words: the QR in its densest level, or — past even that — no QR and «too big», never a crash
    public void AHugeRuleNeverBreaksTheShare() => On((app, ui, win, _) =>
    {
        var rnd = new Random(46);
        string Words(int n, int len) => string.Join(",", Enumerable.Range(0, n).Select(_ => new string([.. Enumerable.Range(0, len).Select(_ => (char)('a' + rnd.Next(26)))])));
        var chans = Enumerable.Range(0, 10).Select(i => $"chan{i:00}xx").ToArray();
        MixRule Rule(int words, int len) => new()
        {
            AllChannels = false, Channels = [.. chans], Take = MixTake.Keywords, Keywords = Words(words, len),
            PerChannel = chans.ToDictionary(c => c, _ => new ChannelSource { Keywords = Words(words, len) }, StringComparer.OrdinalIgnoreCase),
        };
        var mid = MixLink.Encode(new MixShare("M", WallpaperFit.Fill, [], Rule(4, 12)));
        Assert.NotNull(PhoneUi.TryQrBitmap(PhoneUi.QrText(mid), 400));                       // a QR as before
        var big = MixLink.Encode(new MixShare("M", WallpaperFit.Fill, [], Rule(20, 24)));
        Assert.True(big.Length > 4296, $"{big.Length}");
        Assert.NotNull(MixLink.Decode(big));                                                // still a mix as a line
        Assert.Null(PhoneUi.TryQrBitmap(PhoneUi.QrText(big), 400));                          // past the densest QR
        var (_, mix) = app.Host.Mixes!.Create("Слова", Rule(20, 24), auto: true);
        ui.ShowShare(mix!.Id);                                                              // no exception
        Settle();
        Assert.False(Find<Border>(ui.Shell, "SharePlate").IsVisible);
        Assert.Equal(ui.LastShareForTests!.Value.Link, Find<TextBox>(ui.Shell, "ShareLink").Text);
    });

    [Fact] // a sync working: one status banner, no «Оновити»; the shade's offer whole under it; then «Готово» and «Оновити» back
    public void TheStatusLineWhileASyncWorks()
    {
        var issues = new List<string>();
        On((app, ui, win, tg) =>
        {
            ui.Shell.SwitchTab(NavTab.Channels);
            Wait.Until(() => { Settle(); ui.ChannelsTab?.Update(); return ui.ChannelsTab?.StatusLineForTests.Shown.Look == StatusLook.Work; }, 10);
            var shell = ui.Shell;
            Assert.Single(shell.GetVisualDescendants().OfType<Border>(), b => b.Name == "StatusBanner" && b.IsEffectivelyVisible);
            Assert.False(Find<Button>(shell, "RefreshButton").IsEffectivelyVisible);
            Assert.True(Find<Grid>(shell, "ShadeOffer").IsEffectivelyVisible);
            for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
            issues.AddRange(LayoutChecks.Run(win).Select(x => "[status-work] " + x));
            tg.HoldPages!.TrySetResult();
            Wait.Until(() => { Settle(); ui.ChannelsTab?.Update(); return ui.ChannelsTab?.StatusLineForTests.Shown.Look == StatusLook.None; }, 30);
            Assert.True(Find<Button>(shell, "RefreshButton").IsEffectivelyVisible);
        }, holdPages: true);
        Assert.True(issues.Count == 0, string.Join("\n", issues.Distinct().Take(30)));
    }

    [Fact] // 20 mixes of one's own: an import is refused with the reason, nothing opens
    public void TwentyMixesRefuseAnImport() => On((app, ui, win, _) =>
    {
        for (var i = 0; i < Mix.MaxCustom; i++) app.Host.Mixes!.Create($"M{i}", null, auto: false);
        ui.OpenLink(MixLink.Encode(new MixShare("Море", WallpaperFit.Fill, [("vizualhub", 3)])));
        Settle();
        Assert.Null(ui.ImportForTests.Add);
        Assert.Contains(T.Get("imp.fullT"), ui.Shell.ToastForTests ?? "");
    });

    [Theory] // the new sheets and the status line pass the layout checks (uk/en, light/dark, 360/412)
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheNewScreensPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        On((app, ui, win, tg) =>
        {
            var prefix = $"p046-{lang}-{theme}-{width}-";
            void Check(string id)
            {
                for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                Ui.Save(win, prefix + id);
                issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
            }
            ui.Shell.SwitchTab(NavTab.Channels);
            Settle();
            Check("channels");
            ui.Shell.SwitchTab(NavTab.Mixes);
            Settle();
            Click(Find<Button>(ui.Shell, "MixAdd"));
            Check("new-mix-choice");
            ui.Shell.CloseModal();
            ui.ShowGetMix();
            Check("import-field");
            ui.Shell.CloseModal();
            var (_, mix) = app.Host.Mixes!.Create("Нове", new MixRule { AllChannels = true, Count = 5 }, auto: true);
            ui.ShowShare(mix!.Id);
            Check("share-rule");
            var link = ui.LastShareForTests!.Value.Link;
            ui.Shell.CloseModal();
            ui.OpenLink(link);
            Wait.Until(() => { Settle(); return ui.ImportForTests.Plan is not null; }, 10);
            Check("import-rule");
            ui.Shell.GoBack();
            ui.ConfirmRemoveForTests("second_pics");
            Check("remove-channel");
            ui.Shell.CloseModal();
        }, lang, theme, width, height);
        Assert.True(issues.Count == 0, string.Join("\n", issues.Distinct().Take(60)));
    }
}

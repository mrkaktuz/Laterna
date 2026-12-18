using Avalonia.Controls;
using Avalonia.VisualTree;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Settings;
using static Twp.App.UiTests.PhoneScreensTests;

namespace Twp.App.UiTests;

/// <summary>
/// 0.4.4 on the phone: the group «Копії», the backups' page, the restore sheet, «Поділитись» with its
/// QR, «Отримати добірку», the import page and the backups' offer — uk/en, light/dark, 360 and 412; layout checks
/// (nothing cut, nothing under the system bars) and frames .
/// </summary>
public class Phone044RenderTests
{
    [Theory]
    [MemberData(nameof(PhoneStateTests.Variants), MemberType = typeof(PhoneStateTests))]
    public void TheBackupAndShareScreensPassTheLayoutChecks(string lang, string theme, int width, int height)
    {
        var issues = new List<string>();
        var dir = Directory.CreateTempSubdirectory("laterna-p044");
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
                    GalleryTelegram.MakeImage();
                    var app = Fakes.Controller(dir.FullName, screens: true);
                    var tg = new GalleryTelegram { HoldOriginals = new TaskCompletionSource() };
                    tg.Channels["vizualhub"] = new() { Count = 30 };
                    tg.Channels["second_pics"] = new() { Count = 20 };
                    Assert.Empty(app.Engine.ApplySettings(app.Engine.Settings with { Channels = ["vizualhub", "second_pics"], Channel = "vizualhub", LatestOrientation = ImageOrientation.All }));
                    app.Engine.SetSource(tg);
                    var (_, ui, win) = PhoneStateTests.Phone(dir.FullName, width, height, controller: app);
                    ui.ShowHome();
                    var prefix = $"p044-{lang}-{theme}-{width}-";
                    void Check(string id)
                    {
                        for (var i = 0; i < 25; i++) { Ui.Pump(); Thread.Sleep(15); }
                        Ui.Save(win, prefix + id);
                        issues.AddRange(LayoutChecks.Run(win).Concat(PhoneStateTests.UnderSystemBars(win, PhoneStateTests.Bars)).Select(i => $"[{prefix}{id}] {i}"));
                    }
                    Settle();
                    // Settings → «Копії» (scrolled to it).
                    ui.ShowSettings();
                    Settle();
                    var group = ui.Settings!.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "Group_gs.bk");
                    group.BringIntoView();
                    Check("settings-backups");
                    Click(Find<Button>(ui.Settings!, "BackupNow"));
                    Wait.Until(() => { Settle(); lock (tg.Saved) return tg.Saved.Count == 1; }, 10);
                    // The backups' page and the restore sheet.
                    ui.ShowBackups();
                    Wait.Until(() => { Settle(); return ui.BackupsListForTests?.Children.OfType<Button>().Any() == true; }, 10);
                    Check("backups-list");
                    Click(ui.BackupsListForTests!.Children.OfType<Button>().First());
                    Wait.Until(() => { Settle(); return ui.RestoreForTests is not null; }, 10);
                    Check("restore");
                    ui.Shell.CloseModal();
                    ui.Shell.GoBack();
                    ui.Shell.GoBack();
                    Settle();
                    // «Поділитись» of a mix with pictures, «Отримати добірку», the import page.
                    ui.Shell.SwitchTab(NavTab.Mixes);
                    Settle();
                    tg.HoldOriginals.TrySetResult();                                            // the channels get ready
                    var (_, mix) = app.Host.Mixes!.Create("Квіти", null, auto: false, [.. Enumerable.Range(1, 12).Select(i => GalleryTelegram.Img("vizualhub", i))]);
                    Wait.Until(() => { Settle(); return app.Host.Screens!.PicturesOf(mix!).Count > 0; }, 30);
                    Assert.True(app.Host.Screens!.PicturesOf(mix!).Count > 0, "the mix shows no picture");
                    ui.ShowShare(mix!.Id);
                    Settle();
                    Check("share");
                    var link = ui.LastShareForTests!.Value.Link;
                    ui.Shell.CloseModal();
                    ui.ShowGetMix();
                    Settle();
                    Check("get-mix");
                    ui.Shell.CloseModal();
                    ui.OpenLink(link);
                    Wait.Until(() => { Settle(); return ui.ImportForTests.Plan is not null; }, 10);
                    Check("import");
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
        Assert.True(issues.Count == 0, string.Join("\n", issues.Distinct().Take(60)));
    }
}

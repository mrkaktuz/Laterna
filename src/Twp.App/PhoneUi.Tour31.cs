using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Twp.App.Controls;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.App;

/// <summary>
/// 0.3.1: the first load and the interactive tour of a new install.
/// The first load waits for the first sync of one channel (no bottom bar, no gear, no buttons but «Спробувати знову»
/// on an error); then the tour: add @vizualhub, the mix «Чорно-білі» (a rule), the mix «Вибрані» (picked), «Вписати»
/// in it, the two screens, the end. Each step is worked out from what is on screen and in the data (the person may
/// close a sheet — the tour leads back); a step with one target dims the rest with a hole over it, a form keeps a
/// pinned card over its action and checks the form when the action is tapped (nothing is saved while it is not right).
/// The step is kept in tour-031.json: a restart goes on from it. Skipping the whole tour asks first.
/// </summary>
internal sealed partial class PhoneUi
{
    internal const int Tour31Steps = 6;

    /// <summary>Headless tests that do not look at the tour turn it off (a new install there starts with the tabs).</summary>
    internal static bool Tour31OffForTests { get; set; }

    private string Tour31File => System.IO.Path.Combine(_app.Host.Paths.Root, "tour-031.json");
    private int? _tour31; // null: no tour; 0: the first load / the start; 1–6: the steps
    private Avalonia.Threading.DispatcherTimer? _tourTimer;
    /// <summary>The person folded the card over a sheet or a form (a new scene or an error opens it again).</summary>
    private bool _tourFolded;
    private string? _tourSceneId;
    private string? _tourError;
    private string? _tourErrorScene;
    private string? _tourScene;
    private string? _tourDialog; // "skip" / "again" over the tour

    /// <summary>The tour's step now (tests): 0 — first load / start, 1–6, null — none.</summary>
    internal int? Tour31Step => _tour31;

    /// <summary>The tour leads now (the old cache's masters wait, the gear is hidden).</summary>
    internal bool Tour31Running => _tour31 is not null;

    /// <summary>The tour's card shown now (tests).</summary>
    internal Border? Tour31Card { get; private set; }

    /// <summary>The control the tour points at now (tests).</summary>
    internal Control? Tour31Target { get; private set; }

    /// <summary>The error the tour shows now (tests).</summary>
    internal string? Tour31Error => _tourError;

    // ---- state ----------------------------------------------------------------------------------------------------

    private sealed class TourState
    {
        [System.Text.Json.Serialization.JsonPropertyName("step")] public int Step { get; set; }
        /// <summary>0.3.2: the tour of a new install (not «Пройти тур знову» / «Почати з нуля»).</summary>
        [System.Text.Json.Serialization.JsonPropertyName("fresh")] public bool Fresh { get; set; }
        /// <summary>0.3.5: the mixes there before «Пройти тур знову» — they do not count.</summary>
        [System.Text.Json.Serialization.JsonPropertyName("before")] public List<string>? Before { get; set; }
    }

    private bool _tourFresh;
    private HashSet<string> _tourBefore = [];

    private void LoadTour()
    {
        _tour31 = null;
        if (Tour31OffForTests) return;
        var paths = _app.Host.Paths;
        // A new install (the new-install marker, written before the first settings): its tour begins with the first load.
        if (File.Exists(paths.FirstChoiceFile) && !File.Exists(Tour31File))
        {
            _tourFresh = true;
            SaveTour(0);
            try { File.Delete(paths.FirstChoiceFile); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        try
        {
            if (File.Exists(Tour31File) && JsonSerializer.Deserialize<TourState>(File.ReadAllText(Tour31File)) is { } s && s.Step is >= 0 and <= Tour31Steps) { _tour31 = s.Step; _tourFresh = s.Fresh; _tourBefore = [.. s.Before ?? []]; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { AppLog.Warn($"Tour state not read ({ex.GetType().Name})."); }
    }

    private void SaveTour(int? step)
    {
        _tour31 = step;
        try
        {
            if (step is null) File.Delete(Tour31File);
            else
            {
                // Never half a file (a killed write would lose the tour): a temp file moved into place.
                var tmp = Tour31File + ".tmp";
                File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(new TourState { Step = step.Value, Fresh = _tourFresh, Before = _tourBefore.Count > 0 ? [.. _tourBefore] : null }));
                File.Move(tmp, Tour31File, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Tour state not saved ({ex.GetType().Name})."); }
    }

    /// <summary>Tests: the pages' start again (their notification handler, the tour where it was).</summary>
    internal void RestartPagesForTests() => StartTour31();

    /// <summary>After the sign-in: the tour where it was (the timer drives it).</summary>
    private void StartTour31()
    {
        // A tapped notification: "Wallpapers" (an update's banner is there too); 0.3.7: new pictures — their channel
        // (one) or «Канали» (several).
        _app.Host.OpenRequested = OpenFromNotification;
        LoadTour();
        _app.Host.TourRunning = () => _tour31 is not null;
        if (_tour31 is null)
        {
            EndTourUi();
            // 0.3.7: a notification tapped while the app was not running — its page now that the pages are here.
            if (_app.Host.PendingOpen is { } pending) { _app.Host.PendingOpen = null; Avalonia.Threading.Dispatcher.UIThread.Post(() => OpenFromNotification(pending)); }
            return;
        }
        _app.Host.PendingOpen = null; // the tour leads; a tapped notification does not take it elsewhere
        AppLog.Info($"Tour at step {_tour31}.");
        _tourTimer ??= new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(300), Avalonia.Threading.DispatcherPriority.Background, (_, _) => TourTick());
        _tourTimer.Start();
        Shell.BackGuard = TourBack;
        TourTick();
    }

    private void EndTourUi()
    {
        _tourTimer?.Stop();
        Shell.SetTour(null);
        Shell.TourTop = 0;
        Shell.NavSuppressed = false;
        Shell.BackHidden = false;
        Shell.BackGuard = null;
        TourNewMix = null;
        TourNewMixCheck = null;
        TourRuleCheck = null;
        TourChangeCheck = null;
        TourAddCheck = null;
        PickDone = null;
        Tour31Card = null;
        Tour31Target = null;
        _tourScene = null;
        foreach (var g in _gears) g.IsVisible = true;
    }

    /// <summary>
    /// 0.3.2: a new install's tour skipped before step 1 added @vizualhub — it is
    /// added quietly (as any channel: nothing changes in the Telegram account). Not on «Пройти тур знову» / «Почати з
    /// нуля», not over the limit of channels, never twice.
    /// </summary>
    private void AddTourChannelQuietly()
    {
        if (!_tourFresh) return;
        var s = _app.Engine.Settings;
        if (s.AllChannels.Contains(TwpSettings.TourChannel, StringComparer.OrdinalIgnoreCase) || s.AllChannels.Count >= TwpSettings.MaxChannels) return;
        var problems = _app.Engine.ApplySettings(s with { Channels = [.. s.AllChannels, TwpSettings.TourChannel] });
        AppLog.Info(problems.Count == 0 ? "Tour skipped: its channel added." : $"Tour skipped: its channel not added ({problems[0].Error}).");
    }

    /// <summary>
    /// 0.3.3: a new install starts with two channels; once its tour ends or is
    /// skipped, the two more of the earlier start are offered (both at once, or not now).
    /// </summary>
    private void OfferSuggestedChannels()
    {
        var s = _app.Engine.Settings;
        var missing = TwpSettings.SuggestedChannels.Where(c => !s.AllChannels.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count == 0 || s.AllChannels.Count + missing.Count > TwpSettings.MaxChannels) return;
        ShowConfirm(T.Get("sug.title"), T.Get("sug.body"), T.Get("sug.later"), T.Get("sug.add"), danger: false, () =>
        {
            var now = _app.Engine.Settings;
            var problems = _app.Engine.ApplySettings(now with { Channels = [.. now.AllChannels, .. missing.Where(c => !now.AllChannels.Contains(c, StringComparer.OrdinalIgnoreCase))] });
            AppLog.Info(problems.Count == 0 ? "Suggested channels added." : $"Suggested channels not added ({problems[0].Error}).");
            UpdateTabs();
        });
    }

    /// <summary>
    /// 0.4.8: a new install after its tour (or its skip) — copies of the channels and mixes in the account's «Збережене»
    /// (from another device, an earlier install) are offered first: their list, to restore one; none, a look that fails,
    /// or «Not now» — the suggested channels as before.
    /// </summary>
    private async Task OfferBackupsAsync()
    {
        IReadOnlyList<Twp.Core.Backups.SavedFile> list = [];
        if (_app.Engine.SignedInSource is not null)
        {
            try { list = await Task.Run(() => _app.Host.Backups.ListAsync()); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Backups not looked for after the tour ({ex.GetType().Name})."); }
        }
        try
        {
            var latest = list.MaxBy(f => f.Date);
            if (latest is null) { OfferSuggestedChannels(); return; }
            AppLog.Info($"Backups found after the tour: {list.Count}.");
            BackupsOfferedForTests = true;
            ShowConfirm(T.Get("bk.foundT"), T.Get("bk.foundB", ("from", DeviceOf(latest.Caption)), ("when", SettingsView.When(latest.Date))),
                T.Get("bk.foundLater"), T.Get("bk.foundGo"), danger: false, ShowBackups, OfferSuggestedChannels);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Backups not offered after the tour ({ex.GetType().Name})."); }
    }

    /// <summary>Tests: the copies were offered after the tour.</summary>
    internal bool BackupsOfferedForTests { get; private set; }

    private void FinishTour()
    {
        SaveTour(null);
        EndTourUi();
        AppLog.Info("Tour finished.");
        if (_tourFresh) Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = OfferBackupsAsync(), Avalonia.Threading.DispatcherPriority.Background);
        // The old cache becomes masters now (it waited for the tour).
        _ = Task.Run(() => { try { _app.Engine.ProcessOldCache(); } catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Old cache not checked ({ex.GetType().Name})."); } });
    }

    /// <summary>"Back" during the tour: a sheet or a menu closes as always; nothing else leaves the step.</summary>
    private bool TourBack() => _tour31 is >= 1 && !Shell.ModalOpen;

    /// <summary>«Пройти тур знову» and «Почати з нуля»: the tour from <paramref name="step"/>.</summary>
    internal void RestartTour(int step)
    {
        _firstShownAt = null;
        _firstStartNow = false;
        _tourFresh = false;
        // 0.3.5: the mixes made in an earlier tour do not count — a repeat makes its own,
        // or every step was skipped as done.
        _tourBefore = [.. MixesOrThrow.All.Select(m => m.Id)];
        SaveTour(step);
        StartTour31();
    }

    /// <summary>
    /// «Почати з нуля»: like a new install but signed in — no mixes, both screens not set up, nothing
    /// hidden, the cache emptied (the pictures on the screens stay there), the four default channels (the language and
    /// the theme stay); then the tour from its start.
    /// </summary>
    internal async Task StartOverAsync()
    {
        var mixes = MixesOrThrow;
        var screens = ScreensOrThrow;
        foreach (var m in mixes.All) mixes.Remove(m.Id);
        screens.SetMode(ScreenKind.Home, ScreenMode.None);
        screens.SetMode(ScreenKind.Lock, ScreenMode.None);
        _app.Engine.ClearHidden();
        _app.Engine.ClearPhotoChoices(); // 0.4.2: as a new install — Laterna looks at each channel again
        try { File.Delete(NotifyOfferMarker); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        try { File.Delete(BatteryOfferMarker); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // 0.3.7: offered again too
        try { File.Delete(BackupOfferMarker); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // 0.4.4: the backups' card again (while they are off)
        try { File.Delete(Path.Combine(_app.Host.Paths.Root, "shade-offer.done")); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // 0.4.6: the shade's offer again
        var now = _app.Engine.Settings;
        // The person's own switches stay — above all "Check for updates" (never turned on silently).
        var fresh = TwpSettings.ForNewInstall() with
        {
            Language = now.Language, Theme = now.Theme, SyncNetwork = now.SyncNetwork, SyncHours = now.SyncHours, CacheLimitGb = now.CacheLimitGb,
            AutoUpdate = now.AutoUpdate, NotifyNew = now.NotifyNew, NotifyUpdates = now.NotifyUpdates, KeepAlive = now.KeepAlive,
        };
        await Task.Run(() => _app.Engine.ApplySettings(fresh));
        await Task.Run(() => _app.Engine.ClearCache([]));
        AppLog.Info("Started over (signed in).");
        Shell.SwitchTab(NavTab.Wallpapers);
        Shell.PopToRoot();
        RestartTour(0);
    }

    // ---- what is done -----------------------------------------------------------------------------------------------

    private string BwName => T.Get("tr.nameBw");
    private string PickName => T.Get("tr.namePick");

    /// <summary>A name not taken yet: "Name", else "Name 2", "Name 3"…</summary>
    private string FreeName(string name)
    {
        var all = MixesOrThrow.All.Select(m => m.Name.Trim()).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var n = name;
        for (var i = 2; all.Contains(n); i++) n = $"{name} {i}";
        return n;
    }

    private static bool BwRule(MixRule r) => BwErrors(r).Count == 0;

    /// <summary>Step 2's list: (item key, done) and the first error's text.</summary>
    private static List<(string Key, bool Ok, string Error)> BwChecks(MixRule r)
    {
        var off = r.AllChannels ? (r.PerChannel ?? []).Count(kv => kv.Value.Off == true) : 0;
        return
        [
            ("tr.c.allCh", r.AllChannels, T.Get("tr.e.chans")),
            ("tr.c.n5", r.Take == MixTake.Latest && r.Count == 5, T.Get("tr.e.n5")),
            // The platform's orientation — a phone portrait, a tablet landscape.
            (Landscape ? "tr.c.land" : "tr.c.port", r.Orientation == TwpSettings.PlatformOrientation, T.Get(Landscape ? "tr.e.land" : "tr.e.port")),
            ("tr.c.bw", r.Colors.Count == 1 && r.Colors[0] == ColorTag.Mono, T.Get("tr.e.bw")),
            ("tr.c.skip1", off == 1, off == 0 ? T.Get("tr.e.skip0") : T.Get("tr.e.skip2", ("n", off))),
        ];
    }

    private static List<string> BwErrors(MixRule r) => [.. BwChecks(r).Where(c => !c.Ok).Select(c => c.Error)];

    private Mix? BwMix => MixesOrThrow.All.FirstOrDefault(m => m.Auto && m.Rule is { } r && BwRule(r) && !_tourBefore.Contains(m.Id));

    /// <summary>The tour of a tablet asks for landscape pictures (the platform's orientation).</summary>
    private static bool Landscape => TwpSettings.PlatformOrientation == ImageOrientation.Landscape;

    private static List<(string Key, bool Ok, string Error)> PickChecks(IReadOnlyList<ChannelImage> picked)
    {
        var wrong = picked.Count(i => !ImageClassifier.Fits(i.Target, TwpSettings.PlatformOrientation));
        var channels = picked.Select(i => i.Channel).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var list = new List<(string, bool, string)> { ("tr.c.pick3", picked.Count >= 3, T.Get("tr.e.pick3", ("n", picked.Count))) };
        // The tour's risk: the starting channels have few landscape pictures (wallpapers 0, androidwalls 8 of
        // the first 50) — on a tablet any channel will do.
        if (!Landscape) list.Add(("tr.c.pick2", channels >= 2, T.Get("tr.e.pick2")));
        list.Add(Landscape
            ? ("tr.c.pickLand", picked.Count > 0 && wrong == 0, T.Get("tr.e.pickPort", ("n", wrong)))
            : ("tr.c.pickPort", picked.Count > 0 && wrong == 0, T.Get("tr.e.pickLand", ("n", wrong))));
        return list;
    }

    private Mix? PickMix => MixesOrThrow.All.FirstOrDefault(m => !m.Auto && m.Manual.Count > 0 && PickChecks(m.Manual).All(c => c.Ok) && !_tourBefore.Contains(m.Id));

    private List<(string Key, bool Ok, string Error)> ScreenChecks(ScreenKind s, ScreenMode mode, IReadOnlyList<string> mixes, QueueOrder order, int interval)
    {
        var list = new List<(string, bool, string)> { ("tr.c.what", mode == ScreenMode.Mixes, T.Get("tr.e.what")) };
        if (s == ScreenKind.Home)
        {
            // 0.3.5: the tour's own mix (step 3), not any one.
            list.Add(("tr.c.tourMix", mixes.Count == 1 && mixes[0] == PickMix?.Id, T.Get("tr.e.tourMix", ("name", PickMix?.Name ?? PickName))));
            list.Add(("tr.c.ordH", order == QueueOrder.Random, T.Get("tr.e.ordH"))); // 0.3.3: the text names «Випадково»
            list.Add(("tr.c.intH", interval == 60, T.Get("tr.e.intH"))); // 0.3.2: the text names "every hour"
            return list;
        }
        var home = ScreensOrThrow.PlanOf(ScreenKind.Home);
        list.Add(("tr.c.tourMix", mixes.Count == 1 && mixes[0] == BwMix?.Id, T.Get("tr.e.tourMix", ("name", BwMix?.Name ?? BwName)))); // step 2's (so not Home's)
        list.Add(("tr.c.ord", order != home.Order, T.Get("tr.e.sameOrd")));
        list.Add(("tr.c.int", interval != home.IntervalMinutes, T.Get("tr.e.sameInt", ("every", IntervalText(home.IntervalMinutes)))));
        return list;
    }

    private static string IntervalText(int minutes) => minutes % 60 == 0 ? T.Plural("every.hour", minutes / 60) : T.Plural("every.min", minutes);

    private bool HomeOk()
    {
        var p = ScreensOrThrow.PlanOf(ScreenKind.Home);
        return ScreenChecks(ScreenKind.Home, p.Mode, p.MixIds, p.Order, p.IntervalMinutes).All(c => c.Item2);
    }

    private bool LockOk()
    {
        var p = ScreensOrThrow.PlanOf(ScreenKind.Lock);
        return ScreenChecks(ScreenKind.Lock, p.Mode, p.MixIds, p.Order, p.IntervalMinutes).All(c => c.Item2);
    }

    // ---- the tick ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// Float — over the dimmed page next to its target; Top — 0.3.2: over a sheet or a form, at the top
    /// of the screen, open, never over a part of it (the page and the sheet start under it); Dialog; Full.
    /// </summary>
    private enum CardKind { Float, Top, Dialog, Full }

    /// <param name="Why">0.3.2: "what this is and why", over the action (Muted).</param>
    private sealed record Scene(string Id, CardKind Kind, string? Target, string Title, string Text, IReadOnlyList<(string Key, bool Ok, string Error)>? Checks = null,
        string? Action = null, (string Label, Action Click)? Button = null, (string Label, Action Click)? Button2 = null, Control? Body = null, string? Why = null);

    /// <summary>A button's label as it is seen now (the tour names it so: «Далі» / «Вибрати картинки»…).</summary>
    private string LabelOf(string name, string fallback) => Find(name) is Button { Content: var c } ? c switch
    {
        string text => text,
        TextBlock tb when tb.Text is { } t => t,
        _ => fallback,
    } : fallback;

    private void TourTick()
    {
        if (_tour31 is not { } step) { EndTourUi(); return; }
        Shell.NavSuppressed = step == 0;
        Shell.BackHidden = step >= 1; // "on the tour's pages there is no Back in the bar"
        foreach (var g in _gears) g.IsVisible = false;
        Scene? scene;
        try { scene = _tourDialog is { } d ? DialogScene(d) : step == 0 ? StartScene() : StepScene(step); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Tour step not worked out ({ex.GetType().Name})."); scene = null; }
        if (_tour31 != step && _tourDialog is null) { _tourError = null; _tourFolded = false; TourTick(); return; } // the step moved on
        Render(scene, step);
    }

    private void Next(int step)
    {
        _tourError = null;
        _tourFolded = false;
        if (step > Tour31Steps) { FinishTour(); return; }
        SaveTour(step);
        AppLog.Info($"Tour step {step}.");
        Avalonia.Threading.Dispatcher.UIThread.Post(TourTick);
    }

    /// <summary>The first load until one channel is read, then the start.</summary>
    private Scene StartScene()
    {
        var channels = _app.Engine.Settings.AllChannels;
        // 0.3.2: the first load waits until every channel has its first 50 pictures
        // (or cannot be read: it does not hold the others), and shows at least 1.5 s (no blink).
        var problems = _app.Engine.Status.ChannelProblems;
        var ready = channels.Count(c => _app.Engine.IsReady(c) || problems.ContainsKey(c));
        _firstShownAt ??= DateTime.UtcNow;
        // A channel's photo is known only once the sync has read the channel: each one is
        // fetched right after that.
        var photoless = channels.Where(c => _app.Engine.Scanned(c) && _app.Engine.StoredAvatar(c) is null && _avatarAsked.Add(c)).ToList();
        if (photoless.Count > 0) FetchAvatarsForFirstLoad(photoless);
        if (!_firstStartNow && (ready < channels.Count || channels.Count == 0 || DateTime.UtcNow - _firstShownAt < TimeSpan.FromSeconds(FirstLoadAtLeastSeconds)))
        {
            // drawn again when what it shows changes (the channels' states, what is here, an error).
            var st = _app.Engine.Status;
            var big = _app.Engine.DownloadingNow is { Size: >= BigPicture } d ? $"{d.Channel}{d.Bytes / (1 << 20)}" : "";
            var sig = $"{st.State}|{st.FloodUntil}|{st.ChannelProblems.Count}|{big}|{FirstLoadLong}|{AvatarsKey(channels)}|"
                + string.Join(",", channels.Select(c => _app.Engine.Readiness(c).Here));
            return new Scene("first", CardKind.Full, null, "", sig, Body: FirstLoadView(channels));
        }
        return new Scene("intro", CardKind.Dialog, null, T.Get("tr.introT"), T.Get("tr.introB"),
            Button: (T.Get("tr.start"), () => Next(1)),
            Button2: (T.Get("tr.skipAll"), () => { _tourDialog = "skip"; TourTick(); }),
            Body: IntroList());
    }

    private Scene? DialogScene(string dialog) => dialog switch
    {
        "skip" => new Scene("skip", CardKind.Dialog, null, T.Get("tr.skipT"), T.Get("tr.skipB"),
            Button: (T.Get("tr.skipOk"), () => { _tourDialog = "again"; TourTick(); }),
            Button2: (T.Get("tr.skipBack"), () => { _tourDialog = null; TourTick(); })),
        "again" => new Scene("again", CardKind.Dialog, null, T.Get("tr.againT"), T.Get("tr.againB"),
            Button: (T.Get("tour.done"), () => { _tourDialog = null; AppLog.Info("Tour skipped."); AddTourChannelQuietly(); FinishTour(); })),
        _ => null,
    };

    private Scene? StepScene(int step)
    {
        var shell = Shell;
        var title = T.Get($"tr.s{step}T");
        // 0.3.3: a page the step does not lead to (a channel opened while it got ready) is
        // closed — there is no "Back" in the tour, and its target (a tab) was hidden under it.
        if (!shell.ModalOpen && shell.Depth > 1)
        {
            var top = shell.Top?.Content;
            var expected = step switch
            {
                2 => RulePage is { } r && top == r,
                // 3 → 4: the picked mix is made while «Обрати» is still on top (its page comes right after).
                3 or 4 => (PickPage is { } pk && top == pk) || (MixPage is { } mp && top == mp),
                _ => false,
            };
            if (!expected) shell.PopToRoot();
        }
        // A sheet the tour does not lead (a confirmation, the mix picker, a colour sheet): the tour steps aside.
        var sheet = shell.ModalOpen ? SheetForTests?.Name : null;
        switch (step)
        {
            case 1:
            {
                TourAddCheck = name => string.Equals(name, TwpSettings.TourChannel, StringComparison.OrdinalIgnoreCase) ? null : T.Get("tr.s1Bad");
                if (_app.Engine.Settings.AllChannels.Contains(TwpSettings.TourChannel, StringComparer.OrdinalIgnoreCase))
                {
                    // 0.3.2: the step goes on once the channel's first pictures are here.
                    if (!_app.Engine.FirstPicturesHere(TwpSettings.TourChannel) && External() is null)
                    {
                        var (n, need) = _app.Engine.Readiness(TwpSettings.TourChannel);
                        return new Scene("1wait", CardKind.Float, $"Channel_{TwpSettings.TourChannel}", title, T.Get("tr.s1Wait", ("n", n), ("total", need)), Body: WaitBar(n, need));
                    }
                    return new Scene("1done", CardKind.Float, $"Channel_{TwpSettings.TourChannel}", title, T.Get("tr.s1Done"), Button: (T.Get("tour.next"), () => Next(2)));
                }
                if (External() is { } why)
                    return new Scene("1ext", CardKind.Float, null, title, why + " " + T.Get("tr.skipStepB"), Button: (T.Get("tr.skipStep"), () => Next(2)));
                if (Find("AddChannelSheet") is not null) return new Scene("1c", CardKind.Top, "AddChannelOk", title, T.Get("tr.s1c"));
                if (shell.ModalOpen) return null;
                if (shell.Tab == NavTab.Channels && shell.Depth == 1) return new Scene("1b", CardKind.Float, "ChannelAdd", title, T.Get("tr.s1b"), Why: T.Get("tr.s1W"));
                return new Scene("1a", CardKind.Float, "nav:Channels", title, T.Get("tr.s1a"), Why: T.Get("tr.s1W"));
            }
            case 2:
            {
                if (BwMix is not null) { Next(3); return null; }
                TourNewMix = (FreeName(BwName), false);
                TourNewMixCheck = pick => { if (pick) TourError("tr.e.kindNew", T.Get("tr.e.kindNew")); return !pick; };
                TourRuleCheck = r => TourCheck(BwChecks(r));
                if (RulePage is { } rule && shell.Top?.Content == rule)
                    return shell.ModalOpen ? null : new Scene("2form", CardKind.Top, "RuleCreate", title, T.Get("tr.s2d", ("button", T.Get("new.create"))), BwChecks(rule.Current), T.Get("new.create"));
                if (sheet == "NewMixSheet") return new Scene("2c", CardKind.Top, "NewMixGo", title, T.Get("tr.s2c", ("button", LabelOf("NewMixGo", T.Get("new.next")))));
                if (shell.ModalOpen) return null;
                if (shell.Tab == NavTab.Mixes && shell.Depth == 1) return new Scene("2b", CardKind.Float, "MixAdd", title, T.Get("tr.s2b"), Why: T.Get("tr.s2W"));
                return new Scene("2a", CardKind.Float, "nav:Mixes", title, T.Get("tr.s2a"), Why: T.Get("tr.s2W"));
            }
            case 3:
            {
                if (PickMix is not null) { Next(4); return null; }
                TourNewMix = (FreeName(PickName), true);
                TourNewMixCheck = pick => { if (!pick) TourError("tr.e.kindPick", T.Get("tr.e.kindPick")); return pick; };
                PickDone = v => TourCheck(PickChecks(v.Picked));
                if (PickPage is { } pick && shell.Top?.Content == pick)
                {
                    if (shell.ModalOpen) return null;
                    var text = T.Get(Landscape ? "tr.s3c1" : "tr.s3c") + (pick.Strip.Orientation != TwpSettings.PlatformOrientation ? " " + T.Get(Landscape ? "tr.s3tipLand" : "tr.s3tip") : "");
                    return new Scene("3form", CardKind.Top, "PickDone", title, text, PickChecks(pick.Picked), T.Get("pick.done"));
                }
                if (sheet == "NewMixSheet") return new Scene("3b", CardKind.Top, "NewMixGo", title, T.Get("tr.s3b", ("button", LabelOf("NewMixGo", T.Get("new.pickGo")))));
                if (shell.ModalOpen) return null;
                if (shell.Tab == NavTab.Mixes && shell.Depth == 1) return new Scene("3a", CardKind.Float, "MixAdd", title, T.Get("tr.s3a"), Why: T.Get("tr.s3W"));
                return new Scene("3n", CardKind.Float, "nav:Mixes", title, T.Get("tr.s3n"), Why: T.Get("tr.s3W"));
            }
            case 4:
            {
                if (PickMix is not { } picked) { Next(3); return null; }
                if (picked.Fit == WallpaperFit.Fit) { Next(5); return null; }
                if (sheet == "FitSheet") return new Scene("4b", CardKind.Top, "MixFit_fit", title, T.Get("tr.s4b"));
                if (shell.ModalOpen) return null;
                var why = T.Get("tr.s4W");
                if (MixPage is { } page && shell.Top?.Content == page && page.Mix?.Id == picked.Id) return new Scene("4a", CardKind.Float, "FitRow", title, T.Get("tr.s4a", ("name", picked.Name)), Why: why);
                if (shell.Tab == NavTab.Mixes && shell.Depth == 1) return new Scene("4m", CardKind.Float, $"Mix_{picked.Id}", title, T.Get("tr.s4m", ("name", picked.Name)), Why: why);
                return new Scene("4n", CardKind.Float, "nav:Mixes", title, T.Get("tr.s3n"), Why: why);
            }
            case 5:
            {
                if (HomeOk() && LockOk()) { Next(6); return null; }
                TourChangeCheck = (s, mode, mixes, order, interval) => TourCheck(ScreenChecks(s, mode, mixes, order, interval));
                if (ChangeOpen is { } open)
                {
                    var d = open.Draft;
                    var home = open.Screen == ScreenKind.Home;
                    var name = home ? (PickMix?.Name ?? PickName) : (BwMix?.Name ?? BwName);
                    // {every}: an interval other than Home's (Home is checked for "every hour"), so the text and the list agree.
                    var every = T.Get(ScreensOrThrow.PlanOf(ScreenKind.Home).IntervalMinutes == 60 ? "set.int.180" : "set.int.60"); // as the segment reads
                    return new Scene($"5{(home ? "h" : "l")}form", CardKind.Top, "ChangeDone", title, T.Get(home ? "tr.s5c" : "tr.s5e", ("name", name), ("every", every)),
                        ScreenChecks(open.Screen, d.Mode, d.Mixes, d.Order, d.Interval), T.Get("chg.done"), Why: T.Get(home ? "tr.s5hW" : "tr.s5lW"));
                }
                if (shell.ModalOpen) return null;
                // 0.3.2: a page left over the root of "Wallpapers" closes (the cards are on the root).
                if (shell.Tab == NavTab.Wallpapers && shell.Depth > 1) shell.PopToRoot();
                if (shell.Tab == NavTab.Wallpapers && shell.Depth == 1)
                    return HomeOk() ? new Scene("5d", CardKind.Float, "card:Lock", title, T.Get("tr.s5d")) : new Scene("5b", CardKind.Float, "card:Home", title, T.Get("tr.s5b"), Why: T.Get("tr.s5W"));
                return new Scene("5a", CardKind.Float, "nav:Wallpapers", title, T.Get("tr.s5a"), Why: T.Get("tr.s5W"));
            }
            default:
                return new Scene("6", CardKind.Dialog, null, T.Get("tr.s6T"), T.Get("tr.s6b"), Button: (T.Get("tour.done"), FinishTour), Body: DoneMark());
        }
    }

    /// <summary>Step 1 cannot be done for an outside reason: the channel is not found or protected, no network, a long FLOOD_WAIT.</summary>
    private string? External()
    {
        var st = _app.Engine.Status;
        if (st.State == Twp.Core.Engine.EngineState.Offline) return T.Get("tr.s1Off");
        if (st.FloodUntil is { } f && f - DateTimeOffset.UtcNow > TimeSpan.FromMinutes(5)) return T.Get("tr.s1Flood", ("min", (int)Math.Ceiling((f - DateTimeOffset.UtcNow).TotalMinutes)));
        if (Find("AddChannelErr") is TextBlock { IsVisible: true } err
            && (err.Text == T.Get("set.channelErr", ("channel", TwpSettings.TourChannel)) || err.Text == T.Get("set.channelProtected", ("channel", TwpSettings.TourChannel))))
            return T.Get("tr.s1Gone");
        return null;
    }

    /// <summary>A form's action tapped: true when every item is done; else the first one's error (the card opens).</summary>
    private bool TourCheck(IReadOnlyList<(string Key, bool Ok, string Error)> checks)
    {
        var bad = checks.FirstOrDefault(c => !c.Ok);
        if (bad.Key is null) { _tourError = null; return true; }
        TourError(bad.Key, bad.Error);
        return false;
    }

    /// <summary>A wrong action on a tour card: the card opens with the error (red, its own text — never the card's).</summary>
    private void TourError(string key, string error)
    {
        _tourError = error;
        _tourErrorScene = null; // bound to the card it is shown on next
        _tourFolded = false;
        _tourScene = null; // draw again
        AppLog.Info($"Tour step {_tour31}: not yet ({key}).");
        Avalonia.Threading.Dispatcher.UIThread.Post(TourTick);
    }

    // ---- drawing ----------------------------------------------------------------------------------------------------

    private readonly List<Button> _gears = [];

    private Control? Find(string name)
    {
        if (name.StartsWith("nav:", StringComparison.Ordinal)) return Shell.NavButton(Enum.Parse<NavTab>(name[4..]));
        if (name == "card:Home") return _screensView?.HomeCard.ChangeButton;
        if (name == "card:Lock") return _screensView?.LockCard.ChangeButton;
        return Shell.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible);
    }

    private void Render(Scene? scene, int step)
    {
        var size = Shell.Bounds.Size;
        if (scene is null || size.Width <= 0) { Shell.SetTour(null); Shell.TourTop = 0; Tour31Card = null; Tour31Target = null; _tourScene = null; return; }
        // 0.3.5 (a tester's note): an error belongs to the card it was made on — the next card of the step starts clean.
        // An error belongs to the card it was first shown on (not the one it was made on: the card may change in the
        // same moment — a sheet made again); another card later starts clean.
        if (scene.Id != _tourSceneId)
        {
            _tourSceneId = scene.Id;
            _tourFolded = false;
            if (_tourError is not null && _tourErrorScene is not null && _tourErrorScene != scene.Id) { _tourError = null; _tourErrorScene = null; }
            AppLog.Debug($"Tour card {scene.Id}.");
        }
        if (_tourError is not null) _tourErrorScene ??= scene.Id;
        if (scene.Kind != CardKind.Top) Shell.TourTop = 0;
        var target = scene.Target is { } t ? Find(t) : null;
        if (target is not null && scene.Kind == CardKind.Float) target.BringIntoView();
        var rect = target?.TransformToVisual(Shell) is { } m ? new Rect(target.Bounds.Size).TransformToAABB(m) : (Rect?)null;
        // 0.3.2: a target made again and not laid out yet (no size) — the card stays where it was.
        if (target is not null && rect is { Width: <= 0 } or { Height: <= 0 } && _tourScene is not null && _tourScene.StartsWith(scene.Id + "|", StringComparison.Ordinal)) return;
        var key = $"{scene.Id}|{rect}|{size}|{_tourFolded}|{Shell.KeyboardOpen}|{_tourError}|{scene.Text}|{string.Join(",", scene.Checks?.Select(c => c.Ok) ?? [])}";
        if (key == _tourScene) return;
        _tourScene = key;
        Tour31Target = target;
        var parts = new List<Control>();
        // A card is measured only once it is in the tree (with the app's styles: a measure before that set the
        // buttons up without them for good); its place is worked out after SetTour.
        Action? place = null;
        switch (scene.Kind)
        {
            case CardKind.Full:
            {
                var page = new Border { Name = "FirstLoad", Width = size.Width, Height = size.Height, Child = scene.Body };
                page[!Border.BackgroundProperty] = page.GetResourceObservable("Bg").ToBinding();
                parts.Add(page);
                Tour31Card = page;
                break;
            }
            case CardKind.Dialog:
            {
                parts.Add(Dim(size, null));
                var card = DialogCard(scene, size);
                parts.Add(card);
                place = () =>
                {
                    card.Measure(new Size(card.Width, double.PositiveInfinity));
                    Canvas.SetLeft(card, (size.Width - card.Width) / 2);
                    Canvas.SetTop(card, Math.Max(16, (size.Height - card.DesiredSize.Height) / 2));
                };
                Tour31Card = card;
                break;
            }
            case CardKind.Float:
            {
                Rect? hole = rect?.Inflate(4).Intersect(new Rect(size).Deflate(2));
                // 0.3.3: while a channel gets its first pictures it is shown, not opened —
                // the dimming has no hole to tap through (the ring still marks it).
                parts.Add(Dim(size, scene.Id == "1wait" ? null : hole));
                if (hole is { } h) parts.Add(Ring(h));
                var card = StepCard(scene, step, size, pinned: false);
                parts.Add(card);
                place = () =>
                {
                    card.Measure(new Size(card.Width, double.PositiveInfinity));
                    var ch = card.DesiredSize.Height;
                    double top;
                    if (hole is { } r) top = r.Bottom + 12 + ch + 16 <= size.Height ? r.Bottom + 12 : Math.Max(16, r.Y - 12 - ch);
                    else top = Math.Max(16, (size.Height - ch) / 2);
                    Canvas.SetLeft(card, 16);
                    Canvas.SetTop(card, top);
                };
                Tour31Card = card;
                break;
            }
            case CardKind.Top:
            {
                // 0.3.2: no dimming, the card at the top of the screen, open; the page (its bar too) and the
                // sheet start under it — it covers no part of them. The action has a ring.
                if (rect is { } r) parts.Add(Ring(r.Inflate(2), target is Button { CornerRadius: var cr } ? cr.TopLeft + 2 : 12));
                var card = StepCard(scene, step, size, pinned: true);
                parts.Add(card);
                place = () =>
                {
                    card.Measure(new Size(card.Width, double.PositiveInfinity));
                    var top = Shell.Safe.Top + 8;
                    Canvas.SetLeft(card, 8);
                    Canvas.SetTop(card, top);
                    Shell.TourTop = 8 + card.DesiredSize.Height + 8;
                };
                Tour31Card = card;
                break;
            }
        }
        Shell.SetTour(parts);
        place?.Invoke();
    }

    private static Avalonia.Controls.Shapes.Path Dim(Size size, Rect? hole)
    {
        Geometry g = hole is { } h
            ? new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { new RectangleGeometry(new Rect(size)), new RectangleGeometry(h, 20, 20) } }
            : new RectangleGeometry(new Rect(size));
        var dim = new Avalonia.Controls.Shapes.Path { Name = "TourDim", Data = g, Fill = new SolidColorBrush(Color.FromArgb(168, 0x0A, 0x09, 0x08)) };
        // A tap outside the target does nothing (the screen reader says so).
        Avalonia.Automation.AutomationProperties.SetName(dim, T.Get("tr.lockedName"));
        dim.PointerPressed += (_, e) => e.Handled = true;
        return dim;
    }

    private static Border Ring(Rect r, double radius = 20)
    {
        var ring = new Border { Name = "TourRing", Width = r.Width, Height = r.Height, CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(2), IsHitTestVisible = false };
        ring[!Border.BorderBrushProperty] = ring.GetResourceObservable("Accent").ToBinding();
        Canvas.SetLeft(ring, r.X);
        Canvas.SetTop(ring, r.Y);
        return ring;
    }

    private Border Card(double width, Control child, string name)
    {
        var card = new Border { Name = name, Width = Math.Max(1, width), // 0.3.5: the window comes back as 1×1 for a moment (a tester's log: -31)
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Child = child,
            BoxShadow = BoxShadows.Parse("0 8 24 0 #33000000") };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("Surface").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable(Shell.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "BorderStrong" : "Border").ToBinding();
        Avalonia.Automation.AutomationProperties.SetLiveSetting(card, Avalonia.Automation.AutomationLiveSetting.Polite);
        return card;
    }

    private Border DialogCard(Scene scene, Size size)
    {
        var stack = new StackPanel { Margin = new Thickness(20, 20, 20, 16) };
        if (scene.Body is { } body && scene.Id == "6") stack.Children.Add(body);
        stack.Children.Add(new TextBlock { Text = scene.Title, FontSize = 20, LineHeight = 28, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = scene.Text, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 16), Classes = { "muted" } });
        if (scene.Body is { } list && scene.Id != "6") stack.Children.Add(list);
        if (scene.Button is { } b)
        {
            var main = new Button { Name = "TourMain", Content = b.Label, Classes = { "primary" }, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            main.Click += (_, _) => b.Click();
            stack.Children.Add(main);
        }
        if (scene.Button2 is { } b2)
        {
            // «Пропустити тур» — ghost; «Повернутися до туру» — a frame and the focus (the safe one).
            var second = new Button { Name = "TourSecond", Content = b2.Label, MinHeight = 48, Width = double.NaN, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), Classes = { scene.Id == "skip" ? "outline" : "ghost" } };
            if (scene.Id != "skip") second[!Button.ForegroundProperty] = second.GetResourceObservable("Muted").ToBinding();
            second.Click += (_, _) => b2.Click();
            stack.Children.Add(second);
            if (scene.Id == "skip") Avalonia.Threading.Dispatcher.UIThread.Post(() => second.Focus());
        }
        return Card(Math.Min(400, size.Width - 32), stack, "TourDialog");
    }

    private Border StepCard(Scene scene, int step, Size size, bool pinned)
    {
        var stack = new StackPanel { Margin = new Thickness(16, 6, 12, 14) };
        // 0.3.2: open on entry; one line while the keyboard is open or when the person folded it.
        // 0.3.3: open while typing too (the field is above the keyboard, the card above the
        // sheet); folded only when the person folds it.
        var collapsed = pinned && _tourFolded && _tourError is null;
        var left = scene.Checks?.Count(c => !c.Ok) ?? 0;
        if (collapsed)
        {
            // one row — the step's name, "Step n of 6 · Left: n" (or all set), and the chevron to open the list.
            var name = new TextBlock { Text = scene.Title, FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            // A step without a list says only where it is (not "all set — tap «»").
            var sub = MixUi.Muted(T.Get("tr.step", ("n", step), ("total", Tour31Steps)) + (scene.Checks is null ? "" : " · " + (left == 0 ? T.Get("tr.allOk", ("button", scene.Action ?? "")) : T.Get("tr.left", ("n", left)))));
            var open = new Button { Name = "TourExpand", Classes = { "ghost" }, Width = 44, Height = 44, Content = MixUi.Icon("Icon.chevU", 20, "Text") };
            Avalonia.Automation.AutomationProperties.SetName(open, T.Get("tr.expand"));
            open.Click += (_, _) => { _tourFolded = false; _tourScene = null; TourTick(); };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 48 };
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, sub } };
            Grid.SetColumn(open, 1);
            row.Children.AddRange([texts, open]);
            stack.Margin = new Thickness(16, 4, 4, 4);
            stack.Children.Add(row);
            return Card(size.Width - 16, stack, "TourCard");
        }
        // The head: "Step n of 6", the dots, «Пропустити тур».
        var count = MixUi.Muted(T.Get("tr.step", ("n", step), ("total", Tour31Steps)));
        count.FontWeight = FontWeight.Medium;
        count.VerticalAlignment = VerticalAlignment.Center;
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        for (var i = 1; i <= Tour31Steps; i++)
        {
            var d = new Border { Width = i == step ? 16 : 6, Height = 6, CornerRadius = new CornerRadius(3), Opacity = i < step ? 0.45 : 1 };
            d[!Border.BackgroundProperty] = d.GetResourceObservable(i <= step ? "Accent" : "BorderStrong").ToBinding();
            dots.Children.Add(d);
        }
        var skip = new Button { Name = "TourSkipAll", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, Padding = new Thickness(10, 0), Content = T.Get("tr.skipAll"), FontSize = 13 };
        skip[!Button.ForegroundProperty] = skip.GetResourceObservable("Muted").ToBinding();
        skip.Click += (_, _) => { _tourDialog = "skip"; TourTick(); };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 44 };
        Grid.SetColumn(dots, 1);
        Grid.SetColumn(skip, 2);
        head.Children.AddRange([count, dots, skip]);
        if (pinned)
        {
            var close = new Button { Name = "TourCollapse", Classes = { "ghost" }, Width = 44, Height = 44, Content = MixUi.Icon("Icon.chevDown", 20, "Text") };
            Avalonia.Automation.AutomationProperties.SetName(close, T.Get("tr.collapse"));
            close.Click += (_, _) => { _tourFolded = true; _tourScene = null; TourTick(); };
            head.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto");
            Grid.SetColumn(close, 3);
            head.Children.Add(close);
        }
        stack.Children.Add(head);
        var titleText = _tourError is not null && scene.Checks is not null ? T.Get("tr.notYet") + " · " + scene.Title : scene.Title;
        var title = new TextBlock { Text = titleText, FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        if (_tourError is not null && scene.Checks is not null) title[!TextBlock.ForegroundProperty] = title.GetResourceObservable("Danger").ToBinding();
        stack.Children.Add(title);
        // 0.3.2: first what this is and why (Muted), then what to tap.
        if (scene.Why is { } why)
            stack.Children.Add(new TextBlock { Name = "TourWhy", Text = why, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 4, 0), Classes = { "muted" } });
        stack.Children.Add(new TextBlock { Name = "TourText", Text = scene.Text, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, scene.Why is null ? 4 : 8, 4, 0) });
        if (scene.Body is { } body) stack.Children.Add(body);
        if (scene.Checks is { } checks)
        {
            var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = size.Width >= 360 ? 2 : 1, Margin = new Thickness(0, 8, 4, 0), Name = "TourChecks" };
            Avalonia.Automation.AutomationProperties.SetName(grid, T.Get("tr.listName"));
            var firstBad = checks.FirstOrDefault(c => !c.Ok).Key;
            foreach (var (k, ok, _) in checks)
            {
                var bad = _tourError is not null && k == firstBad;
                var icon = MixUi.Icon(ok ? "Icon.circleCheck" : bad ? "Icon.circleAlert" : "Icon.circle", 16, ok ? "Accent" : bad ? "Danger" : "Muted");
                var text = new TextBlock { Text = T.Get(k), FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = bad ? FontWeight.Medium : FontWeight.Normal };
                text[!TextBlock.ForegroundProperty] = text.GetResourceObservable(bad ? "Danger" : ok ? "Text" : "Muted").ToBinding();
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(0, 3, 8, 3) };
                Grid.SetColumn(text, 1);
                row.Children.AddRange([icon, text]);
                grid.Children.Add(row);
            }
            stack.Children.Add(grid);
        }
        if (_tourError is { } err)
        {
            var errText = new TextBlock { Name = "TourError", Text = err, FontSize = 13, LineHeight = 18, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            errText[!TextBlock.ForegroundProperty] = errText.GetResourceObservable("Danger").ToBinding();
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6 };
            Grid.SetColumn(errText, 1);
            line.Children.AddRange([MixUi.Icon("Icon.alert", 16, "Danger"), errText]);
            var box = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8), Margin = new Thickness(0, 8, 4, 0), Child = line };
            box[!Border.BackgroundProperty] = box.GetResourceObservable("DangerSoft").ToBinding();
            stack.Children.Add(box);
        }
        if (scene.Button is { } b)
        {
            var main = new Button { Name = "TourMain", Content = b.Label, Classes = { "primary" }, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 4, 0) };
            main.Click += (_, _) => b.Click();
            stack.Children.Add(main);
        }
        return Card(size.Width - (pinned ? 16 : 32), stack, "TourCard");
    }

    /// <summary>A thin progress bar (Accent on Border).</summary>
    private static Control Bar(int n, int total, double height)
    {
        var bar = new ProgressBar { Minimum = 0, Maximum = Math.Max(1, total), Value = Math.Min(n, total), Height = height, MinHeight = height, CornerRadius = new CornerRadius(height / 2) };
        bar[!ProgressBar.ForegroundProperty] = bar.GetResourceObservable("Accent").ToBinding();
        bar[!ProgressBar.BackgroundProperty] = bar.GetResourceObservable("Border").ToBinding();
        return bar;
    }

    /// <summary>0.3.2: the channel's first pictures coming — a loader and a bar (Accent on Border).</summary>
    private static Control WaitBar(int n, int total)
    {
        var bar = new ProgressBar { Name = "TourWaitBar", Minimum = 0, Maximum = Math.Max(1, total), Value = Math.Min(n, total), Height = 4, MinHeight = 4, CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center };
        bar[!ProgressBar.ForegroundProperty] = bar.GetResourceObservable("Accent").ToBinding();
        bar[!ProgressBar.BackgroundProperty] = bar.GetResourceObservable("Border").ToBinding();
        var loader = MixUi.Icon("Icon.loader", 16, "Accent");
        loader.Classes.Add("spin");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, Margin = new Thickness(0, 10, 4, 0) };
        Grid.SetColumn(bar, 1);
        row.Children.AddRange([loader, bar]);
        return row;
    }

    private Control IntroList()
    {
        var list = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (icon, key) in new[] { ("Icon.at", "tr.intro1"), ("Icon.layers", "tr.intro2"), ("Icon.phone", "tr.intro3") })
        {
            var text = new TextBlock { Text = T.Get(key), FontSize = 14, LineHeight = 20, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
            Grid.SetColumn(text, 1);
            row.Children.AddRange([MixUi.Icon(icon, 16, "Accent"), text]);
            list.Children.Add(row);
        }
        return list;
    }

    private static Control DoneMark()
    {
        var circle = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
        circle[!Border.BackgroundProperty] = circle.GetResourceObservable("AccentSoft").ToBinding();
        var icon = MixUi.Icon("Icon.circleCheck", 32, "Accent");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        circle.Child = icon;
        return circle;
    }

    // ---- the first load ----------------------------------------------------------------------------------

    private DateTime? _firstShownAt;
    private readonly HashSet<string> _avatarAsked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>0.3.3: «Почати зараз» was tapped — the tour starts, the rest downloads in the background.</summary>
    private bool _firstStartNow;

    /// <summary>0.3.3: after this long the first load offers «Почати зараз».</summary>
    internal static TimeSpan FirstLoadPatience { get; set; } = TimeSpan.FromMinutes(2);

    private bool FirstLoadLong => _firstShownAt is { } at && DateTime.UtcNow - at >= FirstLoadPatience;

    /// <summary>A file this large gets its own line with its megabytes (it looked stuck).</summary>
    private const long BigPicture = 5L << 20;

    private string AvatarsKey(IEnumerable<string> channels) => string.Join(",", channels.Select(c => _app.Engine.StoredAvatar(c) is null ? 0 : 1));

    /// <summary>0.3.3: the channels' photos on the first load at once.</summary>
    private void FetchAvatarsForFirstLoad(IReadOnlyList<string> channels) => _ = Task.Run(async () =>
    {
        foreach (var c in channels.ToList())
            try { await _app.Engine.GetAvatarAsync(c, CancellationToken.None); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Channel avatar not loaded for the first load ({ex.GetType().Name})."); }
    });

    private static Border FirstAvatar(Twp.Core.Engine.WallpaperEngine engine, string channel)
    {
        var avatar = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
        avatar[!Border.BackgroundProperty] = avatar.GetResourceObservable("AccentSoft").ToBinding();
        avatar.Child = new TextBlock { Text = channel[..1].ToUpperInvariant(), FontSize = 13, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (engine.StoredAvatar(channel) is { } file)
            try { using var fs = File.OpenRead(file); avatar.Child = new Image { Source = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(fs, 64), Stretch = Stretch.UniformToFill }; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Avatar not shown ({ex.GetType().Name})."); }
        return avatar;
    }

    /// <summary>A picture of the first load, as the warning reckons it (originals of a few MB, with room to spare).</summary>
    private const long FirstPictureBytes = 4L << 20;

    /// <summary>The first load shows at least this long (tests: 0).</summary>
    internal static double FirstLoadAtLeastSeconds { get; set; } = 1.5;

    private Control FirstLoadView(IReadOnlyList<string> channels)
    {
        var st = _app.Engine.Status;
        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 24 + Shell.Safe.Top, 24, 24) };
        root.Children.Add(center);
        var error = st.State switch
        {
            Twp.Core.Engine.EngineState.Offline => ("Icon.wifiOff2", "fl.offT", "fl.offB", false),
            Twp.Core.Engine.EngineState.Flood => ("Icon.hourglass", "fl.floodT", "fl.floodB", false),
            _ => st.ChannelProblems.Count == channels.Count && channels.Count > 0 ? ("Icon.alert", "fl.errT", "login.errBody", true) : ((string, string, string, bool)?)null,
        };
        if (error is { } e)
        {
            // a circle with the sign, what happened, «Спробувати знову» and «Вийти з Telegram» at the bottom.
            var circle = new Border { Width = 72, Height = 72, CornerRadius = new CornerRadius(36), HorizontalAlignment = HorizontalAlignment.Center };
            circle[!Border.BackgroundProperty] = circle.GetResourceObservable(e.Item4 ? "DangerSoft" : "Surface2").ToBinding();
            var ic = MixUi.Icon(e.Item1, 32, e.Item4 ? "Danger" : "Muted");
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            ic.VerticalAlignment = VerticalAlignment.Center;
            circle.Child = ic;
            var floodTime = st.FloodUntil is { } f ? T.Time(f) : "";
            center.Children.Add(circle);
            center.Children.Add(new TextBlock { Text = T.Get(e.Item2), FontSize = 20, LineHeight = 28, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 16, 0, 0) });
            center.Children.Add(new TextBlock { Text = T.Get(e.Item3, ("time", floodTime)), FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0), Classes = { "muted" } });
            var retry = new Button { Name = "FirstRetry", Classes = { "primary" }, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { MixUi.Icon("Icon.refresh", 16, "OnAccent"), new TextBlock { Text = T.Get("login.retry"), VerticalAlignment = VerticalAlignment.Center } } },
                IsEnabled = st.State != Twp.Core.Engine.EngineState.Flood };
            retry.Click += (_, _) => _ = _app.Engine.SyncNowAsync();
            var logout = new Button { Name = "FirstLogout", Classes = { "ghost" }, Width = double.NaN, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center, Content = T.Get("set.logout") };
            logout[!Button.ForegroundProperty] = logout.GetResourceObservable("Muted").ToBinding();
            logout.Click += (_, _) => ShowSignOut();
            var bottom = new StackPanel { Margin = new Thickness(16, 0, 16, 16 + Shell.Safe.Bottom), Spacing = 4, Children = { retry, logout } };
            Grid.SetRow(bottom, 1);
            root.Children.Add(bottom);
            return root;
        }
        // the mark, the title, what happens, the channels with their state, the bar, what was found.
        var mark = new Image { Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left };
        try { mark.Source = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Twp.App/Assets/app-64.png"))); } catch (Exception) { }
        center.Children.Add(mark);
        center.Children.Add(new TextBlock { Text = T.Get("fl.title"), FontSize = 20, LineHeight = 28, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 20, 0, 0) });
        center.Children.Add(new TextBlock { Text = T.Get("fl.body"), FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 24), Classes = { "muted" } });
        var list = new StackPanel { Name = "FirstChannels" };
        var problems = st.ChannelProblems;
        int allHere = 0, allNeed = 0, readyCount = 0;
        foreach (var c in channels)
        {
            // 0.3.2: «N з 50» and a thin bar under the name while it comes; done — a check; a problem — the alert.
            var problem = problems.ContainsKey(c);
            var done = !problem && _app.Engine.FirstPicturesHere(c);
            var (here, need) = _app.Engine.Readiness(c);
            if (!problem) { allHere += Math.Min(here, need); allNeed += need; }
            if (done || problem) readyCount++;
            var state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            if (problem)
            {
                var failed = problems[c] == Twp.Core.Engine.ChannelProblem.Failed;
                state.Children.Add(MixUi.Icon("Icon.alert", 16, failed ? "Warn" : "Danger"));
                state.Children.Add(MixUi.Muted(T.Get(failed ? "ch.failed" : problems[c] == Twp.Core.Engine.ChannelProblem.Protected ? "ch.protected" : "ch.notFound")));
            }
            else if (done) { state.Children.Add(MixUi.Icon("Icon.check", 16, "Accent")); state.Children.Add(MixUi.Muted(T.Get("fl.chDone"))); }
            else state.Children.Add(MixUi.Muted(here == 0 && !_app.Engine.Scanned(c) ? T.Get("fl.chWait") : T.Get("fl.chProg", ("n", here), ("total", need))));
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10, MinHeight = 52, Margin = new Thickness(12, 0) };
            var nameText = new TextBlock { Text = "@" + c, FontSize = 14, FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis };
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4, Children = { nameText } };
            if (!done && !problem && here > 0) name.Children.Add(Bar(here, need, 3));
            var avatar = FirstAvatar(_app.Engine, c);
            Grid.SetColumn(name, 1);
            Grid.SetColumn(state, 2);
            row.Children.AddRange([avatar, name, state]);
            if (list.Children.Count > 0) { var l = new Border { Height = 1 }; l[!Border.BackgroundProperty] = l.GetResourceObservable("Border").ToBinding(); list.Children.Add(l); }
            list.Children.Add(row);
        }
        var box = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Child = list };
        box[!Border.BackgroundProperty] = box.GetResourceObservable("Surface").ToBinding();
        box[!Border.BorderBrushProperty] = box.GetResourceObservable("Border").ToBinding();
        // 0.3.2: low storage — a warning over the list (the downloads go on as far as they can).
        var needBytes = (long)Twp.Core.Engine.WallpaperEngine.FirstPictures * Math.Max(1, channels.Count) * FirstPictureBytes;
        if (_app.Engine.FreeBytes() is { } free && free - Twp.Core.Engine.WallpaperEngine.FreeSpaceReserve < needBytes)
        {
            var warnText = new TextBlock { Name = "FirstSpace", Text = T.Get("fl.space", ("free", SizeText(free)), ("need", SizeText(needBytes))), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
            warnText[!TextBlock.ForegroundProperty] = warnText.GetResourceObservable("Warn").ToBinding();
            var warnRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
            Grid.SetColumn(warnText, 1);
            warnRow.Children.AddRange([MixUi.Icon("Icon.warn", 16, "Warn"), warnText]);
            var warn = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8), Margin = new Thickness(0, 0, 0, 12), Child = warnRow };
            warn[!Border.BackgroundProperty] = warn.GetResourceObservable("WarnSoft").ToBinding();
            center.Children.Add(warn);
        }
        center.Children.Add(box);
        var share = allNeed == 0 ? 0 : (double)allHere / allNeed;
        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 16, 0, 0), ClipToBounds = true };
        track[!Border.BackgroundProperty] = track.GetResourceObservable("Border").ToBinding();
        var bar = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, (Shell.Bounds.Width - 48) * share) };
        bar[!Border.BackgroundProperty] = bar.GetResourceObservable("Accent").ToBinding();
        track.Child = bar;
        center.Children.Add(track);
        center.Children.Add(new TextBlock { Name = "FirstFound", Text = T.Get("fl.total", ("k", readyCount), ("m", channels.Count), ("size", SizeText(_app.Engine.CacheBytes()))),
            FontSize = 12, LineHeight = 16, Margin = new Thickness(0, 8, 0, 0), Classes = { "muted" } });
        if (_app.Engine.DownloadingNow is { Size: >= BigPicture } d)
            center.Children.Add(new TextBlock { Name = "FirstBig", Text = T.Get("fl.big", ("channel", d.Channel), ("done", (d.Bytes / 1048576.0).ToString("0.0", T.Culture)), ("total", (d.Size / 1048576.0).ToString("0.0", T.Culture))),
                FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Classes = { "muted" } });
        center.Children.Add(new TextBlock { Text = T.Get("fl.next"), FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Classes = { "muted" } });
        if (FirstLoadLong)
        {
            // 0.3.3: never kept waiting long — start now, the rest comes in the background.
            center.Children.Add(new TextBlock { Text = T.Get("fl.startNowB"), FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 20, 0, 8) });
            var now = new Button { Name = "FirstStartNow", Classes = { "primary" }, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = T.Get("fl.startNow") };
            now.Click += (_, _) => { _firstStartNow = true; AppLog.Info("First load: started before every channel was ready."); TourTick(); };
            center.Children.Add(now);
        }
        return new ScrollViewer { Content = root, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }
}

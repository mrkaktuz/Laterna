using Avalonia.Controls;
using Avalonia.Threading;
using Twp.Core;
using Twp.Core.Settings;

namespace Twp.App.Views;

/// <summary>
/// rc.10: the phone's general settings have no "Save". A segment, a switch or the language list applies at once; a
/// field (the custom interval, the cache limit) 1 s after the last change or when it loses the focus. A value that does
/// not pass shows its error at the field and the last good one stays in effect. "Back" applies a pending field and goes.
/// </summary>
public partial class SettingsView
{
    /// <summary>The pause after the last change of a field before it is applied (tests shorten it).</summary>
    internal static TimeSpan ApplyDelay { get; set; } = TimeSpan.FromSeconds(1);

    private int _applyGen;
    private bool _applyWaiting, _applying, _applyAgain;

    /// <summary>The general phone page applies every change itself (no footer, no "Back" question).</summary>
    internal bool AutoApply => _phone && _phonePage == PhoneSettingsPage.General;

    /// <summary>Applied settings (the language too): the pages around follow.</summary>
    public event Action<TwpSettings>? Applied;

    /// <summary>Called once the page shows the saved values: from now on a change is the person's.</summary>
    private void HookAutoApply()
    {
        Footer.IsVisible = false;
        foreach (var b in _intervalButtons) b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true && (int)b.Tag! != CustomInterval) ApplySoon(now: true); };
        foreach (var group in new[] { _targetButtons, _fitButtons, _networkButtons, _syncButtons, _themeButtons })
            foreach (var b in group) b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true) ApplySoon(now: true); };
        AutoUpdate.IsCheckedChanged += (_, _) => { _autoUpdateChanged = true; ApplySoon(now: true); };
        Autostart.IsCheckedChanged += (_, _) => ApplyAutostart();
        LangBox.SelectionChanged += (_, _) => ApplySoon(now: true);
        CustomValue.ValueChanged += (_, _) => { if (CustomSelected) ApplySoon(now: false); };
        CustomUnit.SelectionChanged += (_, _) => { if (CustomSelected) ApplySoon(now: false); };
        CacheGb.ValueChanged += (_, _) => ApplySoon(now: false);
        foreach (var field in new Control[] { CustomValue, CustomUnit, CacheGb })
            field.LostFocus += (_, _) => { if (_applyWaiting) ApplySoon(now: true); };
    }

    private bool _autostartReverting;

    private bool _autoUpdateChanged;

    /// <summary>Raised after the "update by itself" switch was applied: on, off or failed (null).</summary>
    internal event Action<bool?>? AutoUpdateApplied;

    /// <summary>Raised after the autostart switch was applied: on (true), off (false) or failed (null).</summary>
    internal event Action<bool?>? AutostartApplied;

    /// <summary>
    /// The autostart switch writes Windows' Run entry at once (it is not a setting of the file): on — the entry of this
    /// exe with --autostart, off — none. A refusal puts the switch back to what Windows has.
    /// </summary>
    private void ApplyAutostart()
    {
        if (_autostartReverting || !_app.Host.AutoStart.IsSupported) return;
        var want = Autostart.IsChecked == true;
        try
        {
            if (want) _app.Host.AutoStart.SetEnabled(true);
            else if (_app.Host.AutoStart.IsEnabled) _app.Host.AutoStart.SetEnabled(false);
            AppLog.Info($"Autostart {(want ? "on" : "off")}.");
            AutostartApplied?.Invoke(want);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Autostart not changed ({ex.GetType().Name}).");
            _autostartReverting = true;
            try { Autostart.IsChecked = _app.Host.AutoStart.IsEnabled; }
            catch (Exception again) when (again is not OutOfMemoryException) { Autostart.IsChecked = !want; }
            finally { _autostartReverting = false; }
            AutostartApplied?.Invoke(null);
        }
    }

    /// <summary>
    /// Now (a tap: after the radio group settles — the new button is checked before the old one unchecks), or after the
    /// pause of typing / ▲▼ (one apply for many steps).
    /// </summary>
    private void ApplySoon(bool now)
    {
        var gen = ++_applyGen;
        if (now)
        {
            _applyWaiting = false;
            Dispatcher.UIThread.Post(() => _ = ApplyNowAsync(), DispatcherPriority.Background);
            return;
        }
        _applyWaiting = true;
        _ = Task.Delay(ApplyDelay).ContinueWith(_ =>
        {
            if (gen != _applyGen || !_applyWaiting) return;
            _applyWaiting = false;
            _ = ApplyNowAsync();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>A field still waiting for its pause, or being applied (tests).</summary>
    internal bool ApplyPending => _applyWaiting || _applying;

    /// <summary>
    /// What the page shows, over the settings in effect now (the channels and their sources are not this page's): the
    /// interval only when it passes; a bad custom value shows its error and the interval in effect stays.
    /// </summary>
    internal async Task ApplyNowAsync()
    {
        if (_applying) { _applyAgain = true; return; }
        _applying = true;
        try
        {
            do
            {
                _applyAgain = false;
                var error = CustomIntervalError();
                if (error is not null) Err(CustomValueFrame, IntervalErr, IntervalErrRow, IntervalHelp, error);
                else { IntervalErrRow.IsVisible = false; CustomValueFrame.Classes.Set("error", false); IntervalHelp.IsVisible = CustomSelected; }
                var now = _app.Engine.Settings;
                var settings = now with
                {
                    IntervalMinutes = SelectedInterval() ?? now.IntervalMinutes,
                    Target = SelectedTarget(),
                    Fit = SelectedFitP(),
                    SyncNetwork = SelectedNetwork(),
                    SyncHours = SelectedSyncHours(),
                    Theme = SelectedTheme(),
                    CacheLimitGb = (int)(CacheGb.Value ?? now.CacheLimitGb),
                    Language = SelectedLanguage(),
                    AutoUpdate = AutoUpdate.IsChecked != false,
                };
                if (settings == now) continue;
                var problems = await Task.Run(() => _app.Engine.ApplySettings(settings));
                if (problems.Count > 0)
                {
                    AppLog.Warn($"Settings not applied ({problems[0].Error}).");
                    ShowError(problems[0]);
                    if (_autoUpdateChanged && settings.AutoUpdate != now.AutoUpdate)
                    {
                        _autoUpdateChanged = false;
                        AutoUpdate.IsChecked = now.AutoUpdate; // back to what is in effect
                        AutoUpdateApplied?.Invoke(null);
                    }
                    continue;
                }
                _initial = _app.Engine.Settings;
                Applied?.Invoke(_initial);
                if (_autoUpdateChanged && settings.AutoUpdate != now.AutoUpdate) AutoUpdateApplied?.Invoke(settings.AutoUpdate);
                _autoUpdateChanged = false;
                if (settings.Language != now.Language) { _app.ApplyLanguage(settings.Language); return; } // the pages are made again
            }
            while (_applyAgain);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Settings not applied ({ex.GetType().Name})."); }
        finally { _applying = false; }
    }

    /// <summary>"Back": a field waiting for its pause is applied now; the page goes at once (no question).</summary>
    private void ApplyPendingOnBack()
    {
        if (!_applyWaiting) return;
        _applyGen++;
        _applyWaiting = false;
        _ = ApplyNowAsync();
    }
}

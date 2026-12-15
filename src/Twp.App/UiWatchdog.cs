using Avalonia.Threading;
using Twp.Core;

namespace Twp.App;

/// <summary>
/// 0.3.2: the app froze for minutes and the log said nothing. A thread off the UI asks
/// the UI thread to answer every second; when it does not for longer than <see cref="Threshold"/>, one line goes to the
/// log once it answers again — how long, the page, what the engine was doing — so the next freeze can be told.
/// </summary>
internal sealed class UiWatchdog : IDisposable
{
    /// <summary>A block of the UI thread longer than this is logged.</summary>
    internal static TimeSpan Threshold { get; set; } = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(1);

    private readonly Func<string> _what;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _thread;

    /// <param name="what">What was going on (asked on the watchdog's thread: it must not touch the UI).</param>
    public UiWatchdog(Func<string> what, Action<string>? log = null)
    {
        _what = what;
        _log = log ?? AppLog.Warn;
        _thread = new Thread(Run) { IsBackground = true, Name = "UiWatchdog", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    private void Run()
    {
        try { Loop(_cts.Token); }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    private void Loop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            // Not while the app is in the background (Android may freeze the process: no false "did not answer").
            if (!Foreground()) { token.WaitHandle.WaitOne(Period * 5); continue; }
            var answered = new ManualResetEventSlim();
            var asked = Now();
            try { Dispatcher.UIThread.Post(answered.Set, DispatcherPriority.Send); }
            catch (Exception) { return; }
            if (!answered.Wait(Threshold, token))
            {
                // 0.4.1: a wait that took far longer than it asked for is the computer asleep (every thread stopped),
                // not the UI blocked — no "did not answer" for a night's sleep.
                var slept = Now() - asked > SleepFactor * (long)Threshold.TotalMilliseconds;
                string state;
                try { state = _what(); } catch (Exception ex) { state = ex.GetType().Name; }
                // Waits for the UI to come back to say how long it was.
                var wentAway = false;
                while (true)
                {
                    var before = Now();
                    if (answered.Wait(Period, token)) break;
                    wentAway |= !Foreground();
                    slept |= Now() - before > SleepFactor * (long)Period.TotalMilliseconds;
                }
                var ms = Now() - asked;
                if (slept) AppLog.Info($"The computer slept (the UI answered after {ms / 1000.0:0} s).");
                else if (!wentAway && Foreground()) _log($"The UI did not answer for {ms / 1000.0:0.0} s ({state}).");
            }
            token.WaitHandle.WaitOne(Period);
        }
    }

    /// <summary>A wait that lasted more than this many times what it asked for: the computer slept meanwhile.</summary>
    private const long SleepFactor = 10;

    /// <summary>Milliseconds of the clock the waits are measured by (tests: a clock that jumps, as after a sleep).</summary>
    internal static Func<long> Now { get; set; } = () => Environment.TickCount64;

    /// <summary>Whether the app is on screen (tests: always).</summary>
    internal static Func<bool> Foreground { get; set; } = () => AppForeground.IsOn;

    public void Dispose() => _cts.Cancel();
}

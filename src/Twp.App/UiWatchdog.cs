using Avalonia.Threading;
using Twp.Core;

namespace Twp.App;

/// <summary>
/// 0.3.2 (owner's note 0.3.1-dev п. 30): the app froze for minutes and the log said nothing. A thread off the UI asks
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
            // Review: not while the app is in the background (Android may freeze the process: no false "did not answer").
            if (!Foreground()) { token.WaitHandle.WaitOne(Period * 5); continue; }
            var answered = new ManualResetEventSlim();
            var asked = Environment.TickCount64;
            try { Dispatcher.UIThread.Post(answered.Set, DispatcherPriority.Send); }
            catch (Exception) { return; }
            if (!answered.Wait(Threshold, token))
            {
                string state;
                try { state = _what(); } catch (Exception ex) { state = ex.GetType().Name; }
                // Waits for the UI to come back to say how long it was.
                var wentAway = false;
                while (!answered.Wait(Period, token)) wentAway |= !Foreground();
                var ms = Environment.TickCount64 - asked;
                if (!wentAway && Foreground()) _log($"The UI did not answer for {ms / 1000.0:0.0} s ({state}).");
            }
            token.WaitHandle.WaitOne(Period);
        }
    }

    /// <summary>Whether the app is on screen (tests: always).</summary>
    internal static Func<bool> Foreground { get; set; } = () => AppForeground.IsOn;

    public void Dispose() => _cts.Cancel();
}

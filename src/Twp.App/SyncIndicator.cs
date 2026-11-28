using Avalonia.Threading;
using Twp.Core.Engine;

namespace Twp.App;

/// <summary>A repeating timer; the app's is a <see cref="DispatcherTimer"/>, tests drive a fake one.</summary>
internal interface ITicker
{
    bool IsRunning { get; }
    void Start();
    void Stop();
    event EventHandler? Tick;
}

internal sealed class DispatcherTicker(TimeSpan interval) : ITicker
{
    private readonly DispatcherTimer _timer = new() { Interval = interval };
    public bool IsRunning => _timer.IsEnabled;
    public void Start() => _timer.Start();
    public void Stop() => _timer.Stop();
    public event EventHandler? Tick { add => _timer.Tick += value; remove => _timer.Tick -= value; }
}

/// <summary>
/// "Updating…" in the window's status card (HANDOFF 8, Ф1) and the turning arrows of the tray icon (Ф2), from one
/// place: shown while the engine syncs and at least <see cref="MinShown"/>, so a quick sync does not blink; the frame
/// changes every <see cref="FrameTime"/> only while it is shown (the timer is stopped otherwise). A sync that ends with
/// a problem (offline, signed out, FLOOD_WAIT) hides it at once: the problem has priority.
/// </summary>
public sealed class SyncIndicator
{
    public static readonly TimeSpan MinShown = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(100);
    /// <summary>8 frames of 22.5°: the arrows are symmetric by 180°, so the loop has no seam.</summary>
    public const int Frames = 8;

    private readonly ITicker _ticker;
    private readonly Func<TimeSpan> _now; // monotonic: a clock set back must not hold "Updating…"
    private TimeSpan _since;
    private bool _ending;

    internal SyncIndicator(ITicker ticker, Func<TimeSpan> now)
    {
        _ticker = ticker;
        _now = now;
        _ticker.Tick += (_, _) => OnTick();
    }

    public bool Shown { get; private set; }
    public int Frame { get; private set; }
    public bool Animating => _ticker.IsRunning;

    /// <summary>Raised when <see cref="Shown"/> or <see cref="Frame"/> changes (on the ticker's thread).</summary>
    public event Action? Changed;

    public void Update(EngineState state)
    {
        if (state == EngineState.Sync)
        {
            _ending = false;
            if (Shown) return;
            Shown = true;
            Frame = 0;
            _since = _now();
            _ticker.Start();
            Changed?.Invoke();
            return;
        }
        if (!Shown) return;
        // A normal end waits for the minimum; a problem is shown at once.
        if (state is EngineState.Ok or EngineState.Empty && _now() - _since < MinShown) { _ending = true; return; }
        Hide();
    }

    /// <summary>The app is closing: the timer stops, nothing is raised.</summary>
    public void Stop()
    {
        _ticker.Stop();
        _ending = false;
        Shown = false;
    }

    private void OnTick()
    {
        if (!Shown) { _ticker.Stop(); return; }
        if (_ending && _now() - _since >= MinShown) { Hide(); return; }
        Frame = (Frame + 1) % Frames;
        Changed?.Invoke();
    }

    private void Hide()
    {
        _ticker.Stop();
        _ending = false;
        Shown = false;
        Frame = 0;
        Changed?.Invoke();
    }
}

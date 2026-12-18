using Avalonia.Controls;
using Twp.Core;

namespace Twp.App;

/// <summary>
/// 0.4.4: how smooth a gallery scrolls — while it scrolls, every frame's time is counted; a second
/// after the scrolling stopped (or every 10 s of scrolling without a pause) one line goes to the log: frames, how many
/// took over 32 ms, the longest, the channel. Nothing without scrolling.
/// </summary>
public sealed class ScrollFrames
{
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    public const double SlowMs = 32;

    private readonly Func<TimeSpan> _clock;
    private readonly Action<string> _write;
    private readonly List<double> _frames = [];
    private TimeSpan _lastScroll, _started, _lastFrame;
    private bool _running;
    private string? _channel;

    public ScrollFrames(Func<TimeSpan>? clock = null, Action<string>? write = null)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _clock = clock ?? (() => watch.Elapsed);
        _write = write ?? AppLog.Info;
    }

    /// <summary>The gallery scrolled: frames are counted (the first scroll starts the count).</summary>
    public void Scrolled(Control owner, string? channel)
    {
        _lastScroll = _clock();
        _channel = channel;
        if (_running) return;
        _running = true;
        _started = _lastFrame = _lastScroll;
        _frames.Clear();
        if (TopLevel.GetTopLevel(owner) is { } top) top.RequestAnimationFrame(_ => Frame(top));
    }

    private void Frame(TopLevel top)
    {
        if (!Tick()) return;
        top.RequestAnimationFrame(_ => Frame(top));
    }

    /// <summary>One frame drawn; false when the count ended (a line written).</summary>
    public bool Tick()
    {
        if (!_running) return false;
        var now = _clock();
        _frames.Add((now - _lastFrame).TotalMilliseconds);
        _lastFrame = now;
        if (now - _lastScroll >= Quiet || now - _started >= Every)
        {
            Write();
            var going = now - _lastScroll < Quiet;
            _running = false;
            if (going) { _running = true; _started = now; _frames.Clear(); return true; } // 10 s without a pause: the next line
            return false;
        }
        return true;
    }

    private void Write()
    {
        if (_frames.Count == 0) return;
        var slow = _frames.Count(f => f > SlowMs);
        _write($"Scroll: {_frames.Count} frames, {slow} over {SlowMs:0} ms ({100.0 * slow / _frames.Count:0} %), the longest {_frames.Max():0} ms" +
            (_channel is null ? "." : $"; @{_channel}."));
    }
}

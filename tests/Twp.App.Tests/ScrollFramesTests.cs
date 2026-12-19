namespace Twp.App.Tests;

/// <summary>0.4.4: one log line per scroll with its frame times.</summary>
public sealed class ScrollFramesTests
{
    private TimeSpan _now;
    private readonly List<string> _lines = [];

    private ScrollFrames Make() => new(() => _now, _lines.Add);

    private void Frames(ScrollFrames f, int count, double ms, bool scrolling, Avalonia.Controls.Control? owner = null)
    {
        for (var i = 0; i < count; i++)
        {
            _now += TimeSpan.FromMilliseconds(ms);
            if (scrolling) f.Scrolled(owner ?? new Avalonia.Controls.Border(), "esthetic_foryou");
            f.Tick();
        }
    }

    // Avalonia's controls only on the headless session's thread: a Border made on the test's thread first bound the
    // dispatcher there and the session failed to start for the other classes (CI 19.12).
    [Fact] // a scroll of half a second with two slow frames, then a pause: one line, the counts and the channel
    public void OneLineAScroll() => HeadlessApp.OnUi(() =>
    {
        var f = Make();
        f.Scrolled(new Avalonia.Controls.Border(), "esthetic_foryou");
        Frames(f, 28, 16, scrolling: true);
        Frames(f, 2, 80, scrolling: true);
        Frames(f, 70, 16, scrolling: false);                                            // a second without scrolling
        var line = Assert.Single(_lines);
        Assert.StartsWith("Scroll: ", line);
        Assert.Contains(" 2 over 32 ms", line);
        Assert.Contains("the longest 80 ms", line);
        Assert.Contains("@esthetic_foryou", line);
    });

    [Fact] // no scrolling — no line, whatever is drawn
    public void NothingWithoutScrolling() => HeadlessApp.OnUi(() =>
    {
        var f = Make();
        Frames(f, 200, 16, scrolling: false);
        Assert.Empty(_lines);
    });

    [Fact] // 25 s of scrolling without a pause — a line every 10 s, then the last one
    public void ALineEveryTenSecondsOfScrolling() => HeadlessApp.OnUi(() =>
    {
        var f = Make();
        f.Scrolled(new Avalonia.Controls.Border(), "a");
        Frames(f, 1500, 16, scrolling: true);                                           // 24 s
        Frames(f, 70, 16, scrolling: false);
        Assert.Equal(3, _lines.Count);
        Assert.All(_lines, l => Assert.Contains(" 0 over 32 ms", l));
    });
}

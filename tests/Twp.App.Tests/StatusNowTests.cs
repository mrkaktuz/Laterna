using System.Globalization;
using Twp.Core.Engine;

namespace Twp.App.Tests;

/// <summary>0.4.6: the status line — what it says, which work wins, its pace, its end.</summary>
[Collection("UI language")]
public sealed class StatusNowTests : IDisposable
{
    private readonly CultureInfo _before = T.Culture;

    public StatusNowTests() => T.Culture = new CultureInfo("uk-UA");

    public void Dispose() => T.Culture = _before;

    private static readonly FillStatus NoFill = new(FillState.Done, null, 0, 0, null);
    private static readonly FillStatus Dl = new(FillState.Running, "vizualhub", 12, 100, null);

    [Fact] // each work its own words; several at once — the highest by the table, the downloads' line kept under it
    public void TheHighestWorkWins()
    {
        var read = new EngineActivity(ActivityKind.Read, "vizualhub");
        Assert.Equal(T.Get("now.backup"), StatusNow.Of(read, Dl, backup: true).Text);
        var r = StatusNow.Of(read, Dl, backup: false);
        Assert.Equal((T.Get("now.read", ("channel", "vizualhub")), "Icon.refresh"), (r.Text, r.Icon));
        Assert.Equal(T.Get("now.dlAll", ("n", 12), ("total", 100)), r.Second);
        Assert.Equal(0.12, r.Share!.Value, 3);
        Assert.Equal("Icon.msgText", StatusNow.Of(new(ActivityKind.Comments, "oboi_iphone_ua"), Dl, false).Icon);
        Assert.Equal("Icon.scanEye", StatusNow.Of(new(ActivityKind.Look, "oboi_iphone_ua"), NoFill, false).Icon);
        Assert.Equal(T.Get("now.sync"), StatusNow.Of(new(ActivityKind.Sync, null), NoFill, false).Text);
        Assert.Equal(T.Get("now.dlAll", ("n", 12), ("total", 100)), StatusNow.Of(new(ActivityKind.Sync, null), Dl, false).Text); // the sync's downloads
        Assert.DoesNotContain("vizualhub", StatusNow.Of(EngineActivity.None, Dl, false).Text, StringComparison.Ordinal);       // all the channels' numbers
        var dl = StatusNow.Of(EngineActivity.None, Dl, false);
        Assert.Equal((StatusLook.Work, "Icon.download"), (dl.Look, dl.Icon));
        Assert.Null(dl.Second);
        var wifi = StatusNow.Of(EngineActivity.None, Dl with { State = FillState.WaitingWifi }, false);
        Assert.Equal((StatusLook.Paused, T.Get("dl.wifi")), (wifi.Look, wifi.Text));
        Assert.Equal(StatusLook.Warn, StatusNow.Of(EngineActivity.None, NoFill with { State = FillState.LowSpace }, false).Look);
        Assert.Equal(StatusLook.None, StatusNow.Of(EngineActivity.None, NoFill, false).Look);               // nothing works — nothing
    }

    [Fact] // a long @name is cut in the middle, the verb stays
    public void ALongNameIsCutInTheMiddle()
    {
        Assert.Equal("vizualhub", StatusNow.Name("vizualhub"));
        var cut = StatusNow.Name("a_very_long_channel_name_of_thirty", 14);
        Assert.Equal(14, cut.Length);
        Assert.StartsWith("a_very", cut, StringComparison.Ordinal);
        Assert.EndsWith("thirty", cut, StringComparison.Ordinal);
        Assert.Contains("…", cut, StringComparison.Ordinal);
    }

    [Fact] // 20 changes a second: a new text at most once a second; the same work's numbers at once; «Готово» 1.5 s, then nothing
    public void ThePace()
    {
        var t = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var pace = new StatusPace(() => t);
        var texts = new List<string>();
        for (var i = 0; i < 40; i++)                                                                       // 2 s, 20 a second
        {
            var wanted = StatusNow.Of(new(ActivityKind.Read, $"chan{i % 5:00}x"), NoFill, false);
            var shown = pace.Next(wanted, t);
            if (texts.Count == 0 || texts[^1] != shown.Text) texts.Add(shown.Text);
            t += TimeSpan.FromMilliseconds(50);
        }
        Assert.InRange(texts.Count, 2, 3);                                                                 // not 40
        var a = pace.Next(StatusNow.Of(EngineActivity.None, Dl, false), t); t += TimeSpan.FromSeconds(1.1);
        a = pace.Next(StatusNow.Of(EngineActivity.None, Dl, false), t);
        var b = pace.Next(StatusNow.Of(EngineActivity.None, Dl with { Done = 13 }, false), t);              // same work: at once
        Assert.Equal(T.Get("now.dlAll", ("n", 13), ("total", 100)), b.Text);
        t += TimeSpan.FromSeconds(1.1);
        var done = pace.Next(StatusNow.Nothing, t);
        Assert.Equal(StatusLook.Done, done.Look);
        t += TimeSpan.FromSeconds(1);
        Assert.Equal(StatusLook.Done, pace.Next(StatusNow.Nothing, t).Look);
        t += TimeSpan.FromSeconds(0.6);
        Assert.Equal(StatusLook.None, pace.Next(StatusNow.Nothing, t).Look);
    }
}

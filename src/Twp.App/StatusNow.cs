using Twp.Core.Engine;

namespace Twp.App;

/// <summary>What the status line shows: a work (the ring turns), a pause (waits), a warning, the end, or nothing.</summary>
internal enum StatusLook { None, Work, Paused, Warn, Done }

/// <summary>
/// 0.4.6: one line of what Laterna is doing now (the status line on «Канали», the notification on Android). Priority:
/// a backup, a channel updated or read, originals looked for in comments, a channel's photos looked at, the downloads;
/// a pause (Wi-Fi, Telegram's wait) or a warning (space, cache full) only when nothing works.
/// </summary>
internal sealed record StatusNow(StatusLook Look, string Text, string Icon, string? Second = null, double? Share = null)
{
    /// <summary>The work it is (its numbers aside): the downloads are one work whatever file they are at.</summary>
    public string Work => Icon == "Icon.download" ? Icon : Icon + "|" + Text;

    public static readonly StatusNow Nothing = new(StatusLook.None, "", "");

    /// <summary>The long @name cut in the middle to <paramref name="max"/> characters (the verb and «…» stay).</summary>
    public static string Name(string channel, int max = 22) =>
        channel.Length <= max ? channel : channel[..((max - 1) / 2)] + "…" + channel[^(max - 1 - (max - 1) / 2)..];

    public static StatusNow Of(EngineActivity activity, FillStatus fill, bool backup, int cacheLimitGb = 0, int nameMax = 22)
    {
        var downloading = fill.State is FillState.Running or FillState.Waiting && fill.Total > fill.Done && fill.Channel is not null;
        // 0.4.7: the numbers are all the channels' — no @channel beside them (it read as that channel's own).
        string Dl() => T.Get("now.dlAll", ("n", fill.Done), ("total", fill.Total));
        double? share = fill.Total > 0 ? Math.Clamp((double)fill.Done / fill.Total, 0, 1) : null;
        StatusNow Work(string text, string icon) => downloading ? new(StatusLook.Work, text, icon, Dl(), share) : new(StatusLook.Work, text, icon);
        if (backup) return Work(T.Get("now.backup"), "Icon.archive");
        switch (activity.Kind)
        {
            case ActivityKind.Sync when downloading: return new(StatusLook.Work, Dl(), "Icon.download", null, share); // the sync's own downloads
            case ActivityKind.Sync: return Work(T.Get("now.sync"), "Icon.refresh");
            case ActivityKind.Read: return Work(T.Get("now.read", ("channel", Name(activity.Channel ?? "", nameMax))), "Icon.refresh");
            case ActivityKind.Comments: return Work(T.Get("now.orig", ("channel", Name(activity.Channel ?? "", nameMax))), "Icon.msgText");
            case ActivityKind.Look: return Work(T.Get("now.look", ("channel", Name(activity.Channel ?? "", nameMax))), "Icon.scanEye");
        }
        if (downloading) return new(StatusLook.Work, Dl(), "Icon.download", null, share);
        var left = fill.Total > fill.Done;
        return fill.State switch
        {
            FillState.WaitingWifi when left => new(StatusLook.Paused, T.Get("dl.wifi"), "Icon.wifiOff", T.Get("now.dlPaused", ("n", fill.Done), ("total", fill.Total)), share),
            FillState.Flood when left => new(StatusLook.Paused, T.Get("dl.flood", ("time", fill.Until is { } u ? T.Time(u) : "")), "Icon.hourglass",
                T.Get("now.dlPaused", ("n", fill.Done), ("total", fill.Total)), share),
            FillState.LowSpace => new(StatusLook.Warn, T.Get("dl.space"), "Icon.warn"),
            FillState.CacheFull when left => new(StatusLook.Warn, T.Get("dl.cacheFull", ("limit", cacheLimitGb)), "Icon.warn"),
            _ => Nothing,
        };
    }

    /// <summary>Read aloud by a screen reader (not on every change: the line is not live).</summary>
    public string Spoken => Second is null ? Text : T.Get("now.name", ("now", Text), ("progress", Second));
}

/// <summary>
/// 0.4.6: the status line's pace — a new text at most once a second (a work shorter than that may not show), «Готово»
/// for 1.5 s after the last work, then nothing. The downloads' numbers of the same work change without waiting.
/// </summary>
internal sealed class StatusPace(Func<DateTimeOffset> now)
{
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan DoneFor = TimeSpan.FromSeconds(1.5);
    private StatusNow _shown = StatusNow.Nothing;
    private DateTimeOffset _since = DateTimeOffset.MinValue;
    private DateTimeOffset? _doneAt;

    /// <summary>The line to show now for the wanted one; <paramref name="lastSync"/> for «Готово · оновлено о …».</summary>
    public StatusNow Next(StatusNow wanted, DateTimeOffset? lastSync)
    {
        var t = now();
        if (wanted.Look == StatusLook.None)
        {
            if (_shown.Look is StatusLook.Work or StatusLook.Paused)
            {
                if (t - _since < Hold) return _shown;                                     // it had its second first
                _doneAt = t;
                return Show(new StatusNow(StatusLook.Done, T.Get("now.done", ("time", lastSync is { } ls ? T.Time(ls) : T.Time(t))), "Icon.check"), t);
            }
            if (_shown.Look == StatusLook.Done && _doneAt is { } d && t - d < DoneFor) return _shown;
            return Show(StatusNow.Nothing, t);
        }
        _doneAt = null;
        if (wanted.Work == _shown.Work && wanted.Look == _shown.Look) return _shown = wanted; // the same work: its numbers at once
        if (_shown.Look is StatusLook.Work or StatusLook.Paused && t - _since < Hold) return _shown;
        return Show(wanted, t);
    }

    private StatusNow Show(StatusNow s, DateTimeOffset t)
    {
        if (s.Work != _shown.Work || s.Look != _shown.Look) _since = t;
        return _shown = s;
    }
}

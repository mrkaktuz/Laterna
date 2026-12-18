using System.IO.Compression;
using System.Text.Json;
using Twp.Core.Backups;
using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Core.Tests.Backups;

/// <summary>0.4.4: the backup's content, its file, its fingerprint, and the two ways back.</summary>
public sealed class BackupTests
{
    private static ChannelImage Img(string ch, int id) => new(ch, id, null, DateTimeOffset.UnixEpoch, "", $"{ch}_{id}.png", "image/png", 1000, id, 1080, 1920, true);

    private static Mix Custom(string id, string name, params ChannelImage[] manual) => new() { Id = id, Name = name, Kind = MixKind.Custom, Manual = [.. manual] };

    private static BackupData Sample() => new()
    {
        Install = "inst-a",
        Channels = ["vizualhub", "esthetic_foryou"],
        Sources = new(StringComparer.OrdinalIgnoreCase) { ["vizualhub"] = new ChannelSource() },
        Photos = new(StringComparer.OrdinalIgnoreCase) { ["esthetic_foryou"] = true },
        Mixes = [Custom("m1", "Квіти", Img("vizualhub", 10), Img("esthetic_foryou", 20))],
        Hidden = ["vizualhub_5_5"],
    };

    [Fact] // 10: what is in it — exactly these fields; a round trip keeps them
    public void TheContentIsTheWhiteListAndComesBack()
    {
        var file = Backup.Pack(Sample());
        var (data, problem) = Backup.Unpack(file);
        Assert.Equal(BackupProblem.None, problem);
        Assert.Equal(["vizualhub", "esthetic_foryou"], data!.Channels);
        Assert.Equal("Квіти", Assert.Single(data.Mixes).Name);
        Assert.Equal(2, data.Mixes[0].Manual.Count);
        Assert.True(data.Photos!["esthetic_foryou"]);
        Assert.Equal(["vizualhub_5_5"], data.Hidden);
        using var z = new DeflateStream(new MemoryStream(file, 7, file.Length - 7), CompressionMode.Decompress);
        using var doc = JsonDocument.Parse(z);
        Assert.Equal(["channels", "format", "hidden", "install", "mixes", "photos", "sources"], doc.RootElement.EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact] // 0.4.6: a mix without a name (null, spaces, control characters only) gets one; a name is kept cleaned
    public void AMixWithoutANameGetsOne()
    {
        var d = Sample();
        d.Mixes = [Custom("a", null!), Custom("b", "   "), Custom("c", "\u200e\u0007\u202e"), Custom("d", " Море\u0007 ")];
        var clean = Backup.Clean(d);
        Assert.Equal([Backup.UnnamedMix, Backup.UnnamedMix, Backup.UnnamedMix, "Море"], clean.Mixes!.Select(m => m.Name));
    }

    [Fact] // 11: the same state, another order of «Не показувати» or another device — the same fingerprint; a change — another
    public void TheFingerprintFollowsTheStateOnly()
    {
        var a = Sample();
        var b = Sample();
        b.Install = "inst-b";
        b.Hidden = [.. b.Hidden.Append("x_1_1").Reverse()];
        a.Hidden = [.. a.Hidden, "x_1_1"];
        Assert.Equal(Backup.Fingerprint(a), Backup.Fingerprint(b));
        var renamed = Sample(); renamed.Mixes[0].Name = "Квіти 2";
        var channel = Sample(); channel.Channels.Add("wallpapers");
        var hidden = Sample(); hidden.Hidden.Add("y_2_2");
        Assert.All(new[] { renamed, channel, hidden }, d => Assert.NotEqual(Backup.Fingerprint(Sample()), Backup.Fingerprint(d)));
    }

    [Fact] // 12: «as just installed» is never backed up by itself
    public void AFreshStateIsFresh()
    {
        var fresh = new BackupData { Channels = [.. TwpSettings.PlatformDefaultChannels] };
        Assert.True(Backup.IsFresh(fresh));
        Assert.False(Backup.IsFresh(Sample()));
    }

    [Fact] // 13: a file nobody vouches for — broken, cut, a bomb, too large, newer — a problem, never an exception
    public void AnUntrustedFileNeverThrows()
    {
        var good = Backup.Pack(Sample());
        Assert.Equal(BackupProblem.Broken, Backup.Unpack(good[..(good.Length / 2)]).Problem);
        Assert.Equal(BackupProblem.Broken, Backup.Unpack("hello, not a backup"u8.ToArray()).Problem);
        Assert.Equal(BackupProblem.Broken, Backup.Unpack([]).Problem);
        Assert.Equal(BackupProblem.TooLarge, Backup.Unpack(new byte[Backup.MaxPacked + 1]).Problem);
        var newer = (byte[])good.Clone(); newer[6] = BackupData.CurrentFormat + 1;
        Assert.Equal(BackupProblem.Newer, Backup.Unpack(newer).Problem);
        // A bomb: 40 MB of spaces deflate to a few KB.
        using var ms = new MemoryStream();
        ms.Write("LTRNBK"u8); ms.WriteByte(1);
        using (var z = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true)) { var spaces = new byte[1 << 20]; Array.Fill(spaces, (byte)' '); for (var i = 0; i < 40; i++) z.Write(spaces); }
        Assert.True(ms.Length < Backup.MaxPacked);
        Assert.Equal(BackupProblem.TooLarge, Backup.Unpack(ms.ToArray()).Problem);
    }

    [Fact] // 13: what is not allowed is dropped — bad @names, posts out of range, too many mixes and pictures, bidi and control characters
    public void WhatIsNotAllowedIsDropped()
    {
        var d = Sample();
        d.Channels = ["vizualhub", "bad name", "x", "../etc", "VIZUALHUB", .. Enumerable.Range(0, 20).Select(i => $"chan{i:00}x")];
        d.Mixes = [.. Enumerable.Range(0, 25).Select(i => Custom($"m{i}", $"Mix‮{i}\u0007", Img("vizualhub", 1), Img("bad name", 2), Img("vizualhub", int.MaxValue)))];
        d.Mixes[0].Manual = [.. Enumerable.Range(1, 1500).Select(i => Img("vizualhub", i))];
        var (data, problem) = Backup.Unpack(Backup.Pack(d));
        Assert.Equal(BackupProblem.None, problem);
        Assert.Equal(TwpSettings.MaxChannels, data!.Channels.Count);
        Assert.DoesNotContain(data.Channels, c => !TelegramNames.IsUsername(c));
        Assert.Single(data.Channels, c => c.Equals("vizualhub", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Mix.MaxCustom, data.Mixes.Count);
        Assert.Equal(Mix.MaxManual, data.Mixes[0].Manual.Count);
        Assert.All(data.Mixes.Skip(1), m => Assert.Equal([1], m.Manual.Select(i => i.MessageId)));
        Assert.All(data.Mixes, m => Assert.DoesNotContain(m.Name, c => char.IsControl(c) || c == '‮'));
    }

    [Fact] // 13: a hand-made backup — a mix with no name, 500 «built-in» mixes, unknown kinds and ways, a rule's
    // lists missing — is read without an exception and only as much as a backup may hold
    public void AHandMadeBackupIsKeptInBounds()
    {
        static byte[] Pack(string json)
        {
            using var ms = new MemoryStream();
            ms.Write("LTRNBK"u8); ms.WriteByte(1);
            using (var z = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(System.Text.Encoding.UTF8.GetBytes(json));
            return ms.ToArray();
        }
        var many = string.Join(",", Enumerable.Range(0, 500).Select(i => $"{{\"id\":\"n{i}\",\"kind\":\"New\",\"name\":\"N{i}\"}}"));
        var json = "{\"format\":1,\"channels\":[\"vizualhub\"],\"mixes\":[" +
            "{\"id\":\"a\",\"name\":null}," +
            "{\"id\":\"b\",\"kind\":77,\"name\":\"B\"}," +
            "{\"id\":\"c\",\"fit\":99,\"name\":\"C\"}," +
            "{\"id\":\"d\",\"name\":\"D\",\"auto\":true,\"rule\":{\"colors\":null,\"keywords\":null,\"channels\":null,\"count\":-5}}," +
            many + "],\"hidden\":null}";
        var (data, problem) = Backup.Unpack(Pack(json));
        Assert.Equal(BackupProblem.None, problem);
        Assert.True(data!.Mixes.Count <= Mix.MaxCustom);
        Assert.All(data.Mixes, m => Assert.Equal(MixKind.Custom, m.Kind));
        Assert.DoesNotContain(data.Mixes, m => m.Id is "b" or "c");                     // unknown kind / way: left out
        Assert.Equal(Backup.UnnamedMix, data.Mixes.Single(m => m.Id == "a").Name);                 // 0.4.6: no name — one
        var d = data.Mixes.Single(m => m.Id == "d").Rule!;
        Assert.True(d.Colors is not null && d.Keywords is not null && d.Channels is not null && d.Count >= 1);
        Assert.Empty(data.Hidden);
    }

    [Fact] // 14: «Замінити все» — the backup's channels, mixes and «Не показувати»; the built-in mixes it lacks stay
    public void ReplaceTakesTheBackup()
    {
        var current = new BackupData { Install = "here", Channels = ["wallpapers"], Mixes = [new Mix { Id = "new", Kind = MixKind.New, Name = "" }, Custom("old", "Old")], Hidden = ["a_1_1"] };
        var r = BackupMerge.Replace(current, Sample());
        Assert.Equal(["vizualhub", "esthetic_foryou"], r.Channels);
        Assert.Equal(["Квіти", ""], r.Mixes.Select(m => m.Name));
        Assert.Equal(["vizualhub_5_5"], r.Hidden);
        Assert.Equal("here", r.Install);
    }

    [Fact] // 16: «Додати» — channels joined within 10 (the rest named), mixes by id, a taken name → «Назва 2», over 20 named, hidden joined
    public void AddJoins()
    {
        var current = new BackupData
        {
            Install = "here",
            Channels = [.. Enumerable.Range(0, 9).Select(i => $"chan{i:00}x"), "vizualhub"],
            Mixes = [Custom("own1", "Мої"), Custom("x", "Квіти")],
            Hidden = ["a_1_1"],
        };
        var backup = Sample();
        backup.Mixes.Add(Custom("own1", "Інша назва"));                                  // the same id: not changed
        var (r, report) = BackupMerge.Add(current, backup);
        Assert.Equal(10, r.Channels.Count);
        Assert.Equal(["esthetic_foryou"], report.ChannelsOverLimit);
        Assert.Equal("Мої", r.Mixes.Single(m => m.Id == "own1").Name);
        Assert.Equal(("Квіти", "Квіти 2"), Assert.Single(report.Renamed));
        Assert.Equal(["a_1_1", "vizualhub_5_5"], r.Hidden);
        Assert.Equal(1, report.HiddenAdded);
        var full = new BackupData { Channels = ["vizualhub"], Mixes = [.. Enumerable.Range(0, Mix.MaxCustom).Select(i => Custom($"f{i}", $"F{i}"))] };
        var (_, overMixes) = BackupMerge.Add(full, Sample());
        Assert.Equal(["Квіти"], overMixes.MixesOverLimit);
        var longName = new string('ж', Mix.MaxName);
        var free = BackupMerge.FreeName(longName, [Custom("z", longName)]);
        Assert.True(free.Length <= Mix.MaxName && free.EndsWith(" 2", StringComparison.Ordinal), free);
    }

    [Fact] // 17: a backup made on one platform is read on the other (the same core, other default channels and orientation)
    public void AnotherPlatformReadsIt()
    {
        var file = Backup.Pack(Sample());
        var before = TwpSettings.PlatformOrientation;
        try
        {
            TwpSettings.PlatformOrientation = before == ImageOrientation.Portrait ? ImageOrientation.Landscape : ImageOrientation.Portrait;
            var (data, problem) = Backup.Unpack(file);
            Assert.Equal(BackupProblem.None, problem);
            Assert.Equal(Backup.Fingerprint(Sample()), Backup.Fingerprint(data!));
        }
        finally { TwpSettings.PlatformOrientation = before; }
    }
}

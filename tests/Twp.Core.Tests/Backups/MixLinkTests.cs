using System.Diagnostics;
using Twp.Core.Settings;
using Twp.Core.Sharing;

namespace Twp.Core.Tests.Backups;

/// <summary>0.4.4: a mix as a link — both ways, what is accepted, what nobody vouches for.</summary>
public sealed class MixLinkTests
{
    private static MixShare Share(int pictures, int channels, int gap = 3, string name = "Квіти")
    {
        var rnd = new Random(pictures * 31 + channels);
        var list = new List<(string, int)>();
        for (var c = 0; c < channels; c++)
        {
            var id = rnd.Next(50_000, 400_000);
            for (var i = 0; i < pictures / channels + (c < pictures % channels ? 1 : 0); i++) { list.Add(($"Channel_{c:00}x", id)); id -= rnd.Next(1, gap + 1); }
        }
        return new MixShare(name, WallpaperFit.Fill, list);
    }

    private static void Same(MixShare a, MixShare? b)
    {
        Assert.NotNull(b);
        Assert.Equal(a.Name, b!.Name);
        Assert.Equal(a.Fit, b.Fit);
        Assert.Equal(a.Pictures.Order(), b.Pictures.Order());
    }

    [Theory] // 25: both ways without loss
    [InlineData(1, 1)]
    [InlineData(10, 1)]
    [InlineData(100, 10)]
    [InlineData(1000, 1)]
    [InlineData(1000, 10)]
    public void BothWaysWithoutLoss(int pictures, int channels)
    {
        var s = Share(pictures, channels) with { Fit = WallpaperFit.Fit };
        var link = MixLink.Encode(s);
        Assert.StartsWith(MixLink.Prefix, link);
        Same(s, MixLink.Decode(link));
    }

    [Fact] // 27: a bare string, a link, with spaces and line breaks, inside a message; another scheme or junk — not a mix
    public void WhatIsAccepted()
    {
        var s = Share(30, 2);
        var link = MixLink.Encode(s);
        var bare = link[MixLink.Prefix.Length..];
        Same(s, MixLink.Decode(bare));
        Same(s, MixLink.Decode("  " + link + "\n"));
        Same(s, MixLink.Decode(link[..20] + " \n " + link[20..40] + "\r\n" + link[40..]));
        Same(s, MixLink.Decode(bare.ToLowerInvariant()));
        Same(s, MixLink.Decode($"Добірка «Квіти» для Laterna: {link}"));
        Same(s, MixLink.Decode($"Добірка «Квіти» для Laterna: {link}. Гарного дня!"));
        Assert.Null(MixLink.Decode("https://t.me/vizualhub"));
        Assert.Null(MixLink.Decode("tg://resolve?domain=vizualhub"));
        Assert.Null(MixLink.Decode("laterna://other/" + bare));
        Assert.Null(MixLink.Decode("привіт, як справи?"));
        Assert.Null(MixLink.Decode(""));
        Assert.Null(MixLink.Decode(null));
    }

    [Fact] // 28: what nobody vouches for — cut, too long, newer, bad names and posts, control characters, doubles
    public void AnUntrustedLinkNeverThrows()
    {
        var link = MixLink.Encode(Share(200, 3));
        Assert.Null(MixLink.Decode(link[..(link.Length / 2)]));
        Assert.Null(MixLink.Decode(MixLink.Prefix + new string('A', MixLink.MaxChars + 1)));
        var bad = new MixShare("Mix‮\u0007" + new string('я', 80), WallpaperFit.Fill,
            [("bad name", 1), ("vizualhub", 0), ("vizualhub", int.MaxValue), ("vizualhub", 5), ("vizualhub", 5), ("ok_channel", 7)]);
        var got = MixLink.Decode(MixLink.Encode(bad));
        Assert.NotNull(got);
        Assert.Equal([("ok_channel", 7), ("vizualhub", 5)], got!.Pictures.Order());
        Assert.True(got.Name.Length <= Twp.Core.Mixes.Mix.MaxName);
        Assert.DoesNotContain(got.Name, c => char.IsControl(c) || c == '‮');
        var watch = Stopwatch.StartNew();
        var rnd = new Random(7);
        for (var i = 0; i < 10_000; i++)
        {
            var chars = link.ToCharArray();
            for (var k = 0; k < 1 + rnd.Next(5); k++) chars[MixLink.Prefix.Length + rnd.Next(chars.Length - MixLink.Prefix.Length)] = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"[rnd.Next(32)];
            _ = MixLink.Decode(new string(chars));                                     // never throws
            var junk = new string([.. Enumerable.Range(0, rnd.Next(1, 400)).Select(_ => (char)rnd.Next(32, 0x500))]);
            _ = MixLink.Decode(junk);
        }
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed}");
        var worst = MixLink.Encode(Share(1000, 10, gap: 400));
        watch.Restart();
        Assert.NotNull(MixLink.Decode(worst));
        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(100));
    }

    private static byte[] Raw(int format, string name, params (string Channel, int[] Ids)[] channels)
    {
        var ms = new MemoryStream();
        ms.WriteByte((byte)format); ms.WriteByte(0);
        void V(uint v) { while (v >= 0x80) { ms.WriteByte((byte)(v | 0x80)); v >>= 7; } ms.WriteByte((byte)v); }
        void S(string t) { var b = System.Text.Encoding.UTF8.GetBytes(t); V((uint)b.Length); ms.Write(b); }
        S(name);
        V((uint)channels.Length);
        foreach (var (c, ids) in channels)
        {
            S(c); V((uint)ids.Length); V((uint)ids[0]);
            for (var i = 1; i < ids.Length; i++) V((uint)(ids[i - 1] - ids[i]));
        }
        return [0, .. ms.ToArray()];
    }

    [Fact] // 28: each limit on its own — a newer format, too many pictures, too many channels, a «bomb», a name
    // with bidi characters as it comes in the link, another scheme with valid letters
    public void EachLimitHolds()
    {
        int[] Ids(int n, int top = 50_000) => [.. Enumerable.Range(0, n).Select(i => top - i)];
        Assert.Null(MixLink.Decode(MixLink.LinkOfBody(Raw(3, "M", ("vizualhub", Ids(3))))));           // newer format
        Assert.Null(MixLink.Decode(MixLink.LinkOfBody(Raw(2, "M", ("vizualhub", Ids(3))))));           // a rule's format without its rule
        Assert.Null(MixLink.Decode(MixLink.LinkOfBody(Raw(1, "M", ("vizualhub", Ids(1001))))));        // over 1000 in a channel
        var two = MixLink.Decode(MixLink.LinkOfBody(Raw(1, "M", ("vizualhub", Ids(600)), ("wallpapers", Ids(600)))));
        Assert.Equal(Twp.Core.Mixes.Mix.MaxManual, two!.Pictures.Count);                                // 1200 → 1000
        var eleven = MixLink.Decode(MixLink.LinkOfBody(Raw(1, "M", [.. Enumerable.Range(0, 11).Select(i => ($"chan{i:00}x", Ids(2)))])));
        Assert.Equal(TwpSettings.MaxChannels, eleven!.Channels.Count);                                  // 11 → 10
        var bidi = MixLink.Decode(MixLink.LinkOfBody(Raw(1, "Ab‮c" + new string('я', 100), ("vizualhub", Ids(2)))));
        Assert.True(bidi!.Name.Length <= Twp.Core.Mixes.Mix.MaxName && !bidi.Name.Contains('‮') && !bidi.Name.Contains(''));
        using var packed = new MemoryStream();
        using (var z = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true)) z.Write(new byte[200_000]);
        var bomb = MixLink.LinkOfBody([1, .. packed.ToArray()]);
        Assert.True(bomb.Length <= MixLink.MaxChars);
        Assert.Null(MixLink.Decode(bomb));                                                             // unpacks past 64 KB
        var valid = MixLink.Encode(Share(5, 1));
        Assert.Null(MixLink.Decode("http://" + valid[MixLink.Prefix.Length..]));                      // another scheme
        Assert.Null(MixLink.Decode(MixLink.Prefix + valid[MixLink.Prefix.Length..] + new string('A', MixLink.MaxChars)));
    }

    [Fact] // 31–32: the worst 1000 fits a Windows command line with room; the same mix — the same link
    public void TheWorstFitsAndTheSameGivesTheSame()
    {
        var worst = MixLink.Encode(Share(1000, 10, gap: 400));
        Assert.True(worst.Length < 32767 / 4, $"{worst.Length} characters");
        Assert.True(worst.Length <= MixLink.MaxChars);
        var s = Share(300, 4);
        var shuffled = s with { Pictures = [.. s.Pictures.Reverse()] };
        Assert.Equal(MixLink.Encode(s), MixLink.Encode(shuffled));
    }
}

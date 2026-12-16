using Twp.Core.Engine;

namespace Twp.Core.Tests.Engine;

/// <summary>
/// 0.4.2: the previews' file of a channel — what it keeps, its size for 500 pictures, a damaged or missing file (no
/// previews, nothing thrown), the newest kept within the limit, the files of channels not in the list removed.
/// </summary>
public class PreviewStoreTests
{
    private static byte[] Jpeg(int n) => [.. Enumerable.Range(0, 900).Select(i => (byte)(i * n))]; // ≈ a real one's size

    [Fact]
    public void FiveHundredPicturesStayUnderAMegabyteAndComeBack()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-previews");
        try
        {
            var store = new PreviewStore(dir.FullName);
            store.Add(Enumerable.Range(1, 500).Select(i => ("chan_a", $"chan_a/{1_000_000 + i}", Jpeg(i))));
            store.Save();
            var file = new FileInfo(Path.Combine(dir.FullName, "chan_a.bin"));
            Assert.True(file.Length < 1024 * 1024, $"{file.Length} bytes");
            Assert.Empty(dir.GetFiles("*.tmp"));                                               // written whole, the temp moved
            var again = new PreviewStore(dir.FullName);
            Assert.Equal(Jpeg(7), again.Of(new ChannelImage("chan_a", 7, null, default, "", "x.png", "image/png", 1, 1_000_007, 1, 1, true)));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ADamagedOrMissingFileIsNoPreviews()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-previews");
        try
        {
            var image = new ChannelImage("chan_b", 1, null, default, "", "x.png", "image/png", 1, 5, 1, 1, true);
            Assert.Null(new PreviewStore(dir.FullName).Of(image));                             // no file
            var path = Path.Combine(dir.FullName, "chan_b.bin");
            File.WriteAllBytes(path, [5, 76, 84, 80, 86, 49, 255, 255, 255, 127]);            // the magic, then a count too big
            Assert.Null(new PreviewStore(dir.FullName).Of(image));
            File.WriteAllBytes(path, [1, 2, 3]);                                               // not ours at all
            Assert.Null(new PreviewStore(dir.FullName).Of(image));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void TheOldestGoAboveTheLimitAndOtherChannelsFilesGo()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-previews");
        try
        {
            var store = new PreviewStore(dir.FullName);
            store.Add(Enumerable.Range(1, PreviewStore.MaxPerChannel).Select(i => ("chan_c", $"chan_c/{i}", Jpeg(1))));
            store.Add([("chan_c", "chan_c/1", Jpeg(2))]);                                     // replaced: stays where it was
            store.Add([("chan_c", "chan_c/99999", Jpeg(3))]);                                 // one more: the oldest goes
            store.Add([("chan_d", "chan_d/1", Jpeg(4))]);
            store.Save();
            Img(store, "chan_c", 1, null);
            Img(store, "chan_c", 2, Jpeg(1));
            Img(store, "chan_c", 99999, Jpeg(3));
            store.Keep(["chan_c"]);
            Assert.False(File.Exists(Path.Combine(dir.FullName, "chan_d.bin")));
            Assert.True(File.Exists(Path.Combine(dir.FullName, "chan_c.bin")));
        }
        finally { dir.Delete(true); }

        static void Img(PreviewStore s, string channel, long doc, byte[]? want) =>
            Assert.Equal(want, s.Of(new ChannelImage(channel, 1, null, default, "", "x.png", "image/png", 1, doc, 1, 1, true)));
    }
}

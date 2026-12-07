using System.Text;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.Core.Tests;

public class AlbumCaptionsTests
{
    [Fact]
    public void CaptionOfAlbumGoesToAllItsImages()
    {
        var imgs = new[]
        {
            ImageClassifierTests.Img(10, 1, 1, "Шпалери на ваші desktop", group: 7),
            ImageClassifierTests.Img(11, 1, 1, "", group: 7),
            ImageClassifierTests.Img(12, 1, 1, "", group: 8),
            ImageClassifierTests.Img(13, 1, 1, "single"),
        };
        var r = AlbumCaptions.Spread(imgs).ToDictionary(i => i.MessageId, i => i.Caption);
        Assert.Equal("Шпалери на ваші desktop", r[11]);
        Assert.Equal("", r[12]);
        Assert.Equal("single", r[13]);
    }
}

public class ChannelImageTests
{
    [Theory]
    [InlineData("IMG_6902.PNG", "image/png", "vizualhub_1_10001.png")]
    [InlineData("", "image/jpeg", "vizualhub_1_10001.jpg")]
    [InlineData("..\\..\\evil.exe:x", "image/png", "vizualhub_1_10001.png")] // never trust remote names
    [InlineData("evil.exe", "image/png", "vizualhub_1_10001.png")]
    [InlineData("photo.scr", "image/jpeg", "vizualhub_1_10001.jpg")]
    [InlineData("x.png", "application/octet-stream", "vizualhub_1_10001.bin")]
    public void CacheFileNameIsSafe(string fileName, string mime, string expected)
    {
        var img = ImageClassifierTests.Img(1, 1, 1, "") with { FileName = fileName, MimeType = mime };
        Assert.Equal(expected, img.CacheFileName);
    }
}

public class SecureSessionStreamTests
{
    private sealed class XorProtector(byte key) : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> data) => [.. data.ToArray().Select(b => (byte)(b ^ key)), key];
        public byte[] Unprotect(ReadOnlySpan<byte> data)
        {
            if (data.Length == 0 || data[^1] != key) throw new InvalidDataException("wrong key");
            return [.. data[..^1].ToArray().Select(b => (byte)(b ^ key))];
        }
    }

    [Fact]
    public void RoundTripAndEncryptedOnDisk()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-test");
        try
        {
            var path = Path.Combine(dir.FullName, "s", "session.dat");
            var secret = Encoding.UTF8.GetBytes("session-secret");
            using (var s = new SecureSessionStream(path, new XorProtector(0x5A)))
            {
                Assert.Equal(0, s.Length);
                s.Write(secret, 0, secret.Length);
            }
            Assert.NotEqual(secret, File.ReadAllBytes(path)[..secret.Length]);

            using var again = new SecureSessionStream(path, new XorProtector(0x5A));
            var buf = new byte[again.Length];
            again.ReadExactly(buf);
            Assert.Equal(secret, buf);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void OtherKeyGivesEmptySessionNotCrash()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-test");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            using (var s = new SecureSessionStream(path, new XorProtector(1))) s.Write([1, 2, 3], 0, 3);
            using var other = new SecureSessionStream(path, new XorProtector(2));
            Assert.True(other.LoadFailed);
            Assert.Equal(0, other.Length);
            SecureSessionStream.Delete(path);
            Assert.False(File.Exists(path));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void LastWriteReplacesWholeSession()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-test");
        try
        {
            var path = Path.Combine(dir.FullName, "session.dat");
            using (var s = new SecureSessionStream(path, new XorProtector(7)))
            {
                s.Write([1, 2, 3, 4, 5], 0, 5);
                s.Write([9, 9], 0, 2);
            }
            using var r = new SecureSessionStream(path, new XorProtector(7));
            Assert.Equal(2, r.Length);
        }
        finally { dir.Delete(true); }
    }
}

public class AppLogTests
{
    [Theory]
    [InlineData("phone +380 67 123 45 67 logged", "phone [***] logged")]
    [InlineData("user 380671234567", "user [***]")]
    [InlineData("downloaded 3 files, 12 MB", "downloaded 3 files, 12 MB")]
    public void RedactsPhoneLikeNumbers(string input, string expected) => Assert.Equal(expected, AppLog.Redact(input));
}

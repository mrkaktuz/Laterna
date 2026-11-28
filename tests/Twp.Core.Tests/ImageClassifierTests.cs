using Twp.Core;

namespace Twp.Core.Tests;

public class ImageClassifierTests
{
    [Theory]
    [InlineData(3840, 2160, null, ImageTarget.Desktop)]
    [InlineData(1179, 2556, null, ImageTarget.Phone)]
    [InlineData(320, 180, "", ImageTarget.Desktop)]          // thumbnail aspect is enough
    [InlineData(2000, 2000, "Шпалери на ваші desktop", ImageTarget.Desktop)]
    [InlineData(2000, 2000, "Шпалери для телефону", ImageTarget.Phone)]
    [InlineData(2000, 2000, "Нові шпалери", ImageTarget.Unknown)]
    [InlineData(2000, 2000, "desktop і телефон", ImageTarget.Unknown)]
    [InlineData(null, null, "для iPhone", ImageTarget.Phone)]
    [InlineData(null, null, null, ImageTarget.Unknown)]
    public void Classifies(int? w, int? h, string? caption, ImageTarget expected) =>
        Assert.Equal(expected, ImageClassifier.Classify(w, h, caption));

    [Fact]
    public void ShortLatinHintsAreWholeWordsOnly()
    {
        // "pc" inside "space" must not count as a desktop hint.
        Assert.Equal(ImageTarget.Unknown, ImageClassifier.Classify(1000, 1000, "space"));
        Assert.Equal(ImageTarget.Desktop, ImageClassifier.Classify(1000, 1000, "for PC"));
    }

    [Fact]
    public void AspectWinsOverCaption()
    {
        // Album "for desktop" may still contain a portrait image: it is not a desktop wallpaper.
        Assert.Equal(ImageTarget.Phone, ImageClassifier.Classify(1080, 1920, "Шпалери на ваші desktop"));
    }

    [Fact]
    public void MixedSetWithDesktopFilterKeepsLandscapeAndHintedSquares()
    {
        var set = new[]
        {
            Img(1, 3840, 2160, ""),
            Img(2, 1080, 2400, ""),
            Img(3, 1500, 1500, "desktop"),
            Img(4, 1500, 1500, "iphone"),
            Img(5, 1500, 1500, ""),
        };
        var desktop = set.Where(i => i.Target == ImageTarget.Desktop).Select(i => i.MessageId);
        Assert.Equal([1, 3], desktop);
    }

    internal static ChannelImage Img(int id, int? w, int? h, string caption, long? group = null) =>
        new("vizualhub", id, group, DateTimeOffset.UnixEpoch, caption, $"IMG_{id}.PNG", "image/png", 1000, 10_000 + id, w, h, true);
}

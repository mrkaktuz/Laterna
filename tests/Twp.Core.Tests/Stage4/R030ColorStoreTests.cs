using Twp.Core;

namespace Twp.Core.Tests.Stage4;

public class R030ColorStoreTests
{
    [Fact]
    public void LabelsSurviveARestartAndGoWithTheirPictures()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-colors").FullName;
        var path = Path.Combine(dir, "colors.json");
        var store = new ColorStore(path);
        store.Set("vizualhub_1_11.png", new ColorInfo(ColorTag.Blue, new Dictionary<ColorTag, double> { [ColorTag.Blue] = 0.8, [ColorTag.Orange] = 0.2 }, 0.6));
        store.Set("vizualhub_2_22.jpg", new ColorInfo(ColorTag.Mono, new Dictionary<ColorTag, double>(), 0.01));
        store.Flush();
        var again = new ColorStore(path);
        Assert.Equal(ColorTag.Blue, again.Of("vizualhub_1_11.png")!.Tag);
        Assert.Equal(0.2, again.Of("vizualhub_1_11.png")!.Shares[ColorTag.Orange]);
        Assert.Equal(ColorTag.Mono, again.Of("VIZUALHUB_2_22.JPG")!.Tag);
        again.Keep(new HashSet<string> { "vizualhub_2_22.jpg" });
        Assert.Null(new ColorStore(path).Of("vizualhub_1_11.png"));
    }

    [Fact]
    public void ADamagedFileIsSetAside()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-colors").FullName;
        var path = Path.Combine(dir, "colors.json");
        File.WriteAllText(path, "{not json");
        Assert.Equal(0, new ColorStore(path).Count);
        File.WriteAllText(path, """{"a_1_1.png":{"v":1,"tag":"nonsense"},"b_2_2.png":{"v":1,"tag":"green"},"c_3_3.png":{"v":0,"tag":"red"}}""");
        var s = new ColorStore(path);
        Assert.Null(s.Of("a_1_1.png"));                       // an unknown label is dropped, the rest kept
        Assert.Equal(ColorTag.Green, s.Of("b_2_2.png")!.Tag);
        Assert.Null(s.Of("c_3_3.png"));                       // another classifier's label: decided again
    }
}

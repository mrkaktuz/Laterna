namespace Twp.App.Tests;

/// <summary>Windows 0.4.4: the window's place and size between starts.</summary>
public sealed class WindowPlacementTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("laterna-wp").FullName;
    private string File_ => Path.Combine(_dir, "window.json");

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static readonly WindowPlacement.Area Primary = new(0, 0, 1920, 1040, 1.25, true);
    private static readonly WindowPlacement.Area Second = new(1920, 0, 2560, 1400, 1.0, false);

    [Fact] // kept and read back as it was, maximized too
    public void KeptAndReadBack()
    {
        var p = new WindowPlacement(2000, 100, 1400, 900, Maximized: true);
        p.Save(File_);
        Assert.Equal(p, WindowPlacement.Load(File_));
    }

    [Theory] // a broken, empty or senseless file: the default place (null), no error
    [InlineData("")]
    [InlineData("{not json")]
    [InlineData("{\"X\":1,\"Y\":2,\"Width\":0,\"Height\":-5,\"Maximized\":false}")]
    public void ABrokenFileGivesTheDefault(string text)
    {
        File.WriteAllText(File_, text);
        Assert.Null(WindowPlacement.Load(File_));
        Assert.Null(WindowPlacement.Load(Path.Combine(_dir, "none.json")));
    }

    [Fact] // on a screen still there: the same place and size
    public void OnAScreenStillThereTheSame()
    {
        var p = new WindowPlacement(2100, 200, 1400, 900, false);
        Assert.Equal(p, p.Fit([Primary, Second], 720, 560));
    }

    [Fact] // the screen it was on is gone (unplugged): the middle of the primary, within it
    public void ItsScreenGoneTheMiddleOfThePrimary()
    {
        var p = new WindowPlacement(2100, 200, 1400, 900, true).Fit([Primary], 720, 560);
        Assert.Equal((260, 70, 1400, 900, true), (p.X, p.Y, p.Width, p.Height, p.Maximized));
    }

    [Fact] // smaller than the minimum (DIP × the scale) → the minimum; larger than the area → the area; partly out → moved in
    public void SizeAndPlaceKeptWithinBounds()
    {
        var small = new WindowPlacement(100, 100, 300, 200, false).Fit([Primary], 720, 560);
        Assert.Equal((900, 700), (small.Width, small.Height));                       // 720×560 at 125 %
        var big = new WindowPlacement(10, 10, 5000, 3000, false).Fit([Primary], 720, 560);
        Assert.Equal((1920, 1040, 0, 0), (big.Width, big.Height, big.X, big.Y));
        var edge = new WindowPlacement(1000, 300, 1000, 800, false).Fit([Primary], 720, 560);
        Assert.Equal((920, 240), (edge.X, edge.Y));                                   // its right and bottom edges inside
    }

    [Fact] // no screens known (headless): as it was
    public void NoScreensAsItWas()
    {
        var p = new WindowPlacement(5, 6, 1000, 800, false);
        Assert.Equal(p, p.Fit([], 720, 560));
    }
}

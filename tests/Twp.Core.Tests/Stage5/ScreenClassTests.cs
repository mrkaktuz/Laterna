using Twp.Core.Platform;

namespace Twp.Core.Tests.Stage5;

/// <summary>Stage 5 / T1.5: the line between a phone and a tablet, and the display's shorter side in dp.</summary>
public class ScreenClassTests
{
    [Theory]
    [InlineData(599, false)]
    [InlineData(600, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(800, true)]
    [InlineData(411, false)]
    public void TheLineIs600Dp(int dp, bool tablet) => Assert.Equal(tablet, ScreenClass.IsTablet(dp));

    [Theory]
    [InlineData(2560, 1600, 2.0f, 800)]   // a tablet in landscape: the shorter side
    [InlineData(1600, 2560, 2.0f, 800)]   // the same in portrait
    [InlineData(1080, 2400, 2.625f, 411)] // a phone
    [InlineData(1199, 1998, 2.0f, 599)]   // just under the line
    [InlineData(1200, 1998, 2.0f, 600)]   // on it
    [InlineData(1200, 1998, 0f, 0)]       // no density: not known
    public void TheShorterSideInDp(int w, int h, float density, int dp) => Assert.Equal(dp, ScreenClass.ShorterSideDp(w, h, density));
}

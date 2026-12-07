using Twp.Core.Platform;

namespace Twp.Core.Tests.Windows;

/// <summary>Windows 0.4.0: the ways of a mix in a frame, and the frame of a desktop with several monitors.</summary>
public class W1LayoutTests
{
    [Theory]
    [InlineData(6000, 3990, 1920, 1080)] // a wide original on Full HD
    [InlineData(1080, 1920, 2560, 1440)] // a portrait picture on a landscape monitor
    [InlineData(2560, 1440, 1920, 1080)] // the same proportions
    [InlineData(1000, 1000, 3840, 1600)] // a square on an ultrawide, smaller than the frame
    public void FillCoversTheFrameFromTheMiddle(int w, int h, int fw, int fh)
    {
        var c = WallpaperLayout.FillCrop(w, h, fw, fh);
        // Inside the picture, in its middle (± 1 px of rounding).
        Assert.InRange(c.X, 0, w - c.Width);
        Assert.InRange(c.Y, 0, h - c.Height);
        Assert.InRange(c.X - (w - c.Width - c.X), -1, 1);
        Assert.InRange(c.Y - (h - c.Height - c.Y), -1, 1);
        // The frame's proportions (no bars, nothing squeezed): within a pixel of rounding on the shorter side.
        Assert.InRange((double)c.Width / c.Height, (double)fw / fh * 0.99, (double)fw / fh * 1.01);
        // One side is whole: as little is cut as possible.
        Assert.True(c.Width == w || c.Height == h);
    }

    [Theory]
    [InlineData(6000, 3990, 1920, 1080)]
    [InlineData(1080, 1920, 2560, 1440)]
    [InlineData(1000, 1000, 3840, 1600)]
    [InlineData(3840, 1600, 1920, 1080)]
    public void FitShowsTheWholePictureInTheMiddle(int w, int h, int fw, int fh)
    {
        var r = WallpaperLayout.FitRect(w, h, fw, fh);
        Assert.InRange(r.X, 0, fw - r.Width);
        Assert.InRange(r.Y, 0, fh - r.Height);
        Assert.InRange(r.X - (fw - r.Width - r.X), -1, 1);
        Assert.InRange(r.Y - (fh - r.Height - r.Y), -1, 1);
        // The picture's own proportions, touching the frame on one side.
        Assert.InRange((double)r.Width / r.Height, (double)w / h * 0.99, (double)w / h * 1.01);
        Assert.True(r.Width == fw || r.Height == fh);
    }

    [Fact]
    public void StretchIsTheWholeFrame() => Assert.Equal(new PixelRect(0, 0, 2560, 1440), WallpaperLayout.StretchRect(2560, 1440));

    [Fact]
    public void TheDesktopFrameCoversEveryMonitor()
    {
        // Full HD + QHD: the QHD.
        Assert.Equal((2560, 1440), WallpaperLayout.DesktopFrame([(1920, 1080), (2560, 1440)]));
        // A portrait monitor beside a landscape one: wide enough for one, high enough for the other.
        Assert.Equal((1920, 1920), WallpaperLayout.DesktopFrame([(1920, 1080), (1080, 1920)]));
        Assert.Equal((3840, 2160), WallpaperLayout.DesktopFrame([(3840, 2160), (0, 0)]));
        Assert.Null(WallpaperLayout.DesktopFrame([]));
    }

    [Fact]
    public void ABadSizeIsAnError()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WallpaperLayout.FillCrop(0, 10, 10, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => WallpaperLayout.FitRect(10, 10, 0, 10));
    }
}

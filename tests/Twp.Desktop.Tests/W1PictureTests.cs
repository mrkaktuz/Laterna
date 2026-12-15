using SkiaSharp;
using Twp.Core.Settings;
using Twp.Desktop.Platform;

namespace Twp.Desktop.Tests;

/// <summary>Windows 0.4.0: the pictures Laterna makes on Windows — "Fit" without black bars, masters turned by EXIF.</summary>
public class W1PictureTests
{
    private static string Jpeg(string dir, int w, int h, SKColor color)
    {
        using var b = new SKBitmap(w, h);
        b.Erase(color);
        var path = Path.Combine(dir, $"p-{w}x{h}.jpg");
        using var fs = File.Create(path);
        b.Encode(fs, SKEncodedImageFormat.Jpeg, 90);
        return path;
    }

    [Fact] // "Fit" on a wide frame: the whole picture in the middle, its copy behind — no black anywhere
    public void FitHasNoBlackBars()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-fit").FullName;
        var src = Jpeg(dir, 1000, 2000, new SKColor(200, 120, 40));            // a portrait picture
        var made = WindowsWallpaperSetter.MakeReady(src, Path.Combine(dir, "fit"), (1920, 1080), WallpaperFit.Fit)!;
        using var bmp = SKBitmap.Decode(made);
        Assert.Equal((1920, 1080), (bmp.Width, bmp.Height));
        foreach (var (x, y) in new[] { (2, 2), (1917, 2), (2, 1077), (1917, 1077), (960, 540) })
        {
            var c = bmp.GetPixel(x, y);
            Assert.True(c.Red + c.Green + c.Blue > 60, $"black at {x},{y}");
        }
    }

    [Theory] // 0.4.1 "Center": the picture at its own size in the middle, the blurred copy around (no black), on two monitors
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public void CenterIsTheRealSizeInTheMiddle(int fw, int fh)
    {
        var dir = Directory.CreateTempSubdirectory("laterna-center").FullName;
        var src = Jpeg(dir, 800, 600, new SKColor(200, 120, 40));
        var made = WindowsWallpaperSetter.MakeReady(src, Path.Combine(dir, "fit"), (fw, fh), WallpaperFit.Center)!;
        using var bmp = SKBitmap.Decode(made);
        Assert.Equal((fw, fh), (bmp.Width, bmp.Height));
        var r = Twp.Core.Platform.WallpaperLayout.CenterRect(800, 600, fw, fh);           // the geometry of the preview too
        Assert.Equal(((fw - 800) / 2, (fh - 600) / 2), (r.X, r.Y));
        var inside = bmp.GetPixel(r.X + 400, r.Y + 300);
        Assert.InRange(inside.Red, 180, 220);                                     // the picture itself, unscaled
        foreach (var (x, y) in new[] { (2, 2), (fw - 3, fh - 3) })
        {
            var c = bmp.GetPixel(x, y);
            Assert.True(c.Red + c.Green + c.Blue > 60, $"black at {x},{y}");     // its blurred copy around
        }
    }

    [Theory] // 0.4.1 "Tile": Windows' own tiling; the tiles from the top left corner, cut at the right and the bottom
    [InlineData(1920, 1080, 12)]
    [InlineData(2560, 1440, 20)]
    public void TilesStartAtTheTopLeft(int fw, int fh, int count)
    {
        var tiles = Twp.Core.Platform.WallpaperLayout.Tiles(600, 400, fw, fh).ToList();
        Assert.Equal(count, tiles.Count);
        Assert.Equal((0, 0), (tiles[0].X, tiles[0].Y));
        Assert.All(tiles, t => Assert.True(t.X < fw && t.Y < fh));
        Assert.Equal(WallpaperFit.Tile, WindowsWallpaperSetter.Placement(WallpaperFit.Tile));     // set as Windows' Tile
        Assert.Equal(WallpaperFit.Fill, WindowsWallpaperSetter.Placement(WallpaperFit.Center));   // a made picture, set as Fill
    }

    [Fact] // a master of a JPEG turned by EXIF 6 is upright (portrait) and not bigger than it must be
    public void AMasterIsUprightAndSmaller()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-master").FullName;
        // 6000×4000 stored, EXIF orientation 6 (turn 90° clockwise to look right): looks 4000×6000.
        using var b = new SKBitmap(6000, 4000);
        b.Erase(new SKColor(30, 140, 220));
        var path = Path.Combine(dir, "turned.jpg");
        using (var data = b.Encode(SKEncodedImageFormat.Jpeg, 85))
            File.WriteAllBytes(path, WithOrientation(data.ToArray(), 6));
        var part = Path.Combine(dir, "turned.part");
        var r = WindowsMasterCopy.Make(path, part, (1920, 1920))!;
        Assert.True(r.Written);
        Assert.True(r.Height > r.Width, $"{r.Width}×{r.Height} is not upright");
        Assert.InRange(r.Width, 1920, 1921);                                    // covers the need, no more
        using var made = SKBitmap.Decode(part);
        Assert.Equal((r.Width, r.Height), (made.Width, made.Height));
    }

    /// <summary>A JPEG with an APP1 Exif segment that says this orientation (inserted after SOI).</summary>
    private static byte[] WithOrientation(byte[] jpeg, ushort orientation)
    {
        byte[] tiff =
        [
            (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, // big-endian TIFF, IFD at 8
            0, 1,                                    // one entry
            0x01, 0x12, 0, 3, 0, 0, 0, 1, (byte)(orientation >> 8), (byte)orientation, 0, 0, // Orientation, SHORT, 1
            0, 0, 0, 0,                              // no next IFD
        ];
        var payload = new List<byte>("Exif\0\0"u8.ToArray());
        payload.AddRange(tiff);
        var len = payload.Count + 2;
        var app1 = new List<byte> { 0xFF, 0xE1, (byte)(len >> 8), (byte)len };
        app1.AddRange(payload);
        return [.. jpeg.Take(2), .. app1, .. jpeg.Skip(2)];
    }
}

using SkiaSharp;
using Twp.Core.Settings;
using Twp.Core.Sharing;
using ZXing;
using ZXing.Common;

namespace Twp.App.UiTests;

/// <summary>
/// 0.4.4: the share QR for 10 / 50 / 100 / 250 / 1000 pictures and the worst 1000 (10
/// channels, posts far apart) — made at the size the sheet asks (≥ 400 px), read back from the PNG; the table goes to
/// the test's output.
/// </summary>
public sealed class ShareQrTests(ITestOutputHelper output)
{
    private static MixShare Share(int pictures, int channels, int gap)
    {
        var rnd = new Random(pictures + channels * 7);
        var list = new List<(string, int)>();
        for (var c = 0; c < channels; c++)
        {
            var id = rnd.Next(50_000, 400_000);
            for (var i = 0; i < pictures / channels + (c < pictures % channels ? 1 : 0); i++) { list.Add(($"channel_{c:00}x", id)); id -= rnd.Next(1, gap + 1); }
        }
        return new MixShare("Квіти", WallpaperFit.Fill, list);
    }

    private static string? Read(byte[] png)
    {
        using var bmp = SKBitmap.Decode(png);
        var pixels = bmp.Pixels;
        var lum = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i++) lum[i] = (byte)((pixels[i].Red * 299 + pixels[i].Green * 587 + pixels[i].Blue * 114) / 1000);
        var source = new PlanarYUVLuminanceSource(lum, bmp.Width, bmp.Height, 0, 0, bmp.Width, bmp.Height, false);
        var result = new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), new Dictionary<DecodeHintType, object> { [DecodeHintType.POSSIBLE_FORMATS] = new[] { BarcodeFormat.QR_CODE }, [DecodeHintType.TRY_HARDER] = true });
        return result?.Text;
    }

    [Fact]
    public void EveryMixUpToAThousandHasAQrThatReadsBack()
    {
        var rows = new List<string> { "| Картинок | Каналів | Символів посилання | Модулів QR (з тихою зоною) | Прочитано з PNG |", "|---|---|---|---|---|" };
        foreach (var (n, ch, gap) in new[] { (1, 1, 3), (10, 1, 3), (50, 2, 3), (100, 3, 3), (250, 4, 3), (1000, 4, 3), (1000, 10, 400) })
        {
            var link = MixLink.Encode(Share(n, ch, gap));
            var text = PhoneUi.QrText(link);
            HeadlessApp.OnUi(() =>
            {
                using var gen = new QRCoder.QRCodeGenerator();
                using var data = gen.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M);       // as the sheet makes it
                var modules = data.ModuleMatrix.Count;
                var perModule = Math.Max(4, (int)Math.Ceiling(400 / (double)modules));
                var png = new QRCoder.PngByteQRCode(data).GetGraphic(perModule, [0, 0, 0, 0xFF], [0xFF, 0xFF, 0xFF, 0xFF], drawQuietZones: true);
                var read = Read(png);
                Assert.NotNull(read);
                Assert.Equal(Share(n, ch, gap).Pictures.Order(), MixLink.Decode(read)!.Pictures.Order()); // the same mix back
                var (bitmap, m) = PhoneUi.QrBitmap(text, 400);
                Assert.Equal(modules, m);
                Assert.True(bitmap.PixelSize.Width >= 400);
                bitmap.Dispose();
                rows.Add($"| {n}{(gap > 3 ? " (гірший)" : "")} | {ch} | {link.Length} | {modules} | так |");
            });
        }
        foreach (var r in rows) output.WriteLine(r);
    }
}

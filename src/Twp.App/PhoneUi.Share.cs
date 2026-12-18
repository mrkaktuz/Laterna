using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using QRCoder;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Mixes;
using Twp.Core.Sharing;

namespace Twp.App;

/// <summary>
/// 0.4.4: «Поділитись» a mix — its pictures now, as a snapshot (≤ 1000), as a link and a QR code (always,
/// whatever the size: on a white plate in both themes, never under 400 physical pixels); «Копіювати» and, on Android,
/// «Надіслати» (the system's share sheet, a sentence with the link).
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>Tests: the last shared link and its QR's modules (with the quiet zone).</summary>
    internal (string Link, string QrText, int Modules)? LastShareForTests { get; private set; }

    /// <summary>The mix as a link: its pictures shown now (the newest first), up to <see cref="Mix.MaxManual"/>.</summary>
    internal MixShare? ShareOf(Mix mix)
    {
        var pictures = ScreensOrThrow.PicturesOf(mix).Take(Mix.MaxManual).Select(i => (i.Channel, i.MessageId)).ToList();
        return pictures.Count == 0 ? null : new MixShare(MixUi.NameOf(mix), mix.Fit, pictures);
    }

    /// <summary>
    /// The QR's text: the link in capitals — base32 and «LATERNA://MIX/» are all in the QR's dense alphanumeric mode
    /// (lower-case letters would need its byte mode: the worst mix of 1000 would not fit at all). The link reads the same.
    /// </summary>
    internal static string QrText(string link) => link.ToUpperInvariant();

    internal static (Bitmap Bitmap, int Modules) QrBitmap(string text, int minSidePx)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var modules = data.ModuleMatrix.Count; // with the quiet zone (4 modules a side)
        var perModule = Math.Max(4, (int)Math.Ceiling(minSidePx / (double)modules));
        var png = new PngByteQRCode(data).GetGraphic(perModule, [0, 0, 0, 0xFF], [0xFF, 0xFF, 0xFF, 0xFF], drawQuietZones: true);
        return (new Bitmap(new MemoryStream(png)), modules);
    }

    /// <summary>Tests: the QR is on the whole screen now.</summary>
    internal bool WholeQrForTests { get; private set; }

    private void ShowWholeQr(Bitmap bitmap, string name)
    {
        var image = new Image { Source = bitmap, Stretch = Stretch.Uniform, Margin = new Thickness(16) };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
        var title = new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#1E1C19")),
            HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 24, 16, 0) };
        var root = new DockPanel { Background = Brushes.White };
        DockPanel.SetDock(title, Dock.Top);
        root.Children.AddRange([title, image]);
        PhonePage? page = null;
        page = new PhonePage { Content = root, Title = () => "", NoBar = true, NoNav = true, Closed = () => WholeQrForTests = false };
        root.PointerReleased += (_, _) => { if (page is not null) Shell.Close(page); };
        Shell.CloseModal();
        WholeQrForTests = true;
        Shell.Push(page);
    }

    internal void ShowShare(string id)
    {
        if (MixesOrThrow.Find(id) is not { } mix || ShareOf(mix) is not { } share) { Shell.ShowToast(T.Get("mix.shareEmpty")); return; }
        var link = MixLink.Encode(share);
        var qrText = QrText(link);
        var scale = TopLevel.GetTopLevel(Shell)?.RenderScaling ?? 1;
        var (bitmap, modules) = QrBitmap(qrText, (int)Math.Ceiling(400 * Math.Max(1, scale)));
        LastShareForTests = (link, qrText, modules);
        var image = new Image { Name = "ShareQr", Source = bitmap, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None); // crisp modules
        Avalonia.Automation.AutomationProperties.SetName(image, T.Get("sh.qrName", ("name", share.Name)));
        var room = Math.Max(232, (Shell.Bounds.Width > 0 ? Math.Min(Shell.Bounds.Width, 600) : 412) - 64);
        var side = Math.Min(room, Math.Max(Math.Max(232, 400 / Math.Max(1, scale)), modules * 6)); // ≥ 400 physical px where it fits
        var plate = new Border { Name = "SharePlate", Background = Brushes.White, CornerRadius = new CornerRadius(12), Width = side, Height = side, HorizontalAlignment = HorizontalAlignment.Center, Child = image, ClipToBounds = true,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
        // A tap: the QR on the whole screen, on white (a dense code reads from a phone's camera then).
        plate.PointerReleased += (_, _) => ShowWholeQr(bitmap, share.Name);
        var dense = side / modules < 2;
        var help = MixUi.Muted(T.Get(dense ? "sh.dense" : _app.Host.WindowLayout ? "sh.qrHelpWin" : "sh.qrHelp"));
        help.TextAlignment = TextAlignment.Center;
        help.MaxWidth = side;
        help.HorizontalAlignment = HorizontalAlignment.Center;
        var linkBox = new TextBox { Name = "ShareLink", Text = link, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxLines = 2, FontSize = 12,
            FontFamily = new FontFamily("Cascadia Mono, JetBrains Mono, monospace") };
        var content = new StackPanel { Spacing = 10, Children = { plate, help, new TextBlock { Text = T.Get("sh.string"), FontWeight = FontWeight.SemiBold }, linkBox } };
        if (mix.Auto) content.Children.Add(MixUi.Hint("ShareSnapshot", T.Get("sh.snapshot"), default));
        content.Children.Add(MixUi.Hint("ShareNote", T.Get("sh.note"), default));
        content.Children.Add(MixUi.Hint("ShareTg", T.Get("sh.tgNote"), default));
        var copy = new Button { Name = "ShareCopy", Content = T.Get("sh.copy") };
        copy.Click += async (_, _) =>
        {
            try { if (TopLevel.GetTopLevel(Shell)?.Clipboard is { } cb) await cb.SetTextAsync(link); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"The link not copied ({ex.GetType().Name})."); return; }
            copy.Content = T.Get("sh.copied");
            Avalonia.Threading.DispatcherTimer.RunOnce(() => copy.Content = T.Get("sh.copy"), TimeSpan.FromSeconds(2));
        };
        Control footer = copy;
        if (_app.Host.ShareText is { } shareText)
        {
            var send = new Button { Name = "ShareSend", Classes = { "accent" }, Content = T.Get("sh.send") };
            send.Click += (_, _) => shareText(T.Get("sh.sendText", ("name", share.Name), ("link", link)));
            footer = TwoButtons(copy, send);
        }
        else { copy.HorizontalAlignment = HorizontalAlignment.Stretch; copy.HorizontalContentAlignment = HorizontalAlignment.Center; copy.MinHeight = 44; }
        var pics = T.Plural("mix.count", share.Pictures.Count);
        var chans = T.Plural("sh.nCh", share.Channels.Count);
        Shell.ShowModal(Sheet("ShareSheet", T.Get("sh.title", ("name", share.Name)), content, footer, sub: T.Get("sh.sub", ("pics", pics), ("channels", chans))), Shell.CloseModal);
    }
}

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
/// 0.4.4: «Поділитись» a mix — as a link and a QR code (always, whatever the size: on a white plate in both themes,
/// never under 400 physical pixels on a phone); «Копіювати» in the link's field and, on Android, «Надіслати» (the
/// system's share sheet: the link on a line of its own, how to import it under it). 0.4.6: a mix with a rule is shared
/// as its rule (its channels named — «all of mine» becomes the sender's list) with its pictures added by hand; a mix
/// without a rule — its pictures now (≤ 1000). The whole-screen QR closes back to the sheet.
/// </summary>
internal sealed partial class PhoneUi
{
    /// <summary>Tests: the last shared link and its QR's modules (with the quiet zone).</summary>
    internal (string Link, string QrText, int Modules)? LastShareForTests { get; private set; }

    /// <summary>
    /// The mix as a link: an automatic one — its rule (the channels named) and its pictures added by hand; else its
    /// pictures shown now (the newest first), up to <see cref="Mix.MaxManual"/>.
    /// </summary>
    internal MixShare? ShareOf(Mix mix)
    {
        if (mix.Auto && mix.Rule is { } r)
        {
            var channels = r.AllChannels ? [.. _app.Engine.Settings.AllChannels] : r.Channels.ToList();
            var rule = new MixRule
            {
                AllChannels = false, Channels = channels, Take = r.Take, Count = r.Count, Orientation = r.Orientation, Keywords = r.Keywords, Colors = [.. r.Colors],
                PerChannel = r.PerChannel?.Where(e => channels.Contains(e.Key, StringComparer.OrdinalIgnoreCase)).ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase) is { Count: > 0 } own ? own : null,
            };
            var manual = mix.Manual.Where(i => !_app.Engine.IsHiddenKey(i.Key)).Take(Mix.MaxManual).Select(i => (i.Channel, i.MessageId)).ToList();
            return channels.Count == 0 && manual.Count == 0 ? null : new MixShare(MixUi.NameOf(mix), mix.Fit, manual, rule);
        }
        var pictures = ScreensOrThrow.PicturesOf(mix).Take(Mix.MaxManual).Select(i => (i.Channel, i.MessageId)).ToList();
        return pictures.Count == 0 ? null : new MixShare(MixUi.NameOf(mix), mix.Fit, pictures);
    }

    /// <summary>
    /// The QR's text: the link in capitals — base32 and «LATERNA://MIX/» are all in the QR's dense alphanumeric mode
    /// (lower-case letters would need its byte mode: the worst mix of 1000 would not fit at all). The link reads the same.
    /// </summary>
    internal static string QrText(string link) => link.ToUpperInvariant();

    /// <summary>
    /// The QR of a link (error correction M; a link too long for it — L, the densest); null when even L cannot hold it (a
    /// rule with very many words: the link itself still goes by «Копіювати» / «Надіслати»).
    /// </summary>
    internal static (Bitmap Bitmap, int Modules)? TryQrBitmap(string text, int minSidePx)
    {
        foreach (var level in new[] { QRCodeGenerator.ECCLevel.M, QRCodeGenerator.ECCLevel.L })
            try { return QrBitmap(text, minSidePx, level); }
            catch (QRCoder.Exceptions.DataTooLongException) { }
        return null;
    }

    internal static (Bitmap Bitmap, int Modules) QrBitmap(string text, int minSidePx, QRCodeGenerator.ECCLevel level = QRCodeGenerator.ECCLevel.M)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, level);
        var modules = data.ModuleMatrix.Count; // with the quiet zone (4 modules a side)
        var perModule = Math.Max(4, (int)Math.Ceiling(minSidePx / (double)modules));
        var png = new PngByteQRCode(data).GetGraphic(perModule, [0, 0, 0, 0xFF], [0xFF, 0xFF, 0xFF, 0xFF], drawQuietZones: true);
        return (new Bitmap(new MemoryStream(png)), modules);
    }

    private Action? _wholeQr;

    /// <summary>Tests: a tap on the QR of the open «Поділитись».</summary>
    internal void ShowWholeQrForTests(Control plate) => _wholeQr?.Invoke();

    /// <summary>Tests: the QR is on the whole screen now.</summary>
    internal bool WholeQrForTests { get; private set; }

    private void ShowWholeQr(Bitmap bitmap, string name, Action back)
    {
        var image = new Image { Source = bitmap, Stretch = Stretch.Uniform, Margin = new Thickness(16) };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
        var title = new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#1E1C19")),
            HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 24, 16, 0) };
        var root = new DockPanel { Background = Brushes.White };
        DockPanel.SetDock(title, Dock.Top);
        root.Children.AddRange([title, image]);
        PhonePage? page = null;
        // 0.4.6: closing it (a tap, «Назад», Esc) goes back to «Поділитись», not to the mix.
        page = new PhonePage { Content = root, Title = () => "", NoBar = true, NoNav = true, Closed = () => { WholeQrForTests = false; back(); } };
        root.PointerReleased += (_, _) => { if (page is not null) Shell.Close(page); };
        Shell.CloseModal();
        WholeQrForTests = true;
        Shell.Push(page);
    }

    internal void ShowShare(string id)
    {
        if (MixesOrThrow.Find(id) is not { } mix || ShareOf(mix) is not { } share) { Shell.ShowToast(T.Get("mix.shareEmpty")); return; }
        var link = MixLink.Encode(share);
        // 0.4.7: a rule too long for any reader (very many words) is not shared as something else — said so.
        if (!MixLink.Fits(link) || !MixLink.RuleFits(share.Rule)) { Shell.ShowToast(T.Get("sh.ruleTooLong")); return; }
        var qrText = QrText(link);
        var scale = TopLevel.GetTopLevel(Shell)?.RenderScaling ?? 1;
        var qr = TryQrBitmap(qrText, (int)Math.Ceiling(400 * Math.Max(1, scale)));
        Bitmap? bitmap = qr?.Bitmap;
        var modules = qr?.Modules ?? 1;
        LastShareForTests = (link, qrText, qr is null ? 0 : modules);
        var image = new Image { Name = "ShareQr", Source = bitmap, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None); // crisp modules
        Avalonia.Automation.AutomationProperties.SetName(image, T.Get("sh.qrName", ("name", share.Name)));
        var room = Math.Max(232, (Shell.Bounds.Width > 0 ? Math.Min(Shell.Bounds.Width, 600) : 412) - 64);
        var side = Math.Min(room, Math.Max(Math.Max(232, 400 / Math.Max(1, scale)), modules * 6)); // ≥ 400 physical px where it fits
        var win = _app.Host.WindowLayout;
        if (win) side = 200;                                                               // 0.4.6: the dialog of 560, QR on the left
        var plate = new Border { Name = "SharePlate", Background = Brushes.White, CornerRadius = new CornerRadius(12), Width = side, Height = side, HorizontalAlignment = HorizontalAlignment.Center, Child = image, ClipToBounds = true,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
        // A tap: the QR on the whole screen, on white (a dense code reads from a phone's camera then).
        void Whole() { if (bitmap is not null) ShowWholeQr(bitmap, share.Name, () => ShowShare(id)); }
        if (qr is not null) { plate.PointerReleased += (_, _) => Whole(); _wholeQr = Whole; }
        else
        {
            // 0.4.6: a rule with very many words does not fit a QR — said so; the link still goes as a line.
            plate.IsVisible = false;
            _wholeQr = null;
        }
        var dense = qr is not null && side / modules < 2;
        var help = MixUi.Muted(T.Get(qr is null ? "sh.tooLong" : dense ? "sh.dense" : win ? "sh.qrHelpWin" : "sh.qrHelp"));
        help.TextAlignment = TextAlignment.Center;
        help.MaxWidth = side;
        help.HorizontalAlignment = HorizontalAlignment.Center;
        // The link's field with «Копіювати» inside it (copies exactly the link).
        var linkBox = new TextBox { Name = "ShareLink", Text = link, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxLines = win ? 3 : 2, FontSize = 12, MinHeight = 48,
            FontFamily = new FontFamily("Cascadia Mono, JetBrains Mono, monospace") };
        var copyText = new TextBlock { Text = T.Get("sh.copy"), FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        copyText[!TextBlock.ForegroundProperty] = copyText.GetResourceObservable("Accent").ToBinding();
        var copyIcon = new ContentControl { Content = MixUi.Icon("Icon.copy", 16, "Accent") };
        var copy = new Button { Name = "ShareCopy", MinHeight = 36, Padding = new Thickness(10, 0), Margin = new Thickness(6), VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { copyIcon, copyText } } };
        copy[!Button.BackgroundProperty] = copy.GetResourceObservable("Surface").ToBinding();
        Avalonia.Automation.AutomationProperties.SetName(copy, T.Get("sh.copyName"));
        linkBox.InnerRightContent = copy;
        copy.Click += async (_, _) =>
        {
            try { await WriteClipboardAsync(link); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"The link not copied ({ex.GetType().Name})."); return; }
            copyText.Text = T.Get("sh.copied");
            copyIcon.Content = MixUi.Icon("Icon.check", 16, "Accent");
            Avalonia.Threading.DispatcherTimer.RunOnce(() => { copyText.Text = T.Get("sh.copy"); copyIcon.Content = MixUi.Icon("Icon.copy", 16, "Accent"); }, TimeSpan.FromSeconds(2));
        };
        var texts = new StackPanel { Spacing = 10, Children = { new TextBlock { Text = T.Get("sh.string"), FontWeight = FontWeight.SemiBold }, linkBox } };
        if (share.Rule is not null) texts.Children.Add(MixUi.Hint("ShareRule", T.Get("sh.rule"), default));
        else if (mix.Auto) texts.Children.Add(MixUi.Hint("ShareSnapshot", T.Get("sh.snapshot"), default));
        texts.Children.Add(MixUi.Hint("ShareNote", T.Get("sh.note"), default));
        if (win) texts.Children.Add(MixUi.Hint("ShareTg", T.Get("sh.tgNote"), default));
        Control content;
        if (win)
        {
            var left = new StackPanel { Spacing = 8, Width = 200, VerticalAlignment = VerticalAlignment.Top, Children = { plate, help } };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*"), ColumnSpacing = 20 };
            Grid.SetColumn(texts, 1);
            grid.Children.AddRange([left, texts]);
            content = grid;
        }
        else content = new StackPanel { Spacing = 10, Children = { plate, help, texts } };
        Control footer;
        if (_app.Host.ShareText is { } shareText)
        {
            var send = new Button { Name = "ShareSend", Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 48,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { MixUi.Icon("Icon.share2", 16, "OnAccent"), new TextBlock { Text = T.Get("sh.send"), VerticalAlignment = VerticalAlignment.Center } } } };
            send.Click += (_, _) => shareText(SendText(share.Name, link));
            footer = send;
        }
        else
        {
            var close = new Button { Name = "ShareClose", Content = T.Get("sh.close"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 44, IsDefault = true };
            close.Click += (_, _) => Shell.CloseModal();
            footer = close;
        }
        var channelCount = share.Channels.Concat(share.Rule?.Channels ?? []).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var sub = share.Rule is not null ? T.Get("imp.subRule", ("channels", T.Plural("bk.nCh", channelCount)))
            : T.Get("sh.sub", ("pics", T.Plural("mix.count", share.Pictures.Count)), ("channels", T.Plural("sh.nCh", channelCount)));
        var sheet = Sheet("ShareSheet", T.Get("sh.title", ("name", share.Name)), content, footer, sub: sub);
        if (win) sheet.MaxWidth = 560;
        Shell.ShowModal(sheet, Shell.CloseModal);
    }

    /// <summary>«Надіслати»: the mix's name, the link on a line of its own (nothing else on it), how to import it under it.</summary>
    internal static string SendText(string name, string link) => T.Get("sh.sendText", ("name", name), ("link", link));

    /// <summary>Tests: the clipboard's writes; null — the system's.</summary>
    internal Action<string>? ClipboardWriteForTests { get; set; }

    private async Task WriteClipboardAsync(string text)
    {
        if (ClipboardWriteForTests is { } fake) { fake(text); return; }
        if (TopLevel.GetTopLevel(Shell)?.Clipboard is { } cb) await cb.SetTextAsync(text);
    }
}

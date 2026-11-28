using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Twp.App.Controls;

namespace Twp.App.UiTests;

/// <summary>
/// "Traps": deliberately broken markup for every check, so a check that silently stops catching its class of
/// mistakes turns these tests red.
/// </summary>
public class TrapTests
{
    /// <summary>Runs on the UI thread (every test body is wrapped in <see cref="HeadlessApp.OnUi"/>).</summary>
    private static List<string> Check(Control content, Func<Window, IEnumerable<string>> check, double width = 400, double height = 300)
    {
        var w = new Window { Width = width, Height = height, Content = content };
        w.Show();
        Ui.Pump();
        var issues = check(w).ToList();
        w.Close();
        return issues;
    }

    private static Geometry Icon() => Geometry.Parse("M9,18 l6-6-6-6");

    [Fact]
    public void CutTextIsCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            var narrow = new Button { Width = 60, Content = new TextBlock { Text = "A rather long button label" } };
            Assert.NotEmpty(Check(new StackPanel { Children = { narrow } }, LayoutChecks.CutText));
            var ellipsis = new TextBlock { Width = 60, Text = "A rather long label", TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
            Assert.NotEmpty(Check(new StackPanel { Children = { ellipsis } }, LayoutChecks.CutText));
            var allowed = new TextBlock { Width = 60, Text = "A rather long label", TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { LayoutChecks.MayTrim } };
            Assert.Empty(Check(new StackPanel { Children = { allowed } }, LayoutChecks.CutText));
        });
    }

    [Fact]
    public void OutsideTheWindowIsCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            var off = new Border { Width = 100, Height = 20, Margin = new Thickness(350, 0, 0, 0), Background = Brushes.Red, HorizontalAlignment = HorizontalAlignment.Left };
            Assert.NotEmpty(Check(new Canvas { Children = { off } }, LayoutChecks.OutsideWindow));
        });
    }

    [Fact]
    public void OverlapIsCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            var a = new Button { Content = "A", Width = 100, Height = 40 };
            var b = new Button { Content = "B", Width = 100, Height = 40, Margin = new Thickness(50, -20, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            Assert.NotEmpty(Check(new StackPanel { Children = { a, b } }, LayoutChecks.OverlappingControls));
        });
    }

    [Fact] // stage 2: "on-top" exempts only a deliberate overlay over its sibling, not over anything else
    public void OnTopOverAnotherContainerIsStillCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            var a = new Button { Content = "A", Width = 100, Height = 40 };
            var b = new Button { Content = "B", Width = 100, Height = 40, Classes = { LayoutChecks.OnTop } };
            var siblings = new Grid { Children = { a, b } };
            Assert.Empty(Check(siblings, LayoutChecks.OverlappingControls));
            var c = new Button { Content = "C", Width = 100, Height = 40 };
            var d = new Button { Content = "D", Width = 100, Height = 40, Classes = { LayoutChecks.OnTop } };
            var apart = new Grid { Children = { new StackPanel { Children = { c } }, new StackPanel { Children = { d } } } };
            Assert.NotEmpty(Check(apart, LayoutChecks.OverlappingControls));
        });
    }

    [Fact] // stage 2: a sideways scroller may hold content beyond the sides, never above or below the window
    public void TallContentInASidewaysScrollerIsStillCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            var wide = new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                Content = new Border { Width = 900, Height = 40, Background = Brushes.Gray },
            };
            Assert.Empty(Check(new StackPanel { Children = { wide } }, LayoutChecks.OutsideWindow));
            var tall = new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                Content = new Border { Width = 900, Height = 600, Background = Brushes.Gray },
            };
            Assert.NotEmpty(Check(new StackPanel { Children = { tall } }, LayoutChecks.OutsideWindow));
        });
    }

    [Fact]
    public void IconOffCentreIsCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            var b = new Button
            {
                Width = 44, Height = 44, HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top,
                Content = new LineIcon { Data = Icon(), Size = 16 },
            };
            Assert.NotEmpty(Check(new StackPanel { Children = { b } }, LayoutChecks.IconsOffCentre));
            var good = new Button
            {
                Width = 44, Height = 44, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new LineIcon { Data = Icon(), Size = 16 },
            };
            Assert.Empty(Check(new StackPanel { Children = { good } }, LayoutChecks.IconsOffCentre));
        });
    }

    [Fact]
    public void RadioOffItsLabelIsCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            // The app style keeps the label on the circle's line; a tall radio with the label at the bottom breaks it.
            var r = new RadioButton { Content = "Option", MinHeight = 60, VerticalContentAlignment = VerticalAlignment.Bottom, Padding = new Thickness(8, 0, 0, 0) };
            Assert.NotEmpty(Check(new StackPanel { Children = { r } }, LayoutChecks.RadiosOffCentre));
        });
    }

    [Fact]
    public void SwitchOffItsRowIsCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            var row = new Grid { Height = 80, Children = { new ToggleSwitch { VerticalAlignment = VerticalAlignment.Top, OnContent = "", OffContent = "" } } };
            Assert.NotEmpty(Check(new StackPanel { Children = { row } }, LayoutChecks.SwitchesOffCentre));
        });
    }

    [Fact]
    public void NumberOffCentreIsCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            var n = new NumericUpDown { Value = 100, Height = 60, VerticalContentAlignment = VerticalAlignment.Top, Width = 140 };
            Assert.NotEmpty(Check(new StackPanel { Children = { n } }, LayoutChecks.NumbersOffCentre));
        });
    }

    [Fact]
    public void UnevenSegmentsAreCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            static StackPanel Segs(params string[] classes)
            {
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var t in new[] { "15 min", "1 hour", "Every day" })
                {
                    var b = new RadioButton { Content = t, Classes = { "seg" }, GroupName = "g" };
                    foreach (var c in classes) b.Classes.Add(c);
                    panel.Children.Add(b);
                }
                return panel;
            }
            Assert.NotEmpty(Check(Segs(), LayoutChecks.UnevenSegments));
            Assert.Empty(Check(Segs(LayoutChecks.SizedByText), LayoutChecks.UnevenSegments)); // sized by text on purpose
        });
    }

    [Fact] // I8д: controls under a modal card are not compared, the ones inside it still are
    public void OverlapInsideAModalIsCaughtUnderItIsNot()
    {
        HeadlessApp.OnUi(() =>
        {
            var under = new Button { Content = "Under", Width = 200, Height = 40, HorizontalAlignment = HorizontalAlignment.Left };
            var a = new Button { Content = "A", Width = 100, Height = 40, HorizontalAlignment = HorizontalAlignment.Left };
            var modal = new Border { Classes = { LayoutChecks.Modal }, Child = new StackPanel { Children = { a } } };
            Assert.Empty(Check(new Grid { Children = { under, modal } }, LayoutChecks.OverlappingControls));
            var b = new Button { Content = "B", Width = 100, Height = 40, Margin = new Thickness(50, -20, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            var modal2 = new Border { Classes = { LayoutChecks.Modal }, Child = new StackPanel { Children = { new Button { Content = "A", Width = 100, Height = 40, HorizontalAlignment = HorizontalAlignment.Left }, b } } };
            Assert.NotEmpty(Check(new Grid { Children = { new Button { Content = "Under", Width = 200, Height = 40 }, modal2 } }, LayoutChecks.OverlappingControls));
        });
    }

    [Fact] // I8в, Д1
    public void DropDownTextOffCentreIsCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            // The app's style: closed and open lists pass.
            var good = new ComboBox { Width = 200, ItemsSource = new[] { "Fill", "Fit" }, SelectedIndex = 0 };
            var w = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { good } } };
            w.Show(); Ui.Pump();
            good.IsDropDownOpen = true; Ui.Pump();
            Assert.Empty(LayoutChecks.ComboTextOffCentre(w));
            w.Close();
            // Fluent's padding (11,5,11,7) in a 40 px item with the text at the top: the item of the open list.
            var bad = new ComboBox { Width = 200, SelectedIndex = 0 };
            bad.Items.Add(new ComboBoxItem { Content = "Fill", MinHeight = 40, Padding = new Thickness(11, 5, 11, 7), VerticalContentAlignment = VerticalAlignment.Top });
            w = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { bad } } };
            w.Show(); Ui.Pump();
            bad.IsDropDownOpen = true; Ui.Pump();
            Assert.NotEmpty(LayoutChecks.ComboTextOffCentre(w));
            w.Close();
            // A closed box with its text at the top.
            var closed = new ComboBox { Width = 200, Height = 60, VerticalContentAlignment = VerticalAlignment.Top, ItemsSource = new[] { "Fill" }, SelectedIndex = 0 };
            Assert.NotEmpty(Check(new StackPanel { Children = { closed } }, LayoutChecks.ComboTextOffCentre));
        });
    }

    [Fact] // I8в, Д2
    public void SquareNumberCornersAndACutRingAreCaught()
    {
        HeadlessApp.OnUi(() =>
        {
            static Border Ring(NumericUpDown n) => new() { Classes = { "numframe" }, Child = n, HorizontalAlignment = HorizontalAlignment.Left };
            // The app's style passes, and the check really sees the spinner button at the right edge.
            var ok = new NumericUpDown { Width = 120, MinHeight = 44, Value = 5 };
            var win = new Window { Width = 400, Height = 300, Content = new StackPanel { Margin = new Thickness(8), Children = { Ring(ok) } } };
            win.Show(); Ui.Pump();
            Assert.Empty(LayoutChecks.NumberFramesWrong(win));
            Assert.Equal(new CornerRadius(0, 7, 7, 0), ok.GetVisualDescendants().OfType<RepeatButton>().Single(b => b.Name == "PART_DecreaseButton").CornerRadius);
            win.Close();
            // Fluent's corners (3–4 px) under the round ring.
            Assert.NotEmpty(Check(new StackPanel { Margin = new Thickness(8), Children = { Ring(new NumericUpDown { Width = 120, MinHeight = 44, Value = 5, CornerRadius = new CornerRadius(3) }) } },
                LayoutChecks.NumberFramesWrong));
            // The ring (Margin −2) cut by a clipping parent of the box's own size.
            var clip = new Border { ClipToBounds = true, Width = 120, Height = 44, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8),
                Child = Ring(new NumericUpDown { Width = 120, MinHeight = 44, Value = 5 }) };
            Assert.Contains(Check(new StackPanel { Children = { clip } }, LayoutChecks.NumberFramesWrong), i => i.StartsWith("number ring cut"));
        });
    }
}

public class TrapTests2
{
    [Fact]
    public void ButtonTextOffCentreIsCaught() => HeadlessApp.OnUi(() =>
    {
        var b = new Button { Height = 60, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Top, Content = new TextBlock { Text = "Save" } };
        var w = new Window { Width = 300, Height = 200, Content = new StackPanel { Children = { b } } };
        w.Show(); Ui.Pump();
        Assert.NotEmpty(LayoutChecks.ButtonTextOffCentre(w));
        w.Close();
    });
}

/// <summary>I1.6: "What to show" is never taller than 90 % of the working area at 100/125/150 % (regression of the I5 fix).</summary>
public class FitToScreenTests
{
    [Theory]
    [InlineData(1920, 1040, 1.0)]   // 1080p, taskbar 40 px
    [InlineData(1920, 1032, 1.25)]  // the owner's laptop
    [InlineData(1920, 1032, 1.5)]
    [InlineData(1366, 728, 1.0)]
    [InlineData(1280, 600, 1.5)]    // tiny: below the minimum height
    public void FitsTheWorkingArea(int areaW, int areaH, double scale)
    {
        var area = new Avalonia.PixelRect(0, 48, areaW, areaH); // taskbar on top
        var (h, minH, pos) = Twp.App.Views.SettingsWindow.Fit(area, scale, 480, 820, 520);
        Assert.True(h <= areaH / scale * 0.9 + 0.01);
        Assert.True(minH <= h);
        Assert.True(pos.Y >= area.Y);
        Assert.True(pos.Y + h * scale <= area.Bottom + 1);
        Assert.True(pos.X >= area.X && pos.X + 480 * scale <= area.Right + 1);
    }
}

public class TrapTests3
{
    private static List<string> Run(Control content, Func<Window, IEnumerable<string>> check)
    {
        var w = new Window { Width = 400, Height = 300, Content = content };
        w.Show(); Ui.Pump();
        var r = check(w).ToList();
        w.Close();
        return r;
    }

    [Fact]
    public void TextTallerThanItsBoxIsCaught() => HeadlessApp.OnUi(() =>
    {
        var tb = new TextBlock { Text = "A long text that wraps into several lines in a narrow box", Width = 80, Height = 20, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        Assert.NotEmpty(Run(new StackPanel { Children = { tb } }, LayoutChecks.CutText));
    });

    [Fact]
    public void OutsideItsContainerIsCaught() => HeadlessApp.OnUi(() =>
    {
        var card = new Border { Width = 100, Height = 60, ClipToBounds = true, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Child = new Button { Width = 200, Content = "Wide", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left } };
        Assert.NotEmpty(Run(new StackPanel { Children = { card } }, LayoutChecks.OutsideContainer));
    });

    [Fact]
    public void MarginIsNotTakenForCutText() => HeadlessApp.OnUi(() =>
    {
        var tb = new TextBlock { Text = "OK", Margin = new Avalonia.Thickness(20, 0, 20, 0), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, TextWrapping = Avalonia.Media.TextWrapping.NoWrap };
        Assert.Empty(Run(new StackPanel { Children = { tb } }, LayoutChecks.CutText));
    });
}

public class TrapTests4
{
    [Fact]
    public void ScrollerInsideACardIsNotCut() => HeadlessApp.OnUi(() =>
    {
        var list = new StackPanel();
        for (var i = 0; i < 20; i++) list.Children.Add(new Button { Content = $"Item {i}" });
        var card = new Border { ClipToBounds = true, Height = 150, Child = new ScrollViewer { Content = list } };
        var w = new Window { Width = 300, Height = 300, Content = card };
        w.Show(); Ui.Pump();
        Assert.Empty(LayoutChecks.OutsideContainer(w));
        w.Close();
    });

    [Fact]
    public void TextCutByMaxLinesIsCaught() => HeadlessApp.OnUi(() =>
    {
        var tb = new TextBlock { Text = "A long text that needs several lines in this narrow box to be read in full", Width = 80, MaxLines = 1, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var w = new Window { Width = 300, Height = 300, Content = new StackPanel { Children = { tb } } };
        w.Show(); Ui.Pump();
        Assert.NotEmpty(LayoutChecks.CutText(w));
        w.Close();
    });
}

/// <summary>
/// Runs alone: it decodes a 6000×3990 PNG (~96 MB at once, PNG cannot be decoded scaled) and uses the static
/// <see cref="NextPreview.OnDecode"/> hook; next to the parallel render tests the allocation could fail under load.
/// </summary>
[CollectionDefinition("Preview", DisableParallelization = true)]
public sealed class PreviewCollection;

/// <summary>I2: the preview of the next wallpaper.</summary>
[Collection("Preview")]
public class NextPreviewTests
{
    [Fact]
    public void PreviewsAreMadeOffTheCallingThread()
    {
        using var release = new ManualResetEventSlim(false);
        Task<Avalonia.Media.Imaging.Bitmap?>? task = null;
        var returnedBeforeDecoding = false;
        try
        {
            // The decoding waits until released: if it ran on the calling (UI) thread, MakeAsync could not return.
            NextPreview.OnDecode = () => release.Wait(TimeSpan.FromSeconds(10));
            HeadlessApp.OnUi(() =>
            {
                task = NextPreview.MakeAsync(Path.Combine(Path.GetTempPath(), "laterna-none.png"));
                returnedBeforeDecoding = !task.IsCompleted;
            });
            release.Set();
            Assert.True(returnedBeforeDecoding);                // the UI thread was not held by the decoding
        }
        finally { NextPreview.OnDecode = null; }
    }

    [Fact]
    public void AHugePngBecomesASmallPreview()
    {
        var file = Path.Combine(Path.GetTempPath(), $"laterna-big-{Guid.NewGuid():N}.png");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                using (var big = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(6000, 3990), new Avalonia.Vector(96, 96),
                           Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul))
                {
#pragma warning disable CS0618 // Bitmap.Save(string): fine for a test image
                    big.Save(file);
#pragma warning restore CS0618
                }
                // Decoded on the session's thread: in headless tests the image platform is only reachable there.
                using var bmp = NextPreview.Decode(file);
                Assert.True(bmp is not null, NextPreview.LastFailure);
                Assert.True(bmp!.PixelSize.Width <= NextPreview.MaxWidth, $"{bmp.PixelSize.Width} px");
            });
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void CaptionIsTheFirstLineOrThePost()
    {
        HeadlessApp.OnUi(() =>
        {
            Localization.Apply(Twp.Core.Settings.UiLanguage.En);
            var img = new Twp.Core.ChannelImage("vizualhub", 77, null, DateTimeOffset.UnixEpoch, "Autumn forest\nby someone", "a.png", "image/png", 1, 1, 10, 10, true);
            Assert.Equal("Next: Autumn forest", NextPreview.Caption(img));
            Assert.Equal("Next: @vizualhub, post 77", NextPreview.Caption(img with { Caption = "" }));
            Assert.EndsWith("…", NextPreview.Caption(img with { Caption = new string('x', 80) }));
        });
    }

    [Fact]
    public void WithoutANextImageTheTipIsText() => HeadlessApp.OnUi(() =>
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        var app = Fakes.Controller(dir.FullName);
        var s = new Twp.App.Views.SettingsWindow(app);
        s.Show(); Ui.Pump();
        s.UpdateNextTip();
        Assert.False(s.FindControl<Avalonia.Controls.Panel>("NextTipPic")!.IsVisible);
        Assert.Equal(T.Get("set.nextTipNone"), s.FindControl<TextBlock>("NextTipText")!.Text);
        s.Close();
        app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        dir.Delete(true);
    });
}

public class TrapTests5
{
    [Fact]
    public void NumberCutBySpinnerIsCaught() => HeadlessApp.OnUi(() =>
    {
        var n = new NumericUpDown { Width = 70, Value = 1234, FormatString = "0", MinHeight = 44 };
        var w = new Window { Width = 300, Height = 200, Content = new StackPanel { Children = { n } } };
        w.Show(); Ui.Pump();
        Assert.Contains(LayoutChecks.NumbersOffCentre(w), i => i.StartsWith("number cut"));
        w.Close();
    });
}

[Collection("Preview")]
public class PreviewGuardTests
{
    /// <summary>A tiny PNG whose header claims 20000×20000: no decode at all (it would claim 1.6 GB).</summary>
    [Fact]
    public async Task APngBombGetsNoPreview()
    {
        var file = Path.Combine(Path.GetTempPath(), $"laterna-bomb-{Guid.NewGuid():N}.png");
        try
        {
            var ihdr = new byte[] { 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0x4E, 0x20, 0, 0, 0x4E, 0x20, 8, 6, 0, 0, 0, 0, 0, 0, 0 };
            File.WriteAllBytes(file, [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, .. ihdr]);
            HeadlessApp.OnUi(() => Assert.Null(NextPreview.Decode(file)));
        }
        finally { File.Delete(file); }
        await Task.CompletedTask;
    }

    [Fact]
    public async Task ABrokenFileGetsNoPreviewAndNoError()
    {
        var file = Path.Combine(Path.GetTempPath(), $"laterna-broken-{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllBytes(file, [1, 2, 3, 4]);
            HeadlessApp.OnUi(() => Assert.Null(NextPreview.Decode(file)));
            await Task.CompletedTask;
        }
        finally { File.Delete(file); }
    }
}

[Collection("Preview")]
public class PreviewOwnershipTests
{
    private static T Wait<T>(Task<T> t)
    {
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!t.IsCompleted && DateTime.UtcNow < until) Thread.Sleep(10);
        Assert.True(t.IsCompleted);
        return t.Result;
    }

    /// <summary>A forgotten preview is disposed by NextPreview; asking for the same key again gives a fresh, usable bitmap.</summary>
    [Fact]
    public void AForgottenPreviewIsNeverHandedOutAgain()
    {
        var file = Path.Combine(Path.GetTempPath(), $"laterna-small-{Guid.NewGuid():N}.png");
        try
        {
            // Inside the headless session: decoding and bitmap members need its platform (the app has one globally).
            HeadlessApp.OnUi(() =>
            {
                using (var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(800, 500), new Avalonia.Vector(96, 96),
                           Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul))
                {
#pragma warning disable CS0618
                    bmp.Save(file);
#pragma warning restore CS0618
                }
                var p = new NextPreview();
                NextPreview.Maker = f => Task.FromResult(NextPreview.Decode(f)); // on the session's thread (headless)
                var first = Wait(p.For("a", file));
                p.Forget();                                        // e.g. "no next image" for a moment
                var again = Wait(p.For("a", file));
                Assert.NotSame(first, again);
                Assert.True(again!.Size.Width > 0);                // usable, not disposed
                var third = Wait(p.For("b", file));                // a new key disposes "a"
                Assert.True(third!.Size.Width > 0);
            });
        }
        finally { NextPreview.Maker = NextPreview.MakeAsync; File.Delete(file); }
    }
}

/// <summary>I2.4: the "Next" tooltip with the preview of the predicted file.</summary>
[Collection("Preview")]
public class NextTipTests
{
    [Fact]
    public async Task TheTooltipShowsThePreviewOfTheGivenNextImage()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        var file = Path.Combine(dir.FullName, "next.png");
        Twp.App.Views.SettingsWindow? s = null;
        AppController? app = null;
        Task? shown = null;
        HeadlessApp.OnUi(() =>
        {
            using (var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(2624, 1636), new Avalonia.Vector(96, 96),
                       Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul))
            {
#pragma warning disable CS0618
                bmp.Save(file);
#pragma warning restore CS0618
            }
            Localization.Apply(Twp.Core.Settings.UiLanguage.Uk);
            app = Fakes.Controller(Path.Combine(dir.FullName, "data"));
            s = new Twp.App.Views.SettingsWindow(app);
            s.Show(); Ui.Pump();
            var img = new Twp.Core.ChannelImage("vizualhub", 1184, null, DateTimeOffset.UnixEpoch, "Осінній ліс", "a.png", "image/png", 1, 1, 2624, 1636, true);
            NextPreview.Maker = f => Task.FromResult(NextPreview.Decode(f)); // on the session's thread (headless)
            shown = s.ShowNextTip(img, file);
            // The preview is decoded off the UI thread; its continuation runs on the UI thread: pump until it is there.
            var until = DateTime.UtcNow.AddSeconds(20);
            while (!shown.IsCompleted && DateTime.UtcNow < until) { Ui.Pump(); Thread.Sleep(20); }
            Assert.True(shown.IsCompleted, "the preview did not arrive");
            var w = s;
            Ui.Pump();
            Assert.True(w.FindControl<Avalonia.Controls.Panel>("NextTipPic")!.IsVisible);
            var src = w.FindControl<Avalonia.Controls.Image>("NextTipImage")!.Source as Avalonia.Media.Imaging.Bitmap;
            Assert.NotNull(src);
            Assert.True(src!.PixelSize.Width <= NextPreview.MaxWidth);
            Assert.Equal("Далі: Осінній ліс", w.FindControl<TextBlock>("NextTipText")!.Text);
            // The card itself is not rendered here: drawn outside its window, its text comes out garbled in headless
            // mode. Its markup is reviewed by the designer; the real tooltip is in the manual final run.
            w.Close();
            app!.DisposeAsync().AsTask().GetAwaiter().GetResult();
        });
        NextPreview.Maker = NextPreview.MakeAsync;
        dir.Delete(true);
        await Task.CompletedTask;
    }
}

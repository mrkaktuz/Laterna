using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Twp.App.Controls;
using Twp.App.Views;

namespace Twp.App.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });

    /// <summary>One headless session per test process (Avalonia allows only one); shared by all UI test classes.</summary>
    public static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    public static void OnUi(Action action) =>
        Session.Dispatch(action, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
}

/// <summary>
/// Opens real windows with the app's styles on a headless platform (Linux CI): catches XAML / style / animation
/// errors that otherwise only show up when the app starts on Windows.
/// </summary>
public class UiSmokeTests
{
    [Fact]
    public void SpinnerAnimates()
    {
        HeadlessApp.OnUi(() =>
        {
            var icon = new LineIcon { Classes = { "spin" }, Data = (Geometry)Application.Current!.FindResource("Icon.loader")! };
            var window = new Window { Content = icon };
            // The regression this guards against: the spin animation threw at start ("No animator registered…").
            // Whether the angle has visibly moved depends on the session-wide headless animation clock (shared with
            // the other UI tests), so only the start of the animation is asserted, not its progress.
            var ex = Record.Exception(() =>
            {
                window.Show();
                for (var i = 0; i < 10; i++)
                {
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                }
                Dispatcher.UIThread.RunJobs();
            });
            Assert.Null(ex);
            Assert.Contains("spin", icon.Classes);
            window.Close();
        });
    }

    [Fact]
    public void SignOutWindowOpens()
    {
        HeadlessApp.OnUi(() =>
        {
            var w = new SignOutWindow(null!);
            w.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(5);
            Dispatcher.UIThread.RunJobs();
            w.Close();
        });
    }
}

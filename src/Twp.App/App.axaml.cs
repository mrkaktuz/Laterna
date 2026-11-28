using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Twp.Core;

namespace Twp.App;

public partial class App : Application
{
    private AppController? _controller;

    /// <summary>The phone's controller (the Android head's test-APK self-checks reach the pages through it).</summary>
    internal static AppController? PhoneController { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // Number boxes: mark their inner text box, so the app's TextBox focus / error frames skip it (App.axaml).
        Avalonia.Controls.Primitives.TemplatedControl.TemplateAppliedEvent.AddClassHandler<Avalonia.Controls.NumericUpDown>(
            (n, e) => e.NameScope.Find<Avalonia.Controls.TextBox>("PART_TextBox")?.Classes.Add("in-number"));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _controller = new AppController(AppHost.Current, () => desktop.Shutdown());
            // Session end from the OS: Avalonia does not await handlers. Stop the UI part here and wait (bounded)
            // for the background part on the thread pool, so nothing needs the blocked UI thread.
            desktop.ShutdownRequested += (_, _) =>
            {
                var c = _controller;
                if (c is null) return;
                try
                {
                    c.StopUi();
                    Task.Run(c.DisposeBackgroundAsync).Wait(TimeSpan.FromSeconds(5));
                }
                catch (Exception ex) { AppLog.Warn($"Shutdown cleanup: {ex.GetType().Name}"); }
            };
            // Background threads (network events, timers): at least leave a line in the log.
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                AppLog.Error("Unhandled exception", e.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                BackgroundFailure.Log(e.Exception, DateTimeOffset.UtcNow);
                e.SetObserved();
            };
            // Last line of defence: an unexpected UI exception is logged instead of crashing the tray app.
            Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                AppLog.Error("Unhandled UI exception", e.Exception);
                e.Handled = true;
            };
            _ = StartAsync(_controller);
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime phone)
        {
            // Stage 3: one view with the phone's pages (PhoneUi); the system ends the app, there is no "Quit".
            T.DeviceKey = "app.deviceAndroid";
            _controller = PhoneController = new AppController(AppHost.Current, () => { });
            var ui = new PhoneUi(_controller);
            _controller.Phone = ui;
            phone.MainView = ui.Shell;
            AppDomain.CurrentDomain.UnhandledException += (_, e) => AppLog.Error("Unhandled exception", e.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, e) => { BackgroundFailure.Log(e.Exception, DateTimeOffset.UtcNow); e.SetObserved(); };
            Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) => { AppLog.Error("Unhandled UI exception", e.Exception); e.Handled = true; };
            // Not in a process the system started for a background job only: the pages start with the first activity.
            var controller = _controller;
            if (AppHost.Current.StartWithActivity is { } later)
                later(() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    AppHost.Current.DeviceLog?.Invoke("Pages started");
                    _ = StartAsync(controller);
                }));
            else
                _ = StartAsync(controller);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static async Task StartAsync(AppController controller)
    {
        try { await controller.StartAsync(); }
        catch (Exception ex) { AppLog.Error("Start failed", ex); }
    }
}

/// <summary>Exceptions of background tasks nobody waited for (the Telegram library's own requests, timers).</summary>
internal static class BackgroundFailure
{
    private static DateTimeOffset _lastClosed = DateTimeOffset.MinValue;
    private static readonly System.Threading.Lock Gate = new();

    /// <summary>
    /// Network failures of abandoned requests are expected (WARN). The library's keep-alive requests that hit the client
    /// it closed while reconnecting are expected too: one short WARN per reconnect (several such requests within a
    /// minute count once), no stack. Anything else is a bug (ERROR with the stack).
    /// </summary>
    public static void Log(AggregateException ex, DateTimeOffset now)
    {
        if (NetworkErrors.IsNetwork(ex) || ex.InnerExceptions.All(x => x is OperationCanceledException))
            AppLog.Warn($"Background request failed after it was abandoned ({ex.InnerException?.GetType().Name}).");
        else if (ex.InnerExceptions.All(x => x is ObjectDisposedException))
        {
            lock (Gate)
            {
                if (now - _lastClosed < TimeSpan.FromMinutes(1) && now >= _lastClosed) return;
                _lastClosed = now;
            }
            AppLog.Warn($"Background request hit the connection closed by a reconnect ({ex.InnerException?.GetType().Name}).");
        }
        else
            AppLog.Error("Unobserved task exception", ex);
    }

    internal static void ResetForTests() { lock (Gate) _lastClosed = DateTimeOffset.MinValue; }
}


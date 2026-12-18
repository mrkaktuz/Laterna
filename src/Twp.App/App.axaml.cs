using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Twp.Core;

namespace Twp.App;

public partial class App : Application
{
    private AppController? _controller;

    /// <summary>Windows 0.4.0: Laterna started again by hand — the window comes up (the sign-in before signing in), as a click on the tray icon.</summary>
    public static void ShowFromSecondStart() => (Current as App)?._controller?.OnTrayClicked();

    /// <summary>Windows 0.4.1: «Next picture» from the desktop's context menu.</summary>
    public static void NextFromDesktopMenu() => (Current as App)?._controller?.NextFromDesktopMenu();

    /// <summary>0.4.4: a <c>laterna://</c> link from outside — the import page (never added by itself).</summary>
    public static void OpenLink(string link) => (Current as App)?._controller?.OpenLink(link);

    /// <summary>
    /// Windows 0.4.0: the system's "Save as" over the app's window for an original; true saved, false failed, null
    /// cancelled. The suggested name and its type (one choice: the original's own format).
    /// </summary>
    public static async Task<bool?> SaveAsAsync(string path, string name, string mime)
    {
        var tcs = new TaskCompletionSource<bool?>();
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                if ((Current as App)?._controller?.Window is not { } window) { tcs.TrySetResult(false); return; }
                var ext = Path.GetExtension(name).TrimStart('.');
                var file = await window.StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
                {
                    Title = T.Get("win.save"),
                    SuggestedFileName = name,
                    DefaultExtension = ext,
                    ShowOverwritePrompt = true,
                    FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType(ext.ToUpperInvariant()) { Patterns = ["*." + ext], MimeTypes = [mime] }],
                });
                if (file is null) { tcs.TrySetResult(null); return; }
                try
                {
                    await using (var target = await file.OpenWriteAsync())
                    await using (var source = File.OpenRead(path))
                        await source.CopyToAsync(target);
                    tcs.TrySetResult(true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    // No half a file left where the person chose (a full disk, a network folder gone).
                    try { await file.DeleteAsync(); } catch (Exception del) when (del is IOException or UnauthorizedAccessException or InvalidOperationException) { }
                    throw;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                AppLog.Warn($"Save as failed ({ex.GetType().Name}).");
                tcs.TrySetResult(false);
            }
        });
        return await tcs.Task;
    }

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
            // Windows 0.4.0: the phone's pages in one window with a rail; the tray stays.
            if (AppHost.Current.WindowLayout)
            {
                var pages = new PhoneUi(_controller);
                _controller.Phone = pages;
                _controller.Window = new Views.DesktopWindow(_controller, pages);
            }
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
            // One view with the phone's pages (PhoneUi); the system ends the app, there is no "Quit".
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


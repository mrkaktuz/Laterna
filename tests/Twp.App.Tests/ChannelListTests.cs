using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Twp.App.Views;
using Twp.Core;
using Twp.Core.Abstractions;

namespace Twp.App.Tests;

/// <summary>Stage 2 / I3: the channel list in "What to show" — add, check, remove, and what Save does with them.</summary>
public class ChannelListTests
{
    private sealed class Plain : ISecretProtector
    {
        public byte[] Protect(ReadOnlySpan<byte> d) => d.ToArray();
        public byte[] Unprotect(ReadOnlySpan<byte> d) => d.ToArray();
    }

    private sealed class NoWallpaper : IWallpaperSetter
    {
        public bool Supports(WallpaperScreen screen) => true;
        public Task SetAsync(string imagePath, WallpaperScreen screen, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class NoAutoStart : IAutoStart
    {
        public bool IsSupported => true;
        public bool IsEnabled { get; private set; }
        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    /// <summary>Channels known to "Telegram"; everything answers at once (the window awaits on the UI thread).</summary>
    private sealed class FakeTelegram : ITelegramSource
    {
        public readonly Dictionary<string, bool> Known = new(StringComparer.OrdinalIgnoreCase)
            { ["vizualhub"] = false, ["art_daily"] = false, ["closed_art"] = true };
        public readonly Dictionary<string, string> Titles = new(StringComparer.OrdinalIgnoreCase) { ["art_daily"] = "Art Daily" };

        public Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default) =>
            Known.TryGetValue(username, out var prot)
                ? Task.FromResult(new ChannelRef(username, username.GetHashCode(), Titles.GetValueOrDefault(username, username), prot))
                : Task.FromException<ChannelRef>(new ChannelNotFoundException(username));

        public Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default) =>
            Task.FromResult(new HistoryScan([], 0, 0, true));
        public Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default) => Task.FromResult<AccountInfo?>(new(1, "test"));
        public Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default) => throw new NotSupportedException();
        public Task LogOutAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void MarkConnectionStale() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static AppController NewController(string dir)
    {
        var paths = new AppPaths(dir);
        paths.EnsureCreated();
        var host = new AppHost
        {
            Paths = paths, Protector = new Plain(), Wallpaper = new NoWallpaper(), AutoStart = new NoAutoStart(),
            TelegramFor = _ => null, OpenFolder = _ => { },
        };
        return new AppController(host, () => { });
    }

    private static void Pump()
    {
        for (var i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }
    }

    private static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }

    private static void Add(SettingsWindow w, string text)
    {
        w.FindControl<TextBox>("ChannelBox")!.Text = text;
        w.AddChannelAsync().GetAwaiter().GetResult();
        Pump();
    }

    [Fact]
    public void ChannelsAreAddedCheckedRemovedAndSaved()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-ui");
        try
        {
            HeadlessApp.OnUi(() =>
            {
                var app = NewController(dir.FullName);
                app.Engine.SetSource(new FakeTelegram());
                var w = new SettingsWindow(app);
                w.Show();
                Pump();
                Assert.Equal(["vizualhub"], w.ChannelRowsShown.Select(r => r.Name));
                Assert.False(w.ChannelRowsShown[0].Remove.IsEnabled);                     // the last channel cannot go

                // Add: a link works as a name; each new row is checked with Telegram.
                Add(w, "https://t.me/art_daily");
                Add(w, "@nothere_x");
                Assert.Equal(["vizualhub", "art_daily", "nothere_x"], w.ChannelRowsShown.Select(r => r.Name));
                Assert.Equal(["Ok", "Ok", "NotFound"], w.ChannelRowsShown.Select(r => r.State));
                Assert.Equal("Art Daily", w.ChannelRowsShown[1].Title);             // its Telegram title under the name
                Assert.All(w.ChannelRowsShown, r => Assert.True(r.Remove.IsEnabled));
                Assert.Equal("", w.FindControl<TextBox>("ChannelBox")!.Text);

                // A duplicate (any case) is refused under the field and adds nothing.
                Add(w, "ART_DAILY");
                Assert.True(w.FindControl<Grid>("ChannelErrRow")!.IsVisible);
                Assert.Equal(3, w.ChannelRowsShown.Count);

                // Save is blocked by the new broken channel: red stripe on it, the footer error, nothing applied.
                w.FindControl<TextBox>("ChannelBox")!.Text = "";
                Click(w.FindControl<Button>("SaveButton")!);
                Assert.True(w.FindControl<TextBlock>("FooterErr")!.IsVisible);
                Assert.Equal([false, false, true], w.ChannelRowsShown.Select(r => r.Stripe));
                Assert.Same(w.ChannelRowsShown[2].Remove, w.FocusManager?.GetFocusedElement()); // focus on its ×
                Assert.Equal(["vizualhub"], app.Engine.Settings.AllChannels);

                // Removing it clears the footer error; Save keeps the order of the list.
                Click(w.ChannelRowsShown[2].Remove);
                Assert.False(w.FindControl<TextBlock>("FooterErr")!.IsVisible);
                Click(w.FindControl<Button>("SaveButton")!);
                Assert.Equal(["vizualhub", "art_daily"], app.Engine.Settings.AllChannels);
                Assert.Equal("vizualhub", app.Engine.Settings.Channel);                   // the first one, for older versions
                Assert.False(w.IsVisible);                                               // saved and closed

                // Again: remove the first channel; a name left in the field counts as "Add" on Save.
                var w2 = new SettingsWindow(app);
                w2.Show();
                Pump();
                Assert.Equal(["vizualhub", "art_daily"], w2.ChannelRowsShown.Select(r => r.Name));
                Click(w2.ChannelRowsShown[0].Remove);
                Assert.False(w2.ChannelRowsShown[0].Remove.IsEnabled);
                Assert.Equal(T.Get("set.channelLast"), ToolTip.GetTip(w2.ChannelRowsShown[0].Remove));
                w2.FindControl<TextBox>("ChannelBox")!.Text = "closed_art";
                Click(w2.FindControl<Button>("SaveButton")!);
                Assert.Equal(["art_daily", "closed_art"], w2.ChannelRowsShown.Select(r => r.Name));
                Assert.Equal("Protected", w2.ChannelRowsShown[1].State);              // restricts saving: blocked
                Assert.True(w2.FindControl<TextBlock>("FooterErr")!.IsVisible);
                Assert.Equal(["vizualhub", "art_daily"], app.Engine.Settings.AllChannels);
                Click(w2.ChannelRowsShown[1].Remove);
                Click(w2.FindControl<Button>("SaveButton")!);
                Assert.Equal(["art_daily"], app.Engine.Settings.AllChannels);
                Assert.Equal("art_daily", app.Engine.Settings.Channel);
                // The sync posts to the UI thread: keep it running while the controller stops.
                var stop = app.DisposeAsync().AsTask();
                for (var i = 0; i < 500 && !stop.IsCompleted; i++) { Pump(); Thread.Sleep(10); }
                Assert.True(stop.IsCompleted);
            });
        }
        finally { dir.Delete(true); }
    }
}

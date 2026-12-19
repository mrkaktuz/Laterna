namespace Twp.Telegram.Tests;

/// <summary>0.4.8: one request in flight per key (a channel resolved once for the documents asked for at once).</summary>
public class SingleFlightTests
{
    [Fact]
    public async Task ManyAskersMakeOneRequest()
    {
        var flight = new SingleFlight<string, int>(StringComparer.OrdinalIgnoreCase);
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var asks = Enumerable.Range(0, 100).Select(i => flight.RunAsync(i % 2 == 0 ? "pics" : "PICS", () => gate.Task, CancellationToken.None)).ToList();
        gate.SetResult(7);
        Assert.All(await Task.WhenAll(asks), v => Assert.Equal(7, v));
        Assert.Equal(1, flight.Started);
        // done: the next ask is a new request
        Assert.Equal(8, await flight.RunAsync("pics", () => Task.FromResult(8), CancellationToken.None));
        Assert.Equal(2, flight.Started);
    }

    [Fact] // one asker gives up — the request goes on for the others; a failure reaches every asker and is not kept
    public async Task AGivenUpAskerLeavesTheOthersTheirAnswer()
    {
        var flight = new SingleFlight<string, int>();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource();
        var quitter = flight.RunAsync("a", () => gate.Task, cts.Token);
        var stayer = flight.RunAsync("a", () => gate.Task, CancellationToken.None);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => quitter);
        gate.SetResult(3);
        Assert.Equal(3, await stayer);
        var failing = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var f1 = flight.RunAsync("b", () => failing.Task, CancellationToken.None);
        var f2 = flight.RunAsync("b", () => failing.Task, CancellationToken.None);
        failing.SetException(new InvalidOperationException("x"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => f1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f2);
        Assert.Equal(5, await flight.RunAsync("b", () => Task.FromResult(5), CancellationToken.None));
    }
}

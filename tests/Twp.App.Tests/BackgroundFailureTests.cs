using Twp.Core;

namespace Twp.App.Tests;

/// <summary>I8 Ф10: exceptions of background tasks nobody waited for.</summary>
[Collection("AppLog")]
public class BackgroundFailureTests
{
    [Fact]
    public void AClosedClientAfterAReconnectIsOneShortWarnOtherFailuresStayErrors()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-bg");
        try
        {
            AppLog.Init(dir.FullName);
            BackgroundFailure.ResetForTests();
            var t0 = DateTimeOffset.UtcNow;
            ObjectDisposedException Closed() { try { throw new ObjectDisposedException("WTelegram.Client was disposed"); } catch (ObjectDisposedException e) { return e; } }
            BackgroundFailure.Log(new AggregateException(Closed()), t0);
            BackgroundFailure.Log(new AggregateException(Closed()), t0.AddSeconds(1)); // the same reconnect
            InvalidOperationException Bug() { try { throw new InvalidOperationException("bug"); } catch (InvalidOperationException e) { return e; } }
            BackgroundFailure.Log(new AggregateException(Bug()), t0.AddSeconds(2));
            var log = File.ReadAllLines(Path.Combine(dir.FullName, "laterna.log"));
            var closed = log.Where(l => l.Contains("connection closed by a reconnect", StringComparison.Ordinal)).ToList();
            Assert.Single(closed);
            Assert.Contains(" WARN ", closed[0]);
            Assert.DoesNotContain(" at ", closed[0]);                         // no stack
            Assert.Contains(log, l => l.Contains(" ERROR Unobserved task exception", StringComparison.Ordinal));
            BackgroundFailure.Log(new AggregateException(Closed()), t0.AddMinutes(2)); // a later reconnect
            Assert.Equal(2, File.ReadAllLines(Path.Combine(dir.FullName, "laterna.log")).Count(l => l.Contains("connection closed by a reconnect", StringComparison.Ordinal)));
        }
        finally { dir.Delete(true); }
    }
}

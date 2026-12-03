using System.Net.Sockets;
using TL;
using WTelegram;

namespace Twp.Telegram.Tests;

public class ConnectionFailureTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public void ServerAnswersDoNotResetTheConnection()
    {
        Assert.False(ConnectionFailure.Is(new RpcException(400, "USERNAME_NOT_OCCUPIED"), None));
        Assert.False(ConnectionFailure.Is(new RpcException(400, "FILE_REFERENCE_EXPIRED"), None));
        Assert.False(ConnectionFailure.Is(new RpcException(401, "AUTH_KEY_UNREGISTERED"), None));
    }

    [Fact]
    public void NetworkErrorsAndTimeoutsDo()
    {
        Assert.True(ConnectionFailure.Is(new IOException("transport", new SocketException((int)SocketError.TimedOut)), None));
        Assert.True(ConnectionFailure.Is(new TimeoutException(), None));
        Assert.True(ConnectionFailure.Is(new WTException("Connection shut down"), None));
    }

    [Fact]
    public void CallerCancellationIsNotAFailure()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.False(ConnectionFailure.Is(new OperationCanceledException(cts.Token), cts.Token));
        // Cancelled by our own watchdog while the caller did not cancel: connection is stuck.
        Assert.True(ConnectionFailure.Is(new OperationCanceledException(), None));
    }

    [Fact]
    public void OtherErrorsAreNot()
    {
        Assert.False(ConnectionFailure.Is(new InvalidOperationException(), None));
        Assert.False(ConnectionFailure.Is(new IOException("disk full"), None));
    }
}

public class LibraryLogTests
{
    [Theory]
    [InlineData("This account has enabled 2FA. A password is needed. my dog name", "This account has enabled 2FA. A password is needed. [hint hidden]")]
    [InlineData("This account has enabled 2FA. A password is needed.", "This account has enabled 2FA. A password is needed. [hint hidden]")]
    [InlineData("Wrong password!", "Wrong password!")]
    public void PasswordHintNeverReachesTheLog(string input, string expected) =>
        Assert.Equal(expected, WTelegramSource.RedactLibraryMessage(input));
}

public class LibraryLogThrottleTests
{
    [Fact]
    public void SameMessageOncePerWindow()
    {
        var t = new DateTime(2026, 11, 24, 18, 27, 38, DateTimeKind.Utc);
        var msg = $"SocketException HostUnreachable (10065): A socket operation was attempted {Guid.NewGuid()}";
        Assert.False(LibraryLogThrottle.ShouldSkip(msg, t));
        Assert.True(LibraryLogThrottle.ShouldSkip(msg, t.AddSeconds(10)));
        Assert.True(LibraryLogThrottle.ShouldSkip(msg, t.AddMinutes(4)));
        Assert.False(LibraryLogThrottle.ShouldSkip(msg, t.AddMinutes(6)));
        Assert.False(LibraryLogThrottle.ShouldSkip("another " + msg, t.AddSeconds(10)));
    }
}

public class LibraryStackTraceTests
{
    [Fact]
    public void StackFramesAreDropped()
    {
        var msg = "An exception occured in the reactor: System.IO.IOException: Unable to read data\r\n" +
                  "   at WTelegram.Helpers.FullReadAsync(Stream stream)\r\n" +
                  "   at WTelegram.Client.Reactor(Stream stream)\r\n" +
                  "--- End of stack trace from previous location ---\r\n" +
                  "   at System.Runtime.CompilerServices.TaskAwaiter.ThrowForNonSuccess(Task task)";
        var s = WTelegramSource.WithoutStackTrace(msg);
        Assert.Equal("An exception occured in the reactor: System.IO.IOException: Unable to read data [stack: 4 lines]", s);
        Assert.Equal("→ RpcError 420 FLOOD_WAIT_5", WTelegramSource.WithoutStackTrace("→ RpcError 420 FLOOD_WAIT_5"));
        Assert.Equal("x [stack: 1 lines]", WTelegramSource.WithoutStackTrace("x\n   at A.B()"));
        Assert.Equal("Looks like at start at noon we leave", WTelegramSource.WithoutStackTrace("Looks like at start\nat noon we leave"));
        // Order used by the log hook: frames first, then the password hint is cut.
        Assert.Equal("A password is needed. [hint hidden]",
            WTelegramSource.RedactLibraryMessage(WTelegramSource.WithoutStackTrace("A password is needed. h\r\n   at A.B()")));
    }
}

/// <summary>0.3.6 (PRIVACY П10.2): the library's info lines that name the account never reach a dev build's log.</summary>
public class LibraryLogAccountTests
{
    [Theory]
    [InlineData("Connected as User 12345678 Somebody (@someone)", true)]
    [InlineData("Logged-in as user Somebody", true)]
    [InlineData("Connected to DC 2... default_p2p_contacts, revoke_pm_inbox", false)]
    [InlineData("Requested connection to DC -4...", false)]
    public void LinesNamingTheAccountAreLeftOut(string line, bool left) =>
        Assert.Equal(left, WTelegramSource.NamesTheAccount(line));

    [Theory]
    [InlineData(1, "2>Sending something", true, null)]
    [InlineData(2, "Connected to DC 2...", false, null)]
    [InlineData(2, "Connected to DC 2...", true, "mtproto: Connected to DC 2...")]
    [InlineData(2, "Connected as User Somebody", true, null)]
    [InlineData(3, "2>Server salt has changed", true, null)]
    [InlineData(3, "-2>Alt DC disconnected: Connection shut down", false, "mtproto: -2>Alt DC disconnected: Connection shut down")]
    [InlineData(3, "2>A code was sent to s***@example.org", false, "mtproto: 2>a line of level 3 left out (it may name the account).")]
    [InlineData(4, "Logged as user Somebody", false, "mtproto: a line of level 4 left out (it may name the account).")]
    public void TheLevelsOfTheLibrarysLines(int level, string message, bool verbose, string? line) =>
        Assert.Equal(line, WTelegramSource.LibraryLine(level, message, verbose));

    [Fact] // a stack frame with a "User " parameter does not hide the whole error
    public void AStackFrameNamesNobody() =>
        Assert.Contains("broken", WTelegramSource.LibraryLine(4, "2>Reading is broken\n   at WTelegram.Client.Foo(User user, String name)", false));

    [Fact] // a frame of an owner's log (generic arguments, so spaces before the bracket) is a stack frame too
    public void AFrameWithGenericArgumentsIsDropped()
    {
        var line = WTelegramSource.LibraryLine(4, "2>Reading is broken\n   at System.Threading.Tasks.ValueTask`1.ValueTaskSourceAsTask.<>c[[System.Int32, "
            + "System.Private.CoreLib, Version=10.0.0.0, Culture=neutral, PublicKeyToken=7cec85d7bea7798e]].<.cctor>b__4_0(Object state)", false)!;
        Assert.Contains("broken", line);
        Assert.DoesNotContain("ValueTaskSourceAsTask", line);
    }
}

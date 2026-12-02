namespace WTelegram
{
    /// <summary>A stand-in for the library's session (its frame is what tells a broken session).</summary>
    internal static class Session
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static void Save() => throw new System.ObjectDisposedException(null, "Cannot access a closed Stream.");
    }
}

namespace Twp.Telegram.Tests
{

/// <summary>0.3.2 (owner's note 0.3.1-dev п. 36): what tells a client that cannot save its session any more.</summary>
public class R032BrokenClientTests
{
    private static Exception From(Action a) { try { a(); } catch (Exception ex) { return ex; } throw new InvalidOperationException("no throw"); }

    private static void SaveSession() => WTelegram.Session.Save();
    private static void ReadSocket() => throw new ObjectDisposedException("System.Net.Sockets.Socket");
    private static void ResetSessions() => throw new ObjectDisposedException("System.Net.Sockets.Socket");

    [Fact]
    public void ABrokenSessionIsToldFromAClosedSocket()
    {
        Assert.True(WTelegramSource.IsPoison(new System.Text.Json.JsonException("SerializeUnableToSerialize")));
        Assert.True(WTelegramSource.IsPoison(new InvalidOperationException("wrapped", new System.Text.Json.JsonException())));
        Assert.True(WTelegramSource.IsPoison(From(SaveSession)));       // the session's store closed under the client
        Assert.False(WTelegramSource.IsPoison(From(ReadSocket)));       // a closed socket: a network failure, not a broken client
        Assert.False(WTelegramSource.IsPoison(new IOException("net_io_readfailure")));
        Assert.False(WTelegramSource.IsPoison(From(ResetSessions)));    // a socket closed during a reset of the sessions
    }
}
}

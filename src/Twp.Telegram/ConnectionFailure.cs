using Twp.Core;
using WTelegram;

namespace Twp.Telegram;

/// <summary>Decides whether an error means the MTProto connection is unusable and must be reset.</summary>
internal static class ConnectionFailure
{
    public static bool Is(Exception ex, CancellationToken ct) => ex switch
    {
        // Server answered (400 USERNAME_NOT_OCCUPIED, FILE_REFERENCE_EXPIRED, 401, 420...): the connection is fine.
        // RpcException derives from WTException, so it must be checked first.
        TL.RpcException => false,
        TimeoutException => true,
        OperationCanceledException => !ct.IsCancellationRequested, // our timeout, not the caller's cancel
        _ when NetworkErrors.IsNetwork(ex) => true,
        WTException => true, // library-level failure without a server answer (reactor, connection shut down)
        _ => false,
    };
}

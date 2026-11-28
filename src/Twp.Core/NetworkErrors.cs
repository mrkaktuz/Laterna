using System.Net.Sockets;

namespace Twp.Core;

public static class NetworkErrors
{
    /// <summary>
    /// True when the error (or anything it wraps) means "no connection": socket errors, timeouts,
    /// HTTP failures, transport IOExceptions ("Unable to read data from the transport connection").
    /// </summary>
    public static bool IsNetwork(Exception? ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case TelegramConnectionException:
                case SocketException:
                case TimeoutException:
                case System.Net.Http.HttpRequestException:
                    return true;
                case AggregateException agg when agg.InnerExceptions.Any(IsNetwork):
                    return true;
            }
        }
        return false;
    }
}

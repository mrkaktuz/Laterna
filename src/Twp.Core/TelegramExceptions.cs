namespace Twp.Core;

// Library-neutral errors of ITelegramSource, so the UI never depends on the MTProto library.

public sealed class ChannelNotFoundException(string username, Exception? inner = null, bool isGroup = false)
    : Exception($"Channel '@{username}' was not found, is private or is not a channel.", inner)
{
    public string Username { get; } = username;

    /// <summary>Windows 0.4.0: the name is a public group, not a channel (Windows says so; a phone: "not found").</summary>
    public bool IsGroup { get; } = isGroup;
}

public sealed class ImageGoneException(ChannelImage image)
    : Exception($"Image {image.Channel}/{image.MessageId} is no longer available.")
{
    public ChannelImage Image { get; } = image;
}

public sealed class ImageTooLargeException(ChannelImage image)
    : Exception($"Image {image.Channel}/{image.MessageId} is {image.Size} bytes, over the {ChannelImage.MaxDownloadBytes} limit.")
{
    public ChannelImage Image { get; } = image;
}

/// <summary>The connection to Telegram failed (library-neutral: socket errors, timeouts, broken connection).</summary>
public sealed class TelegramConnectionException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>Telegram refused a request (an API error other than auth/flood), e.g. CHANNEL_PRIVATE, 5xx.</summary>
public sealed class TelegramRequestException(int code, string error, Exception? inner = null)
    : Exception($"Telegram error {code} {error}", inner)
{
    public int Code { get; } = code;
    public string Error { get; } = error;
}

/// <summary>The session is no longer valid (logged out elsewhere, terminated from the phone).</summary>
public sealed class NotAuthorizedException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Telegram asked to wait (FLOOD_WAIT) longer than the client waits by itself.</summary>
public sealed class FloodWaitException(int seconds, Exception inner)
    : Exception($"Telegram asks to wait {seconds} s.", inner)
{
    public int Seconds { get; } = seconds;
}

namespace Twp.Core;

/// <summary>
/// The channel or post has content protection ("restrict saving content"). Telegram requires
/// clients to disable downloads for such content: https://core.telegram.org/api/content-protection
/// </summary>
public sealed class ContentProtectedException(string channel)
    : Exception($"Channel '@{channel}' restricts saving content.")
{
    public string Channel { get; } = channel;
}

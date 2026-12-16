using System.Text.RegularExpressions;

namespace Twp.Core;

/// <summary>Telegram channel names as the user types them, and bounds of message ids.</summary>
public static partial class TelegramNames
{
    // Telegram usernames: 4–32 chars of letters, digits and single underscores; starts with a letter, does not end with '_'.
    [GeneratedRegex(@"^[A-Za-z](?:[A-Za-z0-9]|_(?!_)){2,30}[A-Za-z0-9]\z", RegexOptions.CultureInvariant)]
    private static partial Regex Username();

    [GeneratedRegex(@"^(?:https?://)?(?:www\.)?(?:t\.me|telegram\.me|telegram\.dog)/(?:s/)?", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex LinkPrefix();

    /// <summary>Message ids above this are rejected when the index, the ticks or the cache names are read back.</summary>
    public const int MaxMessageId = int.MaxValue - 100;

    /// <summary>A public username by Telegram's rule (4–32 characters).</summary>
    public static bool IsUsername(string? name) => name is not null && Username().IsMatch(name);

    /// <summary>Normalizes "@name", "t.me/name", "https://t.me/name" to "name".</summary>
    public static bool TryParseChannel(string? text, out string channel)
    {
        channel = "";
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = LinkPrefix().Replace(text.Trim(), "");
        if (s.StartsWith('@')) s = s[1..];
        s = s.TrimEnd('/');
        if (!Username().IsMatch(s)) return false;
        channel = s;
        return true;
    }
}

using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Twp.Desktop.Platform;

/// <summary>
/// 0.4.2: a channel's link (https://t.me/&lt;name&gt;) goes straight to Telegram Desktop when it is installed — the
/// <c>tg:</c> protocol is registered — not through the browser first; else the browser, as before.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class TelegramLink
{
    // The path of a channel's link: "/name" or "/name/"; the name by Telegram's own rule (TelegramNames).
    [GeneratedRegex(@"^/([^/]+)/?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ChannelPath();

    /// <summary>What to open for <paramref name="uri"/>: tg://resolve for a channel when Telegram takes tg:, else the uri.</summary>
    internal static Uri Target(Uri uri, bool telegramInstalled)
    {
        if (!telegramInstalled || uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, "t.me", StringComparison.OrdinalIgnoreCase)
            || uri.Query.Length > 0 || ChannelPath().Match(uri.AbsolutePath) is not { Success: true } m
            || !Twp.Core.TelegramNames.IsUsername(m.Groups[1].Value))
            return uri;
        return new Uri($"tg://resolve?domain={m.Groups[1].Value}");
    }

    /// <summary>Telegram Desktop (or another app) took the tg: protocol for this user or the machine.</summary>
    internal static bool TelegramInstalled()
    {
        try
        {
            using (var user = Registry.CurrentUser.OpenSubKey(@"Software\Classes\tg"))
                if (user?.GetValue("URL Protocol") is not null) return true;
            using (var machine = Registry.ClassesRoot.OpenSubKey("tg"))
                if (machine?.GetValue("URL Protocol") is not null) return true;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return false;
    }
}

using Twp.Shared;
using System.Globalization;
using System.Reflection;
using Twp.Core;
using Twp.Core.Settings;
using Twp.Telegram;

namespace Twp.Desktop.Platform;

internal static class ApiKeys
{
    /// <summary>
    /// Telegram options for the given custom keys: custom (Advanced) → TWP_API_ID/TWP_API_HASH → built into the
    /// official build (see <see cref="ApiKeyResolver"/>). Null when there are no valid keys at all.
    /// </summary>
    public static TelegramOptions? For(CustomApiKeys custom, string version)
    {
        var builtIn = BuiltInKeys.Get();
        var keys = ApiKeyResolver.Resolve(custom,
            Environment.GetEnvironmentVariable("TWP_API_ID"), Environment.GetEnvironmentVariable("TWP_API_HASH"),
            builtIn.Id, builtIn.Hash);
        if (keys is null) { AppLog.Info("Telegram API keys: none."); return null; }
        AppLog.Info($"Telegram API keys: {keys.Source}."); // which level only, never the values
        return new TelegramOptions
        {
            ApiId = keys.ApiId,
            ApiHash = keys.ApiHash,
            DeviceModel = AppNames.DeviceWindows,
            AppVersion = version,
            LangCode = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? "uk" : "en",
        };
    }

    /// <summary>Built-in / environment keys only (compatibility for tests).</summary>
    public static TelegramOptions? Load(string version) => For(CustomApiKeys.None, version);
}

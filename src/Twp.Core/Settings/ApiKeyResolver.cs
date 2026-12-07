using System.Globalization;

namespace Twp.Core.Settings;

public enum ApiKeySource { Custom, Environment, BuiltIn }

public sealed record ResolvedApiKeys(int ApiId, string ApiHash, ApiKeySource Source)
{
    /// <summary>Never prints the key values (a careless "{keys}" in a log line must not leak them).</summary>
    public override string ToString() => $"ResolvedApiKeys {{ Source = {Source} }}";
}

/// <summary>
/// Which Telegram API keys to use, in this order:
/// 1) the user's own keys from "Advanced" (if both are valid),
/// 2) TWP_API_ID / TWP_API_HASH environment variables (developers checking a contribution),
/// 3) the keys built into the official release.
/// Invalid values at a level are skipped; null when no level has valid keys.
/// </summary>
public static class ApiKeyResolver
{
    public static ResolvedApiKeys? Resolve(CustomApiKeys custom, string? envId, string? envHash, string? builtInId, string? builtInHash)
    {
        if (!custom.IsEmpty && Parse(custom.ApiId, custom.ApiHash, ApiKeySource.Custom) is { } c) return c;
        if (Parse(envId, envHash, ApiKeySource.Environment) is { } e) return e;
        return Parse(builtInId, builtInHash, ApiKeySource.BuiltIn);
    }

    private static ResolvedApiKeys? Parse(string? id, string? hash, ApiKeySource source)
    {
        id = id?.Trim();
        hash = hash?.Trim();
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(hash)) return null;
        if (SettingsValidator.ValidateApiKeys(new CustomApiKeys(id, hash)).Count > 0) return null;
        return int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? new ResolvedApiKeys(n, hash.ToLowerInvariant(), source) : null;
    }
}

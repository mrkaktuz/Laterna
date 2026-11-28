namespace Twp.Telegram;

public sealed class TelegramOptions
{
    public required int ApiId { get; init; }
    public required string ApiHash { get; init; }
    /// <summary>Shown in Telegram → Settings → Devices, e.g. "Laterna on Windows".</summary>
    public required string DeviceModel { get; init; }
    public required string AppVersion { get; init; }
    public string LangCode { get; init; } = "en";
    /// <summary>Waits for FLOOD_WAIT shorter than this are done automatically by the client; longer ones throw.</summary>
    public int FloodWaitAutoSeconds { get; init; } = 120;
}

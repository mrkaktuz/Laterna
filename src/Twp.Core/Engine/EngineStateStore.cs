using System.Text.Json;
using Twp.Core.Settings;

namespace Twp.Core.Engine;

public sealed class EngineStateFile
{
    public DateTimeOffset? LastChange { get; set; }
    public string? CurrentKey { get; set; }
    public DateTimeOffset? LastSync { get; set; }
    /// <summary>Telegram's FLOOD_WAIT pause, kept over a restart (a phone's process ends between background jobs).</summary>
    public DateTimeOffset? FloodUntil { get; set; }
    /// <summary>The error backoff's next try, kept over a restart for the same reason.</summary>
    public DateTimeOffset? RetryAt { get; set; }
    /// <summary>Stage 4: the pictures shown, oldest first (at most <see cref="WallpaperEngine.HistoryLimit"/>), for "Back".</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantStringArrayConverter))]
    public string[]? History { get; set; }
    /// <summary>Stage 4: the history's position of the picture on screen (−1: before the first).</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantIntConverter))]
    public int HistoryCursor { get; set; }
}

/// <summary>state.json: when the wallpaper last changed and which one is on screen; survives restarts.</summary>
public sealed class EngineStateStore(string path)
{
    public EngineStateFile Load()
    {
        JsonFile.CleanStaleTemps(path);
        try
        {
            var bytes = JsonFile.ReadLimited(path, 64 * 1024, "Engine state");
            if (bytes is not null) return JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.EngineStateFile) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            JsonFile.SetAside(path, "Engine state", ex.GetType().Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Engine state cannot be read ({ex.GetType().Name}).");
        }
        return new EngineStateFile();
    }

    public void Save(EngineStateFile state) =>
        JsonFile.WriteAtomic(path, JsonSerializer.SerializeToUtf8Bytes(state, CoreJsonContext.Default.EngineStateFile));
}

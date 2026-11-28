namespace Twp.Core;

public static class MimeTypes
{
    private static readonly string[] Supported = ["image/png", "image/jpeg", "image/webp", "image/bmp"];

    public static bool IsSupportedImage(string? mimeType) =>
        mimeType is not null && Supported.Contains(mimeType, StringComparer.OrdinalIgnoreCase);

    public static string ToExtension(string? mimeType) => mimeType?.ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/jpeg" => ".jpg",
        "image/webp" => ".webp",
        "image/bmp" => ".bmp",
        _ => ".bin",
    };
}

namespace Twp.Desktop.Platform;

/// <summary>THIRD-PARTY-NOTICES.txt: the file next to Laterna.exe (as in the release zip), else the copy built into the exe.</summary>
internal static class ThirdPartyNotices
{
    private const string FileName = "THIRD-PARTY-NOTICES.txt";
    private const long MaxBytes = 4 * 1024 * 1024;

    public static string? Read()
    {
        var path = Path.Combine(AppContext.BaseDirectory, FileName);
        if (File.Exists(path) && new FileInfo(path).Length <= MaxBytes) return File.ReadAllText(path);
        using var s = typeof(ThirdPartyNotices).Assembly.GetManifestResourceStream(FileName);
        if (s is null) return null;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}

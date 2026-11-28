using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Twp.Core.Update;

/// <summary>A published release and its files.</summary>
public sealed record ReleaseInfo(string Tag, SemVer Version, bool Prerelease, IReadOnlyList<ReleaseAsset> Assets);

public sealed record ReleaseAsset(string Name, Uri Url, long Size);

/// <summary>Where new versions come from: GitHub Releases in the app (fixed address); a local folder in update tests.</summary>
public interface IReleaseFeed
{
    /// <summary>Published releases (not drafts), newest first as the feed lists them. Empty when there are none (or the repository is private).</summary>
    Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct);

    /// <summary>Downloads a file of a release; fails when it is bigger than <paramref name="maxBytes"/>.</summary>
    Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct);
}

/// <summary>The feed answered with something the updater must not use (wrong host, too big, bad JSON). Logged as WARN.</summary>
public sealed class UpdateFeedException(string message, Exception? inner = null) : Exception(message, inner);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(List<GitHubReleaseFeed.GhRelease>))]
internal sealed partial class UpdateJsonContext : JsonSerializerContext;

/// <summary>
/// GitHub Releases of the official repository, anonymously (no token; works for a public repository only — a private
/// one answers 404, which is "no releases", not an error). The address is a constant: not taken from settings,
/// environment variables or arguments. Only GitHub hosts are contacted, redirects included; sizes are limited.
/// </summary>
public sealed class GitHubReleaseFeed : IReleaseFeed, IDisposable
{
    /// <summary>The official repository. Changing it is a code change reviewed like any other.</summary>
    public const string Repository = "mrkaktuz/Laterna";

    /// <summary>Every host a request or a redirect may go to (DEVELOPMENT.md lists them too).</summary>
    public static readonly IReadOnlySet<string> AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "api.github.com", "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com",
    };

    public const long MaxApiBytes = 2 * 1024 * 1024;
    private const int MaxRedirects = 5;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    /// <summary>A download fails when no bytes arrive for this long.</summary>
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;

    public GitHubReleaseFeed(string appVersion, HttpMessageHandler? handler = null)
    {
        // Redirects are followed by hand, so every hop is checked against AllowedHosts.
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.None }, disposeHandler: true)
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        };
        // No user data in the request: the product and its version only.
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Laterna", SafeToken(appVersion)));
    }

    private static string SafeToken(string version) =>
        new string([.. version.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-').Take(40)]) is { Length: > 0 } s ? s : "0";

    internal sealed class GhRelease
    {
        public string? TagName { get; set; }
        public bool Draft { get; set; }
        public bool Prerelease { get; set; }
        public List<GhAsset>? Assets { get; set; }
    }

    internal sealed class GhAsset
    {
        public string? Name { get; set; }
        public string? BrowserDownloadUrl { get; set; }
        public long Size { get; set; }
    }

    public async Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken ct)
    {
        var url = new Uri($"https://api.github.com/repos/{Repository}/releases?per_page=20");
        using var response = await SendAsync(url, "application/vnd.github+json", ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return []; // a private repository (or none yet)
        response.EnsureSuccessStatusCode();
        using var body = new MemoryStream();
        await CopyLimitedAsync(response, body, MaxApiBytes, ct).ConfigureAwait(false);
        List<GhRelease>? list;
        try { list = JsonSerializer.Deserialize(body.ToArray(), UpdateJsonContext.Default.ListGhRelease); }
        catch (JsonException ex) { throw new UpdateFeedException("GitHub answered with JSON Laterna cannot read.", ex); }
        var result = new List<ReleaseInfo>();
        foreach (var r in list ?? [])
        {
            if (r is null || r.Draft || !SemVer.TryParse(r.TagName, out var version)) continue;
            var assets = (r.Assets ?? [])
                .Where(a => a?.Name is not null && Uri.TryCreate(a.BrowserDownloadUrl, UriKind.Absolute, out var u) && IsReleaseFile(u))
                .Select(a => new ReleaseAsset(a.Name!, new Uri(a.BrowserDownloadUrl!), a.Size))
                .ToList();
            result.Add(new ReleaseInfo(r.TagName!, version, r.Prerelease, assets));
        }
        return result;
    }

    public async Task DownloadAsync(ReleaseAsset asset, Stream destination, long maxBytes, CancellationToken ct)
    {
        if (asset.Size > maxBytes) throw new UpdateFeedException($"{asset.Name} is larger than allowed.");
        using var response = await SendAsync(asset.Url, "application/octet-stream", ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await CopyLimitedAsync(response, destination, maxBytes, ct).ConfigureAwait(false);
    }

    /// <summary>A file of this repository's releases (where GitHub redirects from is checked hop by hop).</summary>
    public static bool IsReleaseFile(Uri url) =>
        IsAllowed(url) && url.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        && url.AbsolutePath.StartsWith($"/{Repository}/releases/download/", StringComparison.OrdinalIgnoreCase); // GitHub names are case-insensitive

    public static bool IsAllowed(Uri url) => url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort && AllowedHosts.Contains(url.Host);

    /// <summary>GET with redirects followed by hand (each one checked) and a timeout for the answer's headers.</summary>
    private async Task<HttpResponseMessage> SendAsync(Uri url, string accept, CancellationToken ct)
    {
        for (var hop = 0; ; hop++)
        {
            if (!IsAllowed(url)) throw new UpdateFeedException($"Refused to contact {url.Host}.");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(Timeout);
            HttpResponseMessage response;
            try { response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("GitHub did not answer in time."); }
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                response.Dispose();
                if (hop >= MaxRedirects) throw new UpdateFeedException("Too many redirects.");
                url = location.IsAbsoluteUri ? location : new Uri(url, location);
                continue;
            }
            return response;
        }
    }

    private static async Task CopyLimitedAsync(HttpResponseMessage response, Stream destination, long maxBytes, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength is { } length && length > maxBytes) throw new UpdateFeedException("The answer is larger than allowed.");
        await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buffer = new byte[81920];
        long total = 0;
        while (true)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(IdleTimeout);
            int read;
            try { read = await source.ReadAsync(buffer, idle.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("The download stalled."); }
            if (read == 0) break;
            total += read;
            if (total > maxBytes) throw new UpdateFeedException("The answer is larger than allowed.");
            await destination.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
    }

    public void Dispose() => _http.Dispose();
}

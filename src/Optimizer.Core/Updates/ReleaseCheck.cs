using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Optimizer.Core.Updates;

public enum ReleaseCheckStatus { UpToDate, NewerAvailable, NoRelease, Error }

/// <summary>Download links of a release's exe, its SHA-256 file and its signature (only links into this repository's releases).</summary>
public sealed record ReleaseAssets(string ExeUrl, string ChecksumUrl, string SignatureUrl);

public sealed record ReleaseCheckResult(ReleaseCheckStatus Status, Version? Latest = null, ReleaseAssets? Assets = null);

/// <summary>
/// Opt-in check for a newer version: asks GitHub for the latest published release of this repository and compares its
/// tag with the running version. Nothing is downloaded here: the release page link is built here (never taken from the
/// response), and an update is only downloaded by <see cref="Updater"/> after the user confirms it.
/// </summary>
public sealed partial class ReleaseCheck(HttpMessageHandler? handler = null) : IDisposable
{
    public const string Repository = "jozuern/Tunero";

    /// <summary>
    /// GitHub's id of the repository: it stays the same when the repository is renamed (it was jozuern/PCOptimizer up to
    /// 0.7.3), so the release check keeps working through a rename without following a redirect.
    /// </summary>
    public const long RepositoryId = 1412188031;

    /// <summary>The repository's name up to 0.7.3; its download links stay valid for a release made before the rename.</summary>
    public const string LegacyRepository = "jozuern/PCOptimizer";

    public const string LatestReleaseUrl = "https://github.com/" + Repository + "/releases/latest";

    /// <summary>The page of one release, with its notes.</summary>
    public static string PageOf(Version version) => $"https://github.com/{Repository}/releases/tag/v{version.ToString(3)}";
    public const string DownloadUrlPrefix = "https://github.com/" + Repository + "/releases/download/";
    public const string LegacyDownloadUrlPrefix = "https://github.com/" + LegacyRepository + "/releases/download/";
    /// <summary>The exe of a release; its checksum and signature are "&lt;exe&gt;.sha256" and "&lt;exe&gt;.sig".</summary>
    public const string ExeAsset = "Tunero.exe";

    /// <summary>
    /// The asset names up to 0.7.3. 0.8.0 also carried the exe under this name, for installed versions from before the
    /// rename; later releases carry only Tunero.exe. This version takes the old names when a release has no Tunero.exe.
    /// </summary>
    public const string LegacyExeAsset = "PCOptimizer.exe";

    // A release object is a few kilobytes; a larger answer is not GitHub's and is refused (HttpRequestException).
    private readonly HttpClient _http = new(handler ?? new HttpClientHandler())
    {
        BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1 << 20,
    };

    public async Task<ReleaseCheckResult> CheckAsync(Version current, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"repositories/{RepositoryId}/releases/latest");
        // GitHub rejects API requests without a User-Agent.
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Tunero", Normalize(current).ToString(3)));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        try
        {
            using var response = await _http.SendAsync(request, ct);
            // 404: no published release yet (drafts and pre-releases are not "latest").
            if (response.StatusCode == HttpStatusCode.NotFound) return new(ReleaseCheckStatus.NoRelease);
            if (!response.IsSuccessStatusCode) return new(ReleaseCheckStatus.Error);
            return Evaluate(current, await response.Content.ReadAsStringAsync(ct));
        }
        catch (HttpRequestException)
        {
            return new(ReleaseCheckStatus.Error);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(ReleaseCheckStatus.Error); // timeout
        }
    }

    /// <summary>Reads tag_name ("v0.4.0") from a GitHub release object and compares it with the running version.</summary>
    public static ReleaseCheckResult Evaluate(Version current, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new(ReleaseCheckStatus.Error);
            if (Flag(root, "draft") || Flag(root, "prerelease")) return new(ReleaseCheckStatus.NoRelease);
            if (!root.TryGetProperty("tag_name", out var tag) || ParseTag(tag.ValueKind == JsonValueKind.String ? tag.GetString() : null) is not { } latest)
                return new(ReleaseCheckStatus.Error);
            return new(latest > Normalize(current) ? ReleaseCheckStatus.NewerAvailable : ReleaseCheckStatus.UpToDate, latest, Assets(root));
        }
        catch (JsonException)
        {
            return new(ReleaseCheckStatus.Error);
        }
    }

    /// <summary>The exe, its checksum and its signature, only when all download links point into this repository's releases.</summary>
    private static ReleaseAssets? Assets(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        string? Url(string name) => assets.EnumerateArray()
            .Where(a => a.ValueKind == JsonValueKind.Object && a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == name)
            .Select(a => a.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null)
            .FirstOrDefault(IsReleaseDownload);
        ReleaseAssets? Set(string exeName) =>
            Url(exeName) is { } exe && Url(exeName + ".sha256") is { } sha && Url(exeName + ".sig") is { } sig ? new ReleaseAssets(exe, sha, sig) : null;
        return Set(ExeAsset) ?? Set(LegacyExeAsset);
    }

    /// <summary>
    /// A download link into this repository's releases. The link must already be in canonical form: "../" or encoded
    /// dots would pass a plain prefix check and then resolve to another repository.
    /// </summary>
    public static bool IsReleaseDownload(string? url) =>
        url is not null && (url.StartsWith(DownloadUrlPrefix, StringComparison.Ordinal) || url.StartsWith(LegacyDownloadUrlPrefix, StringComparison.Ordinal)) &&
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        string.Equals(uri.AbsoluteUri, url, StringComparison.Ordinal) && uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
        !url.Contains("..", StringComparison.Ordinal) && !url.Contains('%') && !url.Contains('\\');

    /// <summary>"v1.2.3" or "1.2.3"; anything else (suffixes, four parts) is not a release tag of this app.</summary>
    public static Version? ParseTag(string? tag) =>
        tag is not null && TagRegex().Match(tag) is { Success: true } m
            ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value))
            : null;

    /// <summary>Assembly versions have four parts (0.3.0.0); release tags have three.</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static bool Flag(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    [GeneratedRegex(@"^v?(\d{1,5})\.(\d{1,5})\.(\d{1,5})$")]
    private static partial Regex TagRegex();

    public void Dispose() => _http.Dispose();
}

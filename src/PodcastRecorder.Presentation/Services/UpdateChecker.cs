using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace PodcastRecorder.App.Services;

/// <summary>A release on GitHub that is newer than the running app.</summary>
/// <param name="DownloadUrl">The file for this platform (the MSI on Windows), or the release page if there is none.</param>
public sealed record UpdateInfo(Version Version, string Tag, string PageUrl, string DownloadUrl);

/// <summary>
/// Asks GitHub for the latest release once at start-up. Sends nothing but the request itself
/// (no settings, no identifiers); any failure (offline, rate limit, proxy) just means "no update".
/// </summary>
public static class UpdateChecker
{
    public const string ReleasesUrl = "https://github.com/anilkay/PodcastRecorder/releases";
    private const string LatestApi = "https://api.github.com/repos/anilkay/PodcastRecorder/releases/latest";

    /// <summary>The running version, from &lt;Version&gt; in Directory.Build.props.</summary>
    public static Version Current { get; } = Trim(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));

    public static async Task<UpdateInfo?> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PodcastRecorder", Current.ToString()));
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            await using var stream = await http.GetStreamAsync(LatestApi, cancellationToken);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return Parse(json.RootElement, Current);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The update in a GitHub "latest release" object, or null when it is not newer than <paramref name="current"/>.</summary>
    public static UpdateInfo? Parse(JsonElement release, Version current)
    {
        if (release.TryGetProperty("draft", out var draft) && draft.GetBoolean()) return null;
        if (release.TryGetProperty("prerelease", out var pre) && pre.GetBoolean()) return null;
        var tag = release.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;
        version = Trim(version);
        if (version <= Trim(current)) return null;

        var page = release.TryGetProperty("html_url", out var html) && html.GetString() is { } url ? url : ReleasesUrl;
        var assets = release.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
                .Select(a => (Name: a.GetProperty("name").GetString() ?? "", Url: a.GetProperty("browser_download_url").GetString() ?? ""))
                .ToList()
            : [];
        var download = PickAsset(assets) ?? page;
        return new UpdateInfo(version, tag, page, download);
    }

    /// <summary>The file a user of this platform would download: the MSI on Windows, the AppImage on Linux, the .app zip on a Mac.</summary>
    private static string? PickAsset(List<(string Name, string Url)> assets)
    {
        string[] suffixes;
        if (OperatingSystem.IsWindows()) suffixes = [".msi", "-win-x64.zip"];
        else if (OperatingSystem.IsMacOS())
            suffixes = [RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "-osx-arm64.zip" : "-osx-x64.zip"];
        else suffixes = [".AppImage", "-linux-x64.tar.gz"];

        foreach (var suffix in suffixes)
        {
            var match = assets.FirstOrDefault(a => a.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && a.Url.StartsWith("https://", StringComparison.Ordinal));
            if (match.Url is { Length: > 0 }) return match.Url;
        }
        return null;
    }

    /// <summary>0.0.18.0 and 0.0.18 are the same version.</summary>
    private static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}

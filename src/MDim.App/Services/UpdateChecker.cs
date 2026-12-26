using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace MDim.App.Services;

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    bool IsStoreManaged,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string StatusMessage);

/// <summary>
/// Lightweight, zero-telemetry update checker:
/// - When installed via Microsoft Store / MSIX, defers cleanly to automatic Store updates.
/// - Otherwise checks GitHub Releases once in the background and on user click.
/// </summary>
public static class UpdateChecker
{
    private const string ReleasesApi = "https://api.github.com/repos/kailarysathwik-create/MDim/releases/latest";
    public const string WebsiteDownloadUrl = "https://mdim.kpnstudios.com/#finish-section";
    public const string ReleasesPage = WebsiteDownloadUrl;

    public static string GetCurrentVersionString()
    {
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        return v is null ? "1.11.0" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
    }

    public static bool IsPackagedApp()
    {
        try
        {
            _ = Windows.ApplicationModel.Package.Current.Id;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        string current = GetCurrentVersionString();
        if (IsPackagedApp())
        {
            return new UpdateCheckResult(
                false,
                true,
                current,
                current,
                ReleasesPage,
                "Updates are managed automatically by Microsoft Store.");
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"MDim/{current} (+https://mdim.kpnstudios.com)");
            http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");

            using var resp = await http.GetAsync(ReleasesApi, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, false, current, current, ReleasesPage, $"v{current} · Release check unavailable right now");
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            string tag = doc.RootElement.TryGetProperty("tag_name", out var tEl) ? (tEl.GetString() ?? "") : "";

            // Prefer the direct Setup installer .exe download URL (or website download button) —
            // never send users to the GitHub release/source-code page.
            string url = WebsiteDownloadUrl;
            string? anyExeUrl = null;
            if (doc.RootElement.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                    string dl = asset.TryGetProperty("browser_download_url", out var dEl) ? (dEl.GetString() ?? "") : "";
                    if (string.IsNullOrWhiteSpace(dl) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (name.StartsWith("MDim-Setup-", StringComparison.OrdinalIgnoreCase))
                    {
                        url = dl;
                        anyExeUrl = dl;
                        break;
                    }

                    anyExeUrl ??= dl;
                }
            }

            if (url == WebsiteDownloadUrl && !string.IsNullOrWhiteSpace(anyExeUrl))
                url = anyExeUrl;

            string latestStr = tag.TrimStart('v', 'V').Trim();
            if (Version.TryParse(NormalizeSemver(latestStr), out var latest) &&
                Version.TryParse(NormalizeSemver(current), out var cur) &&
                latest > cur)
            {
                return new UpdateCheckResult(true, false, current, latestStr, url, $"Update v{latestStr} available — click to download");
            }

            return new UpdateCheckResult(false, false, current, string.IsNullOrWhiteSpace(latestStr) ? current : latestStr, url, $"You're up to date (v{current})");
        }
        catch
        {
            return new UpdateCheckResult(false, false, current, current, ReleasesPage, $"v{current} · Could not reach GitHub");
        }
    }

    private static string NormalizeSemver(string v)
    {
        var parts = v.Split('-', 2)[0].Split('.');
        return parts.Length switch
        {
            1 => $"{parts[0]}.0.0",
            2 => $"{parts[0]}.{parts[1]}.0",
            _ => $"{parts[0]}.{parts[1]}.{parts[2]}"
        };
    }
}

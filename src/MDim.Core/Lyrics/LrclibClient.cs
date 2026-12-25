using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using MDim.Core.Media;

namespace MDim.Core.Lyrics;

/// <summary>
/// Fetches synced lyrics from LRCLIB (/api/v2/search + /api/get/{id}) with proper User-Agent,
/// 429 Retry-After honoring, local disk caching, and word-sync -> line-sync -> plain fallback.
/// </summary>
public sealed class LrclibClient : IDisposable
{
    public const string DefaultUserAgent = "MDim/1.0 (https://github.com/kailarysathwik-create/MDim)";
    private const string BaseUrl = "https://lrclib.net/api";

    private readonly HttpClient _http;
    private readonly LyricsDiskCache _cache;
    private readonly bool _ownsHttp;
    private DateTimeOffset _rateLimitedUntil = DateTimeOffset.MinValue;

    public LrclibClient(LyricsDiskCache? cache = null, HttpClient? httpClient = null)
    {
        _cache = cache ?? new LyricsDiskCache();
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", DefaultUserAgent);
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Lrclib-Client", DefaultUserAgent);
            _ownsHttp = true;
        }
    }

    public async Task<LyricDocument> FetchLyricsAsync(
        NowPlayingSnapshot track,
        CancellationToken cancellationToken = default)
    {
        if (!track.HasTrack)
            return LyricDocument.Empty;

        string key = track.TrackKey;
        var cached = await _cache.TryGetAsync(key, cancellationToken).ConfigureAwait(false);
        if (cached is not null && cached.Lines.Count > 0)
            return cached;

        if (DateTimeOffset.UtcNow < _rateLimitedUntil)
            return LyricDocument.Empty;

        double durationSec = track.Duration.TotalSeconds;
        string cleanTitle = StripParenthetical(track.Title);

        var hits = await SearchAsync(cleanTitle, track.Artist, cancellationToken).ConfigureAwait(false);
        var seenIds = new HashSet<long>(hits.Select(h => h.Id));

        if (!HasSynced(hits))
        {
            string query = $"{cleanTitle} {track.Artist}".Trim();
            AddUnique(hits, seenIds, await SearchQueryAsync(query, cancellationToken).ConfigureAwait(false));
        }

        // Fallback to title-only search when artist differs (e.g. Spotify lists composer, LRCLIB lists singer).
        if (!HasSynced(hits) && !string.IsNullOrWhiteSpace(cleanTitle) && !string.IsNullOrWhiteSpace(track.Artist))
        {
            AddUnique(hits, seenIds, await SearchQueryAsync(cleanTitle, cancellationToken).ConfigureAwait(false));
        }

        // Also try full title if stripped returned no synced hits.
        if (!HasSynced(hits) && !string.Equals(cleanTitle, track.Title.Trim(), StringComparison.Ordinal))
        {
            AddUnique(hits, seenIds, await SearchQueryAsync($"{track.Title} {track.Artist}".Trim(), cancellationToken).ConfigureAwait(false));
            if (!HasSynced(hits))
                AddUnique(hits, seenIds, await SearchQueryAsync(track.Title.Trim(), cancellationToken).ConfigureAwait(false));
        }

        var best = LyricsSelector.PickBestHit(hits, cleanTitle, track.Artist, durationSec);
        if (best is null || best.Id <= 0)
            return LyricDocument.Empty;

        var full = await GetByIdAsync(best.Id, cancellationToken).ConfigureAwait(false);
        if (full is null)
            return LyricDocument.Empty;

        var doc = BuildDocument(full, durationSec);
        if (doc.Lines.Count > 0)
            await _cache.SaveAsync(key, doc, cancellationToken).ConfigureAwait(false);

        return doc;
    }

    private static bool HasSynced(List<LyricHit> hits) =>
        hits.Any(h => LyricsSelector.GetKind(h) is LyricsKind.Words or LyricsKind.Lines);

    private static void AddUnique(List<LyricHit> target, HashSet<long> seenIds, IEnumerable<LyricHit> incoming)
    {
        foreach (var hit in incoming)
        {
            if (hit.Id <= 0 || seenIds.Add(hit.Id))
                target.Add(hit);
        }
    }

    internal static LyricDocument BuildDocument(LyricHit hit, double durationFallback)
    {
        if (!string.IsNullOrWhiteSpace(hit.LyricsFile) && hit.HasWordSync)
        {
            var yamlLines = LyricsfileParser.Parse(hit.LyricsFile);
            if (yamlLines.Any(l => l.Words is { Count: > 0 }))
                return new LyricDocument(LyricsTimeline.WithEstimatedWords(yamlLines), LyricsKind.Words, "lrclib:lyricsfile");
        }

        if (!string.IsNullOrWhiteSpace(hit.SyncedLyrics))
        {
            var lrcLines = LrcParser.Parse(hit.SyncedLyrics);
            bool hasRealWords = lrcLines.Any(l => l.Words is { Count: > 0 });
            if (lrcLines.Count > 0)
            {
                return new LyricDocument(
                    LyricsTimeline.WithEstimatedWords(lrcLines),
                    hasRealWords ? LyricsKind.Words : LyricsKind.Lines,
                    hasRealWords ? "lrclib:enhanced-lrc" : "lrclib:lrc");
            }
        }

        if (!string.IsNullOrWhiteSpace(hit.PlainLyrics))
        {
            double dur = durationFallback > 1 ? durationFallback : (hit.Duration > 1 ? hit.Duration : 180);
            var plain = LyricsTimeline.SpreadPlain(hit.PlainLyrics, dur);
            if (plain.Count > 0)
                return new LyricDocument(LyricsTimeline.WithEstimatedWords(plain), LyricsKind.Estimated, "lrclib:plain");
        }

        return LyricDocument.Empty;
    }

    private async Task<List<LyricHit>> SearchAsync(string title, string artist, CancellationToken ct)
    {
        var url = $"{BaseUrl}/v2/search?track_name={Uri.EscapeDataString(title)}" +
                  (string.IsNullOrWhiteSpace(artist) ? "" : $"&artist_name={Uri.EscapeDataString(artist)}");
        return await GetJsonAsync<List<LyricHitDto>>(url, ct).ConfigureAwait(false) is { } dtos
            ? dtos.Select(MapHit).ToList()
            : [];
    }

    private async Task<List<LyricHit>> SearchQueryAsync(string q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q))
            return [];

        var url = $"{BaseUrl}/v2/search?q={Uri.EscapeDataString(q)}";
        return await GetJsonAsync<List<LyricHitDto>>(url, ct).ConfigureAwait(false) is { } dtos
            ? dtos.Select(MapHit).ToList()
            : [];
    }

    private async Task<LyricHit?> GetByIdAsync(long id, CancellationToken ct)
    {
        var dto = await GetJsonAsync<LyricHitDto>($"{BaseUrl}/get/{id}", ct).ConfigureAwait(false);
        return dto is null ? null : MapHit(dto);
    }

    private async Task<T?> GetJsonAsync<T>(string url, CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(10);
                _rateLimitedUntil = DateTimeOffset.UtcNow + retryAfter + TimeSpan.FromMilliseconds(Random.Shared.Next(200, 600));
                return default;
            }

            if (!response.IsSuccessStatusCode)
                return default;

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, cancellationToken: ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return default;
        }
    }

    private static string StripParenthetical(string title)
    {
        int paren = title.IndexOf('(');
        int bracket = title.IndexOf('[');
        int cut = -1;
        if (paren > 0) cut = paren;
        if (bracket > 0 && (cut < 0 || bracket < cut)) cut = bracket;
        return cut > 0 ? title[..cut].Trim() : title.Trim();
    }

    private static LyricHit MapHit(LyricHitDto d) => new(
        d.Id,
        d.TrackName ?? string.Empty,
        d.ArtistName ?? string.Empty,
        d.AlbumName ?? string.Empty,
        d.Duration,
        d.Instrumental,
        d.HasWordSync,
        d.HasSyncedLyrics,
        d.HasPlainLyrics,
        d.SyncedLyrics,
        d.PlainLyrics,
        d.LyricsFile);

    private sealed class LyricHitDto
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("trackName")] public string? TrackName { get; set; }
        [JsonPropertyName("artistName")] public string? ArtistName { get; set; }
        [JsonPropertyName("albumName")] public string? AlbumName { get; set; }
        [JsonPropertyName("duration")] public double Duration { get; set; }
        [JsonPropertyName("instrumental")] public bool Instrumental { get; set; }
        [JsonPropertyName("hasWordSync")] public bool HasWordSync { get; set; }
        [JsonPropertyName("hasSyncedLyrics")] public bool HasSyncedLyrics { get; set; }
        [JsonPropertyName("hasPlainLyrics")] public bool HasPlainLyrics { get; set; }
        [JsonPropertyName("syncedLyrics")] public string? SyncedLyrics { get; set; }
        [JsonPropertyName("plainLyrics")] public string? PlainLyrics { get; set; }
        [JsonPropertyName("lyricsfile")] public string? LyricsFile { get; set; }
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }
}

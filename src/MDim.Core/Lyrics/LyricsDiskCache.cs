using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MDim.Core.Lyrics;

/// <summary>
/// Persists fetched LRCLIB documents under %LocalAppData%\MDim\lyrics-cache\ so tracks load offline instantly.
/// </summary>
public sealed class LyricsDiskCache
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _cacheDir;

    public string CacheDirectory => _cacheDir;

    public LyricsDiskCache(string? customDirectory = null)
    {
        _cacheDir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MDim",
            "lyrics-cache");
    }

    public async Task<LyricDocument?> TryGetAsync(string trackKey, CancellationToken cancellationToken = default)
    {
        string path = GetPath(trackKey);
        if (!File.Exists(path))
            return null;

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<LyricDocument>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    public async Task SaveAsync(string trackKey, LyricDocument document, CancellationToken cancellationToken = default)
    {
        try
        {
            Directory.CreateDirectory(_cacheDir);
            string path = GetPath(trackKey);
            await using var stream = File.Create(path);
            await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            // Non-fatal: cache write failure should not interrupt playback.
        }
    }

    private string GetPath(string trackKey)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(trackKey));
        string name = Convert.ToHexStringLower(hash)[..24];
        return Path.Combine(_cacheDir, $"{name}.json");
    }
}

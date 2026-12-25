using System.Text.Json;

namespace MDim.Core.Config;

/// <summary>
/// Persists per-song lyric timing offsets (in seconds) keyed by normalized track key.
/// </summary>
public sealed class SongOffsetStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly Dictionary<string, double> _offsets = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    public string FilePath { get; }

    public SongOffsetStore(string? customPath = null)
    {
        FilePath = customPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MDim",
            "offsets.json");
        Load();
    }

    public void Load()
    {
        lock (_lock)
        {
            _offsets.Clear();
            try
            {
                if (!File.Exists(FilePath))
                    return;

                string json = File.ReadAllText(FilePath);
                var data = JsonSerializer.Deserialize<Dictionary<string, double>>(json);
                if (data is null)
                    return;

                foreach (var (k, v) in data)
                {
                    if (double.IsFinite(v))
                        _offsets[k] = v;
                }
            }
            catch
            {
                // Ignore corrupt offset file.
            }
        }
    }

    public double Get(string? trackKey)
    {
        if (string.IsNullOrWhiteSpace(trackKey))
            return 0.0;

        lock (_lock)
            return _offsets.TryGetValue(trackKey, out double v) ? v : 0.0;
    }

    public double Adjust(string trackKey, double deltaSeconds)
    {
        if (string.IsNullOrWhiteSpace(trackKey))
            return 0.0;

        double next;
        lock (_lock)
        {
            double cur = _offsets.TryGetValue(trackKey, out double v) ? v : 0.0;
            next = Math.Clamp(Math.Round(cur + deltaSeconds, 3), -15.0, 15.0);
            if (Math.Abs(next) < 0.001)
                _offsets.Remove(trackKey);
            else
                _offsets[trackKey] = next;
        }

        Save();
        return next;
    }

    public void Reset(string trackKey)
    {
        if (string.IsNullOrWhiteSpace(trackKey))
            return;

        lock (_lock)
            _offsets.Remove(trackKey);

        Save();
    }

    public void Save()
    {
        try
        {
            string? dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json;
            lock (_lock)
                json = JsonSerializer.Serialize(_offsets, JsonOptions);

            File.WriteAllText(FilePath, json);
        }
        catch
        {
            // Non-fatal.
        }
    }
}

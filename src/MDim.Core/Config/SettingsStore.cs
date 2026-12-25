using System.Text.Json;
using System.Text.Json.Serialization;

namespace MDim.Core.Config;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public string FilePath { get; }

    public SettingsStore(string? customPath = null)
    {
        FilePath = customPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MDim",
            "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    int diskVersion = 1;
                    using (var doc = JsonDocument.Parse(json))
                    {
                        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                            doc.RootElement.TryGetProperty("configVersion", out var vp) &&
                            vp.TryGetInt32(out int parsed))
                        {
                            diskVersion = parsed;
                        }
                    }

                    if (diskVersion < AppSettings.CurrentConfigVersion)
                    {
                        if (diskVersion < 2)
                        {
                            if (Math.Abs(loaded.LyricVerticalPosition) < 0.01f)
                                loaded.LyricVerticalPosition = -0.16f;
                            if (Math.Abs(loaded.LyricSizeScale - 1.0f) < 0.01f)
                                loaded.LyricSizeScale = 1.18f;
                        }
                        if (diskVersion < 3)
                        {
                            // Ensure all existing users see the new interactive UI tour once on upgrade.
                            loaded.HasSeenTour = false;
                            loaded.AlbumArtFallbackWhenUnsynced = true;
                        }
                        loaded.ConfigVersion = AppSettings.CurrentConfigVersion;
                        Save(loaded);
                    }
                    if (string.Equals(loaded.LyricStyleId, "handwriting", StringComparison.OrdinalIgnoreCase))
                    {
                        loaded.LyricStyleId = "big-line";
                        Save(loaded);
                    }
                    return loaded;
                }
            }
        }
        catch
        {
            // Corrupt JSON falls back gracefully to defaults.
        }

        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            string? dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(FilePath, json);
        }
        catch
        {
            // Non-fatal: settings write failure must not crash the overlay.
        }
    }
}

using MDim.Core.Config;
using MDim.Core.Styles;
using Xunit;

namespace MDim.Core.Tests;

public sealed class ConfigStoreTests
{
    [Fact]
    public void SettingsStore_RoundTripsValuesAndHandlesCorruptFile()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"mdim-test-{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(tempPath);
            var settings = new AppSettings
            {
                LightStyleId = "ripple",
                LyricStyleId = "big-line",
                Thickness = 44f,
                Brightness = 0.8f,
                LyricsOnDesktopOnly = false,
                MotionIntensity = MotionIntensity.Lively,
                ManualColor0 = "#112233"
            };

            store.Save(settings);
            var loaded = store.Load();

            Assert.Equal("ripple", loaded.LightStyleId);
            Assert.Equal("big-line", loaded.LyricStyleId);
            Assert.Equal(44f, loaded.Thickness);
            Assert.False(loaded.LyricsOnDesktopOnly);
            Assert.Equal(MotionIntensity.Lively, loaded.MotionIntensity);
            Assert.Equal("#112233", loaded.ManualColor0);

            File.WriteAllText(tempPath, "{ not valid json");
            var fallback = store.Load();
            Assert.Equal("flow", fallback.LightStyleId);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void SongOffsetStore_PersistsAdjustsAndResetsPerTrack()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"mdim-offsets-{Guid.NewGuid():N}.json");
        try
        {
            var store = new SongOffsetStore(tempPath);
            Assert.Equal(0.0, store.Get("artist|song|album"));

            Assert.Equal(0.1, store.Adjust("artist|song|album", 0.1), 3);
            Assert.Equal(0.25, store.Adjust("artist|song|album", 0.15), 3);

            var reloaded = new SongOffsetStore(tempPath);
            Assert.Equal(0.25, reloaded.Get("artist|song|album"), 3);

            reloaded.Reset("artist|song|album");
            Assert.Equal(0.0, reloaded.Get("artist|song|album"), 3);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void SettingsStore_MigratesV1PositionAndSizeDefaults()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"mdim-migrate-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(tempPath, """
                {
                  "lightStyleId": "flow",
                  "lyricStyleId": "big-line",
                  "lyricVerticalPosition": 0,
                  "lyricSizeScale": 1
                }
                """);
            var store = new SettingsStore(tempPath);
            var migrated = store.Load();

            Assert.Equal(AppSettings.CurrentConfigVersion, migrated.ConfigVersion);
            Assert.Equal(-0.16f, migrated.LyricVerticalPosition, 3);
            Assert.Equal(1.18f, migrated.LyricSizeScale, 3);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void SettingsStore_MigratesRemovedHandwritingStyleToBigLine()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"mdim-hw-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(tempPath, """
                {
                  "configVersion": 2,
                  "lyricStyleId": "handwriting"
                }
                """);
            var loaded = new SettingsStore(tempPath).Load();
            Assert.Equal("big-line", loaded.LyricStyleId);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void SettingsStore_RoundTripsAsciiElementVisualizerOptions()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"mdim-ascii-{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(tempPath);
            var settings = new AppSettings
            {
                AsciiElementPlacement = AsciiElementPlacement.VisualizerOnly,
                AsciiElementShape = AsciiElementShape.AutoCycle,
                AsciiElementIntensity = 0.85f,
                AsciiElementSizeScale = 1.25f
            };
            store.Save(settings);

            var loaded = store.Load();
            Assert.Equal(AsciiElementPlacement.VisualizerOnly, loaded.AsciiElementPlacement);
            Assert.Equal(AsciiElementShape.AutoCycle, loaded.AsciiElementShape);
            Assert.Equal(0.85f, loaded.AsciiElementIntensity, 3);
            Assert.Equal(1.25f, loaded.AsciiElementSizeScale, 3);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }
}

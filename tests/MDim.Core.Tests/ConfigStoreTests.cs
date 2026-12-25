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
}

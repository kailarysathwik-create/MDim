using MDim.Core.Palette;
using MDim.Core.Styles;
using Xunit;

namespace MDim.Core.Tests;

public sealed class StyleRegistryTests
{
    [Fact]
    public void Registry_ResolvesLightAndLyricStylesByIdAndFallsBackToFirst()
    {
        var registry = new StyleRegistry();
        var lightA = new DummyLight("still", "Still");
        var lightB = new DummyLight("flow", "Flow");
        var lyricA = new DummyLyric("big-line", "Big Line");

        registry.Register(lightA);
        registry.Register(lightB);
        registry.Register(lyricA);

        Assert.Same(lightB, registry.GetLight("FLOW"));
        Assert.Same(lightA, registry.GetLight("missing"));
        Assert.Same(lyricA, registry.GetLyric("big-line"));
        Assert.Same(lyricA, registry.GetLyric(null));
        Assert.Equal(2, registry.LightStyles.Count);
        Assert.Single(registry.LyricStyles);
    }

    [Fact]
    public void Registry_ReplacesExistingStyleWithSameId()
    {
        var registry = new StyleRegistry();
        var first = new DummyLight("flow", "Flow v1");
        var second = new DummyLight("flow", "Flow v2");

        registry.Register(first);
        registry.Register(second);

        Assert.Single(registry.LightStyles);
        Assert.Same(second, registry.GetLight("flow"));
    }

    [Fact]
    public void RgbColor_ParsesFormatsAndLerps()
    {
        Assert.True(RgbColor.TryParseHex("#ff2e5b", out var c));
        Assert.Equal(new RgbColor(255, 46, 91), c);
        Assert.Equal("#ff2e5b", c.ToHex());
        Assert.False(RgbColor.TryParseHex("not-a-color", out _));

        var mid = RgbColor.Lerp(new RgbColor(0, 0, 0), new RgbColor(200, 100, 50), 0.5f);
        Assert.Equal(new RgbColor(100, 50, 25), mid);
    }

    private sealed record DummyLight(string Id, string DisplayName) : ILightStyle
    {
        public string Description => "Test light style";
    }

    private sealed record DummyLyric(string Id, string DisplayName) : ILyricStyle
    {
        public string Description => "Test lyric style";
    }
}

using MDim.Core.Palette;
using Xunit;

namespace MDim.Core.Tests;

/// <summary>
/// Ported from backlit test/palette.test.ts (MIT), plus triplet padding checks.
/// </summary>
public sealed class PaletteExtractorTests
{
    private static byte[] MakePixels((byte R, byte G, byte B)[] colors, int countPerColor = 50)
    {
        var bytes = new byte[colors.Length * countPerColor * 4];
        int offset = 0;
        foreach (var (r, g, b) in colors)
        {
            for (int i = 0; i < countPerColor; i++)
            {
                bytes[offset++] = r;
                bytes[offset++] = g;
                bytes[offset++] = b;
                bytes[offset++] = 255;
            }
        }
        return bytes;
    }

    [Fact]
    public void FindsVividColoursInMostlyDarkArt()
    {
        var px = MakePixels([
            (10, 8, 12),
            (10, 8, 12),
            (10, 8, 12),
            (220, 30, 140),
            (120, 40, 230)
        ]);

        var palette = ColorPaletteExtractor.ExtractFromRgba(px);

        Assert.True(palette.Count >= 2);
        Assert.Contains(palette, c => c.R > 200);
    }

    [Fact]
    public void GreysBecomeWarmWhiteAndColoursStayBright()
    {
        var w = ColorPaletteExtractor.ToLight(new RgbColor(128, 128, 128));
        Assert.True(w.R > 190 && w.G > 190);

        var m = ColorPaletteExtractor.ToLight(new RgbColor(90, 10, 60));
        Assert.True(Math.Max(m.R, Math.Max(m.G, m.B)) > 200);
    }

    [Fact]
    public void EmptyInputStillReturnsAColour()
    {
        var palette = ColorPaletteExtractor.ExtractFromRgba([]);
        Assert.Single(palette);
    }

    [Fact]
    public void ToTripletAlwaysProducesThreeColors()
    {
        var (c0, c1, c2) = ColorPaletteExtractor.ToTriplet([new RgbColor(255, 40, 90)]);
        Assert.Equal(new RgbColor(255, 40, 90), c0);
        Assert.NotEqual(c0, c1);
        Assert.NotEqual(c0, c2);
    }
}

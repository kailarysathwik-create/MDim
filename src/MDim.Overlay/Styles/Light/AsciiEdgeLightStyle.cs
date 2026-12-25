using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Light;

/// <summary>
/// Monospace ASCII character border ( . : - = + * # % @ ) driven by live FFT energy bands.
/// Uses the pre-rendered GlyphAtlas via FillOpacityMask — zero per-frame text layout.
/// </summary>
public sealed class AsciiEdgeLightStyle : ID2DLightStyle
{
    private const string Ramp = " .:-=+*#%@";

    public string Id => "ascii-edge";
    public string DisplayName => "ASCII Edge";
    public string Description => "Monospace border where denser characters track audio energy.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.Ascii;

    private float _phase;
    private float _beatFlash;

    public void Render(in D2DRenderContext ctx)
    {
        var atlas = ctx.Atlas;
        if (atlas is null || !atlas.IsReady)
            return;

        var canvas = ctx.Canvas;
        var frame = ctx.Frame;
        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        if (w <= 40f || h <= 40f)
            return;

        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);
        _phase = (_phase + dt * 0.18f * Math.Clamp(frame.Speed, 0.05f, 4f)) % 1f;
        if (frame.BeatTriggered)
            _beatFlash = 1f;
        else
            _beatFlash = MathF.Max(0f, _beatFlash - dt * 4.5f);

        float power = Math.Clamp(frame.Brightness, 0f, 1.5f);
        if (power <= 0.001f)
            return;

        float cw = atlas.CellWidth;
        float ch = atlas.CellHeight;
        int cols = Math.Max(4, (int)MathF.Floor(w / cw));
        int rows = Math.Max(4, (int)MathF.Floor(h / ch));
        int layers = Math.Clamp((int)MathF.Round(frame.Thickness / 18f), 1, 4);

        var bands = frame.SpectrumBands;
        float bass = Math.Clamp(frame.BassLevel, 0f, 1f);

        atlas.BeginBatch(canvas, out var prevMode);
        try
        {
            for (int layer = 0; layer < layers; layer++)
            {
                float layerFalloff = 1f - (layer / (float)Math.Max(1, layers)) * 0.65f;
                float yTop = layer * ch;
                float yBot = h - (layer + 1) * ch;
                float xLeft = layer * cw;
                float xRight = w - (layer + 1) * cw;

                // Top & bottom borders
                for (int c = layer; c < cols - layer; c++)
                {
                    float norm = c / (float)cols;
                    float band = SampleBand(bands, norm, bass);
                    float energy = ComputeEnergy(norm, band, bass, _beatFlash, layerFalloff, _phase);
                    char glyph = RampChar(energy);
                    if (glyph == ' ') continue;

                    var colorTop = FlowLightStyle.SampleTriplet(frame.Color0, frame.Color1, frame.Color2, norm * 0.5f + _phase);
                    float alphaTop = Math.Clamp((0.35f + energy * 0.65f) * layerFalloff * power, 0f, 1f);
                    atlas.DrawChar(canvas, glyph, c * cw, yTop, cw, ch, new Color4(colorTop.Rf, colorTop.Gf, colorTop.Bf, alphaTop));

                    var colorBot = FlowLightStyle.SampleTriplet(frame.Color0, frame.Color1, frame.Color2, 0.5f + (1f - norm) * 0.5f + _phase);
                    atlas.DrawChar(canvas, glyph, c * cw, yBot, cw, ch, new Color4(colorBot.Rf, colorBot.Gf, colorBot.Bf, alphaTop));
                }

                // Left & right borders (skip corners already drawn by top/bottom)
                for (int r = layer + 1; r < rows - layer - 1; r++)
                {
                    float norm = r / (float)rows;
                    float band = SampleBand(bands, 1f - norm, bass);
                    float energy = ComputeEnergy(norm + 0.37f, band, bass, _beatFlash, layerFalloff, _phase);
                    char glyph = RampChar(energy);
                    if (glyph == ' ') continue;

                    var colorLeft = FlowLightStyle.SampleTriplet(frame.Color0, frame.Color1, frame.Color2, 0.75f + (1f - norm) * 0.25f + _phase);
                    float alpha = Math.Clamp((0.35f + energy * 0.65f) * layerFalloff * power, 0f, 1f);
                    atlas.DrawChar(canvas, glyph, xLeft, r * ch, cw, ch, new Color4(colorLeft.Rf, colorLeft.Gf, colorLeft.Bf, alpha));

                    var colorRight = FlowLightStyle.SampleTriplet(frame.Color0, frame.Color1, frame.Color2, 0.25f + norm * 0.25f + _phase);
                    atlas.DrawChar(canvas, glyph, xRight, r * ch, cw, ch, new Color4(colorRight.Rf, colorRight.Gf, colorRight.Bf, alpha));
                }
            }
        }
        finally
        {
            atlas.EndBatch(canvas, prevMode);
        }
    }

    private static float SampleBand(float[]? bands, float norm, float bassFallback)
    {
        if (bands is null || bands.Length == 0)
            return bassFallback;

        // Mirror spectrum symmetrically from center so both halves look musical.
        float sym = MathF.Abs(norm * 2f - 1f);
        int idx = Math.Clamp((int)(sym * (bands.Length - 1)), 0, bands.Length - 1);
        return bands[idx];
    }

    private static float ComputeEnergy(
        float pos,
        float band,
        float bass,
        float beatFlash,
        float layerFalloff,
        float phase)
    {
        float wave = 0.5f + 0.5f * MathF.Sin((pos + phase) * MathF.PI * 6f);
        float e = (0.14f + band * 0.58f + bass * 0.28f + wave * 0.14f + beatFlash * 0.25f) * layerFalloff;
        return Math.Clamp(e, 0f, 1f);
    }

    private static char RampChar(float energy)
    {
        int idx = Math.Clamp((int)MathF.Round(energy * (Ramp.Length - 1)), 0, Ramp.Length - 1);
        return Ramp[idx];
    }
}

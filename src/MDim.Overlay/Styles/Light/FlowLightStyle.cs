using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DCommon.AlphaMode;

namespace MDim.Overlay.Styles.Light;

/// <summary>
/// Ultra-fast orbiting 3-colour edge glow.
/// Pre-renders 4 tiny alpha-faded RGBA edge strip bitmaps (only refreshed ~10 Hz or on palette change)
/// and draws them with plain hardware textured quads — zero PushLayer/PopLayer passes, zero per-frame allocations.
/// </summary>
public sealed class FlowLightStyle : ID2DLightStyle, IDisposable
{
    public string Id => "flow";
    public string DisplayName => "Flow";
    public string Description => "Three-colour glow orbiting around the screen edges, pulsing with bass.";
    public bool IsAnimated => true;

    private const int StripLen = 192;
    private const int StripThick = 48;

    private float _phase;
    private float _beatFlash;
    private float _cachedPhase = -1f;
    private RgbColor _c0, _c1, _c2;
    private bool _disposed;

    private ID2D1Bitmap1? _texTop;
    private ID2D1Bitmap1? _texRight;
    private ID2D1Bitmap1? _texBottom;
    private ID2D1Bitmap1? _texLeft;

    private readonly byte[] _bufTop = new byte[StripLen * StripThick * 4];
    private readonly byte[] _bufRight = new byte[StripThick * StripLen * 4];
    private readonly byte[] _bufBottom = new byte[StripLen * StripThick * 4];
    private readonly byte[] _bufLeft = new byte[StripThick * StripLen * 4];
    private static readonly float[] AlphaLut = BuildAlphaLut();

    private static float[] BuildAlphaLut()
    {
        var lut = new float[StripThick];
        for (int i = 0; i < StripThick; i++)
        {
            float t = i / (float)(StripThick - 1);
            // Smooth exponential falloff matching the original 4-stop alpha mask (1.0 -> 0.46 -> 0.14 -> 0.0)
            lut[i] = t <= 0.30f
                ? 1.0f - (t / 0.30f) * 0.54f
                : t <= 0.68f
                    ? 0.46f - ((t - 0.30f) / 0.38f) * 0.32f
                    : MathF.Max(0f, 0.14f * (1f - (t - 0.68f) / 0.32f));
        }
        return lut;
    }

    public void Render(in D2DRenderContext ctx)
    {
        var canvas = ctx.Canvas;
        var frame = ctx.Frame;
        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        if (w <= 2f || h <= 2f)
            return;

        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);
        float speed = Math.Clamp(frame.Speed, 0.05f, 4f);
        float bass = Math.Clamp(frame.BassLevel, 0f, 1f);

        _phase = (_phase + dt * 0.14f * speed) % 1f;
        if (frame.BeatTriggered)
            _beatFlash = 1f;
        else
            _beatFlash = MathF.Max(0f, _beatFlash - dt * 3.8f);

        float power = Math.Clamp(frame.Brightness, 0f, 2.4f);
        if (power <= 0.001f)
            return;

        float audioBoost = 0.55f + bass * 0.65f + _beatFlash * 0.35f;
        float bloomSpread = frame.NightModeActive ? 2.65f : 1.9f;
        float maxDepth = frame.NightModeActive ? 280f : 160f;
        float baseDepth = Math.Clamp(frame.Thickness, 6f, maxDepth) * (0.85f + bass * 0.55f + _beatFlash * 0.25f);
        float shift = frame.NightModeActive ? MathF.Sin((float)(frame.ElapsedSeconds * 0.06)) * 0.03f : 0f;

        EnsureTextures(canvas, frame.Color0, frame.Color1, frame.Color2, (_phase + shift + 1f) % 1f);

        // 3 smooth layered passes using zero-cost hardware bitmap quads (NO PushLayer!)
        DrawEdgePass(canvas, w, h, baseDepth * bloomSpread, Math.Clamp((frame.NightModeActive ? 0.42f : 0.32f) * power * audioBoost, 0f, 1f));
        DrawEdgePass(canvas, w, h, baseDepth * (frame.NightModeActive ? 1.25f : 1.0f), Math.Clamp(0.58f * power * audioBoost, 0f, 1f));
        DrawEdgePass(canvas, w, h, Math.Max(4f, baseDepth * 0.28f), Math.Clamp(0.86f * power * (0.8f + bass * 0.35f), 0f, 1f));
    }

    private void DrawEdgePass(ID2D1DeviceContext canvas, float w, float h, float depth, float alpha)
    {
        depth = Math.Min(depth, Math.Min(w, h) * 0.44f);
        if (depth <= 0.5f || alpha <= 0.005f || _texTop is null)
            return;

        canvas.DrawBitmap(_texTop, new Rect(0, 0, w, depth), alpha, BitmapInterpolationMode.Linear, new Rect(0, 0, StripLen, StripThick));
        canvas.DrawBitmap(_texRight!, new Rect(w - depth, 0, depth, h), alpha, BitmapInterpolationMode.Linear, new Rect(0, 0, StripThick, StripLen));
        canvas.DrawBitmap(_texBottom!, new Rect(0, h - depth, w, depth), alpha, BitmapInterpolationMode.Linear, new Rect(0, 0, StripLen, StripThick));
        canvas.DrawBitmap(_texLeft!, new Rect(0, 0, depth, h), alpha, BitmapInterpolationMode.Linear, new Rect(0, 0, StripThick, StripLen));
    }

    private void EnsureTextures(ID2D1DeviceContext canvas, RgbColor c0, RgbColor c1, RgbColor c2, float phase)
    {
        if (_texTop is not null && c0 == _c0 && c1 == _c1 && c2 == _c2 && Math.Abs(phase - _cachedPhase) < 0.012f)
            return;

        _c0 = c0; _c1 = c1; _c2 = c2;
        _cachedPhase = phase;

        // Top: (0,0) -> (w,0), t in [0.00..0.25], alpha fades top->bottom
        FillHorizontal(_bufTop, 0.00f, 0.25f, phase, c0, c1, c2, flipVertical: false);
        // Bottom: (0,h) -> (w,h), t in [0.75..0.50], alpha fades bottom->top
        FillHorizontal(_bufBottom, 0.75f, 0.50f, phase, c0, c1, c2, flipVertical: true);
        // Right: (w,0) -> (w,h), t in [0.25..0.50], alpha fades right->left
        FillVertical(_bufRight, 0.25f, 0.50f, phase, c0, c1, c2, flipHorizontal: true);
        // Left: (0,0) -> (0,h), t in [1.00..0.75], alpha fades left->right
        FillVertical(_bufLeft, 1.00f, 0.75f, phase, c0, c1, c2, flipHorizontal: false);

        UploadOrCreate(canvas, ref _texTop, _bufTop, StripLen, StripThick);
        UploadOrCreate(canvas, ref _texBottom, _bufBottom, StripLen, StripThick);
        UploadOrCreate(canvas, ref _texRight, _bufRight, StripThick, StripLen);
        UploadOrCreate(canvas, ref _texLeft, _bufLeft, StripThick, StripLen);
    }

    private static void FillHorizontal(byte[] buf, float tStart, float tEnd, float phase, RgbColor c0, RgbColor c1, RgbColor c2, bool flipVertical)
    {
        for (int x = 0; x < StripLen; x++)
        {
            var col = SampleTriplet(c0, c1, c2, tStart + (tEnd - tStart) * (x / (float)(StripLen - 1)) + phase);
            for (int y = 0; y < StripThick; y++)
            {
                float a = AlphaLut[flipVertical ? (StripThick - 1 - y) : y];
                int idx = (y * StripLen + x) * 4;
                buf[idx + 0] = (byte)(col.B * a);
                buf[idx + 1] = (byte)(col.G * a);
                buf[idx + 2] = (byte)(col.R * a);
                buf[idx + 3] = (byte)(255f * a);
            }
        }
    }

    private static void FillVertical(byte[] buf, float tStart, float tEnd, float phase, RgbColor c0, RgbColor c1, RgbColor c2, bool flipHorizontal)
    {
        for (int y = 0; y < StripLen; y++)
        {
            var col = SampleTriplet(c0, c1, c2, tStart + (tEnd - tStart) * (y / (float)(StripLen - 1)) + phase);
            for (int x = 0; x < StripThick; x++)
            {
                float a = AlphaLut[flipHorizontal ? (StripThick - 1 - x) : x];
                int idx = (y * StripThick + x) * 4;
                buf[idx + 0] = (byte)(col.B * a);
                buf[idx + 1] = (byte)(col.G * a);
                buf[idx + 2] = (byte)(col.R * a);
                buf[idx + 3] = (byte)(255f * a);
            }
        }
    }

    private static void UploadOrCreate(ID2D1DeviceContext canvas, ref ID2D1Bitmap1? bmp, byte[] data, int w, int h)
    {
        uint pitch = (uint)(w * 4);
        unsafe
        {
            fixed (byte* ptr = data)
            {
                if (bmp is null)
                {
                    var props = new BitmapProperties1(
                        new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
                        96f, 96f, BitmapOptions.None);
                    bmp = canvas.CreateBitmap(new SizeI(w, h), (IntPtr)ptr, pitch, props);
                }
                else
                {
                    bmp.CopyFromMemory((IntPtr)ptr, pitch);
                }
            }
        }
    }

    internal static RgbColor SampleTriplet(RgbColor c0, RgbColor c1, RgbColor c2, float t)
    {
        t -= MathF.Floor(t);
        float scaled = t * 3f;
        if (scaled < 1f) return RgbColor.Lerp(c0, c1, scaled);
        if (scaled < 2f) return RgbColor.Lerp(c1, c2, scaled - 1f);
        return RgbColor.Lerp(c2, c0, scaled - 2f);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _texTop?.Dispose();
        _texRight?.Dispose();
        _texBottom?.Dispose();
        _texLeft?.Dispose();
    }
}

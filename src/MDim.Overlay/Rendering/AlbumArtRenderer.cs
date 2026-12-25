using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using MDim.Core.Palette;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MDim.Overlay.Rendering;

/// <summary>
/// Renders centered, bass-reactive rounded album art with title/artist when a track
/// has no synced lyrics (preventing out-of-sync guessed lyrics on tracks like regional songs).
/// Decodes the cover image once per track into a cached ID2D1Bitmap1.
/// </summary>
public sealed class AlbumArtRenderer : IDisposable
{
    private byte[]? _lastBytesRef;
    private ID2D1Bitmap1? _bitmap;
    private int _bmpWidth;
    private int _bmpHeight;
    private float _beatPulse;
    private float _fadeAlpha;

    public void EnsureBitmap(ID2D1DeviceContext ctx, byte[]? imageBytes)
    {
        if (ReferenceEquals(imageBytes, _lastBytesRef))
            return;

        _lastBytesRef = imageBytes;
        _bitmap?.Dispose();
        _bitmap = null;
        _bmpWidth = 0;
        _bmpHeight = 0;

        if (imageBytes is null || imageBytes.Length == 0)
            return;

        try
        {
            var decoded = DecodeToBgra(imageBytes);
            if (decoded is null)
                return;

            var (pixels, width, height) = decoded.Value;
            var props = new BitmapProperties1(
                new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                96f,
                96f,
                BitmapOptions.None);

            unsafe
            {
                fixed (byte* ptr = pixels)
                {
                    _bitmap = ctx.CreateBitmap(new SizeI(width, height), (IntPtr)ptr, (uint)(width * 4), props);
                }
            }
            _bmpWidth = width;
            _bmpHeight = height;
        }
        catch
        {
            _bitmap = null;
        }
    }

    public void Render(
        in D2DRenderContext ctx,
        byte[]? imageBytes,
        string? title,
        string? artist,
        bool active)
    {
        var frame = ctx.Frame;
        float dt = Math.Max(0.001f, frame.DeltaSeconds);

        float targetFade = active ? frame.LyricOpacity : 0f;
        float fadeStep = dt / 0.35f;
        _fadeAlpha = _fadeAlpha < targetFade
            ? Math.Min(targetFade, _fadeAlpha + fadeStep)
            : Math.Max(targetFade, _fadeAlpha - fadeStep);

        if (_fadeAlpha <= 0.01f)
            return;

        if (frame.BeatTriggered)
            _beatPulse = 1f;
        else
            _beatPulse = Math.Max(0f, _beatPulse - dt * 4.2f);

        EnsureBitmap(ctx.Canvas, imageBytes);

        float minDim = Math.Min(frame.ViewportWidth, frame.ViewportHeight);
        float baseSize = Math.Clamp(minDim * 0.25f * Math.Clamp(frame.LyricSizeScale, 0.7f, 1.55f), 170f, 360f);
        float beatScale = frame.MotionIntensity == MDim.Core.Styles.MotionIntensity.Off
            ? 1f
            : 1f + frame.BassLevel * 0.025f + _beatPulse * 0.032f;
        float artSize = baseSize * beatScale;

        float floatY = frame.MotionIntensity == MDim.Core.Styles.MotionIntensity.Off
            ? 0f
            : MathF.Sin((float)(frame.ElapsedSeconds * 0.9)) * 6f;

        float cx = frame.WorkAreaCenterX;
        float cy = frame.WorkAreaCenterY + frame.LyricVerticalPosition * (frame.ViewportHeight * 0.30f) + floatY;
        float left = cx - artSize * 0.5f;
        float top = cy - artSize * 0.5f - 18f;
        float radius = Math.Clamp(artSize * 0.095f, 16f, 32f);

        var c0 = frame.Color0;
        var c1 = frame.Color1;

        // 1. Soft palette-colored halo bloom behind the album cover
        float haloR = artSize * (0.86f + frame.BassLevel * 0.14f + _beatPulse * 0.08f);
        var haloCenter = new Vector2(cx, top + artSize * 0.5f);
        GradientStop[] haloStops =
        [
            new(0.0f, new Color4(c0.R / 255f, c0.G / 255f, c0.B / 255f, 0.44f * _fadeAlpha)),
            new(0.55f, new Color4(c1.R / 255f, c1.G / 255f, c1.B / 255f, 0.18f * _fadeAlpha)),
            new(1.0f, new Color4(0f, 0f, 0f, 0f))
        ];
        using (var stopCol = ctx.Canvas.CreateGradientStopCollection(haloStops, Gamma.Linear, ExtendMode.Clamp))
        using (var haloBrush = ctx.Canvas.CreateRadialGradientBrush(
            new RadialGradientBrushProperties(haloCenter, Vector2.Zero, haloR, haloR), stopCol))
        {
            ctx.Canvas.FillEllipse(new Ellipse(haloCenter, haloR, haloR), haloBrush);
        }

        // 2. Soft dark elevation drop shadow
        using (var shadowBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.48f * _fadeAlpha)))
        {
            var shadowRect = new RoundedRectangle(new System.Drawing.RectangleF(left, top + 12f, artSize, artSize), radius, radius);
            ctx.Canvas.FillRoundedRectangle(shadowRect, shadowBrush);
        }

        // 3. Rounded album artwork (or subtle vinyl-style fallback tile when player gives no thumbnail)
        var cardRect = new RoundedRectangle(new System.Drawing.RectangleF(left, top, artSize, artSize), radius, radius);
        if (_bitmap is not null && _bmpWidth > 0 && _bmpHeight > 0)
        {
            using var roundedGeo = ctx.Canvas.Factory.CreateRoundedRectangleGeometry(cardRect);
            using var layer = ctx.Canvas.CreateLayer();
            ctx.Canvas.PushLayer(new LayerParameters1
            {
                ContentBounds = new Rect(left - 2f, top - 2f, artSize + 4f, artSize + 4f),
                GeometricMask = roundedGeo,
                Opacity = _fadeAlpha
            }, layer);

            // Center-crop cover art to square
            float srcSide = Math.Min(_bmpWidth, _bmpHeight);
            float sx = (_bmpWidth - srcSide) * 0.5f;
            float sy = (_bmpHeight - srcSide) * 0.5f;
            ctx.Canvas.DrawBitmap(
                _bitmap,
                new Rect(left, top, artSize, artSize),
                1f,
                Vortice.Direct2D1.BitmapInterpolationMode.Linear,
                new Rect(sx, sy, srcSide, srcSide));

            ctx.Canvas.PopLayer();
        }
        else
        {
            using var fallbackBrush = ctx.Canvas.CreateSolidColorBrush(
                new Color4(c0.R / 255f * 0.25f, c0.G / 255f * 0.25f, c0.B / 255f * 0.25f, 0.85f * _fadeAlpha));
            ctx.Canvas.FillRoundedRectangle(cardRect, fallbackBrush);
            DrawFallbackGlyph(in ctx, cx, top + artSize * 0.5f, artSize * 0.36f, c0, _fadeAlpha);
        }

        // 4. Delicate translucent rim border
        using (var rimBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.22f * _fadeAlpha)))
        {
            ctx.Canvas.DrawRoundedRectangle(cardRect, rimBrush, 1.5f);
        }

        // 5. Crisp Track Title & Artist beneath cover art
        float textTop = top + artSize + 20f;
        float maxTextW = Math.Clamp(frame.ViewportWidth * 0.56f, 280f, 760f);

        if (!string.IsNullOrWhiteSpace(title) && ctx.Fonts is not null)
        {
            float titleSize = Math.Clamp(22f * Math.Clamp(frame.LyricSizeScale, 0.8f, 1.3f), 19f, 32f);
            string family = ctx.Fonts.PickFamilyForText(title, isDisplay: true);
            using var titleFormat = ctx.Fonts.CreateFormat(
                family,
                titleSize,
                FontWeight.Bold,
                TextAlignment.Center,
                ParagraphAlignment.Near,
                WordWrapping.NoWrap);
            using var trim = ctx.DWrite.CreateEllipsisTrimmingSign(titleFormat);
            titleFormat.SetTrimming(new Trimming { Granularity = TrimmingGranularity.Character }, trim);

            using var shadowBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.65f * _fadeAlpha));
            using var titleBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(0.97f, 0.96f, 0.99f, 0.96f * _fadeAlpha));
            ctx.Canvas.DrawText(title, titleFormat, new Rect(cx - maxTextW * 0.5f, textTop + 1.5f, maxTextW, titleSize * 1.45f), shadowBrush);
            ctx.Canvas.DrawText(title, titleFormat, new Rect(cx - maxTextW * 0.5f, textTop, maxTextW, titleSize * 1.45f), titleBrush);
            textTop += titleSize * 1.35f;
        }

        if (!string.IsNullOrWhiteSpace(artist) && ctx.Fonts is not null)
        {
            float artistSize = Math.Clamp(14.5f * Math.Clamp(frame.LyricSizeScale, 0.85f, 1.25f), 13f, 20f);
            string family = ctx.Fonts.PickFamilyForText(artist, isDisplay: false);
            using var artistFormat = ctx.Fonts.CreateFormat(
                family,
                artistSize,
                FontWeight.Medium,
                TextAlignment.Center,
                ParagraphAlignment.Near,
                WordWrapping.NoWrap);
            using var trim = ctx.DWrite.CreateEllipsisTrimmingSign(artistFormat);
            artistFormat.SetTrimming(new Trimming { Granularity = TrimmingGranularity.Character }, trim);

            using var artistBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(0.84f, 0.82f, 0.88f, 0.72f * _fadeAlpha));
            ctx.Canvas.DrawText(artist, artistFormat, new Rect(cx - maxTextW * 0.5f, textTop, maxTextW, artistSize * 1.5f), artistBrush);
        }
    }

    private static void DrawFallbackGlyph(in D2DRenderContext ctx, float cx, float cy, float size, RgbColor c0, float alpha)
    {
        using var fmt = ctx.DWrite.CreateTextFormat("Segoe UI Symbol", FontWeight.Normal, FontStyle.Normal, size);
        fmt.TextAlignment = TextAlignment.Center;
        fmt.ParagraphAlignment = ParagraphAlignment.Center;
        using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(c0.R / 255f, c0.G / 255f, c0.B / 255f, 0.9f * alpha));
        ctx.Canvas.DrawText("\u266B", fmt, new Rect(cx - size, cy - size, size * 2f, size * 2f), brush);
    }

    private static (byte[] Pixels, int Width, int Height)? DecodeToBgra(byte[] encoded)
    {
        using var stream = new InMemoryRandomAccessStream();
        stream.WriteAsync(encoded.AsBuffer()).AsTask().GetAwaiter().GetResult();
        stream.Seek(0);

        var decoder = BitmapDecoder.CreateAsync(stream).AsTask().GetAwaiter().GetResult();
        var transform = new BitmapTransform
        {
            InterpolationMode = Windows.Graphics.Imaging.BitmapInterpolationMode.Linear
        };
        var pixelData = decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            transform,
            ExifOrientationMode.RespectExifOrientation,
            ColorManagementMode.DoNotColorManage).AsTask().GetAwaiter().GetResult();

        byte[] bytes = pixelData.DetachPixelData();
        return (bytes, (int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight);
    }

    public void Dispose()
    {
        _bitmap?.Dispose();
        _bitmap = null;
        _lastBytesRef = null;
    }
}

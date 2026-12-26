using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using MDim.Core.Palette;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace MDim.Overlay.Rendering;

/// <summary>
/// Renders centered, bass-reactive rounded album art with title/artist when a track
/// has no synced lyrics. Caches the decoded bitmap, text layouts, and brushes once per track
/// for zero per-frame allocations and silky 60 fps.
/// </summary>
public sealed class AlbumArtRenderer : IDisposable
{
    private byte[]? _lastBytesRef;
    private ID2D1Bitmap1? _bitmap;
    private int _bmpWidth;
    private int _bmpHeight;
    private float _beatPulse;
    private float _fadeAlpha;

    private string _cachedTitle = string.Empty;
    private float _cachedTitleSize;
    private float _cachedTextW;
    private IDWriteTextFormat? _titleFmt;
    private IDWriteTextLayout? _titleLayout;

    private string _cachedArtist = string.Empty;
    private float _cachedArtistSize;
    private IDWriteTextFormat? _artistFmt;
    private IDWriteTextLayout? _artistLayout;

    private ID2D1SolidColorBrush? _shadowBrush;
    private ID2D1SolidColorBrush? _rimBrush;
    private ID2D1SolidColorBrush? _titleBrush;
    private ID2D1SolidColorBrush? _artistBrush;
    private ID2D1SolidColorBrush? _fallbackBrush;
    private ID2D1GradientStopCollection? _haloStops;
    private ID2D1RadialGradientBrush? _haloBrush;
    private RgbColor _haloC0;
    private RgbColor _haloC1;

    private ID2D1Layer? _clipLayer;
    private float _cachedGeoX, _cachedGeoY, _cachedGeoSize, _cachedGeoR;
    private ID2D1RoundedRectangleGeometry? _roundedGeo;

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
                96f, 96f, BitmapOptions.None);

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

        if (frame.BeatTriggered) _beatPulse = 1f;
        else _beatPulse = Math.Max(0f, _beatPulse - dt * 4.2f);

        EnsureBitmap(ctx.Canvas, imageBytes);
        EnsureBrushes(ctx.Canvas, frame.Color0, frame.Color1);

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

        // 1. Cached halo bloom behind cover art
        float haloR = artSize * (0.86f + frame.BassLevel * 0.14f + _beatPulse * 0.08f);
        var haloCenter = new Vector2(cx, top + artSize * 0.5f);
        _haloBrush!.Center = haloCenter;
        _haloBrush.RadiusX = haloR;
        _haloBrush.RadiusY = haloR;
        _haloBrush.Opacity = _fadeAlpha;
        ctx.Canvas.FillEllipse(new Ellipse(haloCenter, haloR, haloR), _haloBrush);

        // 2. Soft dark elevation drop shadow
        _shadowBrush!.Color = new Color4(0f, 0f, 0f, 0.48f * _fadeAlpha);
        ctx.Canvas.FillRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(left, top + 12f, artSize, artSize), radius, radius), _shadowBrush);

        // 3. Rounded album artwork (cached mask geometry & layer)
        var cardRect = new RoundedRectangle(new System.Drawing.RectangleF(left, top, artSize, artSize), radius, radius);
        if (_bitmap is not null && _bmpWidth > 0 && _bmpHeight > 0)
        {
            if (_roundedGeo is null || Math.Abs(left - _cachedGeoX) > 0.5f || Math.Abs(top - _cachedGeoY) > 0.5f ||
                Math.Abs(artSize - _cachedGeoSize) > 0.5f || Math.Abs(radius - _cachedGeoR) > 0.5f)
            {
                _roundedGeo?.Dispose();
                _cachedGeoX = left; _cachedGeoY = top; _cachedGeoSize = artSize; _cachedGeoR = radius;
                _roundedGeo = ctx.Canvas.Factory.CreateRoundedRectangleGeometry(cardRect);
            }
            _clipLayer ??= ctx.Canvas.CreateLayer();
            ctx.Canvas.PushLayer(new LayerParameters1
            {
                ContentBounds = new Rect(left - 2f, top - 2f, artSize + 4f, artSize + 4f),
                GeometricMask = _roundedGeo,
                Opacity = _fadeAlpha
            }, _clipLayer);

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
            _fallbackBrush!.Color = new Color4(frame.Color0.R / 255f * 0.25f, frame.Color0.G / 255f * 0.25f, frame.Color0.B / 255f * 0.25f, 0.85f * _fadeAlpha);
            ctx.Canvas.FillRoundedRectangle(cardRect, _fallbackBrush);
        }

        // 4. Crisp translucent rim border
        _rimBrush!.Color = new Color4(1f, 1f, 1f, 0.22f * _fadeAlpha);
        ctx.Canvas.DrawRoundedRectangle(cardRect, _rimBrush, 1.5f);

        // 5. Cached Track Title & Artist beneath cover art
        float textTop = top + artSize + 20f;
        float maxTextW = Math.Clamp(frame.ViewportWidth * 0.56f, 280f, 760f);

        if (!string.IsNullOrWhiteSpace(title) && ctx.Fonts is not null)
        {
            float titleSize = Math.Clamp(22f * Math.Clamp(frame.LyricSizeScale, 0.8f, 1.3f), 19f, 32f);
            if (_titleLayout is null || !string.Equals(title, _cachedTitle, StringComparison.Ordinal) ||
                Math.Abs(titleSize - _cachedTitleSize) > 0.5f || Math.Abs(maxTextW - _cachedTextW) > 4f)
            {
                _titleLayout?.Dispose(); _titleFmt?.Dispose();
                _cachedTitle = title; _cachedTitleSize = titleSize; _cachedTextW = maxTextW;
                string fam = ctx.Fonts.PickFamilyForText(title, isDisplay: true);
                _titleFmt = ctx.Fonts.CreateFormat(fam, titleSize, FontWeight.Bold, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.NoWrap);
                using var trim = ctx.DWrite.CreateEllipsisTrimmingSign(_titleFmt);
                _titleFmt.SetTrimming(new Trimming { Granularity = TrimmingGranularity.Character }, trim);
                _titleLayout = ctx.DWrite.CreateTextLayout(title, _titleFmt, maxTextW, titleSize * 1.45f);
            }

            _shadowBrush.Color = new Color4(0f, 0f, 0f, 0.65f * _fadeAlpha);
            _titleBrush!.Color = new Color4(0.97f, 0.96f, 0.99f, 0.96f * _fadeAlpha);
            ctx.Canvas.DrawTextLayout(new Vector2(cx - maxTextW * 0.5f, textTop + 1.5f), _titleLayout, _shadowBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(new Vector2(cx - maxTextW * 0.5f, textTop), _titleLayout, _titleBrush, DrawTextOptions.None);
            textTop += titleSize * 1.35f;
        }

        if (!string.IsNullOrWhiteSpace(artist) && ctx.Fonts is not null)
        {
            float artistSize = Math.Clamp(14.5f * Math.Clamp(frame.LyricSizeScale, 0.85f, 1.25f), 13f, 20f);
            if (_artistLayout is null || !string.Equals(artist, _cachedArtist, StringComparison.Ordinal) ||
                Math.Abs(artistSize - _cachedArtistSize) > 0.5f)
            {
                _artistLayout?.Dispose(); _artistFmt?.Dispose();
                _cachedArtist = artist; _cachedArtistSize = artistSize;
                string fam = ctx.Fonts.PickFamilyForText(artist, isDisplay: false);
                _artistFmt = ctx.Fonts.CreateFormat(fam, artistSize, FontWeight.Medium, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.NoWrap);
                using var trim = ctx.DWrite.CreateEllipsisTrimmingSign(_artistFmt);
                _artistFmt.SetTrimming(new Trimming { Granularity = TrimmingGranularity.Character }, trim);
                _artistLayout = ctx.DWrite.CreateTextLayout(artist, _artistFmt, maxTextW, artistSize * 1.5f);
            }

            _artistBrush!.Color = new Color4(0.84f, 0.82f, 0.88f, 0.72f * _fadeAlpha);
            ctx.Canvas.DrawTextLayout(new Vector2(cx - maxTextW * 0.5f, textTop), _artistLayout, _artistBrush, DrawTextOptions.None);
        }
    }

    private void EnsureBrushes(ID2D1DeviceContext canvas, RgbColor c0, RgbColor c1)
    {
        _shadowBrush ??= canvas.CreateSolidColorBrush(new Color4(0, 0, 0, 0.5f));
        _rimBrush ??= canvas.CreateSolidColorBrush(new Color4(1, 1, 1, 0.22f));
        _titleBrush ??= canvas.CreateSolidColorBrush(new Color4(0.97f, 0.96f, 0.99f, 0.96f));
        _artistBrush ??= canvas.CreateSolidColorBrush(new Color4(0.84f, 0.82f, 0.88f, 0.72f));
        _fallbackBrush ??= canvas.CreateSolidColorBrush(new Color4(0.15f, 0.12f, 0.2f, 0.85f));

        if (_haloBrush is null || c0 != _haloC0 || c1 != _haloC1)
        {
            _haloBrush?.Dispose(); _haloStops?.Dispose();
            _haloC0 = c0; _haloC1 = c1;
            GradientStop[] stops =
            [
                new(0.0f, new Color4(c0.R / 255f, c0.G / 255f, c0.B / 255f, 0.44f)),
                new(0.55f, new Color4(c1.R / 255f, c1.G / 255f, c1.B / 255f, 0.18f)),
                new(1.0f, new Color4(0f, 0f, 0f, 0f))
            ];
            _haloStops = canvas.CreateGradientStopCollection(stops, Gamma.Linear, ExtendMode.Clamp);
            _haloBrush = canvas.CreateRadialGradientBrush(new RadialGradientBrushProperties(Vector2.Zero, Vector2.Zero, 100f, 100f), _haloStops);
        }
    }

    private static (byte[] Pixels, int Width, int Height)? DecodeToBgra(byte[] encoded)
    {
        using var ms = new MemoryStream(encoded, writable: false);
        using var img = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: false);
        int w = img.Width;
        int h = img.Height;
        if (w <= 0 || h <= 0)
            return null;

        using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.DrawImage(img, 0, 0, w, h);
        }

        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            int stride = w * 4;
            var pixels = new byte[stride * h];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * stride, stride);
            }
            return (pixels, w, h);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    public void Dispose()
    {
        _bitmap?.Dispose(); _bitmap = null; _lastBytesRef = null;
        _roundedGeo?.Dispose(); _clipLayer?.Dispose();
        _titleLayout?.Dispose(); _titleFmt?.Dispose();
        _artistLayout?.Dispose(); _artistFmt?.Dispose();
        _shadowBrush?.Dispose(); _rimBrush?.Dispose(); _titleBrush?.Dispose(); _artistBrush?.Dispose(); _fallbackBrush?.Dispose();
        _haloBrush?.Dispose(); _haloStops?.Dispose();
    }
}

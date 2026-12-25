using System.Numerics;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DCommon.AlphaMode;
using PixelFormat = Vortice.DCommon.PixelFormat;

namespace MDim.Overlay.Rendering;

/// <summary>
/// Pre-rendered monospace ASCII glyph atlas (0x20..0x7E) stored in a single GPU bitmap.
/// ASCII styles blit cells via FillOpacityMask with a reused solid brush — zero per-frame text layout.
/// </summary>
public sealed class GlyphAtlas : IDisposable
{
    public const int FirstChar = 32;  // ' '
    public const int LastChar = 126;  // '~'
    public const int CharCount = LastChar - FirstChar + 1;

    private const int Columns = 16;
    private const int Rows = (CharCount + Columns - 1) / Columns;

    private readonly float _cellWidth;
    private readonly float _cellHeight;
    private readonly Rect[] _sourceRects = new Rect[CharCount];

    private ID2D1Bitmap1? _atlasBitmap;
    private ID2D1SolidColorBrush? _scratchBrush;
    private bool _disposed;

    public float CellWidth => _cellWidth;
    public float CellHeight => _cellHeight;
    public bool IsReady => _atlasBitmap is not null;

    public GlyphAtlas(ID2D1DeviceContext targetContext, IDWriteFactory dwrite, BundledFonts? bundledFonts = null, float fontSize = 18f)
    {
        _cellWidth = MathF.Ceiling(fontSize * 0.64f);
        _cellHeight = MathF.Ceiling(fontSize * 1.18f);

        Build(targetContext, dwrite, bundledFonts, fontSize);
    }

    private void Build(ID2D1DeviceContext targetContext, IDWriteFactory dwrite, BundledFonts? bundledFonts, float fontSize)
    {
        float atlasW = _cellWidth * Columns;
        float atlasH = _cellHeight * Rows;
        float dpi = 96f;
        targetContext.GetDpi(out float dpiX, out float dpiY);
        if (dpiX > 0) dpi = dpiX;

        int pixelW = Math.Max(1, (int)MathF.Ceiling(atlasW * (dpi / 96f)));
        int pixelH = Math.Max(1, (int)MathF.Ceiling(atlasH * (dpi / 96f)));

        var bmpProps = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
            dpi,
            dpi,
            BitmapOptions.Target);

        _atlasBitmap = targetContext.CreateBitmap(new SizeI(pixelW, pixelH), IntPtr.Zero, 0, bmpProps);

        using var format = bundledFonts is not null && bundledFonts.HasFamily(BundledFonts.AsciiMono)
            ? bundledFonts.CreateFormat(BundledFonts.AsciiMono, fontSize, FontWeight.SemiBold, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.NoWrap)
            : dwrite.CreateTextFormat(PickMonospaceFont(dwrite), null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, fontSize, "en-US");

        format.TextAlignment = TextAlignment.Center;
        format.ParagraphAlignment = ParagraphAlignment.Center;
        format.WordWrapping = WordWrapping.NoWrap;

        var previousTarget = targetContext.Target;
        using var white = targetContext.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));

        targetContext.Target = _atlasBitmap;
        targetContext.BeginDraw();
        targetContext.Clear(new Color4(0f, 0f, 0f, 0f));

        for (int i = 0; i < CharCount; i++)
        {
            int col = i % Columns;
            int row = i / Columns;
            var rect = new Rect(col * _cellWidth, row * _cellHeight, _cellWidth, _cellHeight);
            _sourceRects[i] = rect;

            char c = (char)(FirstChar + i);
            if (c == ' ')
                continue;

            targetContext.DrawText(c.ToString(), format, rect, white, DrawTextOptions.Clip);
        }

        targetContext.EndDraw();
        targetContext.Target = previousTarget;

        _scratchBrush = targetContext.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));
    }

    public void BeginBatch(ID2D1DeviceContext canvas, out AntialiasMode previousMode)
    {
        previousMode = canvas.AntialiasMode;
        canvas.AntialiasMode = AntialiasMode.Aliased;
    }

    public void EndBatch(ID2D1DeviceContext canvas, AntialiasMode previousMode)
    {
        canvas.AntialiasMode = previousMode;
    }

    public void DrawChar(
        ID2D1DeviceContext canvas,
        char ch,
        float x,
        float y,
        float width,
        float height,
        Color4 color)
    {
        if (_disposed || _atlasBitmap is null || _scratchBrush is null)
            return;

        if (ch <= ' ')
            return;

        int idx = ch - FirstChar;
        if ((uint)idx >= CharCount)
            idx = '?' - FirstChar;

        _scratchBrush.Color = color;
        var dest = new Rect(x, y, width, height);
        canvas.FillOpacityMask(
            _atlasBitmap,
            _scratchBrush,
            OpacityMaskContent.Graphics,
            dest,
            _sourceRects[idx]);
    }

    private static string PickMonospaceFont(IDWriteFactory dwrite)
    {
        using var collection = dwrite.GetSystemFontCollection(false);
        string[] candidates = ["Cascadia Mono", "Cascadia Code", "Consolas", "Courier New"];
        foreach (string name in candidates)
        {
            if (collection.FindFamilyName(name, out _))
                return name;
        }
        return "Consolas";
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _scratchBrush?.Dispose();
        _atlasBitmap?.Dispose();
        _scratchBrush = null;
        _atlasBitmap = null;
    }
}

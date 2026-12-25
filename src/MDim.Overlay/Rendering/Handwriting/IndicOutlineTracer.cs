using System.Numerics;
using SharpGen.Runtime;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Rendering.Handwriting;

/// <summary>
/// Extracts shaped Unicode (Telugu, Hindi, etc.) glyph outlines from DirectWrite
/// without breaking conjuncts or matras, flattening them into stroke polylines for neon tracing.
/// </summary>
public static class IndicOutlineTracer
{
    public static (List<Vector2[]> Strokes, float TotalLength) ExtractWordOutlines(
        IDWriteFactory dwrite,
        string word,
        IDWriteTextFormat format,
        float maxWidth,
        float maxHeight)
    {
        using var layout = dwrite.CreateTextLayout(word, format, maxWidth, maxHeight);
        var sink = new PolylineGeometrySink();
        var renderer = new OutlineTextRenderer(sink);

        try
        {
            layout.Draw(IntPtr.Zero, renderer, 0f, 0f);
        }
        finally
        {
            renderer.Dispose();
        }

        var strokes = sink.Strokes;
        float totalLen = 0f;
        foreach (var s in strokes)
        {
            for (int i = 1; i < s.Length; i++)
                totalLen += Vector2.Distance(s[i - 1], s[i]);
        }

        return (strokes, totalLen);
    }

    private sealed class PolylineGeometrySink : CallbackBase, ID2D1SimplifiedGeometrySink
    {
        public List<Vector2[]> Strokes { get; } = [];
        private readonly List<Vector2> _current = [];
        private Vector2 _figureStart;
        private Vector2 _transformOffset;

        public void SetOffset(float x, float y) => _transformOffset = new Vector2(x, y);

        public void SetFillMode(FillMode fillMode) { }
        public void SetSegmentFlags(PathSegment vertexFlags) { }

        public void BeginFigure(Vector2 startPoint, FigureBegin figureBegin)
        {
            _current.Clear();
            var p = startPoint + _transformOffset;
            _figureStart = p;
            _current.Add(p);
        }

        public void AddLines(Vector2[] points)
        {
            for (int i = 0; i < points.Length; i++)
                _current.Add(points[i] + _transformOffset);
        }

        public void AddBeziers(BezierSegment[] beziers)
        {
            const int steps = 5;
            foreach (var b in beziers)
            {
                Vector2 p0 = _current.Count > 0 ? _current[^1] : _figureStart;
                Vector2 p1 = b.Point1 + _transformOffset;
                Vector2 p2 = b.Point2 + _transformOffset;
                Vector2 p3 = b.Point3 + _transformOffset;

                for (int s = 1; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    float u = 1f - t;
                    var pt = (u * u * u) * p0 +
                             (3f * u * u * t) * p1 +
                             (3f * u * t * t) * p2 +
                             (t * t * t) * p3;
                    _current.Add(pt);
                }
            }
        }

        public void EndFigure(FigureEnd figureEnd)
        {
            if (figureEnd == FigureEnd.Closed && _current.Count >= 2)
                _current.Add(_figureStart);

            if (_current.Count >= 2)
                Strokes.Add(_current.ToArray());

            _current.Clear();
        }

        public void Close() { }
    }

    private sealed class OutlineTextRenderer : CallbackBase, IDWriteTextRenderer
    {
        private readonly PolylineGeometrySink _sink;

        public OutlineTextRenderer(PolylineGeometrySink sink)
        {
            _sink = sink;
        }

        public RawBool IsPixelSnappingDisabled(IntPtr clientDrawingContext) => true;

        public Matrix3x2 GetCurrentTransform(IntPtr clientDrawingContext) => Matrix3x2.Identity;

        public float GetPixelsPerDip(IntPtr clientDrawingContext) => 1f;

        public void DrawGlyphRun(
            IntPtr clientDrawingContext,
            float baselineOriginX,
            float baselineOriginY,
            MeasuringMode measuringMode,
            GlyphRun glyphRun,
            GlyphRunDescription glyphRunDescription,
            IUnknown? clientDrawingEffect)
        {
            if (glyphRun.FontFace is null || glyphRun.Indices is null || glyphRun.Indices.Length == 0)
                return;

            _sink.SetOffset(baselineOriginX, baselineOriginY);
            glyphRun.FontFace.GetGlyphRunOutline(
                glyphRun.FontEmSize,
                glyphRun.Indices,
                glyphRun.Advances,
                glyphRun.Offsets,
                glyphRun.IsSideways,
                glyphRun.BidiLevel % 2 == 1,
                _sink);
        }

        public void DrawUnderline(IntPtr clientDrawingContext, float baselineOriginX, float baselineOriginY, ref Underline underline, IUnknown? clientDrawingEffect) { }
        public void DrawStrikethrough(IntPtr clientDrawingContext, float baselineOriginX, float baselineOriginY, ref Strikethrough strikethrough, IUnknown? clientDrawingEffect) { }
        public void DrawInlineObject(IntPtr clientDrawingContext, float originX, float originY, IDWriteInlineObject inlineObject, RawBool isSideways, RawBool isRightToLeft, IUnknown? clientDrawingEffect) { }
    }
}

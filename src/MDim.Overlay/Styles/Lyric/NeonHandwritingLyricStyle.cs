using System.Globalization;
using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using MDim.Overlay.Rendering.Handwriting;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric;

/// <summary>
/// Live handwriting style:
/// - English/Latin reveals along Sacramento centre-line stroke paths with a glowing pen tip,
///   curve slowdown, quick pen lifts, and duration-aware write + hold breathing glow.
/// - Telugu/Hindi reveals whole grapheme clusters one by one in bundled Ramabhadra/Kalam
///   so combined characters are never broken apart.
/// - Dead-centered on monitor work area using full measured line width so text never shifts while writing.
/// </summary>
public sealed class NeonHandwritingLyricStyle : ID2DLyricStyle
{
    public string Id => "neon-handwriting";
    public string DisplayName => "Neon Handwriting";
    public string Description => "Live stroke-by-stroke neon pen writing (Sacramento EN + Ramabhadra/Kalam cluster reveal).";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    private ID2D1StrokeStyle? _roundStroke;
    private int _cachedLineIdx = int.MinValue;
    private float _cachedWidth;
    private float _cachedHeight;
    private float _cachedFontSize;
    private readonly List<PreparedWordStroke> _cachedWords = [];
    private ID2D1PathGeometry? _cachedFullPath;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.Lines is not { Count: > 0 } lines)
            return;

        EnsureStrokeStyle(ctx.Canvas);

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + frame.LyricVerticalPosition * (h * 0.34f);

        float maxLineW = w * 0.70f;
        float sizeScale = Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        float baseFontSize = Math.Clamp(h * 0.088f, 44f, 86f) * sizeScale;

        int lineIdx = frame.CurrentLineIndex;
        var current = frame.CurrentLine;
        var tempo = frame.SongTempoFactor > 0 ? frame.SongTempoFactor : TextMotionHelper.EstimateTempoFactor(current);

        // Previous line above (small & faint) with generous breathing room
        int prevIdx = FindNeighborNonEmpty(lines, lineIdx - 1, -1);
        if (prevIdx >= 0)
        {
            var prev = lines[prevIdx];
            double exitStart = current?.Time ?? frame.SongPositionSeconds;
            var (exY, exScale, exAlpha) = TextMotionHelper.LineExit(frame.SongPositionSeconds, exitStart, frame.MotionIntensity, tempo);
            float prevSize = baseFontSize * 0.40f * exScale;
            DrawStaticCaption(ctx, prev.Text, cx, cy - baseFontSize * 1.12f + (exY + 64f) * 0.25f, maxLineW, prevSize, exAlpha * 0.85f, isBody: true);
        }

        // Next line below (fainter) with generous breathing room
        int nextIdx = FindNeighborNonEmpty(lines, lineIdx + 1, +1);
        if (nextIdx >= 0)
        {
            var next = lines[nextIdx];
            float nextSize = baseFontSize * 0.36f;
            DrawStaticCaption(ctx, next.Text, cx, cy + baseFontSize * 1.28f, maxLineW, nextSize, 0.24f, isBody: true);
        }

        if (current is null || string.IsNullOrWhiteSpace(current.Text))
            return;

        // Motion transforms (strictly song-time-based: instant on pause/seek/offset!)
        var (enterY, enterAlpha, enterBlur) = TextMotionHelper.LineEnter(frame.SongPositionSeconds, current.Time, frame.MotionIntensity, tempo);
        float bassScale = TextMotionHelper.BassLineScale(frame.BassLevel, frame.MotionIntensity);
        float holdAge = current.EndTime.HasValue ? (float)Math.Max(0.0, frame.SongPositionSeconds - current.EndTime.Value) : 0f;
        var (breathGlow, floatY) = TextMotionHelper.HeldBreath(frame.SongPositionSeconds, holdAge, frame.MotionIntensity);

        float lineY = cy + enterY + floatY;
        bool isLatinLine = SacramentoStrokeFont.IsLatinAscii(current.Text);

        var prevTransform = ctx.Canvas.Transform;
        ctx.Canvas.Transform =
            Matrix3x2.CreateScale(bassScale, bassScale, new Vector2(cx, lineY)) * prevTransform;

        try
        {
            if (isLatinLine)
                RenderSacramentoLine(ctx, current, cx, lineY, maxLineW, baseFontSize, enterAlpha, enterBlur, breathGlow);
            else
                RenderIndicClusterLine(ctx, current, cx, lineY, maxLineW, baseFontSize, enterAlpha, enterBlur, breathGlow);
        }
        finally
        {
            ctx.Canvas.Transform = prevTransform;
        }
    }

    private void RenderSacramentoLine(
        in D2DRenderContext ctx,
        LyricLine line,
        float cx,
        float cy,
        float maxLineW,
        float targetFontSize,
        float lineAlpha,
        float blurAmount,
        float breathGlow)
    {
        var words = EnsureWords(line);
        float fontSize;
        List<PreparedWordStroke> built;

        if (ctx.Frame.CurrentLineIndex == _cachedLineIdx &&
            Math.Abs(ctx.Frame.ViewportWidth - _cachedWidth) < 1f &&
            Math.Abs(ctx.Frame.ViewportHeight - _cachedHeight) < 1f &&
            _cachedWords.Count == words.Count &&
            _cachedFullPath is not null)
        {
            fontSize = _cachedFontSize;
            built = _cachedWords;
        }
        else
        {
            float spaceGap = targetFontSize * 0.28f;
            built = new List<PreparedWordStroke>(words.Count);
            float rawTotalW = 0f;

            for (int i = 0; i < words.Count; i++)
            {
                var w = words[i];
                double wEnd = i + 1 < words.Count
                    ? words[i + 1].Time
                    : (line.EndTime ?? (w.Time + 0.8));
                wEnd = w.GetEffectiveEnd(wEnd);

                var pw = SacramentoStrokeFont.Default.BuildWord(w.Text.Trim(), targetFontSize, w.Time, wEnd);
                built.Add(pw);
                rawTotalW += pw.AdvanceWidth;
            }
            rawTotalW += Math.Max(0, built.Count - 1) * spaceGap;

            float fit = rawTotalW > maxLineW ? maxLineW / rawTotalW : 1f;
            fontSize = targetFontSize * fit;
            if (fit < 0.999f)
            {
                built.Clear();
                rawTotalW = 0f;
                spaceGap = fontSize * 0.28f;
                for (int i = 0; i < words.Count; i++)
                {
                    var w = words[i];
                    double wEnd = i + 1 < words.Count
                        ? words[i + 1].Time
                        : (line.EndTime ?? (w.Time + 0.8));
                    wEnd = w.GetEffectiveEnd(wEnd);
                    var pw = SacramentoStrokeFont.Default.BuildWord(w.Text.Trim(), fontSize, w.Time, wEnd);
                    built.Add(pw);
                    rawTotalW += pw.AdvanceWidth;
                }
                rawTotalW += Math.Max(0, built.Count - 1) * spaceGap;
            }

            float cursorX = cx - rawTotalW * 0.5f;
            float baselineY = cy + fontSize * 0.24f;
            foreach (var pw in built)
            {
                pw.OffsetX = cursorX;
                pw.OffsetY = baselineY;
                cursorX += pw.AdvanceWidth + spaceGap;
            }

            _cachedWords.Clear();
            _cachedWords.AddRange(built);
            _cachedLineIdx = ctx.Frame.CurrentLineIndex;
            _cachedWidth = ctx.Frame.ViewportWidth;
            _cachedHeight = ctx.Frame.ViewportHeight;
            _cachedFontSize = fontSize;
            _cachedFullPath?.Dispose();
            using var fCache = ctx.Canvas.Factory;
            _cachedFullPath = BuildFullLineGeometry(fCache, _cachedWords);
        }

        // Draw continuous ID2D1PathGeometry per pass so overlapping segment caps never leave bright joint beads!
        using var factory = ctx.Canvas.Factory;
        using var shadowBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.42f * lineAlpha));
        using var ghostBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.08f * lineAlpha));

        if (_cachedFullPath is not null)
        {
            ctx.Canvas.DrawGeometry(_cachedFullPath, shadowBrush, Math.Max(4f, fontSize * 0.085f), _roundStroke);
            ctx.Canvas.DrawGeometry(_cachedFullPath, ghostBrush, Math.Max(1.4f, fontSize * 0.025f), _roundStroke);
        }

        Vector2? activePenTip = null;
        RgbColor penColor = ctx.Frame.Color0;
        float brightness = Math.Clamp(ctx.Frame.Brightness, 0.2f, 1.5f) * breathGlow;

        for (int i = 0; i < built.Count; i++)
        {
            var pw = built[i];
            var (writeT, isHolding, holdAge) = SacramentoStrokeFont.ComputeWriteState(ctx.Frame.SongPositionSeconds, pw.WordStart, pw.WordEnd);
            if (writeT <= 0.001f)
                continue;

            bool isActive = i == ctx.Frame.WordIndex;
            float wordScale = isActive
                ? TextMotionHelper.ActiveWordScale(ctx.Frame.SongPositionSeconds, pw.WordStart, ctx.Frame.MotionIntensity)
                : 1f;

            var color = (i % 2 == 0) ? ctx.Frame.Color0 : ctx.Frame.Color1;
            var wordCenter = new Vector2(pw.OffsetX + pw.AdvanceWidth * 0.5f, pw.OffsetY - fontSize * 0.25f);

            var savedT = ctx.Canvas.Transform;
            if (Math.Abs(wordScale - 1f) > 0.001f)
                ctx.Canvas.Transform = Matrix3x2.CreateScale(wordScale, wordScale, wordCenter) * savedT;

            try
            {
                float alpha = lineAlpha * (isActive ? 1.0f : 0.90f);
                float extraGlow = isHolding ? (1f + 0.14f * MathF.Sin((float)ctx.Frame.SongPositionSeconds * 3f)) : 1f;

                // Soft unblur expansion during line enter
                float blurExtra = blurAmount * 7f;
                float bloomW = fontSize * 0.16f + blurExtra;
                float midW = fontSize * 0.072f + blurExtra * 0.4f;
                float coreW = Math.Max(2.0f, fontSize * 0.032f);

                using var bloom = ctx.Canvas.CreateSolidColorBrush(new Color4(color.Rf, color.Gf, color.Bf, Math.Clamp(0.24f * alpha * brightness * extraGlow, 0f, 1f)));
                using var mid = ctx.Canvas.CreateSolidColorBrush(new Color4(color.Rf, color.Gf, color.Bf, Math.Clamp(0.68f * alpha * brightness * extraGlow, 0f, 1f)));
                using var core = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, Math.Clamp(0.98f * alpha, 0f, 1f)));

                float targetTime = pw.TotalWeightedTime * writeT;
                var origin = new Vector2(pw.OffsetX, pw.OffsetY);
                using var wordPath = BuildPartialWordGeometry(factory, pw, origin, targetTime, out Vector2? lastTip);
                if (wordPath is not null)
                {
                    ctx.Canvas.DrawGeometry(wordPath, bloom, bloomW, _roundStroke);
                    ctx.Canvas.DrawGeometry(wordPath, mid, midW, _roundStroke);
                    ctx.Canvas.DrawGeometry(wordPath, core, coreW, _roundStroke);
                }

                if (!isHolding && writeT < 0.999f && lastTip is { } tip)
                {
                    activePenTip = Vector2.Transform(tip, Matrix3x2.CreateScale(wordScale, wordScale, wordCenter));
                    penColor = color;
                }
            }
            finally
            {
                ctx.Canvas.Transform = savedT;
            }
        }

        // Glowing pen tip leading the active stroke!
        if (activePenTip is { } pen)
        {
            float rOuter = Math.Max(14f, fontSize * 0.24f);
            float rMid = Math.Max(7f, fontSize * 0.11f);
            float rCore = Math.Max(3.2f, fontSize * 0.05f);

            using var outer = ctx.Canvas.CreateSolidColorBrush(new Color4(penColor.Rf, penColor.Gf, penColor.Bf, 0.28f * lineAlpha));
            using var midG = ctx.Canvas.CreateSolidColorBrush(new Color4(penColor.Rf, penColor.Gf, penColor.Bf, 0.72f * lineAlpha));
            using var hot = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f * lineAlpha));

            ctx.Canvas.FillEllipse(new Ellipse(pen, rOuter, rOuter), outer);
            ctx.Canvas.FillEllipse(new Ellipse(pen, rMid, rMid), midG);
            ctx.Canvas.FillEllipse(new Ellipse(pen, rCore, rCore), hot);
        }
    }

    private static void RenderIndicClusterLine(
        in D2DRenderContext ctx,
        LyricLine line,
        float cx,
        float cy,
        float maxLineW,
        float targetFontSize,
        float lineAlpha,
        float blurAmount,
        float breathGlow)
    {
        string family = ctx.Fonts?.PickFamilyForText(line.Text, isDisplay: true) ?? BundledFonts.TeluguDisplay;
        float fontSize = FitFontSize(ctx, line.Text, family, targetFontSize * 0.88f, maxLineW, maxLines: 2);

        using var format = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(family, fontSize, FontWeight.Normal, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.Wrap)
            : ctx.DWrite.CreateTextFormat(family, null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, fontSize, "");

        using var layout = ctx.DWrite.CreateTextLayout(line.Text, format, maxLineW, fontSize * 3.0f);
        var metrics = layout.Metrics;
        float originX = cx - maxLineW * 0.5f;
        float originY = cy - metrics.Height * 0.5f;
        var origin = new Vector2(originX, originY);

        // Soft shadow + faint ghost of full line (prevents visual shifting during reveal!).
        using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.58f * lineAlpha));
        using var ghost = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.14f * lineAlpha));
        ctx.Canvas.DrawTextLayout(origin + new Vector2(0f, 3f), layout, shadow, DrawTextOptions.None);
        ctx.Canvas.DrawTextLayout(origin, layout, ghost, DrawTextOptions.None);

        var words = EnsureWords(line);
        float brightness = Math.Clamp(ctx.Frame.Brightness, 0.2f, 1.5f) * breathGlow;
        int searchCursor = 0;

        for (int wi = 0; wi < words.Count; wi++)
        {
            var word = words[wi];
            string trimmed = word.Text.Trim();
            if (trimmed.Length == 0)
                continue;

            int wordPos = line.Text.IndexOf(trimmed, searchCursor, StringComparison.Ordinal);
            if (wordPos < 0)
                continue;
            searchCursor = wordPos + trimmed.Length;

            double wEnd = wi + 1 < words.Count ? words[wi + 1].Time : (line.EndTime ?? (word.Time + 0.8));
            wEnd = word.GetEffectiveEnd(wEnd);

            var (writeT, isHolding, _) = SacramentoStrokeFont.ComputeWriteState(ctx.Frame.SongPositionSeconds, word.Time, wEnd);
            if (writeT <= 0.001f)
                continue;

            // Split cleanly by Unicode grapheme cluster so Telugu/Hindi combined characters NEVER break apart!
            var enumerator = StringInfo.GetTextElementEnumerator(trimmed);
            var clusters = new List<(int Offset, int Length)>();
            while (enumerator.MoveNext())
            {
                int idx = enumerator.ElementIndex;
                int len = enumerator.GetTextElement().Length;
                clusters.Add((wordPos + idx, len));
            }

            int revealedCount = isHolding
                ? clusters.Count
                : Math.Clamp((int)MathF.Ceiling(writeT * clusters.Count), 1, clusters.Count);

            var col = (wi % 2 == 0) ? ctx.Frame.Color0 : ctx.Frame.Color1;
            var hot = RgbColor.Lerp(col, RgbColor.White, 0.56f);

            using var glowBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(col.Rf, col.Gf, col.Bf, Math.Clamp(0.45f * lineAlpha * brightness, 0f, 1f)));
            using var coreBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(hot.Rf, hot.Gf, hot.Bf, Math.Clamp(0.98f * lineAlpha, 0f, 1f)));

            for (int ci = 0; ci < revealedCount; ci++)
            {
                var (off, len) = clusters[ci];
                var regions = layout.HitTestTextRange((uint)off, (uint)len, origin.X, origin.Y);
                bool isTipCluster = !isHolding && ci == revealedCount - 1;

                foreach (var r in regions)
                {
                    var clip = new Rect(r.Left - 4f, r.Top - 8f, r.Width + 8f, r.Height + 16f);
                    ctx.Canvas.PushAxisAlignedClip(clip, AntialiasMode.PerPrimitive);

                    // Soft bloom halo + unblur thickening
                    float o = 1.6f + blurAmount * 2.5f;
                    ctx.Canvas.DrawTextLayout(origin + new Vector2(-o, 0), layout, glowBrush, DrawTextOptions.None);
                    ctx.Canvas.DrawTextLayout(origin + new Vector2(o, 0), layout, glowBrush, DrawTextOptions.None);
                    ctx.Canvas.DrawTextLayout(origin + new Vector2(0, -o), layout, glowBrush, DrawTextOptions.None);
                    ctx.Canvas.DrawTextLayout(origin + new Vector2(0, o), layout, glowBrush, DrawTextOptions.None);
                    ctx.Canvas.DrawTextLayout(origin, layout, coreBrush, DrawTextOptions.None);

                    ctx.Canvas.PopAxisAlignedClip();

                    // Glowing pen spark dot trailing the newest revealed Telugu/Hindi cluster.
                    if (isTipCluster)
                    {
                        var tip = new Vector2(r.Left + r.Width * 0.92f, r.Top + r.Height * 0.45f);
                        using var outer = ctx.Canvas.CreateSolidColorBrush(new Color4(col.Rf, col.Gf, col.Bf, 0.34f * lineAlpha));
                        using var spark = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.95f * lineAlpha));
                        ctx.Canvas.FillEllipse(new Ellipse(tip, 16f, 16f), outer);
                        ctx.Canvas.FillEllipse(new Ellipse(tip, 4.5f, 4.5f), spark);
                    }
                }
            }
        }
    }

    private static void DrawStaticCaption(
        in D2DRenderContext ctx,
        string text,
        float cx,
        float cy,
        float maxW,
        float size,
        float alpha,
        bool isBody)
    {
        if (string.IsNullOrWhiteSpace(text) || alpha <= 0.01f)
            return;

        string family = ctx.Fonts?.PickFamilyForText(text, isDisplay: !isBody) ?? BundledFonts.DisplayLatin;
        using var fmt = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(family, Math.Max(14f, size), FontWeight.Normal, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.Wrap)
            : ctx.DWrite.CreateTextFormat(family, null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, Math.Max(14f, size), "");

        var rect = new Rect(cx - maxW * 0.5f, cy - size * 1.1f, maxW, size * 2.2f);
        using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.45f * alpha));
        using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, alpha));
        ctx.Canvas.DrawText(text, fmt, new Rect(rect.X, rect.Y + 2f, rect.Width, rect.Height), shadow);
        ctx.Canvas.DrawText(text, fmt, rect, brush);
    }

    internal static float FitFontSize(in D2DRenderContext ctx, string text, string family, float startSize, float maxW, int maxLines)
    {
        float size = startSize;
        while (size > 22f)
        {
            using var fmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(family, size, FontWeight.SemiBold, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.Wrap)
                : ctx.DWrite.CreateTextFormat(family, null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, size, "");
            using var layout = ctx.DWrite.CreateTextLayout(text, fmt, maxW, 500f);
            if (layout.Metrics.LineCount <= maxLines && layout.Metrics.Width <= maxW + 2f)
                return size;
            size -= 3f;
        }
        return size;
    }

    private static IReadOnlyList<LyricWord> EnsureWords(LyricLine line) =>
        line.Words is { Count: > 0 } w
            ? w
            : LyricsTimeline.WithEstimatedWords([line])[0].Words ?? [];

    private static int FindNeighborNonEmpty(IReadOnlyList<LyricLine> lines, int start, int dir)
    {
        for (int i = start; i >= 0 && i < lines.Count; i += dir)
        {
            if (!string.IsNullOrWhiteSpace(lines[i].Text))
                return i;
        }
        return -1;
    }

    private void EnsureStrokeStyle(ID2D1DeviceContext canvas)
    {
        if (_roundStroke is not null)
            return;

        using var factory = canvas.Factory;
        _roundStroke = factory.CreateStrokeStyle(new StrokeStyleProperties
        {
            StartCap = CapStyle.Round,
            EndCap = CapStyle.Round,
            LineJoin = LineJoin.Round
        });
    }

    private static ID2D1PathGeometry BuildFullLineGeometry(ID2D1Factory factory, List<PreparedWordStroke> words)
    {
        var geom = factory.CreatePathGeometry();
        using var sink = geom.Open();
        foreach (var pw in words)
        {
            var origin = new Vector2(pw.OffsetX, pw.OffsetY);
            bool open = false;
            Vector2 lastEnd = default;
            foreach (var seg in pw.Segments)
            {
                Vector2 a = seg.A + origin;
                Vector2 b = seg.B + origin;
                if (!open || Vector2.DistanceSquared(a, lastEnd) > 0.25f)
                {
                    if (open) sink.EndFigure(FigureEnd.Open);
                    sink.BeginFigure(a, FigureBegin.Hollow);
                    open = true;
                }
                sink.AddLine(b);
                lastEnd = b;
            }
            if (open) sink.EndFigure(FigureEnd.Open);
        }
        sink.Close();
        return geom;
    }

    private static ID2D1PathGeometry? BuildPartialWordGeometry(
        ID2D1Factory factory,
        PreparedWordStroke word,
        Vector2 origin,
        float targetTime,
        out Vector2? tip)
    {
        tip = null;
        if (word.Segments.Count == 0 || targetTime <= 0f)
            return null;

        var geom = factory.CreatePathGeometry();
        using var sink = geom.Open();
        bool open = false;
        bool any = false;
        Vector2 lastEnd = default;

        foreach (var seg in word.Segments)
        {
            if (seg.StartT > targetTime)
                break;

            Vector2 a = seg.A + origin;
            Vector2 b = seg.EndT <= targetTime
                ? seg.B + origin
                : Vector2.Lerp(seg.A, seg.B, Math.Clamp((targetTime - seg.StartT) / Math.Max(0.0001f, seg.EndT - seg.StartT), 0f, 1f)) + origin;

            if (!open || Vector2.DistanceSquared(a, lastEnd) > 0.25f)
            {
                if (open) sink.EndFigure(FigureEnd.Open);
                sink.BeginFigure(a, FigureBegin.Hollow);
                open = true;
            }
            sink.AddLine(b);
            lastEnd = b;
            tip = b;
            any = true;
        }

        if (open) sink.EndFigure(FigureEnd.Open);
        sink.Close();
        if (!any)
        {
            geom.Dispose();
            return null;
        }
        return geom;
    }
}

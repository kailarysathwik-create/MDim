using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric;

/// <summary>
/// Large centered lyric line using bundled OFL fonts (Sora / Ramabhadra / Kalam).
/// Caches text layouts, word hit-test regions, and reusable brushes per line change
/// for silky 60 fps with near-zero allocations.
/// </summary>
public sealed class BigLineLyricStyle : ID2DLyricStyle, IDisposable
{
    public string Id => "big-line";
    public string DisplayName => "Big Line";
    public string Description => "Centered Sora / Ramabhadra / Kalam line filling word by word with palette glow.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    private int _cachedLineIdx = int.MinValue;
    private string _cachedText = string.Empty;
    private float _cachedMaxW;
    private float _cachedBaseSize;
    private float _mainSize;
    private string _displayText = string.Empty;
    private IDWriteTextFormat? _mainFormat;
    private IDWriteTextLayout? _mainLayout;
    private TextMetrics _mainMetrics;

    private string _cachedPrevText = string.Empty;
    private float _cachedPrevSize;
    private IDWriteTextFormat? _prevFormat;
    private IDWriteTextLayout? _prevLayout;

    private string _cachedNextText = string.Empty;
    private float _cachedNextSize;
    private IDWriteTextFormat? _nextFormat;
    private IDWriteTextLayout? _nextLayout;

    private ID2D1SolidColorBrush? _shadowBrush;
    private ID2D1SolidColorBrush? _dimBrush;
    private ID2D1SolidColorBrush? _sungBrush;
    private ID2D1SolidColorBrush? _glowBrush;
    private ID2D1SolidColorBrush? _activeBrush;
    private ID2D1SolidColorBrush? _capBrush;
    private ID2D1SolidColorBrush? _capShadowBrush;

    private readonly List<HitTestMetrics[]> _wordRegionCache = [];
    private int _regionCacheLineIdx = int.MinValue;
    private string _regionCacheText = string.Empty;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.Lines is not { Count: > 0 } lines)
            return;

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + frame.LyricVerticalPosition * (h * 0.34f);

        float maxW = w * 0.78f;
        float left = cx - maxW * 0.5f;
        float sizeScale = Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        int lineIdx = frame.CurrentLineIndex;
        var current = frame.CurrentLine;
        if (current is null)
            return;

        EnsureBrushes(ctx.Canvas);

        if (string.IsNullOrWhiteSpace(current.Text))
        {
            DrawInstrumentalDots(ctx.Canvas, cx, cy, frame.Color0, frame.Color1, frame.ElapsedSeconds);
            return;
        }

        float punchBoost = current.Text.Length is > 0 and <= 18 ? 1.20f : 1.0f;
        float baseSize = Math.Clamp(h * 0.090f, 44f, 94f) * sizeScale * punchBoost;
        float tempo = frame.SongTempoFactor > 0 ? frame.SongTempoFactor : TextMotionHelper.EstimateTempoFactor(current);

        var (driftX, driftY) = TextMotionHelper.AmbientDrift(frame.SongPositionSeconds, tempo, frame.MotionIntensity);
        var (enterY, enterAlpha, enterBlur) = TextMotionHelper.LineEnter(frame.SongPositionSeconds, current.Time, frame.MotionIntensity, tempo);
        enterAlpha *= Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (enterAlpha <= 0.005f) return;

        float bassScale = TextMotionHelper.BassLineScale(frame.BassLevel, frame.MotionIntensity);
        float holdAge = current.EndTime.HasValue ? (float)Math.Max(0.0, frame.SongPositionSeconds - current.EndTime.Value) : 0f;
        var (breathGlow, floatY) = TextMotionHelper.HeldBreath(frame.SongPositionSeconds, holdAge, frame.MotionIntensity);

        EnsureMainLayout(ctx, lineIdx, current.Text, maxW, baseSize);
        if (_mainLayout is null)
            return;

        var drawOrigin = new Vector2(left + driftX, cy - _mainMetrics.Height * 0.5f + enterY + floatY + driftY);
        float capGap = Math.Max(42f, _mainSize * 0.62f);

        // Previous line above (cached layout)
        int prevIdx = FindNeighborNonEmpty(lines, lineIdx - 1, -1);
        if (prevIdx >= 0)
        {
            var prev = lines[prevIdx];
            var (exY, exScale, exAlpha) = TextMotionHelper.LineExit(frame.SongPositionSeconds, current.Time, frame.MotionIntensity, tempo);
            DrawCachedCaption(ctx, prev.Text, left + driftX * 0.45f,
                cy - _mainMetrics.Height * 0.5f - capGap + (exY + 64f) * 0.25f + driftY * 0.45f,
                maxW, baseSize * 0.38f * exScale, exAlpha * 0.85f, isPrev: true);
        }

        // Next line below (cached layout)
        int nextIdx = FindNeighborNonEmpty(lines, lineIdx + 1, +1);
        if (nextIdx >= 0)
        {
            DrawCachedCaption(ctx, lines[nextIdx].Text, left - driftX * 0.35f,
                cy + _mainMetrics.Height * 0.5f + capGap + driftY * 0.35f,
                maxW, baseSize * 0.36f, 0.26f, isPrev: false);
        }

        var savedT = ctx.Canvas.Transform;
        ctx.Canvas.Transform = Matrix3x2.CreateScale(bassScale, bassScale, new Vector2(cx + driftX, cy + enterY + floatY + driftY)) * savedT;

        try
        {
            _shadowBrush!.Color = new Color4(0f, 0f, 0f, 0.58f * enterAlpha);
            ctx.Canvas.DrawTextLayout(drawOrigin + new Vector2(0f, 3f), _mainLayout, _shadowBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(drawOrigin + new Vector2(2f, 2f), _mainLayout, _shadowBrush, DrawTextOptions.None);

            _dimBrush!.Color = new Color4(1f, 1f, 1f, 0.28f * enterAlpha);
            ctx.Canvas.DrawTextLayout(drawOrigin, _mainLayout, _dimBrush, DrawTextOptions.None);

            var words = current.Words;
            if (words is { Count: > 0 } && frame.WordIndex >= 0)
            {
                EnsureWordRegions(lineIdx, words);
                DrawWordFill(ctx.Canvas, _mainLayout, drawOrigin, words, frame.WordIndex, frame.WordProgress,
                    frame.Color0, enterAlpha, enterBlur, breathGlow, frame.SongPositionSeconds, frame.MotionIntensity);
            }
        }
        finally
        {
            ctx.Canvas.Transform = savedT;
        }
    }

    private void EnsureBrushes(ID2D1DeviceContext canvas)
    {
        _shadowBrush ??= canvas.CreateSolidColorBrush(new Color4(0, 0, 0, 0.5f));
        _dimBrush ??= canvas.CreateSolidColorBrush(new Color4(1, 1, 1, 0.28f));
        _sungBrush ??= canvas.CreateSolidColorBrush(new Color4(1, 1, 1, 0.96f));
        _glowBrush ??= canvas.CreateSolidColorBrush(new Color4(1, 1, 1, 0.42f));
        _activeBrush ??= canvas.CreateSolidColorBrush(new Color4(1, 1, 1, 1f));
        _capBrush ??= canvas.CreateSolidColorBrush(new Color4(1, 1, 1, 0.3f));
        _capShadowBrush ??= canvas.CreateSolidColorBrush(new Color4(0, 0, 0, 0.4f));
    }

    private void EnsureMainLayout(in D2DRenderContext ctx, int lineIdx, string text, float maxW, float baseSize)
    {
        if (_mainLayout is not null && lineIdx == _cachedLineIdx &&
            string.Equals(text, _cachedText, StringComparison.Ordinal) &&
            Math.Abs(maxW - _cachedMaxW) < 2f && Math.Abs(baseSize - _cachedBaseSize) < 1f)
            return;

        _mainLayout?.Dispose();
        _mainFormat?.Dispose();

        _cachedLineIdx = lineIdx;
        _cachedText = text;
        _cachedMaxW = maxW;
        _cachedBaseSize = baseSize;
        _regionCacheLineIdx = int.MinValue;

        string family = ctx.Fonts?.PickFamilyForText(text, isDisplay: true) ?? BundledFonts.DisplayLatin;
        _mainSize = TextMotionHelper.FitFontSize(ctx, text, family, baseSize, maxW, maxLines: 2);
        _mainFormat = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(family, _mainSize, FontWeight.SemiBold, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.Wrap)
            : ctx.DWrite.CreateTextFormat(family, null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, _mainSize, "");

        _displayText = BalanceTwoLines(ctx, text, _mainFormat, maxW);
        _mainLayout = ctx.DWrite.CreateTextLayout(_displayText, _mainFormat, maxW, _mainSize * 3.0f);
        _mainMetrics = _mainLayout.Metrics;
    }

    private void EnsureWordRegions(int lineIdx, IReadOnlyList<LyricWord> words)
    {
        if (_mainLayout is null) return;
        if (_regionCacheLineIdx == lineIdx && string.Equals(_regionCacheText, _displayText, StringComparison.Ordinal) && _wordRegionCache.Count == words.Count)
            return;

        _regionCacheLineIdx = lineIdx;
        _regionCacheText = _displayText;
        _wordRegionCache.Clear();

        int searchCursor = 0;
        for (int i = 0; i < words.Count; i++)
        {
            string trimmed = words[i].Text.Trim();
            if (trimmed.Length == 0)
            {
                _wordRegionCache.Add([]);
                continue;
            }
            int pos = _displayText.IndexOf(trimmed, searchCursor, StringComparison.Ordinal);
            if (pos < 0)
            {
                _wordRegionCache.Add([]);
                continue;
            }
            searchCursor = pos + trimmed.Length;
            _wordRegionCache.Add(_mainLayout.HitTestTextRange((uint)pos, (uint)trimmed.Length, 0f, 0f));
        }
    }

    private void DrawWordFill(
        ID2D1DeviceContext canvas,
        IDWriteTextLayout layout,
        Vector2 origin,
        IReadOnlyList<LyricWord> words,
        int activeWordIdx,
        float wordProgress,
        RgbColor c0,
        float alpha,
        float blurAmount,
        float breathGlow,
        double songTime,
        MotionIntensity motion)
    {
        var hitColor = RgbColor.Lerp(c0, RgbColor.White, 0.45f);
        _sungBrush!.Color = new Color4(1f, 1f, 1f, 0.96f * alpha);
        _glowBrush!.Color = new Color4(c0.Rf, c0.Gf, c0.Bf, Math.Clamp(0.42f * alpha * breathGlow, 0f, 1f));
        _activeBrush!.Color = new Color4(hitColor.Rf, hitColor.Gf, hitColor.Bf, alpha);

        int limit = Math.Min(Math.Min(words.Count, _wordRegionCache.Count) - 1, activeWordIdx);
        for (int i = 0; i <= limit; i++)
        {
            var regions = _wordRegionCache[i];
            if (regions.Length == 0) continue;

            bool isActive = i == activeWordIdx;
            float fillFraction = isActive ? Math.Clamp(wordProgress, 0.08f, 1f) : 1f;
            float wScale = isActive ? TextMotionHelper.ActiveWordScale(songTime, words[i].Time, motion) : 1f;

            foreach (var r0 in regions)
            {
                float rLeft = r0.Left + origin.X;
                float rTop = r0.Top + origin.Y;
                var center = new Vector2(rLeft + r0.Width * 0.5f, rTop + r0.Height * 0.5f);
                var saved = canvas.Transform;
                if (isActive && Math.Abs(wScale - 1f) > 0.001f)
                    canvas.Transform = Matrix3x2.CreateScale(wScale, wScale, center) * saved;

                try
                {
                    var clipRect = new Rect(rLeft - 3f, rTop - 8f, r0.Width * fillFraction + 6f, r0.Height + 16f);
                    canvas.PushAxisAlignedClip(clipRect, AntialiasMode.PerPrimitive);

                    if (isActive)
                    {
                        float o = 1.6f + blurAmount * 2.5f;
                        canvas.DrawTextLayout(origin + new Vector2(-o, 0), layout, _glowBrush, DrawTextOptions.None);
                        canvas.DrawTextLayout(origin + new Vector2(o, 0), layout, _glowBrush, DrawTextOptions.None);
                        canvas.DrawTextLayout(origin + new Vector2(0, -o * 0.6f), layout, _glowBrush, DrawTextOptions.None);
                        canvas.DrawTextLayout(origin, layout, _activeBrush, DrawTextOptions.None);

                        float uy = rTop + r0.Height + 2f;
                        canvas.DrawLine(new Vector2(rLeft, uy), new Vector2(rLeft + r0.Width * fillFraction, uy), _activeBrush, 2.4f);
                    }
                    else
                    {
                        canvas.DrawTextLayout(origin, layout, _sungBrush, DrawTextOptions.None);
                    }

                    canvas.PopAxisAlignedClip();
                }
                finally
                {
                    canvas.Transform = saved;
                }
            }
        }
    }

    private void DrawCachedCaption(in D2DRenderContext ctx, string text, float left, float centerY, float maxW, float size, float alpha, bool isPrev)
    {
        if (string.IsNullOrWhiteSpace(text) || alpha <= 0.01f) return;
        float clampedSize = Math.Max(14f, size);

        ref IDWriteTextFormat? fmt = ref (isPrev ? ref _prevFormat : ref _nextFormat);
        ref IDWriteTextLayout? lay = ref (isPrev ? ref _prevLayout : ref _nextLayout);
        ref string cText = ref (isPrev ? ref _cachedPrevText : ref _cachedNextText);
        ref float cSize = ref (isPrev ? ref _cachedPrevSize : ref _cachedNextSize);

        if (lay is null || !string.Equals(text, cText, StringComparison.Ordinal) || Math.Abs(clampedSize - cSize) > 1.5f)
        {
            lay?.Dispose();
            fmt?.Dispose();
            cText = text;
            cSize = clampedSize;
            string family = ctx.Fonts?.PickFamilyForText(text, isDisplay: false) ?? BundledFonts.DisplayLatin;
            fmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(family, clampedSize, FontWeight.Normal, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.Wrap)
                : ctx.DWrite.CreateTextFormat(family, null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, clampedSize, "");
            lay = ctx.DWrite.CreateTextLayout(text, fmt, maxW, clampedSize * 2.2f);
        }

        var origin = new Vector2(left, centerY - clampedSize * 1.1f);
        _capShadowBrush!.Color = new Color4(0f, 0f, 0f, 0.45f * alpha);
        _capBrush!.Color = new Color4(1f, 1f, 1f, alpha);
        ctx.Canvas.DrawTextLayout(origin + new Vector2(0f, 2f), lay, _capShadowBrush, DrawTextOptions.None);
        ctx.Canvas.DrawTextLayout(origin, lay, _capBrush, DrawTextOptions.None);
    }

    private void DrawInstrumentalDots(ID2D1DeviceContext canvas, float cx, float cy, RgbColor c0, RgbColor c1, double time)
    {
        for (int i = 0; i < 3; i++)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin((float)(time * 3.0 - i * 0.55));
            var col = RgbColor.Lerp(c0, c1, i * 0.5f);
            _activeBrush!.Color = new Color4(col.Rf, col.Gf, col.Bf, 0.35f + pulse * 0.6f);
            canvas.FillEllipse(new Ellipse(new Vector2(cx + (i - 1) * 26f, cy - pulse * 5f), 5f + pulse * 2f, 5f + pulse * 2f), _activeBrush);
        }
    }

    private static int FindNeighborNonEmpty(IReadOnlyList<LyricLine> lines, int start, int dir)
    {
        for (int i = start; i >= 0 && i < lines.Count; i += dir)
        {
            if (!string.IsNullOrWhiteSpace(lines[i].Text))
                return i;
        }
        return -1;
    }

    private static string BalanceTwoLines(in D2DRenderContext ctx, string text, IDWriteTextFormat fmt, float maxW)
    {
        using var check = ctx.DWrite.CreateTextLayout(text, fmt, maxW, 500f);
        if (check.Metrics.LineCount <= 1) return text;
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4) return text;

        int mid = text.Length / 2;
        int bestSpace = -1;
        int bestDist = int.MaxValue;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == ' ')
            {
                int d = Math.Abs(i - mid);
                if (d < bestDist) { bestDist = d; bestSpace = i; }
            }
        }
        return bestSpace > 0 ? text[..bestSpace] + "\n" + text[(bestSpace + 1)..] : text;
    }

    public void Dispose()
    {
        _mainLayout?.Dispose(); _mainFormat?.Dispose();
        _prevLayout?.Dispose(); _prevFormat?.Dispose();
        _nextLayout?.Dispose(); _nextFormat?.Dispose();
        _shadowBrush?.Dispose(); _dimBrush?.Dispose(); _sungBrush?.Dispose();
        _glowBrush?.Dispose(); _activeBrush?.Dispose(); _capBrush?.Dispose(); _capShadowBrush?.Dispose();
    }
}

using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Objects;

/// <summary>
/// Renders 15 original cel-shaded vector objects (plus flaming-heart composite for "heart on fire"):
/// heart, broken-heart, rain, sun, moon, star, fire, car, road, city, clock, phone, rose, butterfly, crown.
/// Rules:
/// - Strictly ONE object at a time, landing on its matched word, placed beside the lyric band (never covering it).
/// - No clear match -> draws nothing extra.
/// - Smooth enter (pop overshoot), idle motion, exit shrink/fade, palette tinting, beat bounce, and fisheye depth.
/// - Offline keyword/phrase matching runs once per track load in LyricObjectMatcher.
/// </summary>
public sealed class LyricObjectsRenderer
{
    private const double ObjectLifetimeSeconds = 3.2;

    private sealed class ActiveObject
    {
        public string Category { get; init; } = string.Empty;
        public double StartedAt { get; init; }
        public bool PlaceRight { get; init; }
        public int Seed { get; init; }
    }

    private ActiveObject? _current;
    private int _lastLineIdx = int.MinValue;
    private int _lastWordIdx = -1;
    private bool _sideToggle;
    private float _beatBounce;

    public void Render(in D2DRenderContext ctx, LyricObjectRenderMode mode, float fisheyeStrength = 0f)
    {
        var frame = ctx.Frame;
        if (!frame.ShowObjects || frame.ObjectIntensity <= 0.01f)
            return;

        double now = frame.ElapsedSeconds;
        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);
        float intensity = Math.Clamp(frame.ObjectIntensity, 0f, 1.0f);

        // Crisp beat bounce spring decay.
        if (frame.BeatTriggered)
            _beatBounce = 1f;
        else
            _beatBounce = Math.Max(0f, _beatBounce - dt * 5.2f);

        // Expire finished object.
        if (_current is not null && now - _current.StartedAt >= ObjectLifetimeSeconds)
            _current = null;

        // Trigger pre-matched object cue right when its word is sung (zero matching per frame).
        bool wordChanged = frame.CurrentLineIndex != _lastLineIdx || frame.WordIndex != _lastWordIdx;
        if (wordChanged)
        {
            _lastLineIdx = frame.CurrentLineIndex;
            _lastWordIdx = frame.WordIndex;

            if (frame.CurrentLine?.ObjectCues is { Count: > 0 } cues && frame.WordIndex >= 0)
            {
                foreach (var cue in cues)
                {
                    if (cue.WordIndex != frame.WordIndex)
                        continue;

                    _sideToggle = !_sideToggle;
                    _current = new ActiveObject
                    {
                        Category = cue.Category,
                        StartedAt = now,
                        PlaceRight = _sideToggle,
                        Seed = (frame.CurrentLineIndex * 97 + frame.WordIndex * 31) & 0x7FFF
                    };
                    break; // Strictly one object at a time.
                }
            }
        }

        // No clear match -> show nothing extra!
        if (_current is null)
            return;

        float age = (float)(now - _current.StartedAt);
        float t = Math.Clamp(age / (float)ObjectLifetimeSeconds, 0f, 1f);
        var (enterScale, fade) = ComputeEnterExit(t);
        fade *= intensity * Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (fade <= 0.01f)
            return;

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + frame.LyricVerticalPosition * (h * 0.34f);

        // Position cleanly BESIDE the active lyric line (never covering the word itself!).
        float objX;
        float objY;
        float depthScale = 1f;
        float size = Math.Clamp(Math.Min(w, h) * 0.088f, 52f, 92f);

        if (fisheyeStrength > 0.01f)
        {
            float easeOut = t * t * (1.5f - 0.5f * t);
            float baseAngle = _current.PlaceRight ? -0.18f : (MathF.PI + 0.18f);
            float angle = baseAngle + MathF.Sin(t * 2.2f + _current.Seed * 0.01f) * 0.24f * fisheyeStrength;
            float startDist = Math.Min(w, h) * 0.26f;
            float endDist = Math.Max(w, h) * 0.46f;
            float dist = startDist + (endDist - startDist) * easeOut;
            objX = cx + MathF.Cos(angle) * dist;
            objY = cy + MathF.Sin(angle) * dist * 0.55f;
            depthScale = 0.62f + easeOut * (0.72f + fisheyeStrength * 0.35f);
        }
        else
        {
            float sideOffset = Math.Min(w * 0.36f, 430f);
            objX = _current.PlaceRight ? Math.Min(w - size * 1.1f, cx + sideOffset) : Math.Max(size * 1.1f, cx - sideOffset);
            objY = cy - size * 0.08f + MathF.Sin(age * 2.6f) * 7f;
        }

        float beatScale = 1f + _beatBounce * 0.13f + frame.BassLevel * 0.05f;
        float finalScale = enterScale * depthScale * beatScale;

        var saved = ctx.Canvas.Transform;
        ctx.Canvas.Transform = Matrix3x2.CreateScale(finalScale, finalScale, new Vector2(objX, objY)) * saved;
        try
        {
            DrawCelVectorObject(ctx.Canvas, _current.Category, objX, objY, size, age, fade, frame);
        }
        finally
        {
            ctx.Canvas.Transform = saved;
        }
    }

    private static (float Scale, float Alpha) ComputeEnterExit(float t)
    {
        if (t < 0.12f)
        {
            float e = t / 0.12f;
            // Pop overshoot 0 -> 1.14 -> 1.0
            float s = e < 0.7f ? (e / 0.7f) * 1.14f : 1.14f - ((e - 0.7f) / 0.3f) * 0.14f;
            return (s, Math.Clamp(e * 1.3f, 0f, 1f));
        }
        if (t > 0.86f)
        {
            float ex = (t - 0.86f) / 0.14f;
            return (1f - ex * 0.35f, Math.Clamp(1f - ex, 0f, 1f));
        }
        return (1f, 1f);
    }

    private static void DrawCelVectorObject(
        ID2D1DeviceContext c,
        string category,
        float cx,
        float cy,
        float s,
        float age,
        float fade,
        in StyleFrameContext frame)
    {
        var (hi, mid, shade, ink, rim) = TextMotionHelper.ComputeCelTones(frame.Color0, frame.Color1);
        var accentHi = RgbColor.Lerp(frame.Color2, RgbColor.White, 0.55f);
        var accent = frame.Color2;

        using var bShadow = c.CreateSolidColorBrush(new Color4(ink.Rf, ink.Gf, ink.Bf, 0.88f * fade));
        using var bRim = c.CreateSolidColorBrush(new Color4(rim.Rf, rim.Gf, rim.Bf, 0.94f * fade));
        using var bInk = c.CreateSolidColorBrush(new Color4(ink.Rf, ink.Gf, ink.Bf, fade));
        using var bHi = c.CreateSolidColorBrush(new Color4(hi.Rf, hi.Gf, hi.Bf, fade));
        using var bMid = c.CreateSolidColorBrush(new Color4(mid.Rf, mid.Gf, mid.Bf, fade));
        using var bShade = c.CreateSolidColorBrush(new Color4(shade.Rf, shade.Gf, shade.Bf, fade));
        using var bAcc = c.CreateSolidColorBrush(new Color4(accent.Rf, accent.Gf, accent.Bf, fade));
        using var bAccHi = c.CreateSolidColorBrush(new Color4(accentHi.Rf, accentHi.Gf, accentHi.Bf, fade));

        void DrawCelPoly(Vector2[] pts, bool withHighlight = true)
        {
            using var g = MakePolygon(c, pts);
            DrawCelGeom(c, g, bShadow, bRim, bInk, bShade, bMid, bHi, s, withHighlight);
        }

        void DrawCelLine(Vector2 a, Vector2 b, float thick)
        {
            c.DrawLine(a + new Vector2(3.5f, 3.5f), b + new Vector2(3.5f, 3.5f), bShadow, thick + 3.5f);
            c.DrawLine(a, b, bRim, thick + 7f);
            c.DrawLine(a, b, bInk, thick + 4.2f);
            c.DrawLine(a, b, bMid, thick);
        }

        void DrawCelEllipse(float x, float y, float rx, float ry, ID2D1SolidColorBrush? fill = null)
        {
            var sh = new Ellipse(new Vector2(x + 4f, y + 4f), rx + 2f, ry + 2f);
            var rm = new Ellipse(new Vector2(x, y), rx + 5.2f, ry + 5.2f);
            var ik = new Ellipse(new Vector2(x, y), rx + 3.2f, ry + 3.2f);
            c.FillEllipse(sh, bShadow);
            c.FillEllipse(rm, bRim);
            c.FillEllipse(ik, bInk);
            c.FillEllipse(new Ellipse(new Vector2(x, y), rx, ry), fill ?? bShade);
            if (fill is null)
            {
                c.FillEllipse(new Ellipse(new Vector2(x - rx * 0.12f, y - ry * 0.12f), rx * 0.80f, ry * 0.80f), bMid);
                c.FillEllipse(new Ellipse(new Vector2(x - rx * 0.28f, y - ry * 0.28f), rx * 0.36f, ry * 0.36f), bHi);
            }
        }

        switch (category.ToLowerInvariant())
        {
            case "heart":
            {
                var pts = BuildHeartPoints(cx, cy + s * 0.06f, s * 0.68f);
                DrawCelPoly(pts);
                break;
            }

            case "broken-heart":
            {
                float split = s * (0.06f + 0.03f * MathF.Sin(age * 4f));
                var left = BuildHalfHeart(cx - split, cy + s * 0.06f, s * 0.66f, isLeft: true);
                var right = BuildHalfHeart(cx + split, cy + s * 0.06f, s * 0.66f, isLeft: false);
                DrawCelPoly(left);
                DrawCelPoly(right);
                break;
            }

            case "flaming-heart":
            {
                // Heart wrapped in flat cel flames for "heart on fire"!
                float flick = MathF.Sin(age * 11f) * s * 0.05f;
                Vector2[] flames =
                [
                    new(cx - s * 0.62f, cy + s * 0.08f),
                    new(cx - s * 0.72f, cy - s * 0.38f + flick),
                    new(cx - s * 0.36f, cy - s * 0.26f),
                    new(cx - s * 0.14f, cy - s * 0.82f - flick),
                    new(cx + s * 0.18f, cy - s * 0.36f),
                    new(cx + s * 0.44f, cy - s * 0.68f + flick),
                    new(cx + s * 0.64f, cy - s * 0.10f),
                    new(cx + s * 0.56f, cy + s * 0.28f),
                    new(cx, cy + s * 0.56f)
                ];
                using var fg = MakePolygon(c, flames);
                DrawCelGeom(c, fg, bShadow, bRim, bInk, bAcc, bAcc, bAccHi, s, true);
                DrawCelPoly(BuildHeartPoints(cx, cy + s * 0.12f, s * 0.52f));
                break;
            }

            case "rain":
            {
                // Angled cel rain drops + chunky cloud top.
                for (int i = 0; i < 3; i++)
                {
                    float dropT = (age * 1.8f + i * 0.33f) % 1f;
                    float dx = cx + (i - 1) * s * 0.34f - dropT * s * 0.10f;
                    float dy = cy + s * 0.08f + dropT * s * 0.52f;
                    DrawCelLine(new(dx, dy), new(dx - s * 0.08f, dy + s * 0.22f), 5.5f);
                }
                DrawCelEllipse(cx - s * 0.30f, cy - s * 0.12f, s * 0.28f, s * 0.24f);
                DrawCelEllipse(cx + s * 0.28f, cy - s * 0.10f, s * 0.26f, s * 0.22f);
                DrawCelEllipse(cx, cy - s * 0.24f, s * 0.34f, s * 0.28f);
                break;
            }

            case "sun":
            {
                float rot = age * 0.55f;
                for (int i = 0; i < 8; i++)
                {
                    float a = rot + i * (MathF.PI / 4f);
                    Vector2 p0 = new(cx + MathF.Cos(a) * s * 0.50f, cy + MathF.Sin(a) * s * 0.50f);
                    Vector2 p1 = new(cx + MathF.Cos(a) * s * 0.72f, cy + MathF.Sin(a) * s * 0.72f);
                    DrawCelLine(p0, p1, 6f);
                }
                DrawCelEllipse(cx, cy, s * 0.38f, s * 0.38f);
                break;
            }

            case "moon":
            {
                var pts = new List<Vector2>();
                for (int i = 0; i <= 14; i++)
                {
                    float a = -MathF.PI * 0.65f + (i / 14f) * MathF.PI * 1.3f;
                    pts.Add(new(cx + MathF.Cos(a) * s * 0.52f, cy + MathF.Sin(a) * s * 0.52f));
                }
                for (int i = 14; i >= 0; i--)
                {
                    float a = -MathF.PI * 0.65f + (i / 14f) * MathF.PI * 1.3f;
                    pts.Add(new(cx + s * 0.20f + MathF.Cos(a) * s * 0.36f, cy - s * 0.06f + MathF.Sin(a) * s * 0.36f));
                }
                DrawCelPoly(pts.ToArray());
                DrawCelPoly(BuildStarPoints(cx + s * 0.24f, cy - s * 0.22f, s * 0.16f, s * 0.07f), false);
                break;
            }

            case "star":
            {
                float wobble = MathF.Sin(age * 3.0f) * 0.12f;
                var pts = BuildStarPoints(cx, cy, s * 0.62f, s * 0.28f, wobble);
                DrawCelPoly(pts);
                break;
            }

            case "fire":
            {
                float fl = MathF.Sin(age * 9.5f) * s * 0.06f;
                Vector2[] outer =
                [
                    new(cx - s * 0.42f, cy + s * 0.32f),
                    new(cx - s * 0.46f, cy - s * 0.10f),
                    new(cx - s * 0.20f + fl, cy - s * 0.28f),
                    new(cx + fl, cy - s * 0.72f),
                    new(cx + s * 0.28f - fl, cy - s * 0.24f),
                    new(cx + s * 0.46f, cy + s * 0.08f),
                    new(cx + s * 0.36f, cy + s * 0.42f),
                    new(cx, cy + s * 0.56f)
                ];
                DrawCelPoly(outer);
                Vector2[] inner =
                [
                    new(cx - s * 0.18f, cy + s * 0.32f),
                    new(cx - fl * 0.5f, cy - s * 0.18f),
                    new(cx + s * 0.20f, cy + s * 0.30f),
                    new(cx, cy + s * 0.44f)
                ];
                using var ig = MakePolygon(c, inner);
                c.FillGeometry(ig, bHi);
                break;
            }

            case "car":
            {
                float bounce = MathF.Sin(age * 12f) * 2.5f;
                Vector2[] body =
                [
                    new(cx - s * 0.68f, cy + s * 0.22f + bounce),
                    new(cx - s * 0.68f, cy - s * 0.04f + bounce),
                    new(cx - s * 0.38f, cy - s * 0.08f + bounce),
                    new(cx - s * 0.20f, cy - s * 0.34f + bounce),
                    new(cx + s * 0.24f, cy - s * 0.34f + bounce),
                    new(cx + s * 0.44f, cy - s * 0.06f + bounce),
                    new(cx + s * 0.70f, cy - s * 0.02f + bounce),
                    new(cx + s * 0.70f, cy + s * 0.22f + bounce)
                ];
                DrawCelPoly(body);
                DrawCelEllipse(cx - s * 0.36f, cy + s * 0.26f, s * 0.16f, s * 0.16f, bInk);
                DrawCelEllipse(cx + s * 0.36f, cy + s * 0.26f, s * 0.16f, s * 0.16f, bInk);
                c.FillEllipse(new Ellipse(new Vector2(cx - s * 0.36f, cy + s * 0.26f), s * 0.07f, s * 0.07f), bHi);
                c.FillEllipse(new Ellipse(new Vector2(cx + s * 0.36f, cy + s * 0.26f), s * 0.07f, s * 0.07f), bHi);
                break;
            }

            case "road":
            {
                Vector2[] ribbon =
                [
                    new(cx - s * 0.20f, cy - s * 0.56f),
                    new(cx + s * 0.20f, cy - s * 0.56f),
                    new(cx + s * 0.68f, cy + s * 0.56f),
                    new(cx - s * 0.68f, cy + s * 0.56f)
                ];
                DrawCelPoly(ribbon, withHighlight: false);
                float scroll = (age * 1.8f) % 1f;
                for (int i = 0; i < 4; i++)
                {
                    float d0 = ((i + scroll) / 4f);
                    float y0 = cy - s * 0.48f + d0 * d0 * s * 0.96f;
                    float y1 = Math.Min(cy + s * 0.50f, y0 + s * (0.08f + d0 * 0.12f));
                    c.DrawLine(new(cx, y0), new(cx, y1), bHi, 3.5f + d0 * 5f);
                }
                break;
            }

            case "city":
            {
                float bY = cy + s * 0.52f;
                Vector2[] sky =
                [
                    new(cx - s * 0.62f, bY),
                    new(cx - s * 0.62f, cy - s * 0.08f),
                    new(cx - s * 0.34f, cy - s * 0.08f),
                    new(cx - s * 0.34f, cy - s * 0.56f),
                    new(cx + s * 0.04f, cy - s * 0.56f),
                    new(cx + s * 0.04f, cy - s * 0.22f),
                    new(cx + s * 0.24f, cy - s * 0.22f),
                    new(cx + s * 0.24f, cy - s * 0.44f),
                    new(cx + s * 0.62f, cy - s * 0.44f),
                    new(cx + s * 0.62f, bY)
                ];
                DrawCelPoly(sky);
                // Crisp lit flat windows.
                for (int r = 0; r < 3; r++)
                {
                    c.FillRectangle(new Rect(cx - s * 0.26f, cy - s * 0.42f + r * s * 0.22f, s * 0.08f, s * 0.10f), bHi);
                    c.FillRectangle(new Rect(cx - s * 0.12f, cy - s * 0.42f + r * s * 0.22f, s * 0.08f, s * 0.10f), bHi);
                    c.FillRectangle(new Rect(cx + s * 0.34f, cy - s * 0.30f + r * s * 0.20f, s * 0.08f, s * 0.10f), bHi);
                    c.FillRectangle(new Rect(cx + s * 0.46f, cy - s * 0.30f + r * s * 0.20f, s * 0.08f, s * 0.10f), bHi);
                }
                break;
            }

            case "clock":
            {
                DrawCelEllipse(cx, cy, s * 0.50f, s * 0.50f);
                DrawCelEllipse(cx, cy, s * 0.38f, s * 0.38f, bHi);
                float minA = age * 1.4f - MathF.PI * 0.5f;
                float hrA = age * 0.25f - MathF.PI * 0.2f;
                c.DrawLine(new(cx, cy), new(cx + MathF.Cos(hrA) * s * 0.20f, cy + MathF.Sin(hrA) * s * 0.20f), bInk, 5.2f);
                c.DrawLine(new(cx, cy), new(cx + MathF.Cos(minA) * s * 0.30f, cy + MathF.Sin(minA) * s * 0.30f), bShade, 3.8f);
                c.FillEllipse(new Ellipse(new Vector2(cx, cy), 5f, 5f), bInk);
                break;
            }

            case "phone":
            {
                float shake = MathF.Sin(age * 20f) * 0.08f;
                var prev = c.Transform;
                c.Transform = Matrix3x2.CreateRotation(shake, new Vector2(cx, cy)) * prev;
                try
                {
                    var outer = new RoundedRectangle(new System.Drawing.RectangleF(cx - s * 0.32f, cy - s * 0.54f, s * 0.64f, s * 1.08f), s * 0.14f, s * 0.14f);
                    var sh = new RoundedRectangle(new System.Drawing.RectangleF(cx - s * 0.32f + 5f, cy - s * 0.54f + 5f, s * 0.64f, s * 1.08f), s * 0.14f, s * 0.14f);
                    c.FillRoundedRectangle(sh, bShadow);
                    c.DrawRoundedRectangle(outer, bRim, 10f);
                    c.DrawRoundedRectangle(outer, bInk, 6f);
                    c.FillRoundedRectangle(outer, bMid);
                    c.FillRectangle(new Rect(cx - s * 0.22f, cy - s * 0.38f, s * 0.44f, s * 0.66f), bHi);
                    c.FillEllipse(new Ellipse(new Vector2(cx, cy + s * 0.40f), 4.5f, 4.5f), bInk);
                }
                finally
                {
                    c.Transform = prev;
                }
                break;
            }

            case "rose":
            {
                DrawCelLine(new(cx, cy + s * 0.06f), new(cx, cy + s * 0.62f), 5.5f);
                DrawCelEllipse(cx - s * 0.22f, cy + s * 0.36f, s * 0.16f, s * 0.08f);
                DrawCelEllipse(cx + s * 0.22f, cy + s * 0.26f, s * 0.15f, s * 0.08f);
                DrawCelEllipse(cx, cy - s * 0.14f, s * 0.36f, s * 0.34f);
                c.FillEllipse(new Ellipse(new Vector2(cx - s * 0.06f, cy - s * 0.16f), s * 0.18f, s * 0.16f), bShade);
                c.FillEllipse(new Ellipse(new Vector2(cx - s * 0.04f, cy - s * 0.18f), s * 0.09f, s * 0.09f), bHi);
                break;
            }

            case "butterfly":
            {
                float flap = 0.62f + 0.38f * MathF.Abs(MathF.Sin(age * 9f));
                Vector2[] lWing =
                [
                    new(cx - s * 0.06f, cy),
                    new(cx - s * 0.64f * flap, cy - s * 0.48f),
                    new(cx - s * 0.56f * flap, cy + s * 0.06f),
                    new(cx - s * 0.42f * flap, cy + s * 0.44f),
                    new(cx - s * 0.06f, cy + s * 0.16f)
                ];
                Vector2[] rWing =
                [
                    new(cx + s * 0.06f, cy),
                    new(cx + s * 0.64f * flap, cy - s * 0.48f),
                    new(cx + s * 0.56f * flap, cy + s * 0.06f),
                    new(cx + s * 0.42f * flap, cy + s * 0.44f),
                    new(cx + s * 0.06f, cy + s * 0.16f)
                ];
                DrawCelPoly(lWing);
                DrawCelPoly(rWing);
                DrawCelEllipse(cx, cy + s * 0.04f, s * 0.07f, s * 0.32f, bInk);
                break;
            }

            case "crown":
            {
                Vector2[] cr =
                [
                    new(cx - s * 0.58f, cy + s * 0.34f),
                    new(cx - s * 0.64f, cy - s * 0.24f),
                    new(cx - s * 0.28f, cy + s * 0.04f),
                    new(cx, cy - s * 0.46f),
                    new(cx + s * 0.28f, cy + s * 0.04f),
                    new(cx + s * 0.64f, cy - s * 0.24f),
                    new(cx + s * 0.58f, cy + s * 0.34f)
                ];
                DrawCelPoly(cr);
                c.FillEllipse(new Ellipse(new Vector2(cx - s * 0.26f, cy + s * 0.18f), 6f, 6f), bAccHi);
                c.FillEllipse(new Ellipse(new Vector2(cx, cy + s * 0.18f), 7f, 7f), bHi);
                c.FillEllipse(new Ellipse(new Vector2(cx + s * 0.26f, cy + s * 0.18f), 6f, 6f), bAccHi);
                break;
            }
        }
    }

    private static ID2D1PathGeometry MakePolygon(ID2D1DeviceContext c, Vector2[] pts)
    {
        using var factory = c.Factory;
        var geom = factory.CreatePathGeometry();
        using var sink = geom.Open();
        sink.BeginFigure(pts[0], FigureBegin.Filled);
        for (int i = 1; i < pts.Length; i++)
            sink.AddLine(pts[i]);
        sink.EndFigure(FigureEnd.Closed);
        sink.Close();
        return geom;
    }

    private static void DrawCelGeom(
        ID2D1DeviceContext c,
        ID2D1Geometry geom,
        ID2D1SolidColorBrush bShadow,
        ID2D1SolidColorBrush bRim,
        ID2D1SolidColorBrush bInk,
        ID2D1SolidColorBrush bShade,
        ID2D1SolidColorBrush bMid,
        ID2D1SolidColorBrush bHi,
        float s,
        bool withBands)
    {
        var bounds = geom.GetBounds();
        var prev = c.Transform;

        // Solid offset 3D shadow (down-right, hard edge).
        c.Transform = Matrix3x2.CreateTranslation(5.5f, 5.5f) * prev;
        c.FillGeometry(geom, bShadow);
        c.Transform = prev;

        // Thin light outer rim + thick dark ink outline.
        c.DrawGeometry(geom, bRim, 11f);
        c.DrawGeometry(geom, bInk, 6.8f);

        if (!withBands)
        {
            c.FillGeometry(geom, bMid);
            return;
        }

        // 3 hard-edged flat cel tones clipped horizontally across bounds (zero blur, zero gradients!).
        float h = Math.Max(4f, bounds.Bottom - bounds.Top);
        float yTop = bounds.Top + h * 0.30f;
        float yBot = bounds.Top + h * 0.68f;

        float bw = bounds.Right - bounds.Left;
        c.PushAxisAlignedClip(new Rect(bounds.Left - 2f, bounds.Top - 2f, bw + 4f, yTop - bounds.Top + 2f), AntialiasMode.Aliased);
        c.FillGeometry(geom, bHi);
        c.PopAxisAlignedClip();

        c.PushAxisAlignedClip(new Rect(bounds.Left - 2f, yTop, bw + 4f, yBot - yTop), AntialiasMode.Aliased);
        c.FillGeometry(geom, bMid);
        c.PopAxisAlignedClip();

        c.PushAxisAlignedClip(new Rect(bounds.Left - 2f, yBot, bw + 4f, bounds.Bottom - yBot + 4f), AntialiasMode.Aliased);
        c.FillGeometry(geom, bShade);
        c.PopAxisAlignedClip();
    }

    private static Vector2[] BuildHeartPoints(float cx, float cy, float size)
    {
        const int n = 24;
        var pts = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float a = (i / (float)n) * MathF.PI * 2f;
            float x = 16f * MathF.Pow(MathF.Sin(a), 3f);
            float y = -(13f * MathF.Cos(a) - 5f * MathF.Cos(2f * a) - 2f * MathF.Cos(3f * a) - MathF.Cos(4f * a));
            pts[i] = new Vector2(cx + (x / 16f) * size, cy + (y / 16f) * size);
        }
        return pts;
    }

    private static Vector2[] BuildHalfHeart(float cx, float cy, float size, bool isLeft)
    {
        var full = BuildHeartPoints(cx, cy, size);
        var half = new List<Vector2>();
        foreach (var p in full)
        {
            if (isLeft ? p.X <= cx + 1f : p.X >= cx - 1f)
                half.Add(p);
        }
        // Jagged crack down the center.
        float zig = size * 0.14f;
        half.Add(new(cx + (isLeft ? -zig : zig), cy + size * 0.25f));
        half.Add(new(cx + (isLeft ? zig * 0.6f : -zig * 0.6f), cy - size * 0.05f));
        half.Add(new(cx, cy - size * 0.35f));
        return half.ToArray();
    }

    private static Vector2[] BuildStarPoints(float cx, float cy, float outerR, float innerR, float rot = 0f)
    {
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float r = i % 2 == 0 ? outerR : innerR;
            float a = rot - MathF.PI * 0.5f + i * (MathF.PI / 5f);
            pts[i] = new Vector2(cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r);
        }
        return pts;
    }
}

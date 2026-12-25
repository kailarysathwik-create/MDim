using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Objects;

/// <summary>
/// Procedurally renders keyword-triggered objects (rain, heart, moon, star, fire, night, bird, flower)
/// as neon line art OR ASCII glyphs matching the active style. Enforces max 2 active object types,
/// peripheral safe zones away from lyrics, and subtle beat-driven ambient particles on non-matches.
/// </summary>
public sealed class LyricObjectsRenderer
{
    private const int MaxConcurrentTypes = 2;
    private const double ObjectLifetimeSeconds = 3.8;

    private sealed class ActiveObjectEffect
    {
        public string Category { get; init; } = string.Empty;
        public double StartedAt { get; init; }
        public bool PlaceRight { get; init; }
        public int Seed { get; init; }
    }

    private sealed class AmbientParticle
    {
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public float Size;
        public float Alpha;
        public int ColorIndex;
    }

    private readonly List<ActiveObjectEffect> _active = new(4);
    private readonly List<AmbientParticle> _particles = new(24);
    private ID2D1SolidColorBrush? _particleBrush;
    private int _lastLineIdx = int.MinValue;
    private int _lastWordIdx = -1;
    private bool _sideToggle;
    private bool _particlesSeeded;

    public void Render(in D2DRenderContext ctx, LyricObjectRenderMode mode, float fisheyeStrength = 0f)
    {
        var frame = ctx.Frame;
        if (!frame.ShowObjects || frame.ObjectIntensity <= 0.01f)
            return;

        float intensity = Math.Clamp(frame.ObjectIntensity, 0f, 1.5f);
        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        double now = frame.ElapsedSeconds;
        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);

        // Expire finished object effects.
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            if (now - _active[i].StartedAt >= ObjectLifetimeSeconds)
                _active.RemoveAt(i);
        }

        // Trigger pre-matched object cues attached to the active word (zero string matching per frame!).
        bool lineChanged = frame.CurrentLineIndex != _lastLineIdx;
        bool wordChanged = frame.WordIndex != _lastWordIdx;
        if (lineChanged || wordChanged)
        {
            _lastLineIdx = frame.CurrentLineIndex;
            _lastWordIdx = frame.WordIndex;

            if (frame.CurrentLine?.ObjectCues is { Count: > 0 } cues && frame.WordIndex >= 0)
            {
                foreach (var cue in cues)
                {
                    if (cue.WordIndex != frame.WordIndex)
                        continue;

                    // Refresh existing type if already active; otherwise enforce max 2 concurrent types.
                    int existing = _active.FindIndex(a => string.Equals(a.Category, cue.Category, StringComparison.OrdinalIgnoreCase));
                    if (existing >= 0)
                    {
                        _active[existing] = new ActiveObjectEffect
                        {
                            Category = cue.Category,
                            StartedAt = now,
                            PlaceRight = _active[existing].PlaceRight,
                            Seed = _active[existing].Seed
                        };
                    }
                    else
                    {
                        if (_active.Count >= MaxConcurrentTypes)
                            _active.RemoveAt(0);

                        _sideToggle = !_sideToggle;
                        _active.Add(new ActiveObjectEffect
                        {
                            Category = cue.Category,
                            StartedAt = now,
                            PlaceRight = _sideToggle,
                            Seed = Random.Shared.Next(1, 10000)
                        });
                    }
                }
            }
        }

        if (_active.Count > 0)
        {
            foreach (var fx in _active)
            {
                float age = (float)(now - fx.StartedAt);
                float t = Math.Clamp(age / (float)ObjectLifetimeSeconds, 0f, 1f);
                float fade = ComputeEnvelope(t) * Math.Clamp(intensity, 0f, 1f);
                if (fade <= 0.01f)
                    continue;

                // Normal mode keeps objects in peripheral safe zones.
                // Fisheye mode gives depth: objects start small near the center, then grow and curve outward past the lens!
                float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
                float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f) + frame.LyricVerticalPosition * (h * 0.28f);
                float zoneCenterX;
                float zoneCenterY;
                float zoneRadius;
                float depthScale = 1f;

                if (fisheyeStrength > 0.01f)
                {
                    float easeOut = t * t * (1.6f - 0.6f * t);
                    float baseAngle = fx.PlaceRight ? -0.35f : (MathF.PI + 0.35f);
                    float angle = baseAngle + MathF.Sin(t * 1.9f + fx.Seed * 0.01f) * 0.38f * fisheyeStrength;
                    float startDist = Math.Min(w, h) * 0.14f;
                    float endDist = Math.Max(w, h) * 0.56f;
                    float dist = startDist + (endDist - startDist) * easeOut;

                    zoneCenterX = cx + MathF.Cos(angle) * dist;
                    zoneCenterY = cy + MathF.Sin(angle) * dist * 0.72f;
                    depthScale = 0.42f + easeOut * (0.95f + fisheyeStrength * 0.45f);
                    zoneRadius = Math.Min(w, h) * 0.11f * depthScale;
                }
                else
                {
                    zoneCenterX = fx.PlaceRight ? w * 0.86f : w * 0.14f;
                    zoneCenterY = h * 0.34f;
                    zoneRadius = Math.Min(w, h) * 0.14f;
                }

                if (frame.VisualTheme == VisualTheme.Cel)
                    DrawCelObject(ctx.Canvas, fx, zoneCenterX, zoneCenterY, zoneRadius, t, fade, frame);
                else if (mode == LyricObjectRenderMode.Ascii && ctx.Atlas is { IsReady: true })
                    DrawAsciiObject(ctx.Canvas, ctx.Atlas, fx, zoneCenterX, zoneCenterY, zoneRadius, t, fade, frame);
                else
                    DrawNeonObject(ctx.Canvas, fx, zoneCenterX, zoneCenterY, zoneRadius, t, fade, frame);
            }
        }
        else
        {
            // No keyword match active: render subtle beat-reactive particles in album colors.
            RenderAmbientParticles(ctx, mode, w, h, dt, intensity, fisheyeStrength);
        }
    }

    private void RenderAmbientParticles(in D2DRenderContext ctx, LyricObjectRenderMode mode, float w, float h, float dt, float intensity, float fisheyeStrength)
    {
        if (!_particlesSeeded)
        {
            _particlesSeeded = true;
            var rng = Random.Shared;
            for (int i = 0; i < 18; i++)
            {
                bool right = i % 2 == 0;
                _particles.Add(new AmbientParticle
                {
                    X = right ? w * (0.78f + rng.NextSingle() * 0.19f) : w * (0.03f + rng.NextSingle() * 0.19f),
                    Y = h * (0.12f + rng.NextSingle() * 0.72f),
                    Vx = (rng.NextSingle() - 0.5f) * 14f,
                    Vy = -12f - rng.NextSingle() * 18f,
                    Size = 2.0f + rng.NextSingle() * 3.0f,
                    Alpha = 0.20f + rng.NextSingle() * 0.35f,
                    ColorIndex = i % 3
                });
            }
        }

        float beatBoost = ctx.Frame.BeatTriggered ? 1.8f : (1f + ctx.Frame.BassLevel * 0.65f);
        float lensCx = ctx.Frame.WorkAreaCenterX > 0 ? ctx.Frame.WorkAreaCenterX : w * 0.5f;
        float lensCy = (ctx.Frame.WorkAreaCenterY > 0 ? ctx.Frame.WorkAreaCenterY : h * 0.5f) + ctx.Frame.LyricVerticalPosition * (h * 0.28f);
        float maxR = MathF.Sqrt(lensCx * lensCx + lensCy * lensCy);

        foreach (var p in _particles)
        {
            float drawScale = 1f;
            if (fisheyeStrength > 0.01f)
            {
                float dx = p.X - lensCx;
                float dy = p.Y - lensCy;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < 8f) { dx = p.ColorIndex % 2 == 0 ? 12f : -12f; dy = -8f; d = 14.4f; }
                float speed = (48f + (d / Math.Max(1f, maxR)) * 180f) * dt * beatBoost * (0.65f + fisheyeStrength);
                p.X += (dx / d) * speed;
                p.Y += (dy / d) * speed;
                drawScale = 0.45f + (d / Math.Max(1f, maxR)) * (1.25f + fisheyeStrength * 0.5f);

                if (p.X < -20f || p.X > w + 20f || p.Y < -20f || p.Y > h + 20f)
                {
                    float ang = (float)(Random.Shared.NextDouble() * Math.PI * 2.0);
                    float sr = 36f + Random.Shared.NextSingle() * 55f;
                    p.X = lensCx + MathF.Cos(ang) * sr;
                    p.Y = lensCy + MathF.Sin(ang) * sr;
                }
            }
            else
            {
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt * beatBoost;
                if (p.Y < h * 0.08f)
                    p.Y = h * 0.86f;
            }

            var col = p.ColorIndex switch
            {
                0 => ctx.Frame.Color0,
                1 => ctx.Frame.Color1,
                _ => ctx.Frame.Color2
            };
            float alpha = Math.Clamp(p.Alpha * intensity * (0.6f + ctx.Frame.BassLevel * 0.5f), 0f, 0.75f);

            if (ctx.Frame.VisualTheme == VisualTheme.Cel)
            {
                float r = p.Size * beatBoost * drawScale * 1.15f;
                var (hi, mid, _, ink, rim) = TextMotionHelper.ComputeCelTones(ctx.Frame.Color0, ctx.Frame.Color1);
                _particleBrush ??= ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));
                _particleBrush.Color = new Color4(ink.Rf, ink.Gf, ink.Bf, alpha * 0.90f);
                ctx.Canvas.FillEllipse(new Ellipse(new Vector2(p.X + 2f, p.Y + 2f), r + 1.5f, r + 1.5f), _particleBrush);
                _particleBrush.Color = new Color4(rim.Rf, rim.Gf, rim.Bf, alpha * 0.72f);
                ctx.Canvas.FillEllipse(new Ellipse(new Vector2(p.X, p.Y), r + 2.2f, r + 2.2f), _particleBrush);
                _particleBrush.Color = new Color4(ink.Rf, ink.Gf, ink.Bf, alpha);
                ctx.Canvas.FillEllipse(new Ellipse(new Vector2(p.X, p.Y), r + 1.2f, r + 1.2f), _particleBrush);
                _particleBrush.Color = new Color4((p.ColorIndex == 0 ? hi : mid).Rf, (p.ColorIndex == 0 ? hi : mid).Gf, (p.ColorIndex == 0 ? hi : mid).Bf, alpha);
                ctx.Canvas.FillEllipse(new Ellipse(new Vector2(p.X, p.Y), r, r), _particleBrush);
            }
            else if (mode == LyricObjectRenderMode.Ascii && ctx.Atlas is { IsReady: true })
            {
                ctx.Atlas.BeginBatch(ctx.Canvas, out var prev);
                ctx.Atlas.DrawChar(ctx.Canvas, ctx.Frame.BeatTriggered ? '*' : '.', p.X, p.Y,
                    ctx.Atlas.CellWidth * 0.8f * drawScale, ctx.Atlas.CellHeight * 0.8f * drawScale,
                    new Color4(col.Rf, col.Gf, col.Bf, alpha));
                ctx.Atlas.EndBatch(ctx.Canvas, prev);
            }
            else
            {
                float r = p.Size * beatBoost * drawScale;
                _particleBrush ??= ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));
                _particleBrush.Color = new Color4(col.Rf, col.Gf, col.Bf, alpha);
                ctx.Canvas.FillEllipse(new Ellipse(new Vector2(p.X, p.Y), r, r), _particleBrush);
            }
        }
    }

    private static void DrawCelObject(
        ID2D1DeviceContext canvas,
        ActiveObjectEffect fx,
        float cx,
        float cy,
        float radius,
        float t,
        float fade,
        in StyleFrameContext frame)
    {
        var (hi, mid, shade, ink, rim) = TextMotionHelper.ComputeCelTones(
            fx.PlaceRight ? frame.Color1 : frame.Color0,
            fx.PlaceRight ? frame.Color0 : frame.Color1);

        using var shadowBrush = canvas.CreateSolidColorBrush(new Color4(ink.Rf, ink.Gf, ink.Bf, 0.88f * fade));
        using var rimBrush = canvas.CreateSolidColorBrush(new Color4(rim.Rf, rim.Gf, rim.Bf, 0.90f * fade));
        using var inkBrush = canvas.CreateSolidColorBrush(new Color4(ink.Rf, ink.Gf, ink.Bf, fade));
        using var hiBrush = canvas.CreateSolidColorBrush(new Color4(hi.Rf, hi.Gf, hi.Bf, fade));
        using var midBrush = canvas.CreateSolidColorBrush(new Color4(mid.Rf, mid.Gf, mid.Bf, fade));
        using var shadeBrush = canvas.CreateSolidColorBrush(new Color4(shade.Rf, shade.Gf, shade.Bf, fade));

        void CelLine(Vector2 a, Vector2 b, float thick)
        {
            canvas.DrawLine(a + new Vector2(3.5f, 3.5f), b + new Vector2(3.5f, 3.5f), shadowBrush, thick + 3.5f);
            canvas.DrawLine(a, b, rimBrush, thick + 6.5f);
            canvas.DrawLine(a, b, inkBrush, thick + 4.0f);
            canvas.DrawLine(a, b, midBrush, thick);
            canvas.DrawLine(a, new Vector2((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f), hiBrush, thick * 0.65f);
        }

        void CelDisc(float x, float y, float r)
        {
            canvas.FillEllipse(new Ellipse(new Vector2(x + 3.5f, y + 3.5f), r + 2f, r + 2f), shadowBrush);
            canvas.FillEllipse(new Ellipse(new Vector2(x, y), r + 4.2f, r + 4.2f), rimBrush);
            canvas.FillEllipse(new Ellipse(new Vector2(x, y), r + 2.6f, r + 2.6f), inkBrush);
            canvas.FillEllipse(new Ellipse(new Vector2(x, y), r, r), shadeBrush);
            canvas.FillEllipse(new Ellipse(new Vector2(x - r * 0.14f, y - r * 0.14f), r * 0.80f, r * 0.80f), midBrush);
            canvas.FillEllipse(new Ellipse(new Vector2(x - r * 0.28f, y - r * 0.30f), r * 0.42f, r * 0.42f), hiBrush);
        }

        switch (fx.Category)
        {
            case "rain":
                for (int i = 0; i < 10; i++)
                {
                    float rx = cx + (((fx.Seed + i * 37) % 100) / 100f - 0.5f) * radius * 2.0f;
                    float cycle = (t * 2.2f + i * 0.19f) % 1f;
                    float ry = cy - radius + cycle * radius * 2.1f;
                    CelLine(new(rx, ry), new(rx - 4f, ry + 18f), 3.6f);
                }
                break;

            case "heart":
                for (int i = 0; i < 3; i++)
                {
                    float local = Math.Clamp(t * 1.2f - i * 0.15f, 0f, 1f);
                    float hx = cx + (i - 1) * radius * 0.45f + MathF.Sin(local * 5f + i) * 10f;
                    float hy = cy + radius * 0.45f - local * radius * 1.35f;
                    float hs = (18f + i * 4f) * (0.85f + 0.18f * frame.BassLevel);
                    const int segs = 16;
                    for (int s = 0; s < segs; s++)
                    {
                        float a0 = (s / (float)segs) * MathF.PI * 2f;
                        float a1 = ((s + 1) / (float)segs) * MathF.PI * 2f;
                        static Vector2 HP(float a, float cx0, float cy0, float k) =>
                            new(cx0 + MathF.Pow(MathF.Sin(a), 3f) * k,
                                cy0 - (13f * MathF.Cos(a) - 5f * MathF.Cos(2f * a) - 2f * MathF.Cos(3f * a) - MathF.Cos(4f * a)) * (k / 16f));
                        CelLine(HP(a0, hx, hy, hs), HP(a1, hx, hy, hs), 3.2f);
                    }
                }
                break;

            case "moon":
                CelDisc(cx, cy, radius * 0.46f);
                break;

            case "star":
                for (int i = 0; i < 6; i++)
                {
                    float sx = cx + (((fx.Seed + i * 53) % 100) / 100f - 0.5f) * radius * 1.9f;
                    float sy = cy + (((fx.Seed + i * 29) % 100) / 100f - 0.5f) * radius * 1.5f;
                    float sr = 12f * (0.55f + 0.45f * MathF.Abs(MathF.Sin(t * 7f + i * 1.2f)));
                    CelLine(new(sx - sr, sy), new(sx + sr, sy), 3.2f);
                    CelLine(new(sx, sy - sr), new(sx, sy + sr), 3.2f);
                }
                break;

            case "fire":
                for (int i = 0; i < 9; i++)
                {
                    float cycle = (t * 2.0f + i * 0.14f) % 1f;
                    float ex = cx + MathF.Sin(cycle * 7f + i) * radius * 0.5f;
                    float ey = cy + radius * 0.7f - cycle * radius * 1.9f;
                    CelDisc(ex, ey, 5.5f + (1f - cycle) * 6f);
                }
                break;

            case "night":
                for (int i = 0; i < 7; i++)
                {
                    float fxX = cx + MathF.Sin(t * 2.1f + i * 1.7f) * radius * 0.85f;
                    float fxY = cy + MathF.Cos(t * 1.8f + i * 2.3f) * radius * 0.72f;
                    CelDisc(fxX, fxY, 5.5f + 3f * MathF.Abs(MathF.Sin(t * 5f + i)));
                }
                break;

            case "bird":
                for (int i = 0; i < 3; i++)
                {
                    float dir = fx.PlaceRight ? -1f : 1f;
                    float bx = cx + dir * (t * 1.5f - 0.75f) * radius * 2.2f + (i - 1) * 34f;
                    float by = cy + (i - 1) * 20f + MathF.Sin(t * 8f + i) * 8f;
                    float flap = MathF.Sin(t * 14f + i * 1.4f) * 9f;
                    CelLine(new(bx - 16f, by - flap), new(bx, by), 3.2f);
                    CelLine(new(bx, by), new(bx + 16f, by - flap), 3.2f);
                }
                break;

            case "flower":
                for (int i = 0; i < 7; i++)
                {
                    float px = cx + (((fx.Seed + i * 41) % 100) / 100f - 0.5f) * radius * 1.9f + MathF.Sin(t * 4f + i) * 20f;
                    float py = cy - radius * 0.5f + ((t + i * 0.16f) % 1f) * radius * 1.8f;
                    CelDisc(px, py, 8f);
                }
                break;
        }
    }

    private static void DrawNeonObject(
        ID2D1DeviceContext canvas,
        ActiveObjectEffect fx,
        float cx,
        float cy,
        float radius,
        float t,
        float fade,
        in StyleFrameContext frame)
    {
        var col = fx.PlaceRight ? frame.Color1 : frame.Color0;
        var hot = RgbColor.Lerp(col, RgbColor.White, 0.5f);
        using var glow = canvas.CreateSolidColorBrush(new Color4(col.Rf, col.Gf, col.Bf, 0.35f * fade));
        using var core = canvas.CreateSolidColorBrush(new Color4(hot.Rf, hot.Gf, hot.Bf, 0.92f * fade));

        switch (fx.Category)
        {
            case "rain":
                for (int i = 0; i < 12; i++)
                {
                    float rx = cx + (((fx.Seed + i * 37) % 100) / 100f - 0.5f) * radius * 2.0f;
                    float cycle = (t * 2.4f + i * 0.17f) % 1f;
                    float ry = cy - radius + cycle * radius * 2.2f;
                    canvas.DrawLine(new(rx, ry), new(rx - 3f, ry + 18f), glow, 5f);
                    canvas.DrawLine(new(rx, ry), new(rx - 3f, ry + 18f), core, 1.8f);
                }
                break;

            case "heart":
                for (int i = 0; i < 3; i++)
                {
                    float local = Math.Clamp(t * 1.2f - i * 0.15f, 0f, 1f);
                    float hx = cx + (i - 1) * radius * 0.45f + MathF.Sin(local * 5f + i) * 10f;
                    float hy = cy + radius * 0.5f - local * radius * 1.4f;
                    float hs = (16f + i * 4f) * (0.7f + 0.3f * MathF.Sin(frame.BassLevel * 3f + 0.5f));
                    DrawNeonHeart(canvas, hx, hy, hs, glow, core);
                }
                break;

            case "moon":
                float r = radius * 0.48f;
                canvas.DrawEllipse(new Ellipse(new Vector2(cx, cy), r, r), glow, 8f);
                canvas.DrawEllipse(new Ellipse(new Vector2(cx, cy), r, r), core, 2.2f);
                canvas.DrawEllipse(new Ellipse(new Vector2(cx + r * 0.36f, cy - r * 0.14f), r * 0.80f, r * 0.80f), glow, 3f);
                break;

            case "star":
                for (int i = 0; i < 7; i++)
                {
                    float sx = cx + (((fx.Seed + i * 53) % 100) / 100f - 0.5f) * radius * 2.0f;
                    float sy = cy + (((fx.Seed + i * 29) % 100) / 100f - 0.5f) * radius * 1.6f;
                    float tw = 0.4f + 0.6f * MathF.Abs(MathF.Sin(t * 9f + i * 1.3f));
                    float sr = 12f * tw;
                    canvas.DrawLine(new(sx - sr, sy), new(sx + sr, sy), glow, 4.5f);
                    canvas.DrawLine(new(sx, sy - sr), new(sx, sy + sr), glow, 4.5f);
                    canvas.DrawLine(new(sx - sr, sy), new(sx + sr, sy), core, 1.6f);
                    canvas.DrawLine(new(sx, sy - sr), new(sx, sy + sr), core, 1.6f);
                }
                break;

            case "fire":
                for (int i = 0; i < 14; i++)
                {
                    float cycle = (t * 2.0f + i * 0.13f) % 1f;
                    float ex = cx + MathF.Sin(cycle * 7f + i) * radius * 0.5f;
                    float ey = cy + radius * 0.8f - cycle * radius * 2.0f;
                    float er = (3f + (1f - cycle) * 4f);
                    canvas.FillEllipse(new Ellipse(new Vector2(ex, ey), er * 2f, er * 2f), glow);
                    canvas.FillEllipse(new Ellipse(new Vector2(ex, ey), er, er), core);
                }
                break;

            case "night":
                for (int i = 0; i < 9; i++)
                {
                    float fxX = cx + MathF.Sin(t * 2.2f + i * 1.7f) * radius * 0.85f;
                    float fxY = cy + MathF.Cos(t * 1.8f + i * 2.3f) * radius * 0.72f;
                    float pulse = 0.35f + 0.65f * MathF.Abs(MathF.Sin(t * 6f + i * 0.9f));
                    canvas.FillEllipse(new Ellipse(new Vector2(fxX, fxY), 8f * pulse, 8f * pulse), glow);
                    canvas.FillEllipse(new Ellipse(new Vector2(fxX, fxY), 3f * pulse, 3f * pulse), core);
                }
                break;

            case "bird":
                for (int i = 0; i < 3; i++)
                {
                    float dir = fx.PlaceRight ? -1f : 1f;
                    float bx = cx + dir * (t * 1.6f - 0.8f) * radius * 2.2f + (i - 1) * 32f;
                    float by = cy + (i - 1) * 20f + MathF.Sin(t * 8f + i) * 8f;
                    float flap = MathF.Sin(t * 14f + i * 1.4f) * 8f;
                    canvas.DrawLine(new(bx - 14f, by - flap), new(bx, by), core, 2.2f);
                    canvas.DrawLine(new(bx, by), new(bx + 14f, by - flap), core, 2.2f);
                }
                break;

            case "flower":
                for (int i = 0; i < 8; i++)
                {
                    float px = cx + (((fx.Seed + i * 41) % 100) / 100f - 0.5f) * radius * 1.9f + MathF.Sin(t * 4f + i) * 22f;
                    float py = cy - radius * 0.6f + ((t + i * 0.14f) % 1f) * radius * 1.9f;
                    canvas.DrawEllipse(new Ellipse(new Vector2(px, py), 8f, 4f), glow, 3.5f);
                    canvas.DrawEllipse(new Ellipse(new Vector2(px, py), 6f, 3f), core, 1.4f);
                }
                break;
        }
    }

    private static void DrawNeonHeart(ID2D1DeviceContext canvas, float cx, float cy, float s, ID2D1SolidColorBrush glow, ID2D1SolidColorBrush core)
    {
        const int segs = 20;
        Vector2 prev = Vector2.Zero;
        for (int i = 0; i <= segs; i++)
        {
            float a = (i / (float)segs) * MathF.PI * 2f;
            float x = 16f * MathF.Pow(MathF.Sin(a), 3f);
            float y = -(13f * MathF.Cos(a) - 5f * MathF.Cos(2f * a) - 2f * MathF.Cos(3f * a) - MathF.Cos(4f * a));
            var pt = new Vector2(cx + (x / 16f) * s, cy + (y / 16f) * s);
            if (i > 0)
            {
                canvas.DrawLine(prev, pt, glow, 5f);
                canvas.DrawLine(prev, pt, core, 1.8f);
            }
            prev = pt;
        }
    }

    private static void DrawAsciiObject(
        ID2D1DeviceContext canvas,
        GlyphAtlas atlas,
        ActiveObjectEffect fx,
        float cx,
        float cy,
        float radius,
        float t,
        float fade,
        in StyleFrameContext frame)
    {
        char glyph = fx.Category switch
        {
            "rain" => '|',
            "heart" => '<',
            "moon" => ')',
            "star" => '*',
            "fire" => '^',
            "night" => '.',
            "bird" => 'v',
            "flower" => '@',
            _ => '+'
        };

        var col = fx.PlaceRight ? frame.Color1 : frame.Color0;
        var color4 = new Color4(col.Rf, col.Gf, col.Bf, fade * 0.92f);

        atlas.BeginBatch(canvas, out var prev);
        try
        {
            int count = fx.Category is "moon" ? 1 : 9;
            float scale = fx.Category is "moon" ? 2.8f : 1.0f;
            float cw = atlas.CellWidth * scale;
            float ch = atlas.CellHeight * scale;

            for (int i = 0; i < count; i++)
            {
                float x = cx + (((fx.Seed + i * 31) % 100) / 100f - 0.5f) * radius * 1.8f;
                float y = fx.Category switch
                {
                    "rain" => cy - radius + ((t * 2.2f + i * 0.17f) % 1f) * radius * 2.1f,
                    "fire" => cy + radius * 0.7f - ((t * 1.9f + i * 0.15f) % 1f) * radius * 1.8f,
                    "bird" => cy + MathF.Sin(t * 7f + i) * 18f,
                    _ => cy + (((fx.Seed + i * 47) % 100) / 100f - 0.5f) * radius * 1.5f
                };

                if (fx.Category == "bird")
                    x = cx + (t * 1.4f - 0.7f) * radius * 2.0f + (i - 4) * 18f;

                if (fx.Category == "heart")
                {
                    atlas.DrawChar(canvas, '<', x, y, cw, ch, color4);
                    atlas.DrawChar(canvas, '3', x + cw * 0.85f, y, cw, ch, color4);
                }
                else
                {
                    atlas.DrawChar(canvas, glyph, x, y, cw, ch, color4);
                }
            }
        }
        finally
        {
            atlas.EndBatch(canvas, prev);
        }
    }

    private static float ComputeEnvelope(float t)
    {
        if (t < 0.15f) return t / 0.15f;
        if (t > 0.72f) return Math.Clamp((1f - t) / 0.28f, 0f, 1f);
        return 1f;
    }
}

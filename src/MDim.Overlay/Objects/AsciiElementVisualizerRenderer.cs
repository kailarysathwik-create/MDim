using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Objects;

/// <summary>
/// Audio-reactive 3D ASCII musical note visualizer rendered natively via GlyphAtlas.
/// Zero per-frame TextLayout, brush, or particle list allocations.
/// Supports Treble Clef, Eighth Note, Beamed Notes, and Auto-Cycle per song.
/// </summary>
public sealed class AsciiElementVisualizerRenderer : IDisposable
{
    private const string AsciiCore = "@#%*";
    private const string AsciiRim = "*+~=";
    private const string AsciiShade = ":.-";
    private const int MaxSparks = 96;
    private const int OrbiterCount = 24;

    private enum ParticleTier : byte
    {
        Shade = 0,
        Core = 1,
        Rim = 2
    }

    private readonly struct NoteParticle
    {
        public readonly float Bx;
        public readonly float By;
        public readonly float Bz;
        public readonly char Ch;
        public readonly ParticleTier Tier;
        public readonly float GlitterPhase;
        public readonly float SizeFactor;
        public readonly byte BandIndex;

        public NoteParticle(float bx, float by, float bz, char ch, ParticleTier tier, float glitterPhase, float sizeFactor, byte bandIndex)
        {
            Bx = bx;
            By = by;
            Bz = bz;
            Ch = ch;
            Tier = tier;
            GlitterPhase = glitterPhase;
            SizeFactor = sizeFactor;
            BandIndex = bandIndex;
        }
    }

    private struct ProjectedParticle
    {
        public float X;
        public float Y;
        public float Z;
        public float Scale;
        public float Band;
        public int ParticleIndex;
    }

    private struct BurstSpark
    {
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public float Life;
        public float Size;
        public bool White;
    }

    private readonly struct Orbiter
    {
        public readonly float Angle;
        public readonly float Radius;
        public readonly float Speed;
        public readonly float YOff;
        public readonly char Ch;
        public readonly float Phase;
        public readonly byte BandIndex;

        public Orbiter(float angle, float radius, float speed, float yOff, char ch, float phase, byte bandIndex)
        {
            Angle = angle;
            Radius = radius;
            Speed = speed;
            YOff = yOff;
            Ch = ch;
            Phase = phase;
            BandIndex = bandIndex;
        }
    }

    private readonly NoteParticle[] _trebleParticles;
    private readonly NoteParticle[] _eighthParticles;
    private readonly NoteParticle[] _beamedParticles;
    private readonly Orbiter[] _orbiters;
    private readonly BurstSpark[] _sparks = new BurstSpark[MaxSparks];
    private readonly ProjectedParticle[] _projected;
    private readonly float[] _smoothBands = new float[16];
    private readonly Random _rng = new(4219);

    private int _sparkCursor;
    private float _smoothBass;
    private float _smoothMid;
    private float _smoothHigh;
    private float _beatPulse;
    private float _time;
    private float _currentScale = 1f;

    // Cached D2D resources (reused across frames, disposed cleanly)
    private ID2D1DeviceContext? _cachedCtx;
    private ID2D1SolidColorBrush? _sparkBrush;
    private ID2D1RadialGradientBrush? _hazeBrush;
    private ID2D1GradientStopCollection? _hazeStops;
    private RgbColor _lastHazeColor;
    private bool _hasHazeColor;
    private bool _disposed;

    public AsciiElementVisualizerRenderer()
    {
        _trebleParticles = BuildTrebleClef();
        _eighthParticles = BuildEighthNote();
        _beamedParticles = BuildBeamedNotes();

        int maxCount = Math.Max(_trebleParticles.Length, Math.Max(_eighthParticles.Length, _beamedParticles.Length));
        _projected = new ProjectedParticle[maxCount];

        _orbiters = new Orbiter[OrbiterCount];
        for (int i = 0; i < OrbiterCount; i++)
        {
            char ch = (i % 4) switch
            {
                0 => '*',
                1 => '+',
                2 => '.',
                _ => ':'
            };
            _orbiters[i] = new Orbiter(
                angle: i * (MathF.Tau / OrbiterCount),
                radius: 0.94f + (i % 3) * 0.16f,
                speed: 0.22f + (i % 4) * 0.06f,
                yOff: MathF.Sin(i * 1.9f) * 0.72f,
                ch: ch,
                phase: i * 0.65f,
                bandIndex: (byte)(i % 16));
        }
    }

    public static AsciiElementShape ResolveActiveShape(AsciiElementShape configured, int trackGeneration)
    {
        if (configured != AsciiElementShape.AutoCycle)
            return configured;

        int idx = Math.Abs(trackGeneration) % 3;
        return idx switch
        {
            0 => AsciiElementShape.TrebleClef,
            1 => AsciiElementShape.EighthNote,
            _ => AsciiElementShape.BeamedNotes
        };
    }

    public void Render(in D2DRenderContext ctx, bool heroMode)
    {
        if (_disposed || ctx.Atlas is null || !ctx.Atlas.IsReady)
            return;

        var frame = ctx.Frame;
        float intensity = Math.Clamp(frame.AsciiElementIntensity, 0f, 1.0f);
        if (intensity <= 0.01f)
            return;

        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.08f);
        if (frame.IsPlaying)
            _time += dt;
        else
            _time += dt * 0.18f; // Gentle slow breathe when idle/paused in preview

        // Smooth audio envelopes
        float attack = Math.Clamp(dt * 14f, 0f, 1f);
        float decay = Math.Clamp(dt * 5.2f, 0f, 1f);
        _smoothBass = frame.BassLevel > _smoothBass
            ? _smoothBass + (frame.BassLevel - _smoothBass) * attack
            : _smoothBass + (frame.BassLevel - _smoothBass) * decay;
        _smoothMid = frame.MidLevel > _smoothMid
            ? _smoothMid + (frame.MidLevel - _smoothMid) * attack
            : _smoothMid + (frame.MidLevel - _smoothMid) * decay;
        _smoothHigh = frame.HighLevel > _smoothHigh
            ? _smoothHigh + (frame.HighLevel - _smoothHigh) * attack
            : _smoothHigh + (frame.HighLevel - _smoothHigh) * decay;

        if (frame.BeatTriggered)
            _beatPulse = 1f;
        else
            _beatPulse = Math.Max(0f, _beatPulse - dt * 4.4f);

        var bands = frame.SpectrumBands;
        for (int i = 0; i < 16; i++)
        {
            float target = bands is not null && i < bands.Length ? Math.Clamp(bands[i], 0f, 1.5f) : 0f;
            _smoothBands[i] = target > _smoothBands[i]
                ? _smoothBands[i] + (target - _smoothBands[i]) * Math.Clamp(dt * 16f, 0f, 1f)
                : _smoothBands[i] + (target - _smoothBands[i]) * Math.Clamp(dt * 6.5f, 0f, 1f);
        }

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + (heroMode ? 0f : frame.LyricVerticalPosition * (h * 0.22f))
                   + MathF.Sin(_time * 1.05f) * 6f;

        float targetScale = 1f + _smoothBass * 0.14f + _beatPulse * 0.11f;
        _currentScale += (targetScale - _currentScale) * Math.Clamp(dt * 12f, 0f, 1f);

        float userSize = Math.Clamp(frame.AsciiElementSizeScale, 0.5f, 1.8f);
        float baseUnit = Math.Min(w, h) * (heroMode ? 0.24f : 0.28f) * userSize;
        float unitScale = baseUnit * _currentScale;

        float modeAlpha = heroMode ? 1.0f : 0.36f;
        float nightAlpha = frame.NightModeActive ? 0.80f : 1.0f;
        float alphaMaster = intensity * modeAlpha * nightAlpha * Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (alphaMaster <= 0.01f)
            return;

        EnsureBrushes(ctx.Canvas, frame.Color0);

        // Ambient palette haze behind the note (cached radial gradient brush, zero per-frame blur)
        if (_hazeBrush is not null)
        {
            float hazeR = unitScale * (1.85f + _smoothBass * 0.38f + _beatPulse * 0.22f);
            _hazeBrush.Center = new Vector2(cx, cy);
            _hazeBrush.RadiusX = hazeR;
            _hazeBrush.RadiusY = hazeR;
            _hazeBrush.Opacity = Math.Clamp((0.26f + _smoothBass * 0.28f + _beatPulse * 0.20f) * alphaMaster, 0f, 0.85f);
            ctx.Canvas.FillEllipse(new Ellipse(new Vector2(cx, cy), hazeR, hazeR), _hazeBrush);
        }

        // Emit beat spark bursts from the note core into our zero-allocation ring buffer
        if (frame.BeatTriggered && frame.IsPlaying)
        {
            int burstCount = heroMode ? 18 : 11;
            EmitBurst(cx, cy, burstCount, unitScale * 0.25f, 110f + _smoothBass * 180f);
        }

        // Select prebuilt 3D note array
        var shape = ResolveActiveShape(frame.AsciiElementShape, frame.TrackGeneration);
        var particles = shape switch
        {
            AsciiElementShape.EighthNote => _eighthParticles,
            AsciiElementShape.BeamedNotes => _beamedParticles,
            _ => _trebleParticles
        };

        float yaw = MathF.Sin(_time * 0.48f) * 0.56f + _smoothMid * 0.14f;
        float pitch = MathF.Cos(_time * 0.34f) * 0.11f;
        float cosY = MathF.Cos(yaw);
        float sinY = MathF.Sin(yaw);
        float cosX = MathF.Cos(pitch);
        float sinX = MathF.Sin(pitch);

        var primary = frame.Color0;
        var secondary = frame.Color1;
        var deepShade = RgbColor.Lerp(primary, new RgbColor(0, 0, 0), 0.55f);
        var rimBright = RgbColor.Lerp(primary, RgbColor.White, 0.78f);
        var coreLit = RgbColor.Lerp(primary, secondary, 0.28f);

        ctx.Atlas.BeginBatch(ctx.Canvas, out var prevMode);
        try
        {
            // Orbiting musical dust driven by 16 FFT bands
            for (int i = 0; i < _orbiters.Length; i++)
            {
                ref readonly var o = ref _orbiters[i];
                float bandVal = _smoothBands[o.BandIndex];
                float a = o.Angle + _time * (o.Speed + _smoothMid * 0.18f);
                float rad = unitScale * (o.Radius + bandVal * 0.32f + _beatPulse * 0.10f);
                float ox = cx + MathF.Cos(a) * rad;
                float oy = cy + o.YOff * unitScale + MathF.Sin(a) * unitScale * 0.22f;
                float tw = 0.42f + 0.58f * MathF.Sin(_time * 2.5f + o.Phase);
                float sz = (11f + bandVal * 9f) * (heroMode ? 1.05f : 0.9f);

                var col = tw > 0.84f || bandVal > 0.65f ? rimBright : primary;
                float al = Math.Clamp((0.20f + tw * 0.35f + bandVal * 0.42f) * alphaMaster, 0f, 1f);
                ctx.Atlas.DrawChar(ctx.Canvas, o.Ch, ox - sz * 0.32f, oy - sz * 0.58f, sz * 0.64f, sz * 1.16f,
                    new Color4(col.Rf, col.Gf, col.Bf, al));
            }

            // Project all particles into reusable buffer with live FFT radial displacement
            int count = particles.Length;
            for (int i = 0; i < count; i++)
            {
                ref readonly var p = ref particles[i];
                float bandVal = _smoothBands[p.BandIndex];
                float radialBoost = 1f + bandVal * 0.18f + _beatPulse * 0.05f;

                float bx = p.Bx * radialBoost;
                float by = p.By * radialBoost;
                float bz = p.Bz * (1f + bandVal * 0.10f);

                float x1 = bx * cosY + bz * sinY;
                float z1 = -bx * sinY + bz * cosY;
                float y2 = by * cosX - z1 * sinX;
                float z2 = by * sinX + z1 * cosX;

                float persp = 3.2f / (3.2f - z2);
                _projected[i] = new ProjectedParticle
                {
                    X = cx + x1 * unitScale * persp,
                    Y = cy + y2 * unitScale * persp,
                    Z = z2,
                    Scale = persp,
                    Band = bandVal,
                    ParticleIndex = i
                };
            }

            // Depth-sort back-to-front in place (zero allocation)
            Array.Sort(_projected, 0, count, ProjectedZComparer.Instance);

            float glyphBaseScale = Math.Clamp(Math.Min(w, h) / 72f, 9f, 17f) * (heroMode ? 1.0f : 0.92f) * MathF.Sqrt(userSize);
            for (int i = 0; i < count; i++)
            {
                ref readonly var item = ref _projected[i];
                ref readonly var p = ref particles[item.ParticleIndex];

                float depthNorm = Math.Clamp((item.Z + 0.65f) / 1.3f, 0f, 1f);
                float twinkle = 0.5f + 0.5f * MathF.Sin(_time * 3.2f + p.GlitterPhase);
                bool isGlitter = p.Tier == ParticleTier.Rim && (twinkle > 0.84f || item.Band > 0.72f || _beatPulse > 0.55f);

                float charH = glyphBaseScale * p.SizeFactor * item.Scale * (1f + item.Band * 0.22f);
                float charW = charH * 0.60f;

                RgbColor rgb;
                float alpha;
                if (isGlitter)
                {
                    rgb = RgbColor.White;
                    alpha = Math.Clamp((0.88f + _smoothHigh * 0.12f) * alphaMaster, 0f, 1f);
                }
                else if (p.Tier == ParticleTier.Core)
                {
                    rgb = depthNorm > 0.52f ? primary : coreLit;
                    alpha = Math.Clamp((0.56f + depthNorm * 0.42f + item.Band * 0.12f) * alphaMaster, 0f, 1f);
                }
                else if (p.Tier == ParticleTier.Rim)
                {
                    rgb = depthNorm > 0.48f ? rimBright : secondary;
                    alpha = Math.Clamp((0.48f + depthNorm * 0.48f + item.Band * 0.12f) * alphaMaster, 0f, 1f);
                }
                else
                {
                    rgb = deepShade;
                    alpha = Math.Clamp((0.28f + depthNorm * 0.34f) * alphaMaster, 0f, 1f);
                }

                ctx.Atlas.DrawChar(
                    ctx.Canvas,
                    p.Ch,
                    item.X - charW * 0.5f,
                    item.Y - charH * 0.5f,
                    charW,
                    charH,
                    new Color4(rgb.Rf, rgb.Gf, rgb.Bf, alpha));
            }
        }
        finally
        {
            ctx.Atlas.EndBatch(ctx.Canvas, prevMode);
        }

        // Update & render beat glitter spark particles (reused single brush)
        if (_sparkBrush is not null)
        {
            float damp = MathF.Pow(0.24f, dt);
            for (int i = 0; i < MaxSparks; i++)
            {
                ref var s = ref _sparks[i];
                if (s.Life <= 0f)
                    continue;

                s.Life -= dt * 1.45f;
                if (s.Life <= 0f)
                    continue;

                s.X += s.Vx * dt;
                s.Y += s.Vy * dt;
                s.Vx *= damp;
                s.Vy += 38f * dt;

                var c = s.White ? RgbColor.White : secondary;
                _sparkBrush.Color = new Color4(c.Rf, c.Gf, c.Bf, Math.Clamp(s.Life * alphaMaster, 0f, 1f));
                float r = s.Size * (0.35f + s.Life * 0.65f);
                ctx.Canvas.FillEllipse(new Ellipse(new Vector2(s.X, s.Y), r, r), _sparkBrush);
            }
        }
    }

    private void EmitBurst(float cx, float cy, int count, float spread, float baseSpeed)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = (MathF.Tau * i) / count + ((float)_rng.NextDouble() - 0.5f) * 0.45f;
            float speed = baseSpeed * (0.45f + (float)_rng.NextDouble() * 1.05f);
            float dist = (float)_rng.NextDouble() * spread;

            _sparks[_sparkCursor] = new BurstSpark
            {
                X = cx + MathF.Cos(angle) * dist,
                Y = cy + MathF.Sin(angle) * dist,
                Vx = MathF.Cos(angle) * speed,
                Vy = MathF.Sin(angle) * speed - 18f,
                Life = 0.72f + (float)_rng.NextDouble() * 0.35f,
                Size = 2.0f + (float)_rng.NextDouble() * 2.8f,
                White = _rng.NextDouble() > 0.42
            };
            _sparkCursor = (_sparkCursor + 1) % MaxSparks;
        }
    }

    private void EnsureBrushes(ID2D1DeviceContext canvas, RgbColor primary)
    {
        if (!ReferenceEquals(_cachedCtx, canvas))
        {
            DisposeBrushes();
            _cachedCtx = canvas;
            _sparkBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));
            _hasHazeColor = false;
        }

        if (!_hasHazeColor || _lastHazeColor != primary)
        {
            _lastHazeColor = primary;
            _hasHazeColor = true;
            _hazeBrush?.Dispose();
            _hazeStops?.Dispose();

            var mid = RgbColor.Lerp(primary, new RgbColor(0, 0, 0), 0.55f);
            var stops = new[]
            {
                new GradientStop(0.0f, new Color4(primary.Rf, primary.Gf, primary.Bf, 0.58f)),
                new GradientStop(0.45f, new Color4(mid.Rf, mid.Gf, mid.Bf, 0.24f)),
                new GradientStop(1.0f, new Color4(0f, 0f, 0f, 0f))
            };
            _hazeStops = canvas.CreateGradientStopCollection(stops);
            _hazeBrush = canvas.CreateRadialGradientBrush(
                new RadialGradientBrushProperties(Vector2.Zero, Vector2.Zero, 100f, 100f),
                _hazeStops);
        }
    }

    private void DisposeBrushes()
    {
        _sparkBrush?.Dispose();
        _hazeBrush?.Dispose();
        _hazeStops?.Dispose();
        _sparkBrush = null;
        _hazeBrush = null;
        _hazeStops = null;
        _hasHazeColor = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        DisposeBrushes();
        _cachedCtx = null;
    }

    private sealed class ProjectedZComparer : IComparer<ProjectedParticle>
    {
        public static readonly ProjectedZComparer Instance = new();
        public int Compare(ProjectedParticle a, ProjectedParticle b) => a.Z.CompareTo(b.Z);
    }

    private static List<Vector3> SampleCatmullRom(Vector3[] pts, int samplesPerSeg)
    {
        var output = new List<Vector3>((pts.Length - 1) * samplesPerSeg + 1);
        Vector3 Get(int i) => pts[Math.Clamp(i, 0, pts.Length - 1)];

        for (int i = 0; i < pts.Length - 1; i++)
        {
            var p0 = Get(i - 1);
            var p1 = Get(i);
            var p2 = Get(i + 1);
            var p3 = Get(i + 2);
            int steps = i == pts.Length - 2 ? samplesPerSeg + 1 : samplesPerSeg;
            for (int s = 0; s < steps; s++)
            {
                float t = s / (float)samplesPerSeg;
                float t2 = t * t;
                float t3 = t2 * t;
                var v = 0.5f * (
                    2f * p1 +
                    (-p0 + p2) * t +
                    (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                    (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                output.Add(v);
            }
        }
        return output;
    }

    private static void AddParticle(List<NoteParticle> list, float bx, float by, float bz, ParticleTier tier, ref int idx, float sizeFactor = 1f)
    {
        string pool = tier switch
        {
            ParticleTier.Core => AsciiCore,
            ParticleTier.Rim => AsciiRim,
            _ => AsciiShade
        };
        float phase = (idx * 0.71f) % MathF.Tau;
        float tierSize = tier switch
        {
            ParticleTier.Rim => 1.15f,
            ParticleTier.Core => 1.0f,
            _ => 0.84f
        };
        byte band = (byte)(Math.Clamp((int)((by + 1.2f) / 2.4f * 16f), 0, 15));
        list.Add(new NoteParticle(bx, by, bz, pool[idx % pool.Length], tier, phase, tierSize * sizeFactor, band));
        idx++;
    }

    private static NoteParticle[] BuildTrebleClef()
    {
        var list = new List<NoteParticle>(520);
        int idx = 0;

        var spiralPts = SampleCatmullRom(
        [
            new(0.14f, 0.24f, 0.20f),
            new(0.24f, 0.14f, 0.22f),
            new(0.18f, -0.02f, 0.19f),
            new(-0.02f, -0.04f, 0.16f),
            new(-0.22f, 0.10f, 0.13f),
            new(-0.26f, 0.36f, 0.10f),
            new(-0.08f, 0.60f, 0.06f),
            new(0.22f, 0.60f, 0.04f),
            new(0.46f, 0.42f, 0.02f),
            new(0.50f, 0.12f, 0.02f),
            new(0.34f, -0.18f, 0.05f),
            new(0.02f, -0.34f, 0.08f),
            new(-0.36f, -0.22f, 0.06f),
            new(-0.50f, 0.14f, 0.02f),
            new(-0.36f, 0.56f, -0.04f),
            new(0.04f, 0.76f, -0.06f)
        ], 6);

        var loopAndSpinePts = SampleCatmullRom(
        [
            new(-0.34f, 0.50f, -0.04f),
            new(-0.38f, 0.06f, -0.02f),
            new(-0.14f, -0.36f, 0.04f),
            new(0.24f, -0.70f, 0.10f),
            new(0.32f, -1.02f, 0.14f),
            new(0.12f, -1.18f, 0.06f),
            new(-0.08f, -1.04f, -0.06f),
            new(-0.10f, -0.68f, -0.08f),
            new(-0.02f, -0.26f, -0.03f),
            new(0.06f, 0.22f, 0.02f),
            new(0.08f, 0.66f, 0.04f),
            new(-0.04f, 0.96f, 0.02f),
            new(-0.24f, 1.08f, -0.04f),
            new(-0.34f, 0.96f, -0.08f)
        ], 6);

        void EmitTube(List<Vector3> curve, float baseRadius, Func<float, float> radiusFn, int ringPts)
        {
            for (int i = 0; i < curve.Count; i++)
            {
                var p = curve[i];
                float u = i / (float)(curve.Count - 1);
                float rad = baseRadius * radiusFn(u);
                var prev = curve[Math.Max(0, i - 1)];
                var next = curve[Math.Min(curve.Count - 1, i + 1)];
                float tx = next.X - prev.X;
                float ty = next.Y - prev.Y;
                float tLen = MathF.Sqrt(tx * tx + ty * ty);
                if (tLen < 0.0001f) tLen = 1f;
                float nx = -ty / tLen;
                float ny = tx / tLen;

                for (int s = 0; s < ringPts; s++)
                {
                    float a = (s / (float)ringPts) * MathF.Tau + u * 1.4f;
                    float cosA = MathF.Cos(a);
                    float sinA = MathF.Sin(a);
                    var tier = (sinA > 0.52f || cosA > 0.72f)
                        ? ParticleTier.Rim
                        : (sinA > -0.25f ? ParticleTier.Core : ParticleTier.Shade);
                    AddParticle(list, p.X + nx * cosA * rad, p.Y + ny * cosA * rad, p.Z + sinA * rad * 1.15f, tier, ref idx);
                }
            }
        }

        EmitTube(spiralPts, 0.082f, u => 0.7f + 0.55f * MathF.Sin(u * MathF.PI), 4);
        EmitTube(loopAndSpinePts, 0.072f, u => 0.75f + 0.45f * MathF.Sin(MathF.Min(1f, u * 1.35f) * MathF.PI), 4);

        // Signature bottom tail pearl
        for (float z = -0.12f; z <= 0.121f; z += 0.12f)
        {
            float zf = MathF.Sqrt(Math.Max(0.2f, 1f - (z / 0.16f) * (z / 0.16f)));
            int cnt = 7;
            for (int i = 0; i < cnt; i++)
            {
                float a = (i / (float)cnt) * MathF.Tau;
                var tier = z > 0.04f ? ParticleTier.Rim : z >= -0.04f ? ParticleTier.Core : ParticleTier.Shade;
                AddParticle(list, -0.32f + MathF.Cos(a) * 0.11f * zf, 0.94f + MathF.Sin(a) * 0.11f * zf, -0.06f + z, tier, ref idx, 1.05f);
            }
        }

        return list.ToArray();
    }

    private static NoteParticle[] BuildEighthNote()
    {
        var list = new List<NoteParticle>(420);
        int idx = 0;

        // Tilted 3D ellipsoidal notehead
        float[] zLayers = [-0.24f, -0.12f, 0f, 0.12f, 0.24f];
        foreach (float z in zLayers)
        {
            float zf = MathF.Sqrt(Math.Max(0.1f, 1f - (z / 0.28f) * (z / 0.28f)));
            for (float r = 0.28f; r <= 1.01f; r += 0.34f)
            {
                int cnt = Math.Max(6, (int)MathF.Round(15f * r * zf));
                for (int i = 0; i < cnt; i++)
                {
                    float a = (i / (float)cnt) * MathF.Tau + z * 2f;
                    float ex = MathF.Cos(a) * 0.54f * r * zf;
                    float ey = MathF.Sin(a) * 0.36f * r * zf;
                    var tier = r > 0.80f ? ParticleTier.Rim : z >= 0f ? ParticleTier.Core : ParticleTier.Shade;
                    AddParticle(list, ex * 0.9f - ey * 0.43f - 0.16f, ex * 0.43f + ey * 0.9f + 0.62f, z, tier, ref idx);
                }
            }
        }

        // Stem cylinder
        for (float t = 0f; t <= 1.001f; t += 0.06f)
        {
            float y = 0.56f - t * 1.54f;
            for (int s = 0; s < 6; s++)
            {
                float a = (s / 6f) * MathF.Tau;
                var tier = s == 1 || s == 2 ? ParticleTier.Rim : MathF.Sin(a) > -0.05f ? ParticleTier.Core : ParticleTier.Shade;
                AddParticle(list, 0.30f + MathF.Cos(a) * 0.085f, y, MathF.Sin(a) * 0.10f, tier, ref idx);
            }
        }

        // Sweeping flag ribbon
        for (float u = 0f; u <= 1.001f; u += 0.045f)
        {
            float fx = 0.32f + MathF.Sin(u * MathF.PI * 0.86f) * 0.78f + u * 0.14f;
            float fy = -0.96f + u * 0.90f + MathF.Pow(u, 2.2f) * 0.24f;
            float fz = MathF.Sin(u * MathF.PI) * 0.22f;
            float rw = (1f - MathF.Abs(u - 0.42f) * 0.95f) * 0.25f + 0.08f;
            for (float v = -1f; v <= 1.01f; v += 0.5f)
            {
                var tier = MathF.Abs(v) > 0.75f ? ParticleTier.Rim : v < 0f ? ParticleTier.Core : ParticleTier.Shade;
                AddParticle(list, fx + v * 0.04f, fy + v * rw * 0.62f, fz + v * 0.08f, tier, ref idx);
            }
        }

        return list.ToArray();
    }

    private static NoteParticle[] BuildBeamedNotes()
    {
        var list = new List<NoteParticle>(480);
        int idx = 0;

        // Dual 3D noteheads
        (float hx, float hy)[] heads = [(-0.58f, 0.68f), (0.44f, 0.46f)];
        foreach (var (hx, hy) in heads)
        {
            foreach (float z in new[] { -0.19f, 0f, 0.19f })
            {
                float zf = MathF.Sqrt(Math.Max(0.15f, 1f - (z / 0.25f) * (z / 0.25f)));
                for (float r = 0.34f; r <= 1.01f; r += 0.34f)
                {
                    int cnt = Math.Max(6, (int)MathF.Round(13f * r * zf));
                    for (int i = 0; i < cnt; i++)
                    {
                        float a = (i / (float)cnt) * MathF.Tau;
                        float ex = MathF.Cos(a) * 0.42f * r * zf;
                        float ey = MathF.Sin(a) * 0.29f * r * zf;
                        var tier = r > 0.78f ? ParticleTier.Rim : z >= 0f ? ParticleTier.Core : ParticleTier.Shade;
                        AddParticle(list, hx + ex * 0.9f - ey * 0.42f, hy + ex * 0.42f + ey * 0.9f, z, tier, ref idx);
                    }
                }
            }
        }

        // Two stems rising to slanted double beam
        (float sx, float y0, float y1)[] stems = [(-0.22f, 0.62f, -0.78f), (0.80f, 0.40f, -1.04f)];
        foreach (var (sx, y0, y1) in stems)
        {
            for (float t = 0f; t <= 1.001f; t += 0.065f)
            {
                float y = y0 + (y1 - y0) * t;
                for (int s = 0; s < 5; s++)
                {
                    float a = (s / 5f) * MathF.Tau;
                    var tier = s == 1 ? ParticleTier.Rim : MathF.Sin(a) > 0f ? ParticleTier.Core : ParticleTier.Shade;
                    AddParticle(list, sx + MathF.Cos(a) * 0.075f, y, MathF.Sin(a) * 0.085f, tier, ref idx);
                }
            }
        }

        // Bold slanted double beams
        foreach (float bOff in new[] { 0f, 0.28f })
        {
            for (float u = 0f; u <= 1.001f; u += 0.05f)
            {
                float bx = -0.24f + u * 1.08f;
                float by = -0.76f - u * 0.26f + bOff;
                for (float v = -0.09f; v <= 0.091f; v += 0.09f)
                {
                    for (float z = -0.10f; z <= 0.101f; z += 0.10f)
                    {
                        var tier = v < -0.04f || z > 0.05f ? ParticleTier.Rim : z >= 0f ? ParticleTier.Core : ParticleTier.Shade;
                        AddParticle(list, bx, by + v, z, tier, ref idx);
                    }
                }
            }
        }

        return list.ToArray();
    }
}

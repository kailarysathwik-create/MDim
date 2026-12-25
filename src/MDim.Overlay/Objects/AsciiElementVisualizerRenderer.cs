using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Objects;

/// <summary>
/// 3D ASCII musical note visualizer where sound replaces the cursor:
/// - Individual ASCII glyph particles scatter outward with velocity from beat/kick shockwaves
///   and per-band FFT energy, then elastically spring back into the crisp 3D note shape.
/// - Switching shapes or Auto-Cycle smoothly deforms and reforms the EXACT same pooled particles
///   from the current 3D note into the next 3D note with a musical 3D swirl mid-morph.
/// - Zero per-frame TextLayout, brush, or particle list allocations.
/// </summary>
public sealed class AsciiElementVisualizerRenderer : IDisposable
{
    private const string AsciiCore = "@#%*";
    private const string AsciiRim = "*+~=";
    private const string AsciiShade = ":.-";
    private const int ParticleCount = 460;
    private const float AutoCycleIntervalSeconds = 9.0f;
    private const float MorphDurationSeconds = 1.65f;

    private enum ParticleTier : byte
    {
        Shade = 0,
        Core = 1,
        Rim = 2
    }

    private readonly struct ShapeSlot
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly char Ch;
        public readonly ParticleTier Tier;
        public readonly float GlitterPhase;
        public readonly float SizeFactor;
        public readonly byte BandIndex;

        public ShapeSlot(float x, float y, float z, char ch, ParticleTier tier, float glitterPhase, float sizeFactor, byte bandIndex)
        {
            X = x;
            Y = y;
            Z = z;
            Ch = ch;
            Tier = tier;
            GlitterPhase = glitterPhase;
            SizeFactor = sizeFactor;
            BandIndex = bandIndex;
        }
    }

    private struct ParticleState
    {
        public float Ox;
        public float Oy;
        public float Oz;
        public float Vx;
        public float Vy;
        public float Vz;
        public float DirX;
        public float DirY;
        public float DirZ;
    }

    private struct ProjectedParticle
    {
        public float X;
        public float Y;
        public float Z;
        public float Scale;
        public float DispNorm;
        public float Band;
        public int Index;
    }

    private readonly ShapeSlot[] _trebleSlots;
    private readonly ShapeSlot[] _eighthSlots;
    private readonly ShapeSlot[] _beamedSlots;
    private readonly ParticleState[] _states = new ParticleState[ParticleCount];
    private readonly ProjectedParticle[] _projected = new ProjectedParticle[ParticleCount];
    private readonly float[] _smoothBands = new float[16];

    private AsciiElementShape _fromShape = AsciiElementShape.TrebleClef;
    private AsciiElementShape _toShape = AsciiElementShape.TrebleClef;
    private float _morphProgress = 1f;
    private float _autoTimer;
    private int _autoStep;
    private int _lastTrackGen = int.MinValue;
    private AsciiElementShape _lastConfiguredShape = AsciiElementShape.TrebleClef;
    private bool _initialized;

    private float _smoothBass;
    private float _smoothMid;
    private float _smoothHigh;
    private float _beatPulse;
    private float _time;

    // Cached D2D haze brush
    private ID2D1DeviceContext? _cachedCtx;
    private ID2D1RadialGradientBrush? _hazeBrush;
    private ID2D1GradientStopCollection? _hazeStops;
    private RgbColor _lastHazeColor;
    private bool _hasHazeColor;
    private bool _disposed;

    public AsciiElementVisualizerRenderer()
    {
        _trebleSlots = NormalizeToCount(BuildTrebleClef(), ParticleCount);
        _eighthSlots = NormalizeToCount(BuildEighthNote(), ParticleCount);
        _beamedSlots = NormalizeToCount(BuildBeamedNotes(), ParticleCount);

        // Precompute deterministic radial scatter unit directions per particle
        var rng = new Random(1337);
        for (int i = 0; i < ParticleCount; i++)
        {
            float a = (float)(rng.NextDouble() * MathF.Tau);
            float z = (float)(rng.NextDouble() * 2.0 - 1.0);
            float r = MathF.Sqrt(Math.Max(0.05f, 1f - z * z));
            _states[i].DirX = MathF.Cos(a) * r;
            _states[i].DirY = MathF.Sin(a) * r;
            _states[i].DirZ = z;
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

    private ShapeSlot[] GetSlots(AsciiElementShape shape) => shape switch
    {
        AsciiElementShape.EighthNote => _eighthSlots,
        AsciiElementShape.BeamedNotes => _beamedSlots,
        _ => _trebleSlots
    };

    private void StartMorphTo(AsciiElementShape next)
    {
        if (next == _toShape)
            return;

        _fromShape = _toShape;
        _toShape = next;
        _morphProgress = 0f;

        // Give particles a subtle initial unravelling swirl velocity as they deform into the next note
        for (int i = 0; i < ParticleCount; i++)
        {
            ref var st = ref _states[i];
            st.Vx += st.DirX * 0.65f;
            st.Vy += st.DirY * 0.65f;
            st.Vz += st.DirZ * 0.55f;
        }
    }

    public void Render(in D2DRenderContext ctx, bool heroMode)
    {
        if (_disposed || ctx.Atlas is null || !ctx.Atlas.IsReady)
            return;

        var frame = ctx.Frame;
        float intensity = Math.Clamp(frame.AsciiElementIntensity, 0f, 1.0f);
        if (intensity <= 0.01f)
            return;

        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.06f);
        _time += frame.IsPlaying ? dt : dt * 0.35f;

        // Track shape selection / Auto-Cycle morphing
        if (!_initialized)
        {
            _initialized = true;
            _lastTrackGen = frame.TrackGeneration;
            _lastConfiguredShape = frame.AsciiElementShape;
            var initial = ResolveActiveShape(frame.AsciiElementShape, frame.TrackGeneration);
            _fromShape = initial;
            _toShape = initial;
            _morphProgress = 1f;
        }
        else
        {
            if (frame.AsciiElementShape != _lastConfiguredShape)
            {
                _lastConfiguredShape = frame.AsciiElementShape;
                _autoTimer = 0f;
                var target = frame.AsciiElementShape == AsciiElementShape.AutoCycle
                    ? CycleShape(_autoStep)
                    : frame.AsciiElementShape;
                StartMorphTo(target);
            }
            else if (frame.AsciiElementShape == AsciiElementShape.AutoCycle)
            {
                if (frame.TrackGeneration != _lastTrackGen)
                {
                    _lastTrackGen = frame.TrackGeneration;
                    _autoTimer = 0f;
                    _autoStep = (_autoStep + 1) % 3;
                    StartMorphTo(CycleShape(_autoStep));
                }
                else if (frame.IsPlaying)
                {
                    _autoTimer += dt;
                    if (_autoTimer >= AutoCycleIntervalSeconds)
                    {
                        _autoTimer = 0f;
                        _autoStep = (_autoStep + 1) % 3;
                        StartMorphTo(CycleShape(_autoStep));
                    }
                }
            }
        }

        if (_morphProgress < 1f)
            _morphProgress = Math.Min(1f, _morphProgress + dt / MorphDurationSeconds);

        // Smooth audio envelopes
        float attack = Math.Clamp(dt * 22f, 0f, 1f);
        float decay = Math.Clamp(dt * 7.2f, 0f, 1f);
        _smoothBass = frame.BassLevel > _smoothBass
            ? _smoothBass + (frame.BassLevel - _smoothBass) * attack
            : _smoothBass + (frame.BassLevel - _smoothBass) * decay;
        _smoothMid = frame.MidLevel > _smoothMid
            ? _smoothMid + (frame.MidLevel - _smoothMid) * attack
            : _smoothMid + (frame.MidLevel - _smoothMid) * decay;
        _smoothHigh = frame.HighLevel > _smoothHigh
            ? _smoothHigh + (frame.HighLevel - _smoothHigh) * attack
            : _smoothHigh + (frame.HighLevel - _smoothHigh) * decay;

        var bands = frame.SpectrumBands;
        for (int i = 0; i < 16; i++)
        {
            float target = bands is not null && i < bands.Length ? Math.Clamp(bands[i], 0f, 1.5f) : 0f;
            float rate = target > _smoothBands[i] ? 24f : 8.5f;
            _smoothBands[i] += (target - _smoothBands[i]) * Math.Clamp(dt * rate, 0f, 1f);
        }

        if (frame.BeatTriggered && frame.IsPlaying)
            _beatPulse = 1f;
        else
            _beatPulse = Math.Max(0f, _beatPulse - dt * 5.0f);

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float userSize = Math.Clamp(frame.AsciiElementSizeScale, 0.5f, 1.8f);
        float unitScale = Math.Min(w, h) * (heroMode ? 0.27f : 0.31f) * userSize;

        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + (heroMode ? 0f : frame.LyricVerticalPosition * (h * 0.22f))
                   + MathF.Sin(_time * 1.05f) * 5f;

        float modeAlpha = heroMode ? 1.0f : 0.40f;
        float nightAlpha = frame.NightModeActive ? 0.82f : 1.0f;
        float alphaMaster = intensity * modeAlpha * nightAlpha * Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (alphaMaster <= 0.01f)
            return;

        EnsureBrushes(ctx.Canvas, frame.Color0);

        if (_hazeBrush is not null)
        {
            float hazeR = unitScale * (1.72f + _smoothBass * 0.36f + _beatPulse * 0.22f);
            _hazeBrush.Center = new Vector2(cx, cy);
            _hazeBrush.RadiusX = hazeR;
            _hazeBrush.RadiusY = hazeR;
            _hazeBrush.Opacity = Math.Clamp((0.20f + _smoothBass * 0.28f + _beatPulse * 0.24f) * alphaMaster, 0f, 0.86f);
            ctx.Canvas.FillEllipse(new Ellipse(new Vector2(cx, cy), hazeR, hazeR), _hazeBrush);
        }

        // Smooth 3D showcase rotation just like the website note
        float yaw = MathF.Sin(_time * 0.50f) * 0.48f + 0.16f;
        float pitch = MathF.Cos(_time * 0.36f) * 0.10f + 0.05f;
        float cosY = MathF.Cos(yaw), sinY = MathF.Sin(yaw);
        float cosX = MathF.Cos(pitch), sinX = MathF.Sin(pitch);

        var fromSlots = GetSlots(_fromShape);
        var toSlots = GetSlots(_toShape);

        // Smoothstep morph progress + mid-morph swirl dispersion arc
        float mEase = _morphProgress * _morphProgress * (3f - 2f * _morphProgress);
        float midArc = MathF.Sin(_morphProgress * MathF.PI); // 0 -> 1 -> 0 while deforming!
        float damp = MathF.Pow(0.055f, dt);

        var primary = frame.Color0;
        var secondary = frame.Color1;
        var deepShade = RgbColor.Lerp(primary, new RgbColor(0, 0, 0), 0.55f);
        var rimBright = RgbColor.Lerp(primary, RgbColor.White, 0.80f);
        var coreLit = RgbColor.Lerp(primary, secondary, 0.28f);

        ctx.Atlas.BeginBatch(ctx.Canvas, out var prevMode);
        try
        {
            for (int i = 0; i < ParticleCount; i++)
            {
                ref readonly var fa = ref fromSlots[i];
                ref readonly var tb = ref toSlots[i];
                ref var st = ref _states[i];

                // Per-particle staggered morph timing so the note unravels organically and reforms!
                float stagger = (i % 19) / 19f * 0.28f;
                float localM = Math.Clamp((_morphProgress - stagger * 0.6f) / (1f - stagger * 0.6f), 0f, 1f);
                float lmEase = localM * localM * (3f - 2f * localM);

                // Interpolated 3D target position on the note
                float tx = fa.X + (tb.X - fa.X) * lmEase;
                float ty = fa.Y + (tb.Y - fa.Y) * lmEase;
                float tz = fa.Z + (tb.Z - fa.Z) * lmEase;

                // Subtle 3D vortex swirl mid-morph as one note deforms into the next
                if (midArc > 0.001f)
                {
                    float swirlA = midArc * 1.65f * ((i & 1) == 0 ? 1f : -1f);
                    float sc = MathF.Cos(swirlA);
                    float ss = MathF.Sin(swirlA);
                    float rx = tx * sc - tz * ss;
                    float rz = tx * ss + tz * sc;
                    float puff = midArc * 0.28f;
                    tx = rx + st.DirX * puff;
                    ty += st.DirY * puff * 0.65f;
                    tz = rz + st.DirZ * puff;
                }

                // SOUND REPLACES CURSOR:
                // Live FFT band energy & beat shockwaves scatter individual ASCII particles outward,
                // then elastic springs pull them cleanly right back into the note shape!
                float bandVal = _smoothBands[tb.BandIndex];
                if (frame.IsPlaying)
                {
                    float radialLen = MathF.Sqrt(tx * tx + ty * ty + tz * tz);
                    float outX = radialLen > 0.05f ? tx / radialLen : st.DirX;
                    float outY = radialLen > 0.05f ? ty / radialLen : st.DirY;
                    float outZ = radialLen > 0.05f ? tz / radialLen : st.DirZ;

                    if (frame.BeatTriggered)
                    {
                        float kickForce = (2.1f + _smoothBass * 3.4f) * (0.72f + bandVal * 0.9f);
                        st.Vx += (outX * 0.72f + st.DirX * 0.28f) * kickForce;
                        st.Vy += (outY * 0.72f + st.DirY * 0.28f) * kickForce;
                        st.Vz += (outZ * 0.72f + st.DirZ * 0.28f) * kickForce;
                    }

                    // Continuous scatter pressure driven directly by each glyph's live FFT frequency band
                    if (bandVal > 0.08f)
                    {
                        float push = (bandVal - 0.08f) * 4.8f * dt;
                        st.Vx += (outX * 0.65f + st.DirX * 0.35f) * push;
                        st.Vy += (outY * 0.65f + st.DirY * 0.35f) * push;
                        st.Vz += (outZ * 0.65f + st.DirZ * 0.35f) * push;
                    }
                }

                // Elastic spring return — exact same silky feel as cursor scatter returning to place!
                st.Vx += -st.Ox * 30f * dt;
                st.Vy += -st.Oy * 30f * dt;
                st.Vz += -st.Oz * 30f * dt;
                st.Vx *= damp;
                st.Vy *= damp;
                st.Vz *= damp;
                st.Ox = Math.Clamp(st.Ox + st.Vx * dt, -0.95f, 0.95f);
                st.Oy = Math.Clamp(st.Oy + st.Vy * dt, -0.95f, 0.95f);
                st.Oz = Math.Clamp(st.Oz + st.Vz * dt, -0.95f, 0.95f);

                float bx = tx + st.Ox;
                float by = ty + st.Oy;
                float bz = tz + st.Oz;

                float x1 = bx * cosY + bz * sinY;
                float z1 = -bx * sinY + bz * cosY;
                float y2 = by * cosX - z1 * sinX;
                float z2 = by * sinX + z1 * cosX;

                float persp = 3.2f / (3.2f - z2);
                float disp = MathF.Sqrt(st.Ox * st.Ox + st.Oy * st.Oy + st.Oz * st.Oz);

                _projected[i] = new ProjectedParticle
                {
                    X = cx + x1 * unitScale * persp,
                    Y = cy + y2 * unitScale * persp,
                    Z = z2,
                    Scale = persp,
                    DispNorm = Math.Clamp(disp / 0.35f, 0f, 1f),
                    Band = bandVal,
                    Index = i
                };
            }

            Array.Sort(_projected, 0, ParticleCount, ProjectedZComparer.Instance);

            float glyphBaseScale = Math.Clamp(Math.Min(w, h) / 70f, 9f, 17f) * (heroMode ? 1.0f : 0.92f) * MathF.Sqrt(userSize);
            for (int i = 0; i < ParticleCount; i++)
            {
                ref readonly var item = ref _projected[i];
                ref readonly var p = ref (mEase >= 0.5f ? ref toSlots[item.Index] : ref fromSlots[item.Index]);

                float depthNorm = Math.Clamp((item.Z + 0.65f) / 1.3f, 0f, 1f);
                float twinkle = 0.5f + 0.5f * MathF.Sin(_time * 3.1f + p.GlitterPhase);
                bool isLit = (p.Tier == ParticleTier.Rim && twinkle > 0.85f) || item.DispNorm > 0.55f || (midArc > 0.45f && p.Tier == ParticleTier.Rim);

                float charH = glyphBaseScale * p.SizeFactor * item.Scale * (1f + item.DispNorm * 0.16f + item.Band * 0.10f);
                float charW = charH * 0.60f;

                RgbColor rgb;
                float alpha;
                if (isLit)
                {
                    rgb = RgbColor.White;
                    alpha = Math.Clamp((0.86f + item.DispNorm * 0.14f) * alphaMaster, 0f, 1f);
                }
                else if (p.Tier == ParticleTier.Core)
                {
                    rgb = depthNorm > 0.52f ? primary : coreLit;
                    alpha = Math.Clamp((0.56f + depthNorm * 0.42f) * alphaMaster, 0f, 1f);
                }
                else if (p.Tier == ParticleTier.Rim)
                {
                    rgb = depthNorm > 0.48f ? rimBright : secondary;
                    alpha = Math.Clamp((0.48f + depthNorm * 0.48f) * alphaMaster, 0f, 1f);
                }
                else
                {
                    rgb = deepShade;
                    alpha = Math.Clamp((0.30f + depthNorm * 0.34f) * alphaMaster, 0f, 1f);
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
    }

    private static AsciiElementShape CycleShape(int step) => (Math.Abs(step) % 3) switch
    {
        0 => AsciiElementShape.TrebleClef,
        1 => AsciiElementShape.EighthNote,
        _ => AsciiElementShape.BeamedNotes
    };

    private static ShapeSlot[] NormalizeToCount(List<ShapeSlot> raw, int targetCount)
    {
        var result = new ShapeSlot[targetCount];
        if (raw.Count == 0)
            return result;

        for (int i = 0; i < targetCount; i++)
        {
            float pos = i * (raw.Count - 1) / (float)Math.Max(1, targetCount - 1);
            int idx = Math.Clamp((int)MathF.Round(pos), 0, raw.Count - 1);
            result[i] = raw[idx];
        }
        return result;
    }

    private void EnsureBrushes(ID2D1DeviceContext canvas, RgbColor primary)
    {
        if (!ReferenceEquals(_cachedCtx, canvas))
        {
            DisposeBrushes();
            _cachedCtx = canvas;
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
        _hazeBrush?.Dispose();
        _hazeStops?.Dispose();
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

    private static void AddSlot(List<ShapeSlot> list, float x, float y, float z, ParticleTier tier, ref int idx, float sizeFactor = 1f)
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
        byte band = (byte)Math.Clamp((int)((1.2f - y) / 2.4f * 16f), 0, 15);
        list.Add(new ShapeSlot(x, y, z, pool[idx % pool.Length], tier, phase, tierSize * sizeFactor, band));
        idx++;
    }

    private static List<ShapeSlot> BuildTrebleClef()
    {
        var list = new List<ShapeSlot>(520);
        int idx = 0;

        var spiralPts = SampleCatmullRom(
        [
            new(0.14f, 0.24f, 0.20f), new(0.24f, 0.14f, 0.22f), new(0.18f, -0.02f, 0.19f), new(-0.02f, -0.04f, 0.16f),
            new(-0.22f, 0.10f, 0.13f), new(-0.26f, 0.36f, 0.10f), new(-0.08f, 0.60f, 0.06f), new(0.22f, 0.60f, 0.04f),
            new(0.46f, 0.42f, 0.02f), new(0.50f, 0.12f, 0.02f), new(0.34f, -0.18f, 0.05f), new(0.02f, -0.34f, 0.08f),
            new(-0.36f, -0.22f, 0.06f), new(-0.50f, 0.14f, 0.02f), new(-0.36f, 0.56f, -0.04f), new(0.04f, 0.76f, -0.06f)
        ], 6);

        var loopAndSpinePts = SampleCatmullRom(
        [
            new(-0.34f, 0.50f, -0.04f), new(-0.38f, 0.06f, -0.02f), new(-0.14f, -0.36f, 0.04f), new(0.24f, -0.70f, 0.10f),
            new(0.32f, -1.02f, 0.14f), new(0.12f, -1.18f, 0.06f), new(-0.08f, -1.04f, -0.06f), new(-0.10f, -0.68f, -0.08f),
            new(-0.02f, -0.26f, -0.03f), new(0.06f, 0.22f, 0.02f), new(0.08f, 0.66f, 0.04f), new(-0.04f, 0.96f, 0.02f),
            new(-0.24f, 1.08f, -0.04f), new(-0.34f, 0.96f, -0.08f)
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
                    AddSlot(list, p.X + nx * cosA * rad, p.Y + ny * cosA * rad, p.Z + sinA * rad * 1.15f, tier, ref idx);
                }
            }
        }

        EmitTube(spiralPts, 0.082f, u => 0.7f + 0.55f * MathF.Sin(u * MathF.PI), 4);
        EmitTube(loopAndSpinePts, 0.072f, u => 0.75f + 0.45f * MathF.Sin(MathF.Min(1f, u * 1.35f) * MathF.PI), 4);

        for (float z = -0.12f; z <= 0.121f; z += 0.12f)
        {
            float zf = MathF.Sqrt(Math.Max(0.2f, 1f - (z / 0.16f) * (z / 0.16f)));
            for (int i = 0; i < 7; i++)
            {
                float a = (i / 7f) * MathF.Tau;
                var tier = z > 0.04f ? ParticleTier.Rim : z >= -0.04f ? ParticleTier.Core : ParticleTier.Shade;
                AddSlot(list, -0.32f + MathF.Cos(a) * 0.11f * zf, 0.94f + MathF.Sin(a) * 0.11f * zf, -0.06f + z, tier, ref idx, 1.05f);
            }
        }

        return list;
    }

    private static List<ShapeSlot> BuildEighthNote()
    {
        var list = new List<ShapeSlot>(460);
        int idx = 0;

        foreach (float z in new[] { -0.24f, -0.12f, 0f, 0.12f, 0.24f })
        {
            float zf = MathF.Sqrt(Math.Max(0.1f, 1f - (z / 0.28f) * (z / 0.28f)));
            for (float r = 0.26f; r <= 1.01f; r += 0.30f)
            {
                int cnt = Math.Max(6, (int)MathF.Round(16f * r * zf));
                for (int i = 0; i < cnt; i++)
                {
                    float a = (i / (float)cnt) * MathF.Tau + z * 2f;
                    float ex = MathF.Cos(a) * 0.54f * r * zf;
                    float ey = MathF.Sin(a) * 0.36f * r * zf;
                    var tier = r > 0.80f ? ParticleTier.Rim : z >= 0f ? ParticleTier.Core : ParticleTier.Shade;
                    AddSlot(list, ex * 0.9f - ey * 0.43f - 0.16f, ex * 0.43f + ey * 0.9f + 0.62f, z, tier, ref idx);
                }
            }
        }

        for (float t = 0f; t <= 1.001f; t += 0.055f)
        {
            float y = 0.56f - t * 1.54f;
            for (int s = 0; s < 6; s++)
            {
                float a = (s / 6f) * MathF.Tau;
                var tier = s == 1 || s == 2 ? ParticleTier.Rim : MathF.Sin(a) > -0.05f ? ParticleTier.Core : ParticleTier.Shade;
                AddSlot(list, 0.30f + MathF.Cos(a) * 0.085f, y, MathF.Sin(a) * 0.10f, tier, ref idx);
            }
        }

        for (float u = 0f; u <= 1.001f; u += 0.045f)
        {
            float fx = 0.32f + MathF.Sin(u * MathF.PI * 0.86f) * 0.78f + u * 0.14f;
            float fy = -0.96f + u * 0.90f + MathF.Pow(u, 2.2f) * 0.24f;
            float fz = MathF.Sin(u * MathF.PI) * 0.22f;
            float rw = (1f - MathF.Abs(u - 0.42f) * 0.95f) * 0.25f + 0.08f;
            for (float v = -1f; v <= 1.01f; v += 0.48f)
            {
                var tier = MathF.Abs(v) > 0.75f ? ParticleTier.Rim : v < 0f ? ParticleTier.Core : ParticleTier.Shade;
                AddSlot(list, fx + v * 0.04f, fy + v * rw * 0.62f, fz + v * 0.08f, tier, ref idx);
            }
        }

        return list;
    }

    private static List<ShapeSlot> BuildBeamedNotes()
    {
        var list = new List<ShapeSlot>(500);
        int idx = 0;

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
                        AddSlot(list, hx + ex * 0.9f - ey * 0.42f, hy + ex * 0.42f + ey * 0.9f, z, tier, ref idx);
                    }
                }
            }
        }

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
                    AddSlot(list, sx + MathF.Cos(a) * 0.075f, y, MathF.Sin(a) * 0.085f, tier, ref idx);
                }
            }
        }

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
                        AddSlot(list, bx, by + v, z, tier, ref idx);
                    }
                }
            }
        }

        return list;
    }
}

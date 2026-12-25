using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Objects;

/// <summary>
/// Beat-locked grooving 3D ASCII musical note visualizer rendered natively via GlyphAtlas.
/// Zero per-frame TextLayout, brush, or particle list allocations.
/// Physics:
/// - Alternates lean/roll/sway left-right strictly on each kick/beat.
/// - Volume-preserving kick hop + squash & stretch spring.
/// - 3-zone musical flex: Bass pumps notehead/belly, Mid bends spine/stem, High flares top flag/beam.
/// - Crisp 16-band circular ASCII equalizer ring locked directly to FFT bins.
/// </summary>
public sealed class AsciiElementVisualizerRenderer : IDisposable
{
    private const string AsciiCore = "@#%*";
    private const string AsciiRim = "*+~=";
    private const string AsciiShade = ":.-";
    private const int EqSpokeCount = 32; // Mirrored 16 bands left & right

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
        public float Energy;
        public int ParticleIndex;
    }

    private readonly NoteParticle[] _trebleParticles;
    private readonly NoteParticle[] _eighthParticles;
    private readonly NoteParticle[] _beamedParticles;
    private readonly ProjectedParticle[] _projected;
    private readonly float[] _smoothBands = new float[16];

    private float _smoothBass;
    private float _smoothMid;
    private float _smoothHigh;
    private float _beatPulse;
    private float _time;

    // Beat-locked groove spring state (head-bob, alternating sway, hop + squash/stretch)
    private float _grooveDir = 1f;
    private float _swayPos;
    private float _swayVel;
    private float _rollPos;
    private float _rollVel;
    private float _yawPos;
    private float _yawVel;
    private float _hopPos;
    private float _hopVel;
    private float _squashPos;
    private float _squashVel;

    // Cached D2D haze brush (reused across frames)
    private ID2D1DeviceContext? _cachedCtx;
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

        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.06f);
        if (frame.IsPlaying)
            _time += dt;

        // Snappy audio envelopes (fast attack to catch every kick, controlled musical release)
        float attack = Math.Clamp(dt * 24f, 0f, 1f);
        float decay = Math.Clamp(dt * 7.5f, 0f, 1f);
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
            float rate = target > _smoothBands[i] ? 26f : 8.5f;
            _smoothBands[i] += (target - _smoothBands[i]) * Math.Clamp(dt * rate, 0f, 1f);
        }

        // Beat kick impulse — flips groove direction left/right & triggers hop + squash/stretch!
        if (frame.BeatTriggered && frame.IsPlaying)
        {
            _beatPulse = 1f;
            _grooveDir = -_grooveDir;
            float punch = 0.72f + _smoothBass * 0.55f;
            _hopVel = -2.4f * punch;       // Sharp hop upward
            _squashVel = 2.8f * punch;     // Punchy wider-shorter landing squash
            _rollVel += _grooveDir * 2.1f * punch; // Crisp musical head-bob lean
            _yawVel += _grooveDir * 2.8f * punch;  // Turn into the groove
            _swayVel += _grooveDir * 1.4f * punch; // Step side-to-side
        }
        else
        {
            _beatPulse = Math.Max(0f, _beatPulse - dt * 5.2f);
        }

        // Damped springs (rest at 0 cleanly when paused/quiet — no aimless floating!)
        StepSpring(ref _hopPos, ref _hopVel, 0f, stiffness: 150f, damping: 14f, dt);
        StepSpring(ref _squashPos, ref _squashVel, _smoothBass * 0.14f, stiffness: 190f, damping: 13f, dt);
        StepSpring(ref _rollPos, ref _rollVel, _grooveDir * _smoothMid * 0.12f, stiffness: 95f, damping: 10f, dt);
        StepSpring(ref _yawPos, ref _yawVel, _grooveDir * _smoothMid * 0.24f, stiffness: 70f, damping: 8.5f, dt);
        StepSpring(ref _swayPos, ref _swayVel, _grooveDir * _smoothBass * 0.08f, stiffness: 85f, damping: 10f, dt);

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float userSize = Math.Clamp(frame.AsciiElementSizeScale, 0.5f, 1.8f);
        float unitScale = Math.Min(w, h) * (heroMode ? 0.25f : 0.29f) * userSize;

        float cx = (frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f) + _swayPos * unitScale * 0.35f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + (heroMode ? 0f : frame.LyricVerticalPosition * (h * 0.22f))
                   + _hopPos * unitScale * 0.18f;

        // Volume-preserving squash & stretch + bass pump
        float bassPump = 1f + _smoothBass * 0.14f;
        float sq = Math.Clamp(_squashPos, -0.22f, 0.28f);
        float scaleX = bassPump * (1f + sq);
        float scaleY = bassPump / (1f + sq);

        float modeAlpha = heroMode ? 1.0f : 0.38f;
        float nightAlpha = frame.NightModeActive ? 0.80f : 1.0f;
        float alphaMaster = intensity * modeAlpha * nightAlpha * Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (alphaMaster <= 0.01f)
            return;

        EnsureBrushes(ctx.Canvas, frame.Color0);

        // Beat-locked radial haze pulse (cached gradient brush — zero blur)
        if (_hazeBrush is not null)
        {
            float hazeR = unitScale * (1.55f + _smoothBass * 0.45f + _beatPulse * 0.35f);
            _hazeBrush.Center = new Vector2(cx, cy);
            _hazeBrush.RadiusX = hazeR;
            _hazeBrush.RadiusY = hazeR;
            _hazeBrush.Opacity = Math.Clamp((0.18f + _smoothBass * 0.38f + _beatPulse * 0.30f) * alphaMaster, 0f, 0.90f);
            ctx.Canvas.FillEllipse(new Ellipse(new Vector2(cx, cy), hazeR, hazeR), _hazeBrush);
        }

        var shape = ResolveActiveShape(frame.AsciiElementShape, frame.TrackGeneration);
        var particles = shape switch
        {
            AsciiElementShape.EighthNote => _eighthParticles,
            AsciiElementShape.BeamedNotes => _beamedParticles,
            _ => _trebleParticles
        };

        // 3D groove rotation: beat-alternating lean (roll) + turn (yaw) + subtle bass nod (pitch)
        float yaw = Math.Clamp(_yawPos, -0.68f, 0.68f);
        float pitch = -0.06f + _smoothBass * 0.14f + _beatPulse * 0.09f;
        float roll = Math.Clamp(_rollPos, -0.34f, 0.34f);

        float cosY = MathF.Cos(yaw), sinY = MathF.Sin(yaw);
        float cosX = MathF.Cos(pitch), sinX = MathF.Sin(pitch);
        float cosZ = MathF.Cos(roll), sinZ = MathF.Sin(roll);

        var primary = frame.Color0;
        var secondary = frame.Color1;
        var deepShade = RgbColor.Lerp(primary, new RgbColor(0, 0, 0), 0.55f);
        var rimBright = RgbColor.Lerp(primary, RgbColor.White, 0.80f);
        var coreLit = RgbColor.Lerp(primary, secondary, 0.30f);

        ctx.Atlas.BeginBatch(ctx.Canvas, out var prevMode);
        try
        {
            // Clean 16-band mirrored circular ASCII Equalizer ring surrounding the note
            float eqBaseRadius = unitScale * (1.28f + _smoothBass * 0.10f);
            float glyphEqH = Math.Clamp(Math.Min(w, h) / 76f, 8f, 14f) * MathF.Sqrt(userSize);
            for (int s = 0; s < EqSpokeCount; s++)
            {
                int bandIdx = s < 16 ? s : (31 - s);
                float val = _smoothBands[bandIdx];
                if (val < 0.04f && !frame.IsPlaying)
                    continue;

                float angle = (s / (float)EqSpokeCount) * MathF.Tau - MathF.PI * 0.5f;
                float dirX = MathF.Cos(angle);
                float dirY = MathF.Sin(angle);

                int dots = 1 + (int)MathF.Min(4f, val * 4.5f);
                for (int d = 0; d < dots; d++)
                {
                    float r = eqBaseRadius + d * glyphEqH * 0.95f + val * unitScale * 0.18f;
                    float px = cx + dirX * r;
                    float py = cy + dirY * r;
                    char eqCh = d == dots - 1 ? (val > 0.55f ? '*' : '+') : (d == 0 ? ':' : '|');
                    var eqCol = d == dots - 1 && val > 0.5f ? RgbColor.White : (val > 0.35f ? secondary : primary);
                    float eqA = Math.Clamp((0.20f + val * 0.72f) * (1f - d * 0.14f) * alphaMaster, 0f, 1f);
                    float gw = glyphEqH * 0.60f;
                    ctx.Atlas.DrawChar(ctx.Canvas, eqCh, px - gw * 0.5f, py - glyphEqH * 0.5f, gw, glyphEqH,
                        new Color4(eqCol.Rf, eqCol.Gf, eqCol.Bf, eqA));
                }
            }

            // Project note particles with 3-zone musical flex (bass head, mid whip, high flare)
            int count = particles.Length;
            for (int i = 0; i < count; i++)
            {
                ref readonly var p = ref particles[i];
                float bandVal = _smoothBands[p.BandIndex];

                // yNorm: 0 at top (flag/beam/upper loop), 1 at bottom (notehead/belly)
                float yNorm = Math.Clamp((p.By + 1.15f) / 2.3f, 0f, 1f);
                float lowWeight = Math.Clamp((yNorm - 0.52f) / 0.48f, 0f, 1f);
                float midWeight = 1f - MathF.Abs(yNorm - 0.5f) * 2f;
                float highWeight = Math.Clamp((0.48f - yNorm) / 0.48f, 0f, 1f);

                // Bass physically pumps lower notehead outward; Mid whips stem sideways; High flares top flag!
                float headPump = 1f + lowWeight * (_smoothBass * 0.28f + bandVal * 0.18f);
                float stemBend = midWeight * _grooveDir * (_smoothMid * 0.14f + MathF.Sin(_time * 8f + p.By * 2.5f) * _smoothMid * 0.08f);
                float topFlare = 1f + highWeight * (_smoothHigh * 0.22f + bandVal * 0.15f);

                float bx = p.Bx * scaleX * headPump * topFlare + stemBend;
                float by = p.By * scaleY * (1f + highWeight * _smoothHigh * 0.06f);
                float bz = p.Bz * (1f + bandVal * 0.22f);

                // Rotate around Y (groove turn), X (kick nod), then Z (head-bob lean)
                float x1 = bx * cosY + bz * sinY;
                float z1 = -bx * sinY + bz * cosY;
                float y2 = by * cosX - z1 * sinX;
                float z2 = by * sinX + z1 * cosX;
                float xr = x1 * cosZ - y2 * sinZ;
                float yr = x1 * sinZ + y2 * cosZ;

                float persp = 3.2f / (3.2f - z2);
                float zoneEnergy = lowWeight * _smoothBass + midWeight * _smoothMid + highWeight * _smoothHigh + bandVal * 0.45f;
                _projected[i] = new ProjectedParticle
                {
                    X = cx + xr * unitScale * persp,
                    Y = cy + yr * unitScale * persp,
                    Z = z2,
                    Scale = persp,
                    Energy = Math.Clamp(zoneEnergy, 0f, 1.5f),
                    ParticleIndex = i
                };
            }

            Array.Sort(_projected, 0, count, ProjectedZComparer.Instance);

            float glyphBaseScale = Math.Clamp(Math.Min(w, h) / 70f, 9f, 17f) * (heroMode ? 1.0f : 0.92f) * MathF.Sqrt(userSize);
            for (int i = 0; i < count; i++)
            {
                ref readonly var item = ref _projected[i];
                ref readonly var p = ref particles[item.ParticleIndex];

                float depthNorm = Math.Clamp((item.Z + 0.65f) / 1.3f, 0f, 1f);
                bool beatFlash = p.Tier == ParticleTier.Rim && (_beatPulse > 0.48f || item.Energy > 0.78f);

                float charH = glyphBaseScale * p.SizeFactor * item.Scale * (1f + item.Energy * 0.20f);
                float charW = charH * 0.60f;

                RgbColor rgb;
                float alpha;
                if (beatFlash)
                {
                    rgb = RgbColor.White;
                    alpha = Math.Clamp((0.90f + _beatPulse * 0.10f) * alphaMaster, 0f, 1f);
                }
                else if (p.Tier == ParticleTier.Core)
                {
                    rgb = depthNorm > 0.50f ? primary : coreLit;
                    alpha = Math.Clamp((0.58f + depthNorm * 0.40f + item.Energy * 0.12f) * alphaMaster, 0f, 1f);
                }
                else if (p.Tier == ParticleTier.Rim)
                {
                    rgb = depthNorm > 0.46f ? rimBright : secondary;
                    alpha = Math.Clamp((0.50f + depthNorm * 0.46f + item.Energy * 0.12f) * alphaMaster, 0f, 1f);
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

    private static void StepSpring(ref float pos, ref float vel, float target, float stiffness, float damping, float dt)
    {
        float accel = stiffness * (target - pos) - damping * vel;
        vel += accel * dt;
        pos += vel * dt;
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
        byte band = (byte)Math.Clamp((int)((1.2f - by) / 2.4f * 16f), 0, 15); // Bottom=bass bands, Top=high bands!
        list.Add(new NoteParticle(bx, by, bz, pool[idx % pool.Length], tier, phase, tierSize * sizeFactor, band));
        idx++;
    }

    private static NoteParticle[] BuildTrebleClef()
    {
        var list = new List<NoteParticle>(520);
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
                    AddParticle(list, p.X + nx * cosA * rad, p.Y + ny * cosA * rad, p.Z + sinA * rad * 1.15f, tier, ref idx);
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
                AddParticle(list, -0.32f + MathF.Cos(a) * 0.11f * zf, 0.94f + MathF.Sin(a) * 0.11f * zf, -0.06f + z, tier, ref idx, 1.05f);
            }
        }

        return list.ToArray();
    }

    private static NoteParticle[] BuildEighthNote()
    {
        var list = new List<NoteParticle>(420);
        int idx = 0;

        foreach (float z in new[] { -0.24f, -0.12f, 0f, 0.12f, 0.24f })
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

using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DCommon.AlphaMode;
using PixelFormat = Vortice.DCommon.PixelFormat;

namespace MDim.Overlay.Rendering.Handwriting;

public readonly record struct PenPoint(float X, float Y, bool IsMoveTo);

public sealed class TracedWord
{
    public string Text { get; init; } = string.Empty;
    public PenPoint[] Points { get; init; } = [];
    public float Advance { get; init; }
    public float Pad { get; init; }
    public float Height { get; init; }
    public float OffsetX { get; set; }
    public float OffsetY { get; set; }
    public double WordStart { get; set; }
    public double WordEnd { get; set; }
    public int DrawnCount { get; set; }
}

/// <summary>
/// Thread-safe Zhang-Suen centre-line stroke tracer with background pre-tracing.
/// Upcoming lyric lines are traced off the render thread so line transitions take ~0 ms.
/// </summary>
public sealed class ZhangSuenTracer : IDisposable
{
    private readonly ConcurrentDictionary<string, TracedWord> _cache = new(StringComparer.Ordinal);
    private readonly Lock _deviceLock = new();

    private ID3D11Device? _cpuDevice;
    private ID3D11DeviceContext? _cpuCtx;
    private ID2D1Factory1? _d2dFactory;
    private ID2D1Device? _d2dDevice;
    private ID2D1DeviceContext? _d2dCtx;
    private ID2D1SolidColorBrush? _whiteBrush;
    private bool _disposed;

    public bool TryGetCached(string text, float size, out TracedWord word)
    {
        string key = MakeKey(text, size);
        if (_cache.TryGetValue(key, out var cached))
        {
            word = CloneForPlayback(cached);
            return true;
        }
        word = null!;
        return false;
    }

    public void QueuePretrace(IReadOnlyList<string> words, float size, IDWriteFactory dwrite, BundledFonts? bundledFonts)
    {
        if (_disposed || words.Count == 0)
            return;

        int rounded = (int)MathF.Round(size);
        var missing = new List<string>();
        foreach (string w in words)
        {
            string trimmed = w.Trim();
            if (trimmed.Length == 0) continue;
            if (!_cache.ContainsKey($"{rounded}|{trimmed}"))
                missing.Add(trimmed);
        }

        if (missing.Count == 0)
            return;

        _ = Task.Run(() =>
        {
            foreach (string word in missing)
            {
                if (_disposed) break;
                try
                {
                    TraceWord(word, rounded, dwrite, bundledFonts);
                }
                catch
                {
                    // Background pretrace failure is non-fatal.
                }
            }
        });
    }

    public TracedWord TraceWord(
        string text,
        float size,
        IDWriteFactory dwrite,
        BundledFonts? bundledFonts)
    {
        string cacheKey = MakeKey(text, size);
        if (_cache.TryGetValue(cacheKey, out var cached))
            return CloneForPlayback(cached);

        TracedWord result;
        lock (_deviceLock)
        {
            if (_disposed)
                return new TracedWord { Text = text };

            if (_cache.TryGetValue(cacheKey, out var cachedAgain))
                return CloneForPlayback(cachedAgain);

            EnsureDevice();

            bool isTelugu = ContainsRange(text, '\u0C00', '\u0C7F');
            bool isDevanagari = ContainsRange(text, '\u0900', '\u097F');

            string family = isTelugu
                ? BundledFonts.TeluguBody
                : isDevanagari
                    ? BundledFonts.Hindi
                    : BundledFonts.HandwritingLatin; // Sacramento signature font

            float fontSize = (isTelugu || isDevanagari) ? size * 0.62f : size;

            using var fmt = bundledFonts is not null && bundledFonts.HasFamily(family)
                ? bundledFonts.CreateFormat(family, fontSize, FontWeight.Normal, TextAlignment.Leading, ParagraphAlignment.Near, WordWrapping.NoWrap)
                : dwrite.CreateTextFormat(family, null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, fontSize, "");

            using var measure = dwrite.CreateTextLayout(text, fmt, 4096f, size * 2.2f);
            float adv = Math.Max(8f, measure.Metrics.WidthIncludingTrailingWhitespace);
            float pad = size * 0.28f;

            int w = Math.Clamp((int)MathF.Ceiling(adv + pad * 2f), 16, 900);
            int h = Math.Clamp((int)MathF.Ceiling(size * 1.75f), 16, 360);

            // Compact skeletonization grid keeps each background word trace super fast (< 6 ms).
            float gridScale = w > 340 ? 340f / w : (h > 180 ? 180f / h : 1f);
            int gw = Math.Max(16, (int)MathF.Ceiling(w * gridScale));
            int gh = Math.Max(16, (int)MathF.Ceiling(h * gridScale));

            byte[] alpha = RasterizeAlpha(measure, gw, gh, pad * gridScale, gh * 0.62f - measure.Metrics.Height * 0.62f * gridScale, gridScale);
            byte[] binary = new byte[gw * gh];
            for (int y = 1; y < gh - 1; y++)
            {
                int row = y * gw;
                for (int x = 1; x < gw - 1; x++)
                    binary[row + x] = alpha[row + x] > 105 ? (byte)1 : (byte)0;
            }

            var live = SkeletonizeZhangSuen(binary, gw, gh);
            var strokes = TraceStrokes(live, gw);

            float inv = 1f / gridScale;
            var points = new List<PenPoint>(live.Count + strokes.Count);
            foreach (var stroke in strokes)
            {
                for (int i = 0; i < stroke.Count; i++)
                {
                    var p = stroke[i];
                    var q = stroke[Math.Max(0, i - 1)];
                    points.Add(new PenPoint(((p.X + q.X) * 0.5f) * inv, ((p.Y + q.Y) * 0.5f) * inv, i == 0));
                }
            }

            result = new TracedWord
            {
                Text = text,
                Points = points.ToArray(),
                Advance = adv,
                Pad = pad,
                Height = h
            };

            if (_cache.Count > 320)
                _cache.Clear();
            _cache[cacheKey] = result;
        }

        return CloneForPlayback(result);
    }

    private static string MakeKey(string text, float size) => $"{(int)MathF.Round(size)}|{text}";

    private static TracedWord CloneForPlayback(TracedWord src) => new()
    {
        Text = src.Text,
        Points = src.Points,
        Advance = src.Advance,
        Pad = src.Pad,
        Height = src.Height
    };

    private byte[] RasterizeAlpha(IDWriteTextLayout layout, int w, int h, float originX, float originY, float scale)
    {
        var texDesc = new Texture2DDescription
        {
            Width = (uint)w,
            Height = (uint)h,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
        };
        using var gpu = _cpuDevice!.CreateTexture2D(texDesc);
        using var surf = gpu.QueryInterface<IDXGISurface>();
        using var bmp = _d2dCtx!.CreateBitmapFromDxgiSurface(
            surf,
            new BitmapProperties1(
                new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
                96f, 96f,
                BitmapOptions.Target | BitmapOptions.CannotDraw));

        var stageDesc = texDesc;
        stageDesc.Usage = ResourceUsage.Staging;
        stageDesc.BindFlags = BindFlags.None;
        stageDesc.CPUAccessFlags = CpuAccessFlags.Read;
        using var stage = _cpuDevice.CreateTexture2D(stageDesc);

        _d2dCtx.Target = bmp;
        _d2dCtx.BeginDraw();
        _d2dCtx.Clear(new Color4(0f, 0f, 0f, 0f));
        _d2dCtx.Transform = Matrix3x2.CreateScale(scale, scale, Vector2.Zero);
        _d2dCtx.DrawTextLayout(new Vector2(originX / scale, originY / scale), layout, _whiteBrush!, DrawTextOptions.None);
        _d2dCtx.Transform = Matrix3x2.Identity;
        _d2dCtx.EndDraw();
        _d2dCtx.Target = null;

        _cpuCtx!.CopyResource(stage, gpu);
        var mapped = _cpuCtx.Map(stage, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        byte[] alpha = new byte[w * h];
        try
        {
            byte[] rowBuf = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                nint ptr = mapped.DataPointer + y * (int)mapped.RowPitch;
                Marshal.Copy(ptr, rowBuf, 0, rowBuf.Length);
                int dst = y * w;
                for (int x = 0; x < w; x++)
                    alpha[dst + x] = rowBuf[x * 4 + 3];
            }
        }
        finally
        {
            _cpuCtx.Unmap(stage, 0);
        }

        return alpha;
    }

    private static List<int> SkeletonizeZhangSuen(byte[] a, int w, int h)
    {
        Span<int> offsets = stackalloc int[8] { -w, -w + 1, 1, w + 1, w, w - 1, -1, -w - 1 };
        var live = new List<int>(a.Length / 8);
        for (int y = 1; y < h - 1; y++)
        {
            int row = y * w;
            for (int x = 1; x < w - 1; x++)
            {
                int idx = row + x;
                if (a[idx] != 0)
                    live.Add(idx);
            }
        }

        var del = new List<int>(256);
        var nextLive = new List<int>(live.Count);
        Span<byte> p = stackalloc byte[8];
        bool changed = true;

        while (changed)
        {
            changed = false;
            for (int s = 0; s < 2; s++)
            {
                del.Clear();
                for (int li = 0; li < live.Count; li++)
                {
                    int i = live[li];
                    if (a[i] == 0)
                        continue;

                    int B = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        byte v = a[i + offsets[k]];
                        p[k] = v;
                        B += v;
                    }
                    if (B < 2 || B > 6)
                        continue;

                    int A = 0;
                    for (int k = 0; k < 8; k++)
                        if (p[k] == 0 && p[(k + 1) & 7] != 0) A++;
                    if (A != 1)
                        continue;

                    if (s == 0)
                    {
                        if ((p[0] & p[2] & p[4]) != 0 || (p[2] & p[4] & p[6]) != 0)
                            continue;
                    }
                    else
                    {
                        if ((p[0] & p[2] & p[6]) != 0 || (p[0] & p[4] & p[6]) != 0)
                            continue;
                    }

                    del.Add(i);
                }

                if (del.Count > 0)
                {
                    for (int d = 0; d < del.Count; d++)
                        a[del[d]] = 0;
                    changed = true;
                }

                nextLive.Clear();
                for (int li = 0; li < live.Count; li++)
                {
                    int idx = live[li];
                    if (a[idx] != 0)
                        nextLive.Add(idx);
                }
                (live, nextLive) = (nextLive, live);
            }
        }

        return live;
    }

    private static List<List<(int X, int Y)>> TraceStrokes(List<int> live, int w)
    {
        if (live.Count == 0)
            return [];

        var remaining = new HashSet<int>(live);
        Span<int> nbOffsets = stackalloc int[8] { -w, 1, w, -1, -w + 1, w + 1, w - 1, -w - 1 };

        var order = live.OrderBy(p => p % w).ThenBy(p => p).ToList();
        var seeds = new List<int>(order.Count);
        foreach (int idx in order)
        {
            int count = 0;
            for (int k = 0; k < 8; k++)
                if (remaining.Contains(idx + nbOffsets[k])) count++;
            if (count == 1)
                seeds.Add(idx);
        }
        seeds.AddRange(order);

        var strokes = new List<List<(int X, int Y)>>();
        foreach (int seed in seeds)
        {
            if (!remaining.Contains(seed))
                continue;

            int cur = seed;
            float dx = 1f, dy = 0f;
            var s = new List<(int X, int Y)>();

            while (true)
            {
                remaining.Remove(cur);
                int x = cur % w;
                int y = cur / w;
                s.Add((x, y));

                int best = -1;
                float bestScore = -9f;
                for (int k = 0; k < 8; k++)
                {
                    int j = cur + nbOffsets[k];
                    if (!remaining.Contains(j))
                        continue;

                    int ex = (j % w) - x;
                    int ey = (j / w) - y;
                    float len = MathF.Sqrt(ex * ex + ey * ey);
                    float score = (ex * dx + ey * dy) / len;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = j;
                    }
                }

                if (best < 0)
                    break;

                dx = dx * 0.6f + ((best % w) - x) * 0.4f;
                dy = dy * 0.6f + ((best / w) - y) * 0.4f;
                cur = best;
            }

            if (s.Count >= 2)
                strokes.Add(s);
        }

        strokes.Sort((p, q) => p.Min(v => v.X).CompareTo(q.Min(v => v.X)));
        return strokes;
    }

    private void EnsureDevice()
    {
        if (_d2dCtx is not null)
            return;

        Vortice.Direct3D11.D3D11.D3D11CreateDevice(
            null,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            [Vortice.Direct3D.FeatureLevel.Level_11_1, Vortice.Direct3D.FeatureLevel.Level_11_0],
            out _cpuDevice,
            out _,
            out _cpuCtx).CheckError();

        using var dxgi = _cpuDevice!.QueryInterface<IDXGIDevice>();
        _d2dFactory = Vortice.Direct2D1.D2D1.D2D1CreateFactory<ID2D1Factory1>();
        _d2dDevice = _d2dFactory.CreateDevice(dxgi);
        _d2dCtx = _d2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        _whiteBrush = _d2dCtx.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));
    }

    private static bool ContainsRange(string s, char min, char max)
    {
        foreach (char c in s)
            if (c >= min && c <= max) return true;
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        lock (_deviceLock)
        {
            _whiteBrush?.Dispose();
            _d2dCtx?.Dispose();
            _d2dDevice?.Dispose();
            _d2dFactory?.Dispose();
            _cpuCtx?.Dispose();
            _cpuDevice?.Dispose();
        }
    }
}

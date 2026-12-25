namespace MDim.Core.Palette;

/// <summary>
/// Extracts 2-3 vivid glow colours from RGBA cover-art pixels using weighted k-means.
/// Adapted from backlit lib/palette.ts (MIT).
/// </summary>
public static class ColorPaletteExtractor
{
    private readonly record struct WeightedPoint(RgbColor Color, float Weight);

    public static (float H, float S, float L) ToHsl(RgbColor c)
    {
        float r = c.Rf, g = c.Gf, b = c.Bf;
        float max = Math.Max(r, Math.Max(g, b));
        float min = Math.Min(r, Math.Min(g, b));
        float l = (max + min) * 0.5f;

        if (max == min)
            return (0f, 0f, l);

        float d = max - min;
        float s = l > 0.5f ? d / (2f - max - min) : d / (max + min);
        float h;
        if (max == r)
            h = (g - b) / d + (g < b ? 6f : 0f);
        else if (max == g)
            h = (b - r) / d + 2f;
        else
            h = (r - g) / d + 4f;

        return (h * 60f, s, l);
    }

    public static RgbColor FromHsl(float h, float s, float l)
    {
        static float Component(float hue, float sat, float light, int n)
        {
            float k = (n + hue / 30f) % 12f;
            if (k < 0f) k += 12f;
            float a = sat * Math.Min(light, 1f - light);
            float f = Math.Max(-1f, Math.Min(k - 3f, Math.Min(9f - k, 1f)));
            return light - a * f;
        }

        return new RgbColor(
            (byte)Math.Clamp((int)Math.Round(Component(h, s, l, 0) * 255f), 0, 255),
            (byte)Math.Clamp((int)Math.Round(Component(h, s, l, 8) * 255f), 0, 255),
            (byte)Math.Clamp((int)Math.Round(Component(h, s, l, 4) * 255f), 0, 255));
    }

    /// <summary>
    /// Lifts a picked colour to glowing saturation and lightness while keeping its hue.
    /// Greys become a warm white instead of mud.
    /// </summary>
    public static RgbColor ToLight(RgbColor c)
    {
        var (h, s, l) = ToHsl(c);
        if (s < 0.12f)
            return FromHsl(h, 0f, Math.Max(0.78f, l));

        return FromHsl(
            h,
            Math.Max(0.72f, Math.Min(1f, s * 1.25f)),
            Math.Min(0.66f, Math.Max(0.52f, l)));
    }

    /// <summary>
    /// RGBA bytes -> up to k glow colours, most vivid and most present first.
    /// </summary>
    public static IReadOnlyList<RgbColor> ExtractFromRgba(ReadOnlySpan<byte> rgba, int k = 4)
    {
        if (k <= 0) k = 3;

        var pts = new List<WeightedPoint>(Math.Min(rgba.Length / 4, 1024));
        for (int i = 0; i + 3 < rgba.Length; i += 4)
        {
            if (rgba[i + 3] < 128)
                continue;

            var c = new RgbColor(rgba[i], rgba[i + 1], rgba[i + 2]);
            var (_, s, l) = ToHsl(c);
            float w = 0.08f + s * (1f - Math.Abs(l - 0.5f) * 1.6f);
            pts.Add(new WeightedPoint(c, Math.Max(0.02f, w)));
        }

        if (pts.Count == 0)
            return [RgbColor.White];

        // Deterministic seeding: pick the most colourful pixels spread apart.
        var sorted = pts.OrderByDescending(p => p.Weight).ToList();
        var seeds = new List<RgbColor>(k) { sorted[0].Color };

        const int minSeedDistSq = 60 * 60;
        foreach (var p in sorted)
        {
            if (seeds.Count >= k)
                break;

            bool farEnough = true;
            foreach (var s in seeds)
            {
                if (DistSq(s, p.Color) <= minSeedDistSq)
                {
                    farEnough = false;
                    break;
                }
            }

            if (farEnough)
                seeds.Add(p.Color);
        }

        var centroids = seeds.ToArray();
        var mass = new double[centroids.Length];
        var sumR = new double[centroids.Length];
        var sumG = new double[centroids.Length];
        var sumB = new double[centroids.Length];

        for (int it = 0; it < 8; it++)
        {
            Array.Clear(mass);
            Array.Clear(sumR);
            Array.Clear(sumG);
            Array.Clear(sumB);

            foreach (var p in pts)
            {
                int bestIdx = 0;
                int bestDist = int.MaxValue;
                for (int j = 0; j < centroids.Length; j++)
                {
                    int d = DistSq(centroids[j], p.Color);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = j;
                    }
                }

                sumR[bestIdx] += p.Color.R * p.Weight;
                sumG[bestIdx] += p.Color.G * p.Weight;
                sumB[bestIdx] += p.Color.B * p.Weight;
                mass[bestIdx] += p.Weight;
            }

            for (int j = 0; j < centroids.Length; j++)
            {
                if (mass[j] > 0)
                {
                    centroids[j] = new RgbColor(
                        (byte)Math.Clamp((int)Math.Round(sumR[j] / mass[j]), 0, 255),
                        (byte)Math.Clamp((int)Math.Round(sumG[j] / mass[j]), 0, 255),
                        (byte)Math.Clamp((int)Math.Round(sumB[j] / mass[j]), 0, 255));
                }
            }
        }

        var ranked = new List<(RgbColor Color, double Score)>(centroids.Length);
        for (int j = 0; j < centroids.Length; j++)
        {
            if (mass[j] <= 0)
                continue;

            var (_, s, _) = ToHsl(centroids[j]);
            ranked.Add((centroids[j], mass[j] * (0.35 + s)));
        }

        ranked.Sort((a, b) => b.Score.CompareTo(a.Score));

        const int minDedupDistSq = 40 * 40;
        var output = new List<RgbColor>(ranked.Count);
        foreach (var item in ranked)
        {
            var lit = ToLight(item.Color);
            bool unique = true;
            foreach (var existing in output)
            {
                if (DistSq(existing, lit) <= minDedupDistSq)
                {
                    unique = false;
                    break;
                }
            }

            if (unique)
                output.Add(lit);
        }

        return output.Count > 0 ? output : [RgbColor.White];
    }

    /// <summary>
    /// Guarantees a 3-colour triplet for style plugins, deriving a tasteful third hue if needed.
    /// </summary>
    public static (RgbColor C0, RgbColor C1, RgbColor C2) ToTriplet(IReadOnlyList<RgbColor> palette)
    {
        if (palette.Count == 0)
            return PalettePresets.DefaultTriplet;

        if (palette.Count >= 3)
            return (palette[0], palette[1], palette[2]);

        if (palette.Count == 2)
        {
            var c0 = palette[0];
            var c1 = palette[1];
            var c2 = RgbColor.Lerp(c0, c1, 0.5f);
            var (h, s, l) = ToHsl(c2);
            return (c0, c1, FromHsl((h + 28f) % 360f, Math.Max(0.7f, s), Math.Clamp(l, 0.54f, 0.68f)));
        }

        var baseColor = palette[0];
        var (bh, bs, bl) = ToHsl(baseColor);
        return (
            baseColor,
            FromHsl((bh + 38f) % 360f, Math.Max(0.72f, bs), Math.Clamp(bl, 0.52f, 0.66f)),
            FromHsl((bh + 322f) % 360f, Math.Max(0.72f, bs), Math.Clamp(bl, 0.52f, 0.66f)));
    }

    private static int DistSq(RgbColor a, RgbColor b)
    {
        int dr = a.R - b.R;
        int dg = a.G - b.G;
        int db = a.B - b.B;
        return dr * dr + dg * dg + db * db;
    }
}

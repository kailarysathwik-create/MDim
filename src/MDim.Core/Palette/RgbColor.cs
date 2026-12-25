namespace MDim.Core.Palette;

public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static RgbColor White => new(255, 255, 255);

    public float Rf => R / 255f;
    public float Gf => G / 255f;
    public float Bf => B / 255f;

    public string ToHex() => $"#{R:x2}{G:x2}{B:x2}";

    public static bool TryParseHex(string? hex, out RgbColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        ReadOnlySpan<char> span = hex.AsSpan().Trim();
        if (span.StartsWith('#'))
            span = span[1..];

        if (span.Length != 6)
            return false;

        if (!byte.TryParse(span[..2], System.Globalization.NumberStyles.HexNumber, null, out byte r) ||
            !byte.TryParse(span.Slice(2, 2), System.Globalization.NumberStyles.HexNumber, null, out byte g) ||
            !byte.TryParse(span.Slice(4, 2), System.Globalization.NumberStyles.HexNumber, null, out byte b))
        {
            return false;
        }

        color = new RgbColor(r, g, b);
        return true;
    }

    public static RgbColor Lerp(RgbColor a, RgbColor b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new RgbColor(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }
}

namespace MDim.Core.Palette;

public static class PalettePresets
{
    public static readonly (RgbColor C0, RgbColor C1, RgbColor C2) DefaultTriplet =
        (new RgbColor(255, 46, 91), new RgbColor(143, 61, 255), new RgbColor(255, 106, 43));

    public static readonly IReadOnlyDictionary<string, RgbColor[]> All =
        new Dictionary<string, RgbColor[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["From album art"] = [],
            ["Crimson"] = [new(255, 46, 91), new(143, 61, 255), new(255, 106, 43)],
            ["Ocean"] = [new(47, 168, 255), new(25, 224, 200), new(91, 107, 255)],
            ["Ember"] = [new(255, 106, 43), new(255, 177, 47), new(255, 61, 90)],
            ["Magenta"] = [new(255, 47, 179), new(143, 61, 255), new(255, 90, 122)],
            ["Lime"] = [new(182, 255, 59), new(59, 255, 176), new(230, 255, 106)],
            ["Warm White"] = [new(255, 244, 230), new(255, 255, 255), new(255, 226, 196)]
        };
}

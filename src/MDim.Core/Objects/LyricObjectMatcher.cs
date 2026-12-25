using System.Reflection;
using System.Text.Json;
using MDim.Core.Lyrics;

namespace MDim.Core.Objects;

/// <summary>
/// Loads editable keyword mappings (English, Telugu, Hindi + romanized) from objects.json
/// and matches keywords ONCE when lyrics load — never during per-frame rendering.
/// </summary>
public sealed class LyricObjectMatcher
{
    private readonly Dictionary<string, string> _tokenToCategory = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> Categories { get; }

    public string? SourcePath { get; }

    public LyricObjectMatcher(IReadOnlyDictionary<string, string[]> keywordMap, string? sourcePath = null)
    {
        SourcePath = sourcePath;
        var categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (category, keywords) in keywordMap)
        {
            if (string.IsNullOrWhiteSpace(category) || keywords is null)
                continue;

            string cat = category.Trim().ToLowerInvariant();
            categories.Add(cat);
            foreach (string raw in keywords)
            {
                string norm = NormalizeToken(raw);
                if (norm.Length > 0)
                    _tokenToCategory.TryAdd(norm, cat);
            }
        }

        Categories = categories;
    }

    public static string UserObjectsJsonPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MDim",
        "objects.json");

    public static LyricObjectMatcher LoadOrCreateDefault(string? path = null)
    {
        string targetPath = path ?? UserObjectsJsonPath;
        try
        {
            if (!File.Exists(targetPath))
            {
                string? defaultJson = ReadEmbeddedDefaultJson();
                if (!string.IsNullOrWhiteSpace(defaultJson))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                    File.WriteAllText(targetPath, defaultJson);
                }
            }

            if (File.Exists(targetPath))
            {
                string json = File.ReadAllText(targetPath);
                var map = JsonSerializer.Deserialize<Dictionary<string, string[]>>(json);
                if (map is { Count: > 0 })
                    return new LyricObjectMatcher(map, targetPath);
            }
        }
        catch
        {
            // Fall through to embedded defaults if user JSON is malformed.
        }

        return LoadEmbeddedDefault();
    }

    public static LyricObjectMatcher LoadEmbeddedDefault()
    {
        string? json = ReadEmbeddedDefaultJson();
        if (!string.IsNullOrWhiteSpace(json))
        {
            var map = JsonSerializer.Deserialize<Dictionary<string, string[]>>(json);
            if (map is { Count: > 0 })
                return new LyricObjectMatcher(map, "embedded:objects.default.json");
        }

        return new LyricObjectMatcher(new Dictionary<string, string[]>());
    }

    /// <summary>
    /// Returns a new LyricDocument whose lines have pre-computed ObjectCues attached.
    /// Runs once per track load so rendering does zero string matching per frame.
    /// </summary>
    public LyricDocument Annotate(LyricDocument document)
    {
        if (document.Lines.Count == 0)
            return document;

        var annotated = new List<LyricLine>(document.Lines.Count);
        foreach (var line in document.Lines)
        {
            var cues = MatchLine(line);
            annotated.Add(cues.Count > 0 ? line with { ObjectCues = cues } : line);
        }

        return document with { Lines = annotated };
    }

    public List<ObjectCue> MatchLine(LyricLine line)
    {
        var cues = new List<ObjectCue>();
        if (string.IsNullOrWhiteSpace(line.Text))
            return cues;

        var seenCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (line.Words is { Count: > 0 } words)
        {
            for (int i = 0; i < words.Count; i++)
            {
                string norm = NormalizeToken(words[i].Text);
                if (norm.Length > 0 &&
                    _tokenToCategory.TryGetValue(norm, out string? cat) &&
                    seenCategories.Add(cat))
                {
                    cues.Add(new ObjectCue(i, cat, norm));
                }
            }
        }
        else
        {
            var tokens = line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                string norm = NormalizeToken(tokens[i]);
                if (norm.Length > 0 &&
                    _tokenToCategory.TryGetValue(norm, out string? cat) &&
                    seenCategories.Add(cat))
                {
                    cues.Add(new ObjectCue(i, cat, norm));
                }
            }
        }

        return cues;
    }

    public static string NormalizeToken(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        // Trim leading/trailing punctuation while keeping Unicode letters and combining marks intact (Telugu/Hindi!).
        int start = 0;
        int end = raw.Length;
        while (start < end && !IsWordChar(raw[start]))
            start++;
        while (end > start && !IsWordChar(raw[end - 1]))
            end--;

        return start >= end ? string.Empty : raw[start..end].ToLowerInvariant();
    }

    private static bool IsWordChar(char c)
    {
        if (char.IsLetterOrDigit(c))
            return true;

        var cat = char.GetUnicodeCategory(c);
        return cat is System.Globalization.UnicodeCategory.NonSpacingMark
            or System.Globalization.UnicodeCategory.SpacingCombiningMark
            or System.Globalization.UnicodeCategory.EnclosingMark;
    }

    private static string? ReadEmbeddedDefaultJson()
    {
        var asm = Assembly.GetExecutingAssembly();
        string? res = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("objects.default.json", StringComparison.OrdinalIgnoreCase));
        if (res is null)
            return null;

        using var stream = asm.GetManifestResourceStream(res);
        if (stream is null)
            return null;

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

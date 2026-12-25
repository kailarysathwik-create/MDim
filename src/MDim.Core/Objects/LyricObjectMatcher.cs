using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using MDim.Core.Lyrics;

namespace MDim.Core.Objects;

/// <summary>
/// Offline lyric object matcher loaded from editable objects.json (no LLM, API key, or paid service).
/// Supports words, synonyms, short phrases (longest phrase wins over single words),
/// figure-of-speech exclusions ("fall in love" != falling leaves), and negation skipping ("no rain").
/// Matches ONCE when lyrics load — zero string matching per frame.
/// </summary>
public sealed class LyricObjectMatcher
{
    public const int CurrentSchemaVersion = 2;

    private readonly Dictionary<string, string> _keywordToCategory = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string[] Tokens, string Phrase, string Category)> _phrases = [];
    private readonly List<string[]> _exclusions = [];
    private readonly HashSet<string> _negations = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> Categories { get; }
    public string? SourcePath { get; }

    public LyricObjectMatcher(
        IReadOnlyDictionary<string, string[]> keywordMap,
        IReadOnlyDictionary<string, string[]>? phraseMap = null,
        IEnumerable<string>? exclusions = null,
        IEnumerable<string>? negations = null,
        string? sourcePath = null)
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
                    _keywordToCategory.TryAdd(norm, cat);
            }
        }

        if (phraseMap is not null)
        {
            foreach (var (category, phrases) in phraseMap)
            {
                if (string.IsNullOrWhiteSpace(category) || phrases is null)
                    continue;

                string cat = category.Trim().ToLowerInvariant();
                categories.Add(cat);
                foreach (string raw in phrases)
                {
                    var toks = Tokenize(raw);
                    if (toks.Length > 0)
                        _phrases.Add((toks, string.Join(' ', toks), cat));
                }
            }
            // Longest phrase first so "broken heart" beats "heart" and "heart on fire" beats "fire".
            _phrases.Sort((a, b) => b.Tokens.Length.CompareTo(a.Tokens.Length));
        }

        if (exclusions is not null)
        {
            foreach (string raw in exclusions)
            {
                var toks = Tokenize(raw);
                if (toks.Length > 0)
                    _exclusions.Add(toks);
            }
            _exclusions.Sort((a, b) => b.Length.CompareTo(a.Length));
        }

        if (negations is not null)
        {
            foreach (string raw in negations)
            {
                string norm = NormalizeToken(raw);
                if (norm.Length > 0)
                    _negations.Add(norm);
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
            if (File.Exists(targetPath))
            {
                string existingJson = File.ReadAllText(targetPath);
                if (TryParseMatcher(existingJson, targetPath, out var existing, out int version))
                {
                    if (version >= CurrentSchemaVersion)
                        return existing;
                }
            }

            // Write or upgrade user objects.json to v2 schema once.
            string? defaultJson = ReadEmbeddedDefaultJson();
            if (!string.IsNullOrWhiteSpace(defaultJson))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                File.WriteAllText(targetPath, defaultJson);
                if (TryParseMatcher(defaultJson, targetPath, out var created, out _))
                    return created;
            }
        }
        catch
        {
            // Fall through cleanly to embedded defaults.
        }

        return LoadEmbeddedDefault();
    }

    public static LyricObjectMatcher LoadEmbeddedDefault()
    {
        string? json = ReadEmbeddedDefaultJson();
        if (!string.IsNullOrWhiteSpace(json) && TryParseMatcher(json, "embedded:objects.default.json", out var matcher, out _))
            return matcher;

        return new LyricObjectMatcher(new Dictionary<string, string[]>());
    }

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

        string[] tokens;
        if (line.Words is { Count: > 0 } words)
        {
            tokens = new string[words.Count];
            for (int i = 0; i < words.Count; i++)
                tokens[i] = NormalizeToken(words[i].Text);
        }
        else
        {
            tokens = Tokenize(line.Text);
        }

        if (tokens.Length == 0)
            return cues;

        var consumed = new bool[tokens.Length];

        // 1) Mark figure-of-speech exclusions so idioms never trigger wrong literal objects.
        foreach (var ex in _exclusions)
        {
            for (int i = 0; i <= tokens.Length - ex.Length; i++)
            {
                if (MatchAt(tokens, i, ex))
                {
                    for (int k = 0; k < ex.Length; k++)
                        consumed[i + k] = true;
                }
            }
        }

        var found = new List<ObjectCue>();

        // 2) Match phrases (longest first). Phrase matches consume their tokens so single words don't double-fire.
        foreach (var (phraseToks, phraseStr, cat) in _phrases)
        {
            for (int i = 0; i <= tokens.Length - phraseToks.Length; i++)
            {
                if (AnyConsumed(consumed, i, phraseToks.Length))
                    continue;

                if (MatchAt(tokens, i, phraseToks))
                {
                    for (int k = 0; k < phraseToks.Length; k++)
                        consumed[i + k] = true;

                    if (!IsNegated(tokens, i))
                        found.Add(new ObjectCue(i + phraseToks.Length - 1, cat, phraseStr));
                }
            }
        }

        // 3) Match unconsumed single words (skipping negated words like "no rain").
        for (int i = 0; i < tokens.Length; i++)
        {
            if (consumed[i] || tokens[i].Length == 0)
                continue;

            if (_keywordToCategory.TryGetValue(tokens[i], out string? cat))
            {
                if (!IsNegated(tokens, i))
                    found.Add(new ObjectCue(i, cat, tokens[i]));
            }
        }

        // Preserve chronological word order and deduplicate repeated categories within the same line.
        found.Sort((a, b) => a.WordIndex.CompareTo(b.WordIndex));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var cue in found)
        {
            if (seen.Add(cue.Category))
                cues.Add(cue);
        }

        return cues;
    }

    private bool IsNegated(string[] tokens, int startIndex)
    {
        for (int back = 1; back <= 2 && startIndex - back >= 0; back++)
        {
            string prev = tokens[startIndex - back];
            if (prev.Length > 0 && _negations.Contains(prev))
                return true;
        }
        return false;
    }

    private static bool MatchAt(string[] tokens, int start, string[] pattern)
    {
        for (int k = 0; k < pattern.Length; k++)
        {
            if (!string.Equals(tokens[start + k], pattern[k], StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static bool AnyConsumed(bool[] consumed, int start, int len)
    {
        for (int k = 0; k < len; k++)
            if (consumed[start + k]) return true;
        return false;
    }

    public static string[] Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var list = new List<string>(parts.Length);
        foreach (var p in parts)
        {
            string n = NormalizeToken(p);
            if (n.Length > 0)
                list.Add(n);
        }
        return list.ToArray();
    }

    public static string NormalizeToken(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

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
        if (char.IsLetterOrDigit(c) || c == '\'')
            return true;

        var cat = char.GetUnicodeCategory(c);
        return cat is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark;
    }

    private static bool TryParseMatcher(string json, string sourcePath, out LyricObjectMatcher matcher, out int version)
    {
        version = 1;
        matcher = null!;
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            return false;

        if (doc.RootElement.TryGetProperty("keywords", out _))
        {
            var schema = JsonSerializer.Deserialize<ObjectsSchemaV2>(json);
            if (schema?.Keywords is { Count: > 0 })
            {
                version = schema.Version;
                matcher = new LyricObjectMatcher(
                    schema.Keywords,
                    schema.Phrases,
                    schema.Exclusions,
                    schema.Negations,
                    sourcePath);
                return true;
            }
            return false;
        }

        // Legacy v1 flat map fallback.
        var flat = JsonSerializer.Deserialize<Dictionary<string, string[]>>(json);
        if (flat is { Count: > 0 })
        {
            version = 1;
            matcher = new LyricObjectMatcher(flat, sourcePath: sourcePath);
            return true;
        }

        return false;
    }

    private sealed class ObjectsSchemaV2
    {
        [JsonPropertyName("version")] public int Version { get; set; } = 2;
        [JsonPropertyName("negations")] public List<string>? Negations { get; set; }
        [JsonPropertyName("exclusions")] public List<string>? Exclusions { get; set; }
        [JsonPropertyName("phrases")] public Dictionary<string, string[]>? Phrases { get; set; }
        [JsonPropertyName("keywords")] public Dictionary<string, string[]>? Keywords { get; set; }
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

using System.Reflection;
using System.Runtime.InteropServices;
using Vortice.DirectWrite;

namespace MDim.Overlay.Rendering;

/// <summary>
/// Loads bundled OFL fonts (Sora, Sacramento, Ramabhadra, Mandali, Kalam, JetBrains Mono)
/// directly from embedded assembly bytes into DirectWrite via IDWriteInMemoryFontFileLoader.
/// Zero reliance on system default fonts and zero temp files written to disk.
/// </summary>
public sealed class BundledFonts : IDisposable
{
    public const string DisplayLatin = "Sora";
    public const string HandwritingLatin = "Sacramento";
    public const string TeluguDisplay = "Ramabhadra";
    public const string TeluguBody = "Mandali";
    public const string Hindi = "Kalam";
    public const string AsciiMono = "JetBrains Mono";

    private readonly IDWriteFactory5 _factory5;
    private readonly IDWriteInMemoryFontFileLoader _loader;
    private readonly IDWriteFontSet _fontSet;
    private readonly IDWriteFontCollection1 _collection;
    private readonly List<GCHandle> _pinnedBuffers = [];
    private bool _disposed;

    public IDWriteFontCollection Collection => _collection;

    public BundledFonts(IDWriteFactory baseFactory)
    {
        _factory5 = baseFactory.QueryInterface<IDWriteFactory5>();
        _loader = _factory5.CreateInMemoryFontFileLoader();
        _factory5.RegisterFontFileLoader(_loader);

        using var builder = _factory5.CreateFontSetBuilder();
        var asm = Assembly.GetExecutingAssembly();

        foreach (string resName in asm.GetManifestResourceNames())
        {
            if (!resName.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
                continue;

            using var stream = asm.GetManifestResourceStream(resName);
            if (stream is null)
                continue;

            byte[] data = new byte[stream.Length];
            stream.ReadExactly(data);

            var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            _pinnedBuffers.Add(handle);

            var fileRef = _loader.CreateInMemoryFontFileReference(
                _factory5,
                handle.AddrOfPinnedObject(),
                (uint)data.Length,
                null);

            builder.AddFontFile(fileRef);
        }

        _fontSet = builder.CreateFontSet();
        _collection = _factory5.CreateFontCollectionFromFontSet(_fontSet);
    }

    public bool HasFamily(string familyName) => _collection.FindFamilyName(familyName, out _);

    public string PickFamilyForText(string text, bool isDisplay = true, bool preferHandwriting = false)
    {
        bool hasTelugu = false;
        bool hasDevanagari = false;

        foreach (char c in text)
        {
            if (c >= '\u0C00' && c <= '\u0C7F')
                hasTelugu = true;
            else if (c >= '\u0900' && c <= '\u097F')
                hasDevanagari = true;
        }

        if (hasTelugu)
            return isDisplay ? TeluguDisplay : TeluguBody;
        if (hasDevanagari)
            return Hindi;
        return preferHandwriting ? HandwritingLatin : DisplayLatin;
    }

    public IDWriteTextFormat CreateFormat(
        string familyName,
        float fontSize,
        FontWeight weight = FontWeight.Normal,
        TextAlignment alignment = TextAlignment.Center,
        ParagraphAlignment paragraphAlignment = ParagraphAlignment.Center,
        WordWrapping wrapping = WordWrapping.Wrap)
    {
        var fmt = _factory5.CreateTextFormat(
            familyName,
            _collection,
            weight,
            FontStyle.Normal,
            FontStretch.Normal,
            fontSize,
            "");

        fmt.TextAlignment = alignment;
        fmt.ParagraphAlignment = paragraphAlignment;
        fmt.WordWrapping = wrapping;
        return fmt;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _collection.Dispose();
        _fontSet.Dispose();
        _factory5.UnregisterFontFileLoader(_loader);
        _loader.Dispose();
        _factory5.Dispose();

        foreach (var h in _pinnedBuffers)
        {
            if (h.IsAllocated)
                h.Free();
        }
        _pinnedBuffers.Clear();
    }
}

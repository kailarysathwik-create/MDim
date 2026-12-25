using MDim.Core.Styles;
using Vortice.Direct2D1;
using Vortice.DirectWrite;

namespace MDim.Overlay.Rendering;

public readonly record struct D2DRenderContext(
    ID2D1DeviceContext Canvas,
    IDWriteFactory DWrite,
    GlyphAtlas? Atlas,
    BundledFonts? Fonts,
    StyleFrameContext Frame);

public interface ID2DLightStyle : ILightStyle
{
    void Render(in D2DRenderContext ctx);
}

public interface ID2DLyricStyle : ILyricStyle
{
    void Render(in D2DRenderContext ctx);
}

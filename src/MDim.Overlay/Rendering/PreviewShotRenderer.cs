using System.Numerics;
using System.Runtime.InteropServices;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Styles.Light;
using MDim.Overlay.Styles.Lyric;
using SharpGen.Runtime;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using static Vortice.Direct2D1.D2D1;
using static Vortice.Direct3D11.D3D11;
using static Vortice.DirectWrite.DWrite;
using AlphaMode = Vortice.DCommon.AlphaMode;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;
using PixelFormat = Vortice.DCommon.PixelFormat;

namespace MDim.Overlay.Rendering;

/// <summary>
/// Renders offscreen 1920x1080 preview PNGs through the exact Direct2D + BundledFonts pipeline
/// so lyric overhaul screenshots can be inspected directly.
/// </summary>
public static class PreviewShotRenderer
{
    public static async Task<IReadOnlyList<(string Path, string SyncReport)>> RenderAllAsync(string outputDir)
    {
        Directory.CreateDirectory(outputDir);

        const int width = 1920;
        const int height = 1080;
        const float dpiScale = 1.5f;
        float logicalW = width / dpiScale;
        float logicalH = height / dpiScale;
        // Simulated taskbar (48px physical = 32 DIPs at 150%) to verify work-area centering.
        float workCenterX = logicalW * 0.5f;
        float workCenterY = (height - 48f) * 0.5f / dpiScale;

        using var d3dRes = CreateDevice(out var d3dContext);
        using var dxgiDevice = d3dRes.QueryInterface<IDXGIDevice>();
        using var d2dFactory = D2D1CreateFactory<ID2D1Factory1>();
        using var d2dDevice = d2dFactory.CreateDevice(dxgiDevice);
        using var d2dContext = d2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        d2dContext.SetDpi(96f * dpiScale, 96f * dpiScale);

        using var dwrite = DWriteCreateFactory<IDWriteFactory>();
        using var fonts = new BundledFonts(dwrite);
        using var atlas = new GlyphAtlas(d2dContext, dwrite, fonts, 18f);

        var texDesc = new Texture2DDescription
        {
            Width = width,
            Height = height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
        };
        using var gpuTex = d3dRes.CreateTexture2D(texDesc);
        using var dxgiSurface = gpuTex.QueryInterface<IDXGISurface>();
        using var targetBmp = d2dContext.CreateBitmapFromDxgiSurface(
            dxgiSurface,
            new BitmapProperties1(
                new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
                96f * dpiScale,
                96f * dpiScale,
                BitmapOptions.Target | BitmapOptions.CannotDraw));

        var stageDesc = texDesc;
        stageDesc.Usage = ResourceUsage.Staging;
        stageDesc.BindFlags = BindFlags.None;
        stageDesc.CPUAccessFlags = CpuAccessFlags.Read;
        using var stagingTex = d3dRes.CreateTexture2D(stageDesc);

        d2dContext.Target = targetBmp;

        // Build test tracks: English slow, English fast, Telugu slow, Telugu fast.
        var enSlowDoc = new LyricDocument(
            LyricsTimeline.WithEstimatedWords([
                new LyricLine(0.0, "The quiet dusk begins to fall", 3.6),
                new LyricLine(4.0, "Soft rain drifts under silver moonlight", 10.2),
                new LyricLine(10.8, "Hold the echo till the morning light", 16.0)
            ]),
            LyricsKind.Words);

        var enFastDoc = new LyricDocument([
            new LyricLine(0.0, "Shadows fade behind the glow", 2.0),
            new LyricLine(2.1, "Run the beat into the night", 3.6, [
                new LyricWord(2.10, "Run ", 2.34),
                new LyricWord(2.34, "the ", 2.52),
                new LyricWord(2.52, "beat ", 2.82),
                new LyricWord(2.82, "into ", 3.08),
                new LyricWord(3.08, "the ", 3.24),
                new LyricWord(3.24, "night", 3.60)
            ]),
            new LyricLine(3.8, "Feel the bass ignite the sky", 5.5)
        ], LyricsKind.Words);

        var teSlowDoc = new LyricDocument([
            new LyricLine(0.0, "వెన్నెల నవ్వుల రాత్రి ఇది", 4.0),
            new LyricLine(4.2, "ప్రేమ వాన కురిసే చందమామ రాత్రి", 9.8, [
                new LyricWord(4.2, "ప్రేమ ", 5.4),
                new LyricWord(5.4, "వాన ", 6.5),
                new LyricWord(6.5, "కురిసే ", 7.8),
                new LyricWord(7.8, "చందమామ ", 9.0),
                new LyricWord(9.0, "రాత్రి", 9.8)
            ]),
            new LyricLine(10.2, "నీ జ్ఞాపకాలే నా పాటలై", 15.0)
        ], LyricsKind.Words);

        var teFastDoc = new LyricDocument([
            new LyricLine(0.0, "వెన్నెల నవ్వుల రాత్రి ఇది", 2.0),
            new LyricLine(2.1, "ప్రేమ వాన కురిసే చందమామ రాత్రి", 4.1, [
                new LyricWord(2.10, "ప్రేమ ", 2.50),
                new LyricWord(2.50, "వాన ", 2.85),
                new LyricWord(2.85, "కురిసే ", 3.25),
                new LyricWord(3.25, "చందమామ ", 3.70),
                new LyricWord(3.70, "రాత్రి", 4.10)
            ]),
            new LyricLine(4.3, "నీ జ్ఞాపకాలే నా పాటలై", 6.2)
        ], LyricsKind.Words);

        var enProto = new LyricDocument([
            new LyricLine(0.0, "city lights are calling", 4.6, [
                new LyricWord(0.00, "city ", 1.00),
                new LyricWord(1.00, "lights ", 2.15),
                new LyricWord(2.15, "are ", 3.00),
                new LyricWord(3.00, "calling", 4.40)
            ])
        ], LyricsKind.Words);

        var teProto = new LyricDocument([
            new LyricLine(0.0, "నీ పాట నా మనసులో", 5.2, [
                new LyricWord(0.00, "నీ ", 0.90),
                new LyricWord(0.90, "పాట ", 2.00),
                new LyricWord(2.00, "నా ", 2.95),
                new LyricWord(2.95, "మనసులో", 4.95)
            ])
        ], LyricsKind.Words);

        var enSong = new LyricDocument([
            new LyricLine(0.0, "write me into the song", 4.4, [
                new LyricWord(0.00, "write ", 0.95),
                new LyricWord(0.95, "me ", 1.60),
                new LyricWord(1.60, "into ", 2.50),
                new LyricWord(2.50, "the ", 3.10),
                new LyricWord(3.10, "song", 4.25)
            ])
        ], LyricsKind.Words);

        var flow = new FlowLightStyle();
        var neon = new NeonHandwritingLyricStyle();
        var big = new BigLineLyricStyle();

        var shots = new (string File, string Label, LyricDocument Doc, double SongTime, ID2DLyricStyle Style, float Bass, RgbColor P0, RgbColor P1, RgbColor P2)[]
        {
            ("01_en_slow_writing.png", "EN Sacramento — Zhang-Suen centre-line mid-stroke + offset glow", enProto, 3.65, neon, 0.55f, new(53,242,255), new(255,47,179), new(123,77,255)),
            ("02_en_fast_mid.png", "EN Sacramento — 'write me into the song' glowing pen tip", enSong, 2.15, neon, 0.80f, new(141,255,106), new(47,139,255), new(53,242,255)),
            ("03_te_slow_clusters.png", "TE Mandali — Zhang-Suen centre-line live handwriting (mid-stroke)", teProto, 3.85, neon, 0.45f, new(255,210,63), new(123,77,255), new(255,47,179)),
            ("04_te_fast_complete.png", "TE Mandali — Zhang-Suen complete 3-layer neon + pulse", teProto, 4.45, neon, 0.72f, new(255,210,63), new(123,77,255), new(255,47,179)),
            ("05_bigline_sora.png", "Big Line (Sora, balanced 2-line, work-area center)", enProto, 2.50, big, 0.65f, new(255,46,91), new(138,66,255), new(0,212,255))
        };

        var results = new List<(string, string)>();
        var telemetry = new SyncTelemetry();

        foreach (var shot in shots)
        {
            // Force clean fresh phrase trace per shot for neon style
            if (shot.Style is NeonHandwritingLyricStyle n)
            {
                // render fresh state by using distinct synthetic line indices or re-instantiating neon
            }
            var styleToUse = shot.Style is NeonHandwritingLyricStyle ? new NeonHandwritingLyricStyle() : shot.Style;
            try
            {
                int lineIdx = LyricsTimeline.LineAt(shot.Doc.Lines, shot.SongTime);
                var cur = lineIdx >= 0 ? shot.Doc.Lines[lineIdx] : null;
                var (wIdx, wProg) = LyricsTimeline.ActiveWordProgress(cur, shot.SongTime);
                if (cur?.Words is { Count: > 0 } wl && wIdx >= 0)
                    telemetry.Record(wl[wIdx].Time, shot.SongTime);

                var frame = new StyleFrameContext(
                    ViewportWidth: logicalW,
                    ViewportHeight: logicalH,
                    DpiScale: dpiScale,
                    ElapsedSeconds: shot.SongTime,
                    DeltaSeconds: 0.016f,
                    Color0: shot.P0,
                    Color1: shot.P1,
                    Color2: shot.P2,
                    Thickness: 28f,
                    Brightness: 0.95f,
                    Speed: 1.0f,
                    BassLevel: shot.Bass,
                    BeatTriggered: false,
                    ShowGlow: true,
                    ShowLyrics: true,
                    IsPlaying: true,
                    CurrentLineText: cur?.Text ?? string.Empty,
                    WordIndex: wIdx,
                    WordProgress: wProg,
                    Lines: shot.Doc.Lines,
                    CurrentLineIndex: lineIdx,
                    CurrentLine: cur,
                    SongPositionSeconds: shot.SongTime,
                    WorkAreaCenterX: workCenterX,
                    WorkAreaCenterY: workCenterY,
                    LyricVerticalPosition: 0f,
                    LyricSizeScale: 1.0f,
                    MotionIntensity: MotionIntensity.Calm,
                    SongTempoFactor: TextMotionHelper.EstimateTempoFactor(cur));

                d2dContext.BeginDraw();
                d2dContext.Clear(new Color4(0.027f, 0.020f, 0.102f, 1f)); // #07051a deep night matching prototype
                var ctx = new D2DRenderContext(d2dContext, dwrite, atlas, fonts, frame);
                flow.Render(in ctx);
                styleToUse.Render(in ctx);

                using var labelFmt = fonts.CreateFormat(BundledFonts.AsciiMono, 13f, FontWeight.Medium, TextAlignment.Leading, ParagraphAlignment.Near, WordWrapping.NoWrap);
                using var labelBrush = d2dContext.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.65f));
                d2dContext.DrawText($"{shot.Label}  |  work-area center ({workCenterX:F0},{workCenterY:F0})",
                    labelFmt, new Rect(52f, 44f, logicalW - 104f, 32f), labelBrush);

                using var tbBrush = d2dContext.CreateSolidColorBrush(new Color4(0.10f, 0.10f, 0.13f, 0.90f));
                d2dContext.FillRectangle(new Rect(0, logicalH - 32f, logicalW, 32f), tbBrush);

                d2dContext.EndDraw();

                d3dContext.CopyResource(stagingTex, gpuTex);
                string fullPath = Path.Combine(outputDir, shot.File);
                await SaveStagingToPngAsync(d3dContext, stagingTex, width, height, fullPath);
                results.Add((fullPath, shot.Label));
            }
            finally
            {
                if (styleToUse is IDisposable disp && !ReferenceEquals(styleToUse, shot.Style))
                    disp.Dispose();
            }
        }
        neon.Dispose();

        d2dContext.Target = null;
        d3dContext.Dispose();
        return results;
    }

    private static ID3D11Device CreateDevice(out ID3D11DeviceContext context)
    {
        var flags = DeviceCreationFlags.BgraSupport;
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1];
        var hr = D3D11CreateDevice(null, DriverType.Hardware, flags, levels, out var device, out _, out context);
        if (hr.Failure || device is null)
            D3D11CreateDevice(null, DriverType.Warp, flags, levels, out device, out _, out context).CheckError();
        return device!;
    }

    private static async Task SaveStagingToPngAsync(ID3D11DeviceContext d3dContext, ID3D11Texture2D staging, int width, int height, string path)
    {
        var mapped = d3dContext.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            byte[] bgra = new byte[width * height * 4];
            int dstRow = width * 4;
            for (int y = 0; y < height; y++)
            {
                nint src = mapped.DataPointer + y * (int)mapped.RowPitch;
                Marshal.Copy(src, bgra, y * dstRow, dstRow);
            }

            await using var file = File.Create(path);
            using var ras = file.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
            encoder.SetPixelData(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                (uint)width,
                (uint)height,
                96,
                96,
                bgra);
            await encoder.FlushAsync();
        }
        finally
        {
            d3dContext.Unmap(staging, 0);
        }
    }
}

# MDim (Musical Dimension) — Architecture & Implementation Plan

> Native Windows 10/11 desktop app combining reactive screen-edge music lighting and word-by-word synced lyrics overlay, with original MDim light/lyric style plugins, single-stroke handwriting (English Hershey + DirectWrite Indic/Unicode outline tracing), and procedural lyric-triggered objects.

---

## 0. Environment Check & Blockers (Read Before Approving)

During workspace inspection we verified:

| Item | Found | Plan Requirement | Action Needed |
| --- | --- | --- | --- |
| **OS** | Windows 11 Pro (`10.0.26300`) | Windows 10/11 (`19041+`) | OK |
| **.NET SDK** | **9.0.306** only (`C:\Program Files\dotnet\sdk`) | **.NET 10** (`net10.0-windows10.0.19041.0`) | **Decision required:** install .NET 10 SDK (via `winget`) or target `net9.0-windows10.0.19041.0` |
| **Git** | `2.55.0.windows.5`, user `sathwik` / `kailarysathwik@gmail.com` | Remote `https://github.com/kailarysathwik-create/MDim.git` | Ready (`git init` + remote after approval) |
| **Brand Assets** | `MDim-logo.png` (1.2 MB), `MDim-banner.png` (1.1 MB) | App logo & optional in-app banner | Ready (will also generate multi-size `MDim.ico` from `MDim-logo.png`) |
| **Reference Repo** | Cloned read-only to `./reference` (`VedSoni-dev/backlit`, MIT) | Study & reimplement natively; exclude from git | Ready (`/reference` will be in `.gitignore`) |

### Verified NuGet Packages (checked live on `api.nuget.org`)

- `Vortice.Direct2D1` **3.9.0** *(includes DirectWrite bindings under `Vortice.DirectWrite` — there is no separate `Vortice.DirectWrite` package)*
- `Vortice.Direct3D11` **3.9.0**
- `Vortice.DirectComposition` **3.9.0**
- `Vortice.DXGI` **3.9.0**
- `NAudio` **3.4.0** / `NAudio.Wasapi` **3.4.0**
- `YamlDotNet` **18.1.2** *(for LRCLIB `lyricsfile` YAML word-sync parsing)*
- `CommunityToolkit.Mvvm` **8.4.2** *(lightweight MVVM for WPF settings UI)*
- `xunit` **2.9.3**, `xunit.runner.visualstudio` **4.0.2**, `Microsoft.NET.Test.Sdk` **18.13.0**

*(Note: package target framework compatibility will be validated during `dotnet restore` in M1 once the SDK target decision is made.)*

---

## 1. Reference Study (`./reference`, MIT)

We studied the MIT-licensed `VedSoni-dev/backlit` files and will reimplement them natively in C# with zero Electron/WebView/JS wrapping, keeping attribution in `THIRD_PARTY_NOTICES.md`. No Verci or Lumn names, code, or assets will be used.

| Reference File | Native Reimplementation | Key Notes / Improvements |
| --- | --- | --- |
| `lib/lrc.ts` | `MDim.Core/Lyrics/` (`LrcParser`, `LyricsfileParser`, `LyricsSelector`, `LyricsTimeline`) | Port `[mm:ss.xx]`, repeated stamps, `[offset:+/-ms]`, instrumental gap markers, `spreadPlain`, `lineAt` binary search, `guessFromFilename`, `normTitle`, `pickHit`, `fromLyricsfile`, `withWords`, `wordsAt`. **Enhancement:** also parse enhanced LRC `<mm:ss.xx>` inline word tags when present instead of discarding them. |
| `lib/palette.ts` | `MDim.Core/Palette/ColorPaletteExtractor.cs` | Port HSL/RGB conversions, `ToLight` (warm white for grays, vibrant lift for hues), deterministic weighted k-means over sampled RGBA pixels, near-duplicate culling, and fallback presets. |
| `components/Stage.tsx` + `app/app/app.css` | `MDim.Overlay/Styles/Light/FlowLightStyle.cs` & `MDim.Overlay/Styles/Lyric/` | Adapt the 3-layer edge glow principle (wide bloom, soft glow, crisp edge) natively using Direct2D Gaussian blur + premultiplied gradient geometry rings, and design **original** MDim styles per Addendums 1 & 2. |
| `public/link/windows.ps1` | `MDim.Core/Media/GsmtcNowPlayingSource.cs` | Use WinRT `GlobalSystemMediaTransportControlsSessionManager` directly in C# (no HTTP server, no PowerShell). Prefer any `Playing` session, fallback to current session; extrapolate position from `LastUpdatedTime` while playing (clamped sensibly); subscribe to `SessionsChanged`, `PlaybackInfoChanged`, `TimelinePropertiesChanged`, `MediaPropertiesChanged`. |
| `test/lrc.test.ts`, `test/palette.test.ts` | `tests/MDim.Core.Tests/` | Port all unit test cases to xUnit and expand with DSP/beat, keyword matching, offset store, cache, and style-contract tests. |

---

## 2. Solution Architecture & Folder Layout

Target: `net10.0-windows10.0.19041.0` (pending SDK decision in Section 0).

```text
MDim/
├── MDim.sln
├── MDim-logo.png                     # Main brand logo (source for WPF + generated .ico)
├── MDim-banner.png                   # In-app settings header banner
├── PLAN.md
├── THIRD_PARTY_NOTICES.md            # MIT notice for backlit-adapted algorithms & Hershey font attribution
├── .gitignore                        # Ignores bin, obj, .vs, *.user, publish, cache, secrets, /reference
├── reference/                        # Read-only clone of VedSoni-dev/backlit (gitignored)
├── src/
│   ├── MDim.Core/                    # Zero UI, zero WPF/Vortice — unit-testable core library
│   │   ├── Media/
│   │   │   ├── NowPlayingSnapshot.cs
│   │   │   ├── INowPlayingSource.cs
│   │   │   └── GsmtcNowPlayingSource.cs
│   │   ├── Audio/
│   │   │   ├── AudioFrame.cs         # Bass energy (0..1), beat flag, spectrum bands
│   │   │   ├── IAudioAnalyzer.cs
│   │   │   ├── FftProcessor.cs       # Radix-2 Cooley-Tukey FFT + Hann window (pure math, no extra dep)
│   │   │   ├── BeatDetector.cs       # Adaptive bass energy/flux onset detector + cooldown
│   │   │   └── WasapiLoopbackAnalyzer.cs  # NAudio WASAPI loopback; in-memory only, never records/saves
│   │   ├── Lyrics/
│   │   │   ├── LyricModels.cs        # LyricWord, LyricLine, LyricDocument, LyricHit
│   │   │   ├── LrcParser.cs
│   │   │   ├── LyricsfileParser.cs   # YamlDotNet parser for LRCLIB word-sync YAML
│   │   │   ├── LyricsTimeline.cs     # lineAt, wordsAt, wordProgress (0..1), withWords, spreadPlain
│   │   │   ├── LyricsSelector.cs     # normTitle, hitKind, pickHit, guessFromFilename, clock
│   │   │   ├── LrclibClient.cs       # /api/v2/search + /api/get/{id}, User-Agent, 429 Retry-After
│   │   │   └── LyricsDiskCache.cs    # %LocalAppData%\MDim\lyrics-cache\ JSON cache
│   │   ├── Palette/
│   │   │   ├── RgbColor.cs
│   │   │   ├── ColorPaletteExtractor.cs
│   │   │   └── PalettePresets.cs
│   │   ├── Objects/
│   │   │   ├── LyricObjectCategory.cs # rain, heart, moon, star, fire, night, bird, flower
│   │   │   ├── ObjectKeywordMap.cs   # Deserializes editable objects.json
│   │   │   ├── LyricObjectMatcher.cs # Runs ONCE when lyrics load; attaches pre-indexed cues to lines
│   │   │   └── objects.default.json  # English, Telugu, Hindi + romanized keywords
│   │   ├── Styles/
│   │   │   ├── StyleFrameContext.cs  # Immutable per-frame DTO (line, wordProgress, 3 colors, bass, beat, dt, ...)
│   │   │   ├── ILightStyle.cs        # Plugin interface for screen-edge light styles
│   │   │   ├── ILyricStyle.cs        # Plugin interface for lyric rendering styles
│   │   │   └── StyleRegistry.cs      # Discovers/registers styles; renderer never hardcodes style names
│   │   ├── Config/
│   │   │   ├── AppSettings.cs
│   │   │   ├── SettingsStore.cs      # %LocalAppData%\MDim\settings.json
│   │   │   └── SongOffsetStore.cs    # %LocalAppData%\MDim\offsets.json (per-song timing offset)
│   │   └── Preview/
│   │       └── DemoTrackProvider.cs  # Built-in original demo track + made-up lyrics (EN/TE/HI + keywords)
│   ├── MDim.Overlay/                 # Win32 + DirectComposition + D3D11 + D2D1/DirectWrite (Vortice)
│   │   ├── Windowing/
│   │   │   ├── OverlayWindow.cs      # WS_POPUP, WS_EX_TOPMOST|TOOLWINDOW|TRANSPARENT|NOACTIVATE|NOREDIRECTIONBITMAP
│   │   │   ├── MonitorHelper.cs      # EnumDisplayMonitors, DPI scaling, negative coords, hot-plug
│   │   │   └── NativeMethods.cs      # Minimal P/Invoke declarations
│   │   ├── Rendering/
│   │   │   ├── DirectCompHost.cs     # D3D11 device, DXGI composition swap chain, DirectComposition visual
│   │   │   ├── OverlayRenderer.cs    # Frame loop, pause-sleep (0 CPU when idle), style dispatch, perf stats
│   │   │   ├── GlyphAtlas.cs         # Pre-rendered monospace ID2D1Bitmap1 atlas (ASCII styles & ASCII Edge)
│   │   │   └── Handwriting/
│   │   │       ├── HersheyScriptFont.cs    # Embedded public-domain single-stroke Hershey script vectors
│   │   │       ├── ScriptDetector.cs       # ASCII/Latin vs Indic/Unicode (Telugu, Hindi, etc.) run detection
│   │   │       └── OutlineTracer.cs        # IDWriteTextLayout -> custom IDWriteTextRenderer -> GetGlyphRunOutline
│   │   ├── Styles/
│   │   │   ├── Light/
│   │   │   │   ├── FlowLightStyle.cs       # Build first
│   │   │   │   ├── AsciiEdgeLightStyle.cs  # Build first (uses GlyphAtlas)
│   │   │   │   ├── PulseLightStyle.cs
│   │   │   │   ├── RippleLightStyle.cs
│   │   │   │   └── StillLightStyle.cs
│   │   │   └── Lyric/
│   │   │       ├── BigLineLyricStyle.cs          # Build first
│   │   │       ├── AsciiRainLyricStyle.cs        # Uses GlyphAtlas
│   │   │       ├── AsciiTypeLyricStyle.cs        # Uses GlyphAtlas
│   │   │       ├── BubblesLyricStyle.cs
│   │   │       ├── NeonHandwritingLyricStyle.cs  # Hershey EN + DirectWrite outline TE/HI/Unicode
│   │   │       └── DropLyricStyle.cs
│   │   └── Objects/
│   │       └── LyricObjectsRenderer.cs # Procedural neon-line / ASCII renderer, max 2 types, safe zones, beat particles
│   ├── MDim.App/                     # WPF settings window, tray icon, global hotkeys, orchestration
│   │   ├── app.manifest              # Per-Monitor V2 DPI awareness
│   │   ├── Assets/
│   │   │   └── MDim.ico              # Multi-size icon generated from root MDim-logo.png
│   │   ├── Tray/
│   │   │   └── TrayIconService.cs    # Direct Shell_NotifyIconW + dark/native context menu (no WinForms bloat)
│   │   ├── Hotkeys/
│   │   │   └── GlobalHotkeyService.cs # RegisterHotKey (offset -100ms/+100ms, reset, toggle glow/lyrics)
│   │   ├── Startup/
│   │   │   └── StartupRegistration.cs # HKCU\Software\Microsoft\Windows\CurrentVersion\Run
│   │   ├── ViewModels/
│   │   │   └── SettingsViewModel.cs
│   │   └── Views/
│   │       ├── SettingsWindow.xaml   # Uses MDim-banner.png header + MDim-logo.png icon, dark crimson-glass theme
│   │       └── SettingsWindow.xaml.cs
│   └── MDim.Probe/                   # Tiny M1 console harness referencing MDim.Core (excluded from App publish)
└── tests/
    └── MDim.Core.Tests/              # xUnit tests
        ├── LrcParserTests.cs         # Ported from backlit/test/lrc.test.ts
        ├── LyricsfileParserTests.cs  # Word-sync YAML + gap markers + fallback
        ├── PaletteExtractorTests.cs  # Ported from backlit/test/palette.test.ts
        ├── AudioDspTests.cs          # FFT frequency bin detection + beat onset tests
        ├── LyricObjectMatcherTests.cs # EN/TE/HI/romanized matching & limits
        ├── StyleRegistryTests.cs     # Verifies zero-edit plugin registration contract
        └── ConfigStoreTests.cs       # Settings & per-song offset persistence tests
```

---

## 3. Core Architecture & Rendering Design

### 3.1 Transparent Click-Through Overlay Pipeline
- Win32 `WS_POPUP` window sized to target monitor bounds (physical pixels, supporting negative origin coordinates).
- Extended styles: `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP`.
- `DXGI` composition swap chain (`Format.B8G8R8A8_UNorm`, `AlphaMode.Premultiplied`, `SwapEffect.FlipSequential`, `BufferCount = 2`).
- Bound via `IDCompositionDevice` → `IDCompositionTarget` (`topmost: true`) → `IDCompositionVisual`.
- Rendered via `ID2D1DeviceContext` targeting the swap chain back buffer `ID2D1Bitmap1`.
- **Paused / Idle behavior:** On pause or when glow + lyrics are toggled off, render a single fully transparent frame `(0,0,0,0)`, commit, and block the render thread on a wait event (`ManualResetEventSlim`). **Near-zero CPU and 0 GPU draw calls while paused.**

### 3.2 Plugin Architecture (`ILightStyle` & `ILyricStyle`)
- Both interfaces live in `MDim.Core/Styles/` with an abstract renderer surface contract (`IOverlayCanvas` in Core or concrete `D2DRenderSurface` passed via `IRenderContext` in Overlay) so **Core has zero Vortice/UI dependencies** while **Overlay's `OverlayRenderer` never switches on style IDs**.
- `StyleRegistry` collects all registered `ILightStyle` and `ILyricStyle` implementations by metadata (`Id`, `DisplayName`, `Description`, `Category`, `PreferredObjectMode`). Adding a new style is strictly creating one class and registering it in the style assembly list.
- Each frame supplies:
  - Active `LyricLine` (plus previous/next lines for scrolling/fading styles)
  - Active word index and `wordProgress` (`0..1`) within the current word
  - 3-color normalized palette (`RgbColor[3]`)
  - `bassLevel` (`0..1`), `beatTriggered` (`bool`), `energyBands`
  - `deltaTime`, `elapsedTime`, viewport dimensions, DPI scale, user parameters (thickness, brightness, speed, glow/lyric opacity, object intensity)

### 3.3 High-Performance Rendering Strategy
- **Glyph Atlas (`GlyphAtlas`):** At startup / DPI change, pre-render ASCII ramp (` . : - = + * # % @ `) and printable ASCII (`0x20..0x7E`) into an `ID2D1Bitmap1` texture atlas using a crisp monospace font (e.g., `Cascadia Mono` / `Consolas` fallback). `ASCII Edge`, `ASCII Rain`, and `ASCII Type` draw via `DrawBitmap` source-rect blits with palette-tinted brushes/effects — **never** creating `IDWriteTextLayout` per character per frame.
- **Glow Pipeline:** Build edge glow using Direct2D geometry/gradient rings composited through a downscaled offscreen target + `GaussianBlur` effect rather than full-resolution heavy multi-pass blurs at 1080p/4K. This keeps 60 fps well under the **< 5% CPU** budget.
- **Keyword Matching:** Run `LyricObjectMatcher` **once when lyrics load**, producing `IReadOnlyList<ObjectCue>` attached per word index. Zero string scanning or regex per frame.
- **CPU Budget Measurement (M6):** Run an automated 1080p 60 fps benchmark sampling `Process.TotalProcessorTime` over 30 seconds across active styles (Flow, ASCII Edge, Big Line, ASCII Rain, Neon Handwriting, Lyric Objects) and while paused.

### 3.4 Neon Handwriting (Addendum 2)
- **Script routing (`ScriptDetector`):** Split line/word cleanly into grapheme clusters / script runs:
  - **English / basic Latin:** Render along embedded public-domain **Hershey Script** single-stroke vector paths (`HersheyScriptFont.cs`), keeping exact MIT/public-domain attribution in `THIRD_PARTY_NOTICES.md`. Stroke length is parameterized `0..1` so the pen finishes drawing **at the exact end of the word timing**.
  - **Telugu, Hindi, and other scripts:** Use DirectWrite (`IDWriteTextLayout`) with full OpenType/Uniscribe shaping so conjuncts, matras, and combining marks are **never split**. Extract vector geometry via a custom `IDWriteTextRenderer` calling `fontFace.GetGlyphRunOutline(...)` into an `ID2D1PathGeometry`, cache the flattened polyline lengths per line when the line becomes active, trace outlines progressively over `wordProgress`, and blend in the glowing fill.
- **Neon tube look:** Three stacked passes — wide palette bloom, colored mid-glow, crisp bright white core — plus a subtle damped ignition flicker during the first ~120 ms of word onset.

### 3.5 Lyric Objects (Addendum 2)
- Bundled `objects.default.json` copied to `%LocalAppData%\MDim\objects.json` if missing (user-editable, reloadable from settings).
- Contains English, Telugu script, Hindi/Devanagari script, and romanized variants (e.g., `rain`, `vaana`, `వర్షం`, `baarish`, `heart`/`love`, `prema`, `ప్రేమ`, `pyaar`, `moon`, `chandamama`, `చందమామ`, `chaand`, `star`, `fire`, `night`, `bird`, `flower`, etc.).
- Procedural neon-line **or** ASCII sprite rendering matched to the active style's `PreferredObjectMode`.
- Hard caps: max **2 concurrent object types**, bounded lifetime (~2.5–4.5 s), placed strictly in peripheral safe zones (left/right flanks and upper corners, avoiding the lyric bounding box).
- No keyword match on active line → subtle beat-reactive ambient particles in the 3-color album palette.
- Intensity slider (`0..100%`) and master on/off switch.

---

## 4. Branding & Visual Identity
- Main icon: `MDim-logo.png` (glass glowing crimson eighth note on deep obsidian) converted into multi-resolution `MDim.ico` for the `.exe`, WPF window icon, and tray icon.
- Settings header: `MDim-banner.png` integrated cleanly in the WPF Settings window.
- Settings UI palette inspired by the logo: dark obsidian surface (`#0D0A0C`), subtle crimson glass borders/accents (`#E11D48` / `#FF2E5B`), clean typography, live preview toggle.

---

## 5. Milestones & Commit Plan

We will stop after each milestone, give clear manual verification instructions, and wait for your OK. Every single logical change gets its own plain, concise commit pushed immediately to `https://github.com/kailarysathwik-create/MDim.git` (per Addendum 3).

1. **Bootstrap & M1 — Now Playing Console Readout**
   - `git init`, `.gitignore`, remote setup, `THIRD_PARTY_NOTICES.md`, solution scaffold.
   - `MDim.Core`: GSMTC `GsmtcNowPlayingSource`, `NowPlayingSnapshot`, position extrapolation from `LastUpdatedTime`, thumbnail byte extraction.
   - `MDim.Probe`: live updating console readout of title, artist, album, state, duration, extrapolated position, and thumbnail size.
   - Unit tests for position extrapolation & session selection logic.
2. **M2 — Click-Through Transparent Overlay + Static Edge Glow**
   - `MDim.Overlay`: Win32 window, `DirectComposition` + D3D11 + D2D1/DirectWrite host, `MonitorHelper` (multi-monitor + DPI).
   - Plugin interfaces (`ILightStyle`, `ILyricStyle`, `StyleRegistry`).
   - Static edge glow rendered click-through, always-on-top, hidden from taskbar & Alt+Tab.
3. **M3 — Album Colors + Audio-Reactive Motion**
   - `MDim.Core`: port `palette.ts` (+ xUnit tests), `FftProcessor`, `BeatDetector`, `WasapiLoopbackAnalyzer` (NAudio).
   - `MDim.Overlay`: `GlyphAtlas`, `FlowLightStyle`, `AsciiEdgeLightStyle` (first two light styles).
   - Pause = draw nothing / sleep render thread.
4. **M4 — Synced Line & Word-by-Word Lyrics + Remaining Styles & Objects**
   - `MDim.Core`: port `lrc.ts` (+ xUnit tests), `LyricsfileParser` (YamlDotNet), `LrclibClient` + `LyricsDiskCache`, `DemoTrackProvider`.
   - Build **`BigLineLyricStyle`** first (line-synced, then word-by-word fill).
   - Then **one style per commit**:
     - Light styles: `Pulse`, `Ripple`, `Still`
     - Lyric styles: `AsciiRain`, `AsciiType`, `Bubbles`, `Drop`, **`NeonHandwriting`** (Hershey EN + DirectWrite outline TE/HI)
   - **Lyric Objects**: `objects.default.json`, `LyricObjectMatcher` (once on load), `LyricObjectsRenderer` (procedural neon/ASCII + beat particles).
5. **M5 — Tray, Settings UI, Persistence, Global Hotkeys, Preview Mode**
   - `MDim.App`: `MDim.ico` from `MDim-logo.png`, `SettingsWindow` with `MDim-banner.png`, `TrayIconService` (`Shell_NotifyIconW`), `SettingsStore`, `SongOffsetStore`, `GlobalHotkeyService`, `StartupRegistration`, Preview mode using `DemoTrackProvider`.
   - Live monitor switching, DPI change handling (`WM_DPICHANGED`, `WM_DISPLAYCHANGE`).
6. **M6 — Polish, Performance Measurement, Single-File Self-Contained `.exe`**
   - 1080p 60 fps CPU/memory benchmark across styles + paused idle check (target < 5% CPU active, ~0% paused).
   - Optimize any measured hotspots.
   - `dotnet publish` single-file self-contained `win-x64` `.exe` verification (clean run without dev tools).

---

## 6. Key Risks & Mitigations

| Risk | Impact | Mitigation |
| --- | --- | --- |
| **.NET 10 SDK not installed** | Cannot compile `net10.0-windows10.0.19041.0` yet | Confirm whether to install .NET 10 SDK via `winget` or target `net9.0-windows10.0.19041.0`. |
| **Vortice 3.9.0 / NAudio 3.4.0 API shifts** | Compile errors if assuming v2/older APIs | Verify exact package TFMs and method signatures on restore before coding; keep thin wrappers. |
| **Indic glyph shaping & outline tracing** | Broken Telugu/Hindi conjuncts or slow per-frame outline extraction | Never split grapheme clusters; shape with `IDWriteTextLayout` once per line change, extract & cache `ID2D1PathGeometry` polylines asynchronously/on line activation. |
| **Gaussian blur GPU/CPU cost at 1080p/4K** | Exceeding 5% CPU target | Render blur pass on a 1/4–1/2 resolution offscreen bitmap, reuse brushes/bitmaps/atlases, and zero allocations inside the render loop. |
| **Win32 + DirectComposition click-through quirks** | Window steals focus, appears in Alt+Tab, or flickers on resize/DPI change | Use `WS_EX_NOREDIRECTIONBITMAP | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`; resize swap chain cleanly on `WM_DPICHANGED` / `WM_DISPLAYCHANGE`; test with fullscreen apps and multi-monitor negative coordinates. |
| **GSMTC position jitter or stale `LastUpdatedTime`** | Lyrics drift or jump after pause/seek | Only extrapolate when `PlaybackStatus == Playing` and clamp delta (e.g., `0..30s` sanity guard as in `backlit`); snap smoothly on seek/pause transitions; apply per-song offset cleanly. |
| **LRCLIB rate limiting (429) or missing word sync** | Failed lookups or choppy lyrics | Identify with proper `User-Agent`, honor `Retry-After`, cache responses on disk, degrade gracefully: `lyricsfile` word sync → enhanced LRC `<mm:ss>` → line LRC with estimated `withWords` → `spreadPlain`. |
| **Single-file self-contained publish with WPF + native DLLs** | Large exe or missing native resource | Avoid dragging WinForms (`Shell_NotifyIconW` directly); embed Hershey font + `objects.default.json` + brand assets cleanly; smoke-test the published `.exe` outside the repo directory. |

# MDim (Musical Dimension) — Website Storyboard & Design Tokens (`web/PLAN.md`)

> Award-grade, original, story-driven website for **MDim** — a native Windows 10/11 desktop app for screen-edge music lighting, live handwritten neon lyrics, ASCII rain, cel-shaded lyric objects, and Night Mode.
>
> **Location:** `S:\MDim\web\` (kept isolated from the existing C# app's root `PLAN.md` and current `site/` deployment until approved).
> **Gate:** Review and approve this storyboard + design tokens first. Next step will be **Intro + Hero + live recording**, waiting for your OK before building Dimensions 02–06.

---

## 1. Creative Concept — *Scroll = Travelling Through Dimensions*

Instead of stacked marketing sections or template cards, the entire site behaves like **one continuous camera pushing forward through dark musical space**. Every scroll notch scrubs the camera deeper along the Z-axis, morphing each dimension seamlessly into the next:

- **Near-black atmospheric void** (`#05050A`) with generous empty space so light and typography carry all the emotion.
- **Persistent live screen-edge lighting** frames the viewport at all times — reacting to scroll depth AND (once activated) real **Web Audio FFT bass + beat onset**.
- **Handwritten neon ↔ crisp cel-shaded contrast** mirrors MDim itself: luminous soft cyan/magenta edges against sharp, flat-toned comic/cel forms.

---

## 2. Technical Stack & Loading Strategy

| Layer | Choice | Purpose & Budget |
| --- | --- | --- |
| Build & Language | **Vite 6 + TypeScript (strict)** | Fast dev server, tiny tree-shaken bundle, native Vercel deploy |
| Scroll Physics | **Lenis** | Smooth damped scroll inertia (`lerp: 0.085`), synced to GSAP ticker |
| Timeline & Scrubbing | **GSAP 3 + ScrollTrigger** | One master pinned continuous timeline across Dimensions 01–06 |
| 2D Effects | **Native Canvas2D + SVG** | Musical bars loader, SVG stroke-drawn handwriting, ASCII rain grid, cursor light trail |
| 3D & Lens Shader | **Three.js + custom GLSL** *(lazy `import()`)* | Loaded only near Dimension 04 for Z-depth lyric objects + real fisheye barrel/CA/vignette shader |
| Audio Reactivity | **Web Audio API (procedural synth)** | Original royalty-free loop synthesized in-browser; zero audio files, zero autoplay |
| Hosting | **Vercel** | Static Vite build (`dist/`) + optional existing GitHub repo link |

**Performance targets:**
- Initial JS (Intro + Hero, before 3D lazy chunk): **< 95 KB gzipped**
- Target **60 fps** steady on desktop (`1920×1080`), **no frame > 25 ms**
- **Mobile (`< 768px`)**: skips heavy WebGL fisheye post-pass & cursor trail; uses lightweight CSS/Canvas2D curved depth + reduced particle count
- **`prefers-reduced-motion: reduce`**: skips intro, disables Lenis smoothing & camera zoom scrubs, displays legible static chapters with gentle fades

---

## 3. Complete Storyboard

### Intro Sequence *(≤ 2.35 s, skippable, once per session via `sessionStorage`)*

| Time | Visual | Tied To |
| --- | --- | --- |
| `0.00 – 0.90 s` | Pitch-black screen (`#05050A`). Nine slim vertical **musical bars** rise and fall in a rhythmic wave at dead center (cyan → magenta gradient). Small muted **"Skip intro"** button bottom-right (also skipped by `Esc` / `Space` / click). | Real `document.fonts.ready`, `MDim-logo.png` decode, and hero SVG path prep — bars lock into convergence once real readiness reaches 100%. |
| `0.90 – 1.60 s` | The 9 bars accelerate inward, **merging cleanly into the MDim logo mark**, which ignites with a tight cyan→magenta neon ignition pulse and subtle chromatic flash. | Single timeline tween (zero jank). |
| `1.60 – 2.35 s` | A crisp **glow ring expands outward** from the logo straight to the four viewport edges, transforming into the live screen-edge lighting while revealing the Hero underneath. | Hands off directly to Dimension 01 — no hard cut. |

---

### Continuous Scroll Journey *(6 Dimensions, ~680vh master scroll track)*

| # | Dimension | Scroll Span | Camera & Visuals | Continuous Transition Out |
| --- | --- | --- | --- | --- |
| **01** | **Hero** | `0.00 – 0.16` | Vast near-black space. Huge **Sacramento** handwritten neon line writes itself stroke-by-stroke with a luminous glowing pen tip: *"every beat leaves a light in the dark"*. Small **Sora** eyebrow (`MDim · Musical Dimension`), flowing **cyan → magenta edge glow**, floating **"Play the demo"** button, minimal colour-picker trigger, subtle `SCROLL` line. | Camera pushes forward (`scale: 1 → 2.4`), neon line sweeps past edges and opens dark depth ahead. |
| **02** | **Lyrics** | `0.16 – 0.34` | Words arrive **1–3 at a time** at exact scroll beats (original sample lines only, zero copyrighted lyrics). Each word pops forward with a soft spring, dims to a faint ghost behind, while the edge glow breathes to the rhythm. | Active line fractures vertically downward into falling monospace glyph streaks. |
| **03** | **ASCII Rain → Cel** | `0.34 – 0.54` | Dim, unshaded **ASCII rain** (`0 1 # @ $ % * + = : -`) fills the dark viewport at 60 fps. As scroll advances, characters rush inward and **snap with quick squash-and-stretch** into a chunky, solid **3-tone cel-shaded word** (highlight / base / shade, thick `#0B0812` ink outline, thin `#F6F0FF` light rim, solid down-right offset shadow — zero blur/gradients). Scrolling past shatters the word back into falling rain. | Rain clears radially into a dark circular vortex as the lazy-loaded Three.js lens activates. |
| **04** | **Objects + Fisheye** | `0.54 – 0.74` | **Lazy-loaded Three.js + GLSL fisheye shader** (barrel distortion, radial chromatic aberration ≤ 3 px, edge-only blur, soft vignette). Original cel-shaded vector objects (*heart, broken heart, rain, sun, moon, star, fire, car, road, city, clock, phone, rose, butterfly, crown*) spawn small near the center and **fly outward past the curved lens**, rotating subtly and bouncing on Web Audio beats. | Lens aperture narrows smoothly, dimming light down to a quiet midnight circle. |
| **05** | **Night Mode** | `0.74 – 0.88` | Full screen settles into OLED-safe pitch black. Only a **dim, slowly drifting clock** (`23:42` live local time) and **one soft glowing original line** remain, with a whisper-quiet note: *"In-app: keeps display awake · hold Esc 2s to lock Windows."* Edge glow drops to a calming ember. | Clock drifts upward and dissolves into the rising MDim emblem. |
| **06** | **Finish** | `0.88 – 1.00` | Camera pulls gently back to reveal generous calm space: **ignited MDim logo**, crisp **Sora** headline, **Download button showing `"Coming soon"`** *(no fake counts, no fake reviews)*, direct **GitHub repository link** (`kailarysathwik-create/MDim`), concise About-the-Dev note (`sathwik`), and MIT license footer. | Resting end-frame (edge glow continues softly if demo audio is playing). |

---

## 4. Original Sample Lines *(100% original — zero copyrighted lyrics)*

- **Hero (Sacramento neon handwriting):** `every beat leaves a light in the dark`
- **Dimension 02 (1–3 words per scroll beat):**
  - `hold the` / `quiet room`
  - `let the` / `edges breathe`
  - `color follows` / `every low note`
  - `words arrive` / `right on time`
- **Dimension 03 (Cel-shaded ASCII Rain snap words):** `DIMENSION` → `PULSE` → `STATIC`
- **Dimension 05 (Night Mode single glowing line):** `sleep while the light keeps watch`

---

## 5. Interactive Systems

1. **"Play the demo" — Original Procedural Web Audio Loop**
   - Strictly **user-initiated** (never autoplays!).
   - Synthesizes a warm, chill ~104 BPM original electronic loop purely via Web Audio oscillators, filtered noise, and envelopes: soft sub kick, lush minor-9th pad chord cycle, delicate plucked arpeggio, crisp shaker/hat.
   - Connects an `AnalyserNode` (`fftSize = 256`) computing smoothed `bassEnergy (0..1)` and `beatTriggered` edge onset every frame.
   - Live reactivity: edge glow thickness & brightness, hero pen-tip flare, lyric spring pop, cel squash pulse, fisheye distortion spring bump, and object beat bounce.
   - Floating pill toggles Play/Pause + subtle volume bar; cleanly suspends `AudioContext` on pause.

2. **Soft Cursor Light Trail**
   - Ultra-light pooled Canvas2D spline ribbon (`max 22 nodes`), fading smoothly with active theme colour blend (primary → secondary), zero DOM churn.
   - Automatically disabled on touch/mobile pointers and under `prefers-reduced-motion`.

3. **Live Site-Wide Colour Picker**
   - Compact floating icon button (top-right) expands a minimal glass popover:
     - 4 curated dual-light presets:
       - **Neon Night** *(default)*: `#00E5FF` + `#FF2BD6`
       - **Solar Dusk**: `#FFB800` + `#FF3B5C`
       - **Acid Signal**: `#7CFF6B` + `#00D4FF`
       - **Velvet Mist**: `#B983FF` + `#FF6EC7`
     - Two native colour inputs (**Primary Light** / **Secondary Light**) that live-update CSS custom properties, SVG neon strokes, ASCII rain tint, **auto-computed 3-tone cel palette** (highlight / base / shade), cursor trail, and GLSL shader uniforms!

---

## 6. Design Tokens

### Colour Tokens

| Token | Value | Usage |
| --- | --- | --- |
| `--bg-void` | `#05050A` | Primary near-black canvas & intro screen |
| `--bg-elevated` | `#0E0D18` | Minimal floating pills / popover surface |
| `--ink-cel` | `#0B0812` | Thick hard ink outline & solid offset 3D shadow |
| `--rim-light` | `#F6F0FF` | Thin outer rim on cel-shaded word & objects |
| `--text-primary` | `#F5F3FF` | Headlines & body (contrast **> 17:1** on `#05050A`) |
| `--text-muted` | `#A3A0B8` | Captions, eyebrows, metadata (contrast **> 7.5:1** on `#05050A`) |
| `--light-a` | `#00E5FF` | Primary cyan edge/neon/highlight *(picker-editable)* |
| `--light-b` | `#FF2BD6` | Secondary magenta edge/accent/shade *(picker-editable)* |
| `--border-hair` | `rgba(255, 255, 255, 0.14)` | Subtle glass pill hairline |

*Derived Cel Palette (auto-updated when colour picker changes):*
- `--cel-hi`: `mix(--light-a, #FFFFFF, 68%)`
- `--cel-base`: `--light-a`
- `--cel-shade`: `darken(mix(--light-a, --light-b, 50%), 32%)`

### Typography Tokens

| Token | Font & Source | Weight / Size | Usage |
| --- | --- | --- | --- |
| `--font-display` | **Sora** (Google Fonts / bundled woff2) | `700–800`, `clamp(2.5rem, 6.5vw, 5.75rem)`, tracking `-0.035em` | Headlines, Dimension titles, CTA |
| `--font-body` | **Sora** | `400–500`, `clamp(0.95rem, 1.35vw, 1.125rem)`, line-height `1.62` | Sparse poetic captions & Finish copy |
| `--font-script` | **Sacramento** | `400`, `clamp(2.6rem, 6.8vw, 6.2rem)` | Hero neon handwritten line |
| `--font-mono` | **JetBrains Mono** | `500–700`, `0.8rem – 1.1rem` | ASCII rain, Night Mode clock, skip/hud micro labels |

### Spacing, Radii & Motion

| Token | Value |
| --- | --- |
| `--edge-inset` | `clamp(16px, 3vw, 44px)` |
| `--radius-pill` | `999px` |
| `--radius-panel` | `20px` |
| `--ease-expo` | `cubic-bezier(0.16, 1, 0.3, 1)` (smooth camera / reveals) |
| `--ease-snap` | `cubic-bezier(0.22, 1.5, 0.36, 1)` (cel squash-and-stretch pop) |
| `--intro-duration` | `2.35s` (hard cap `< 2.5s`) |
| `--z-edge-glow` | `10` (persistent frame, pointer-events: none) |
| `--z-stage` | `20` (active dimension canvas/SVG/3D) |
| `--z-cursor` | `30` (light trail canvas, pointer-events: none) |
| `--z-hud` | `50` (top minimal controls, demo button, colour picker) |
| `--z-intro` | `90` (black loader overlay, unmounts after reveal) |

### Responsive Breakpoints

- **Desktop (`≥ 1024px`):** Full Three.js + GLSL fisheye shader, dense ASCII rain grid, cursor ribbon trail, full edge-glow spread.
- **Tablet (`768px – 1023px`):** Medium ASCII density, capped DPR `1.5`, cursor trail off on coarse pointers.
- **Mobile (`< 768px`):** Lightweight Canvas2D/CSS curved lens depth (skips WebGL shader pass to preserve battery & 60 fps), compact HUD controls, touch-friendly targets (`≥ 44px`), single-column Finish layout.

---

## 7. Planned Folder Layout (`S:\MDim\web\`)

```text
web/
  PLAN.md                    # This storyboard & design token spec
  package.json               # vite, typescript, gsap, lenis, three (+ @types/three)
  tsconfig.json
  vite.config.ts             # Manual chunking so Three.js loads lazily
  vercel.json                # Static output + security headers
  index.html
  public/
    MDim-logo.png            # Reused brand logo
  src/
    main.ts                  # Bootstraps theme, intro gate, Lenis, ScrollTrigger
    styles/
      tokens.css             # All CSS custom properties & font declarations
      base.css               # Reset, layout, HUD, reduced-motion overrides
    core/
      theme.ts               # Live colour picker + derived 3-tone cel math
      audio.ts               # Procedural royalty-free Web Audio loop + FFT analyser
      cursorTrail.ts         # Pooled Canvas2D soft light ribbon
      edgeGlow.ts            # Persistent reactive screen-edge glow canvas
    sections/
      intro.ts               # 9-bar loader -> logo merge -> expanding ring reveal
      hero.ts                # Sacramento SVG path self-writing neon line + pen tip
      lyrics.ts              # (Phase 2) Scroll-scrubbed 1–3 word original lines
      asciiCel.ts            # (Phase 2) Canvas2D ASCII rain -> 3-tone cel squash word
      fisheyeObjects.ts      # (Phase 2) Lazy Three.js + GLSL fisheye object tunnel
      nightMode.ts           # (Phase 2) Dim drifting clock + single glowing line
      finish.ts              # (Phase 2) Logo, "Coming soon" download, GitHub link
```

---

## 8. Key Risks & Mitigations

| Risk | Mitigation |
| --- | --- |
| **Handwriting SVG path alignment** | Measure Sacramento glyph outlines carefully into single clean center-line/stroke paths for `"every beat leaves a light in the dark"` with `getTotalLength()` + glowing pen tip synced to `stroke-dashoffset`. Test crispness at `1440×900`, `1920×1080`, and `390×844`. |
| **Three.js bloating initial load** | Strict dynamic `import('./sections/fisheyeObjects')` triggered only when scroll approaches Dimension 04 (or idle pre-warm after Hero settles). |
| **Mobile GPU jank** | Detect `prefers-reduced-motion`, coarse pointer, and `< 768px` width; cap canvas DPR at `Math.min(devicePixelRatio, 2)` (`1.5` on mobile). |
| **Audio autoplay blocked** | Zero autoplay; `AudioContext` is created/resumed strictly inside the click handler of **"Play the demo"**. |
| **Fake stats / copyright issues** | Original sample lines only; Download button displays **"Coming soon"** with zero invented download numbers or reviews (configurable flag later when ready). |

---

## 9. Next Step (Waiting for Your Approval)

Once you approve this storyboard and design tokens:
1. I will build **Phase 1 only**: Vite + TypeScript + GSAP + Lenis setup, colour tokens, persistent cyan/magenta **edge glow**, **cursor light trail**, **colour picker**, **"Play the demo"** procedural audio loop, the **< 2.5 s skippable Intro**, and **Dimension 01 — Hero** (self-writing Sacramento neon line).
2. I will **record/capture screenshots & a preview** of the live Intro → Hero transition for you to inspect.
3. After your **OK**, I will build Dimensions 02–06 (Lyrics, ASCII Rain → Cel, lazy Three.js/GLSL Fisheye Objects, Night Mode, Finish) and deploy to Vercel.

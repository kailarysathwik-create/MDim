# Third-Party Notices

MDim is an original native Windows desktop application. Certain pure algorithms,
media-session heuristics, and unit test cases were adapted or ported from the
open-source project listed below under its license terms.

---

## backlit (`VedSoni-dev/backlit`)

Adapted concepts and ported tests:
- LRC / lyricsfile timing parsing, hit ranking, and word-timing estimation (`lib/lrc.ts`, `test/lrc.test.ts`)
- Cover-art palette extraction (`lib/palette.ts`, `test/palette.test.ts`)
- Windows GSMTC session preference and `LastUpdatedTime` position extrapolation (`public/link/windows.ps1`)
- Layered edge-glow concept (`components/Stage.tsx`)

```text
MIT License

Copyright (c) 2026 backlit contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

---

## Hershey Vector Fonts (`scripts.jhf`)

MDim embeds Dr. A. V. Hershey's single-stroke **Script Simplex** vector font
(`scripts.jhf`) for stroke-by-stroke English neon handwriting animation.
The original Hershey font coordinate data produced at the U.S. National Bureau
of Standards / Naval Weapons Laboratory is in the **public domain** and may be
freely used with historical acknowledgment.

---

## Bundled Fonts (SIL Open Font License 1.1)

Full license texts are bundled alongside the font files in
`src/MDim.Overlay/Assets/Fonts/*-OFL.txt`:
- **Sora** (Latin display / Big Line & Bubbles)
- **Sacramento** (English cursive handwriting + generated centre-line strokes `sacramento-centerlines.json`)
- **Ramabhadra** (Telugu display)
- **Mandali** (Telugu body)
- **Kalam** (Hindi / Devanagari)
- **JetBrains Mono** (ASCII / monospace styles & glyph atlas)



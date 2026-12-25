# MDim — Musical Dimension

Native Windows 10/11 desktop app combining reactive **screen-edge music lighting** with **word-by-word synced lyrics** in a single lightweight, click-through overlay. No Electron, no WebView.

## Features

- **Screen-Edge Glow (5 styles):** Flow, Pulse, ASCII Edge, Ripple, and Still — colored automatically from album art or custom hex/preset palettes, driven live by WASAPI loopback bass & beat detection.
- **Synced Lyrics (6 styles):** Big Line, Fisheye, Bubbles, Drop, ASCII Rain (cel-shaded), and ASCII Type — bundled OFL fonts for English (`Sora`), Telugu (`Ramabhadra`, `Mandali`), Hindi (`Kalam`), and ASCII (`JetBrains Mono`).
- **Focus Dim:** Soft click-through vignette behind lyrics (default 40%, 600 ms fade) that lifts automatically when paused or during long instrumental gaps.
- **Visual Theme Toggle (`Cel` / `Neon`):** Switch ASCII Rain and lyric objects between hard-edged **3-tone Cel-shaded** (thick dark outline, thin light rim, chunky offset shadow, squash-and-stretch assembly, dim unshaded rain, full Telugu/Hindi shaping) and glowing **Neon**.
- **Fisheye HLSL Post-Process:** Optional GPU pixel shader on the offscreen lyrics + objects layer (barrel distortion with sharp center, radial chromatic aberration ≤ 3 px, edge blur, vignette, bass spring impulse, and outward depth motion for lyric objects). Leaves edge glow and desktop completely untouched (`Alt+D+E`, default strength 35%).
- **Night Mode:** Full-screen black ambient display across every monitor with dim drifting clock, track info, edge glow, lyrics, and display keep-awake. Hold `Esc` for 2 seconds or press `Alt+D+M` to exit and lock Windows.
- **15 Cel-Shaded Lyric Objects:** Offline `objects.json` matcher (no LLM/API key) supporting words, synonyms, phrases (`"broken heart"` beats `"heart"`, `"heart on fire"` → flaming heart), idiom exclusions (`"fall in love"`), and negations (`"no rain"`). One object at a time beside the lyric band, with pop enter, idle, exit, beat bounce, and fisheye depth (`heart`, `broken-heart`, `rain`, `sun`, `moon`, `star`, `fire`, `car`, `road`, `city`, `clock`, `phone`, `rose`, `butterfly`, `crown`).
- **Desktop-Only Mode:** Optionally fade lyrics out whenever another app covers the desktop center while keeping edge lighting alive.
- **Media Detection:** Works with Windows media controls (GSMTC), prioritizing **Spotify** and **Apple Music**. Automatically fetches synced lyrics from LRCLIB (with title-only fallback for composer-credited tracks) and caches them locally.
- **Zero-Waste Idle:** Draws nothing and uses near-zero CPU when playback is paused.
- **Multi-Monitor & DPI Ready:** Per-Monitor V2 DPI scaling, work-area centering, monitor switcher, global hotkeys, and system tray integration.
- **Privacy First:** Audio is analyzed strictly in memory for FFT bass/beat energy. Audio is never recorded or saved.

## Installation

### Option 1: Setup Installer (recommended)
Download and run `MDim-Setup-1.6.0-win-x64.exe`.
- Requires Windows 10 (build 19041+) or Windows 11 (64-bit).
- No separate .NET runtime needed (fully self-contained).
- Installs per-user by default (no admin required) with optional desktop shortcut and Start with Windows.

### Option 2: Portable Zip
Extract `MDim-1.6.0-win-x64-portable.zip` anywhere and launch `MDim.exe`.

Closing the Settings window keeps MDim running in your **system tray**. Double-clicking `MDim.exe` or the desktop shortcut while running brings Settings straight back to the front.

## Global Hotkeys

| Shortcut | Action |
|---|---|
| `Alt + D + M` | Enter Night Mode (or exit Night Mode and lock Windows) |
| `Alt + D + E` | Toggle Fisheye HLSL shader |
| `Alt + D + F` | Toggle Focus Dim |
| `Alt + D + L` | Toggle lyrics overlay |
| `Alt + D + G` | Toggle edge glow |
| `Alt + D + ←` | Shift lyrics −100 ms (earlier, saved per song) |
| `Alt + D + →` | Shift lyrics +100 ms (later, saved per song) |

## User Data & Logs

- Settings: `%LocalAppData%\MDim\settings.json`
- Per-song offsets: `%LocalAppData%\MDim\offsets.json`
- Lyrics cache: `%LocalAppData%\MDim\lyrics-cache\`
- Keyword objects: `%LocalAppData%\MDim\objects.json`
- Diagnostic log: `%LocalAppData%\MDim\mdim.log`

## Troubleshooting

- **Lyrics aren't showing over apps:** Uncheck **Desktop Only (Lyrics)** in Quick Controls if you want lyrics visible while browsers, editors, or players are open.
- **Lyrics timing feels slightly early/late:** Use `Ctrl+Alt+←` / `→` or the offset buttons in Settings; each track remembers its own offset.
- **No music playing yet:** Turn on **Preview Demo Track** in Settings to preview styles and lighting immediately.

## Building From Source

Prerequisites: `.NET 10 SDK` (Windows), and optionally `Inno Setup 6` (`JRSoftware.InnoSetup`) to build the setup executable.

```powershell
# Run tests
dotnet test tests/MDim.Core.Tests/MDim.Core.Tests.csproj -c Release

# Build release exe, portable zip, SHA256SUMS.txt, and Setup installer
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1 -Version 1.6.0
```

## License & Notices

MIT License — see [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for MIT/OFL attributions.

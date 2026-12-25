# Publishing MDim to the Microsoft Store (and Easy Updates)

Publishing **MDim (Musical Dimension)** on the Microsoft Store solves **two huge problems at once**:
1. **Free Microsoft-trusted signing** — zero Windows SmartScreen "Unknown Publisher" warnings.
2. **Automatic silent updates** — whenever you push a new release to Partner Center, every user receives it automatically through Windows Store.

---

## Step 1: Microsoft Partner Center Account (One-Time)
1. Go to [partner.microsoft.com/dashboard](https://partner.microsoft.com/dashboard) and sign in with your Microsoft account.
2. Enroll as an **Individual Developer** (one-time fee, typically ~$19 USD; check local pricing/region).
3. Complete identity verification.

## Step 2: Reserve the App Name
1. In Partner Center → **Apps and games** → **New product** → **MSIX or PWA app**.
2. Reserve the name **`MDim — Musical Dimension`** (or **`MDim`**).
3. Open **Product management → Product identity** and save these three values:
   - `Package/Identity/Name`
   - `Package/Identity/Publisher`
   - `Package/Identity/PublisherDisplayName` (`KPN Studios`)

## Step 3: Package MDim as MSIX
Because MDim is a **WPF + Win32 DirectComposition** desktop app (`net10.0-windows10.0.19041.0`), you package it as a **desktop-bridge MSIX** with the `runFullTrust` capability:

1. In Visual Studio 2022/2025, add a **Windows Application Packaging Project** (`.wapproj`) targeting Windows 10/11 (`10.0.19041.0` min), OR generate an MSIX directly with `makeappx.exe` from the published folder (`publish\win-x64`).
2. Add your `MDim.App` project reference (self-contained `win-x64`).
3. Include these capabilities in `Package.appxmanifest`:
   - `rescap:runFullTrust` (required for WPF / Win32 DirectComposition / global hotkeys / WASAPI loopback)
   - `internetClient` (for LRCLIB lyrics lookup)
4. Generate required visual assets in `Images/`:
   - `Square44x44Logo.png`, `Square150x150Logo.png`, `Wide310x150Logo.png`, `StoreLogo.png` (50×50), plus splash/badge variants from `MDim-logo.png`.
5. Associate the project with your Partner Center reservation (**Right-click packaging project → Publish → Associate App with the Store**).
6. Build an `.msixbundle` (or `.msix` for `x64`).

> **Note:** You do **NOT** need to buy a commercial EV/OV code-signing certificate for Microsoft Store submission — Microsoft signs the package for you during certification!

## Step 4: Store Certification Notes (Important for MDim!)
Include these exact notes in **Submission → Notes for certification** so reviewers approve MDim on the first try:
- **Purpose:** Desktop overlay showing reactive screen-edge music lighting and synced lyrics (or album art when synced lyrics are unavailable) for Spotify, Apple Music, and Windows media players.
- **Audio loopback (`WASAPI`):** Analyzes real-time bass energy in memory only. Audio is **never recorded, stored, or transmitted**.
- **Keyboard hook (`WH_KEYBOARD_LL`):** Used solely to detect user-defined multi-key global shortcuts (`Alt+D+M`, `Alt+D+E`, `Alt+D+F`, `Alt+D+L`, `Alt+D+G`, `Alt+D+Left/Right`) because Windows `RegisterHotKey` only supports a single non-modifier key. Zero keystrokes are logged, buffered, or sent anywhere.
- **Privacy Policy URL:** Host a short static page (e.g. `https://mdim.kpnstudios.com/privacy` or in your GitHub README) stating that MDim collects zero telemetry, stores settings/offsets/lyrics cache locally in `%LocalAppData%\MDim`, and only queries `lrclib.net` for the current track title/artist/duration.
- **System Requirements:** Windows 10 2004 (19041) or Windows 11, x64.

## Step 5: Store Listing Assets
Prepare:
- 3–5 crisp **1920×1080 PNG screenshots** showing:
  1. Edge Glow + synced lyrics on desktop
  2. Cel-shaded ASCII Rain + lyric object
  3. Album art fallback (for tracks with no synced lyrics)
  4. Claymorphic Settings window
  5. Night Mode
- Short description highlighting **Spotify**, **Apple Music**, **Album Art fallback**, **Night Mode**, and **0% CPU when paused**.

---

## How Future Updates Work (Zero Hassle!)

| Distribution Channel | How Users Get Updates |
| --- | --- |
| **Microsoft Store (MSIX)** | **100% automatic!** Bump the version in `Package.appxmanifest`, upload the new `.msix` in Partner Center, and Windows updates every user in the background. `UpdateChecker.IsPackagedApp()` detects Store installs automatically. |
| **Direct GitHub / Website Installer** | MDim includes a built-in, zero-telemetry **`UpdateChecker`** ([UpdateChecker.cs](../src/MDim.App/Services/UpdateChecker.cs)). Whenever you publish a new GitHub Release tag (e.g., `v1.9.0`), existing users see an **`Update v1.9.0`** button inside Settings opening the latest release page — and clicking **Check for updates** checks anytime. |

> **Recommended release workflow:** Keep tagging every release (`v1.8.0`, `v1.9.0`, etc.) on GitHub so direct `.exe` users get notified automatically, and upload the matching `.msix` to Partner Center so Microsoft Store users update silently!

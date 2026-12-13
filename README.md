<p align="center">
  <img src="assets/auraplay-icon.png" alt="AuraPlay Icon" width="112" height="112" />
</p>

<h1 align="center">AuraPlay</h1>
<p align="center">
  Spatial Liquid Glass Spotify Stage, Apple Music Sing Word-by-Word Lyrics, Live Desktop Music Wallpaper &amp; 200% Native Audio Booster for Windows 10/11.
</p>

<p align="center">
  <a href="https://github.com/25020616/AuraPlay/releases">
    <img src="https://img.shields.io/badge/Windows%2010%2F11-AuraPlay--Setup.exe-6390f7?style=for-the-badge&logo=windows&logoColor=white" alt="Download AuraPlay-Setup.exe" />
  </a>
  <img src="https://img.shields.io/badge/Zero%20Auth-Spotify%20Desktop%20Sync-1DB954?style=for-the-badge&logo=spotify&logoColor=white" alt="Spotify Sync" />
  <img src="https://img.shields.io/badge/Audio%20Boost-0%25%20%E2%86%92%20200%25-f59e0b?style=for-the-badge" alt="200% Audio Boost" />
</p>

<p align="center">
  <img src="assets/previews/preview-stage-lyrics.png" alt="AuraPlay Spatial Liquid Glass Stage with Word-by-Word TTML Lyrics" width="100%" />
</p>

---

## Preview Gallery

<table>
  <tr>
    <td width="50%" align="center">
      <img src="assets/previews/preview-vpop-karaoke.png" alt="Vietnamese KRC Word-by-Word Karaoke & Adaptive Color Theme" width="100%" /><br/>
      <sub><b>Adaptive Theme Color &amp; Vietnamese KRC Word-by-Word Karaoke</b></sub>
    </td>
    <td width="50%" align="center">
      <img src="assets/previews/preview-studio-boost.png" alt="Liquid Glass Studio Popover & 200% Audio Booster" width="100%" /><br/>
      <sub><b>Studio Settings, Live Wallpaper &amp; 0% → 200% Audio Booster</b></sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="assets/previews/preview-discovery-hub.png" alt="Spotify-Style Discovery Hub, Search & Playlists" width="100%" /><br/>
      <sub><b>Discovery Hub — Search Tracks, Artists, Playlists &amp; My Library</b></sub>
    </td>
    <td width="50%" align="center">
      <img src="assets/previews/preview-mini-player.png" alt="Floating Liquid Glass Mini-Player & Boost Drawer" width="100%" /><br/>
      <sub><b>Draggable Floating Mini-Player (Compact Pill &amp; Expanded Boost Drawer)</b></sub>
    </td>
  </tr>
</table>

---

## Highlights

- **Zero-Auth Instant Spotify Sync**: Automatically links to your installed &amp; logged-in `Spotify.exe` via Windows Runtime SMTC, WASAPI Core Audio, and optional Spotify Connect PKCE.
- **Universal Multi-Source Consensus Word-by-Word Lyrics**:
  - Fetches **AMLL TTML** (Apple Music Sing), **Kugou KRC**, **NetEase YRC**, and **LRCLIB** in parallel through a unified Multi-Source Timeline Consensus Engine with Physical Duration Overshoot &amp; Tail-Truncation Shields, Symmetric Variant Parity (`Remix` / `Remake` / `Acoustic` / `Live` / `Drill` / `Interlude`), and Instrumental Track Shield.
  - Spotify-reference phase-lock alignment + vocal-anticipation pre-cue, feathered Apple Music Sing word-by-word glow, vibe-reactive motion (`Chill` / `Groove` / `Rock`), per-track sync offset (`[` / `]`), and automatic tempo-scaling for `Slowed` / `Reverb` / `Sped Up` tracks.
- **Zero-Stutter Live Desktop Music Wallpaper**:
  - Attaches cleanly behind Windows desktop icons (`Progman` Raised Desktop on Windows 11 24H2/25H2 + `WorkerW` fallback on Windows 10).
  - Automatic 1080p Official Music Video with full-speed local SSD caching, native HTTP `206 Partial Content` streaming (`RangeFileStream`), playback freeze watchdog, adaptive color-aura extraction (with true Smoked Obsidian monochrome support), or custom `.mp4`/`.webm` video backdrop.
- **Native 0% → 200% Studio Audio Booster &amp; Zero-Overlay Volume Sync**:
  - `0%–100%`: True 1:1 Spotify in-app slider sync protected by a 3-layer Z-order shield so Spotify never pops over AuraPlay.
  - `101%–200%`: Zero-admin, zero-echo Windows 11 WASAPI Process Loopback (`VAD\Process_Loopback`) preamp (up to `+9.1 dB`) with a stereo-linked soft-knee mastering limiter.
- **Discovery Hub, Playlists &amp; GPU Virtual Track Wheel**:
  - Search songs, artists, and playlists directly inside AuraPlay; load any playlist straight into the 120fps GPU virtual track wheel or 3D Cover Flow and switch tracks seamlessly without opening Spotify.
- **Draggable Floating Mini-Player**:
  - Shrinks to a rounded pill widget in the bottom-right corner with live marquee lyrics, audio equalizer, magnetic corner snapping, and quick `0%–200%` volume drawer.
- **Bilingual UI (English Default / Vietnamese)**: Instant switcher inside Studio Settings.

---

## Shortcuts &amp; Hotkeys

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + Alt + M` | Toggle Full Stage ↔ Floating Mini-Player (global) |
| `Ctrl + Alt + W` | Toggle Live Desktop Music Wallpaper ON / OFF (global) |
| `Space` | Play / Pause |
| `ArrowUp` / `ArrowDown` | Volume `0% → 200%` (`±5%`) |
| `M` | Mute / Unmute |
| `[` / `]` | Per-track Lyric Sync Offset (`±100ms`) |
| `L` | Show / Hide Lyrics |
| `C` | Toggle 3D Cover Flow |
| `Ctrl + K` / `P` | Open Discovery Hub (Search / Playlists) |
| `Q` / `H` | Toggle Queue / Zen Mode |
| `F11` | Toggle Borderless Fullscreen |

---

## Download &amp; Install (Windows 10 / 11)

- **Recommended (1-Click Installer — Zero Admin)**: Download &amp; run **[`AuraPlay-Setup.exe`](release/AuraPlay-Setup.exe)** (also on [GitHub Releases](https://github.com/25020616/AuraPlay/releases)).
  - Installs cleanly to `%LOCALAPPDATA%\Programs\AuraPlay`
  - Automatically registers **Windows Start Menu &amp; Windows Search** (press `Win` → type `AuraPlay`), `Win + R` → `AuraPlay`, optional Desktop shortcut, and **Windows Settings → Installed Apps** (1-click clean uninstall).
- **Portable mode**: Launch **`Launch-AuraPlay.bat`** or `dist\AuraPlay.exe` directly — first launch also self-registers AuraPlay into Windows Start Menu &amp; Search automatically.

## Build &amp; Self-Test

```powershell
# Build both dist\AuraPlay.exe and single-file release\AuraPlay-Setup.exe
powershell -ExecutionPolicy Bypass -File .\Build.ps1

# Run full native self-test suites
.\dist\AuraPlay.exe --selftest
.\release\AuraPlay-Setup.exe --selftest
```

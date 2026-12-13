<p align="center">
  <img src="assets/auraplay-icon.png" alt="AuraPlay Icon" width="112" height="112" />
</p>

<h1 align="center">AuraPlay</h1>
<p align="center">
  Spatial Liquid Glass Spotify Stage, Apple Music Sing Word-by-Word Lyrics, Live Desktop Music Wallpaper &amp; 200% Native Audio Booster for Windows 10/11.
</p>

---

## Highlights

- **Zero-Auth Instant Spotify Sync**: Automatically links to your installed &amp; logged-in `Spotify.exe` via Windows Runtime SMTC, WASAPI Core Audio, and optional Spotify Connect PKCE.
- **Multi-Source Consensus Word-by-Word Lyrics**:
  - Fetches **AMLL TTML** (Apple Music Sing), **Kugou KRC**, **NetEase YRC**, and **LRCLIB** in parallel with a 5-gate Multi-Source Timeline Consensus validator + Instrumental Track Shield.
  - Feathered Apple Music Sing word-by-word glow, vibe-reactive motion (`Chill` / `Groove` / `Rock`), per-track sync offset (`[` / `]`), and automatic tempo-scaling for Slowed / Reverb / Sped-Up tracks.
- **Zero-Stutter Live Desktop Music Wallpaper**:
  - Attaches cleanly behind Windows desktop icons (`Progman` Raised Desktop on Windows 11 24H2/25H2 + `WorkerW` fallback on Windows 10).
  - Automatic 1080p Official Music Video with local SSD caching (`RangeFileStream`), adaptive color-aura extraction (with true Smoked Obsidian monochrome support), or custom `.mp4`/`.webm` video backdrop.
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

## Quick Launch, Build &amp; Self-Test

```powershell
# Launch AuraPlay
.\Launch-AuraPlay.bat

# Build from source (.NET Framework 4.8 + WebView2, zero NuGet restore needed)
powershell -ExecutionPolicy Bypass -File .\Build.ps1

# Run full native self-test suite (33 live checks)
.\dist\AuraPlay.exe --selftest
```

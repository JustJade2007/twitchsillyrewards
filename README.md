![Twitch Silly Rewards Banner](assets/banner.png)

# Twitch Silly Rewards (`v0.1.18`)

[![Release from Changelog](https://github.com/JustJade2007/twitchsillyrewards/actions/workflows/release.yml/badge.svg?branch=release&event=release)](https://github.com/JustJade2007/twitchsillyrewards/actions/workflows/release.yml)

A local-first desktop app (**C# / .NET 9 + Avalonia UI**) for **Windows and Linux** that powers Twitch Channel Point redeemable effects (18 built-in effects). Streamers can create or auto-link Twitch Channel Point rewards, customize viewer-selectable inputs, manage a local sound alert library, and auto-accept or auto-refund redemptions with helpful chat messages.

---

## Features

- **100% Local Configuration & Credentials:** All settings, sound clips, and encrypted OAuth tokens/credentials stay on your machine (`config.json`, `tokens.json`, `credentials.dat`, `sounds/`), encrypted with DPAPI on Windows and AES-256-GCM on Linux.
- **Real-Time Twitch EventSub WebSockets:** No port forwarding or external server required.
- **Auto-Link & 1-Click Reward Creation:** Detects existing Channel Point rewards on your channel, auto-links them by title/keywords, or creates app-managed rewards directly from the UI.
- **Viewer-Chosen Parameters & Auto-Refund:**
  - **Disable Key:** `<Key>` (e.g. `Space`, `R`)
  - **Swap Keys:** `<Key1> and <Key2>` (e.g. `B and A`, `W/S`)
  - **Force Random Inputs:** `<Key1>, <Key2>` (e.g. `Space, R, C`)
  - **Audio Chaos:** `<sound>`, `mute`, or `tts <message>`
  - **Blur Screen:** `Light` or `Heavy` real-time screen blur
  - **Fake Windows Error:** `Title | Message | Button` (or `goose` for Desktop Goose)
  - Invalid formats or disabled effects automatically refund the viewer's Channel Points (on app-managed rewards) and reply in chat with an example (and available sound names).
- **Built-In Slur Censor (`###`):** Filters slurs (including leetspeak/spaced evasions) and custom blocked words across Fake Error popups, TTS, HUD, and OBS overlays.
- **Native Desktop HUD & OBS Browser Source:** Click-through corner HUD plus a local OBS Browser Source at `http://localhost:8765/overlay` and a read-only `GET http://localhost:8765/api/redemptions` JSON feed for Stream Chat Overlay / local overlay integrations (covering all Twitch Channel Point redemptions).
- **Emergency Stop (`Ctrl+Shift+Backspace`):** Instantly cancels all active effects and restores mouse, keyboard, audio, color filter, and display orientation.
- **Auto-Update Ready:** Integrates with [Just Jade Launcher](https://github.com/JustJade2007/Jade-s-Launcher) (`jade-project.json` + `JadeUpdater.exe`) and falls back to GitHub Releases.

---

## Built-In Effects (18)

| # | Effect | Category | What It Does | Viewer Input Format / Example |
|---|---|---|---|---|
| 1 | **Invert Mouse X/Y** | Mouse | Inverts horizontal, vertical, or both mouse axes | `X`, `Y`, or `Both` (e.g. `Both`) |
| 2 | **Mouse DPI Chaos** | Mouse | Randomly spikes or drops mouse sensitivity | *(No input required)* |
| 3 | **Disable a Key** | Keyboard | Temporarily blocks a chosen keyboard key | `<Key>` (e.g. `Space` or `R`) |
| 4 | **Swap Keys** | Keyboard | Swaps two keyboard keys in real time | `<Key1> and <Key2>` (e.g. `B and A`, `W/S`) |
| 5 | **Force Random Inputs** | Keyboard | Periodically presses random keys (jump, crouch, reload) | `<Key1>, <Key2>` (e.g. `Space, R, C`) |
| 6 | **Alt+Tab / Minimize** | Window | Minimizes the active window or triggers `Alt+Tab` | `Minimize` or `AltTab` (e.g. `AltTab`) |
| 7 | **Close Game** | Window | Closes the running game (never closes OBS, Discord, or browsers) | *(No input required)* |
| 8 | **Sound / TTS / Mute** | Audio | Plays a sound alert from your library, reads TTS, or mutes PC audio | `<sound>`, `mute`, or `tts <message>` |
| 9 | **Invert Colors / Grayscale** | Display | Applies a fullscreen color invert or grayscale filter | `Invert` or `Grayscale` |
| 10 | **Rotate Screen 180°** | Display | Flips the primary monitor upside down temporarily | *(No input required)* |
| 11 | **Flashbang / Vignette / Dim** | Display | Click-through flashbang (with bundled flashbang audio & volume), dark vignette, or screen dim | `Flashbang`, `Vignette`, or `Dim` |
| 12 | **Blur Screen** | Display | Click-through mild fullscreen blur so games stay playable *(Windows only)* | `Light` or `Heavy` |
| 13 | **Fake Error / Desktop Goose** | Chaos | Spawns a custom error popup (censored `###`) or a Desktop Goose *(Windows only)* | `Title \| Message \| Button` or `goose` |
| 14 | **Windows Key Spam / Controller** | Chaos | Repeatedly presses the Windows key or cycles virtual controller | *(No input required)* |
| 15 | **End Stream / Turn Off PC** | Chaos | Closes OBS/Streamlabs or shuts down/sleeps PC after a cancellable countdown *(off by default)* | `EndStream`, `Shutdown`, or `Sleep` |
| 16 | **Timeout a Viewer** | Chaos | Times out a viewer (protects Broadcaster, Mods, VIPs, and Subs) | `<username>` (e.g. `someviewer`) |
| 17 | **Emote / Sub / Follower Only (10m)** | Chaos | Switches Twitch chat mode for 10 minutes and restores it afterward | `Emote`, `Sub`, or `Follower` |
| 18 | **Play Ads** | Chaos | Runs a Twitch commercial break on your channel | `30`, `60`, `90`, `120`, `150`, or `180` |

---

## Quick Start

1. **Create a Twitch Developer Application** at <https://dev.twitch.tv/console/apps>:
   - **OAuth Redirect URL:** `http://localhost:8765/callback`
   - **Category:** Application Integration
2. **Launch the App:**
   - **Windows:** Run `Launch-TwitchSillyRewards.bat` (or `dist\TwitchSillyRewards.exe`).
   - **Linux:** Run `dist/TwitchSillyRewards-x86_64.AppImage` (double-click or `chmod +x TwitchSillyRewards-x86_64.AppImage && ./TwitchSillyRewards-x86_64.AppImage`), or use `./Launch-TwitchSillyRewards.sh` / `./dist/linux/TwitchSillyRewards`.
3. **Connect Twitch:**
   - Open **Settings & Updates**, paste your **Client ID** (and optional **Client Secret**), and click **Save & Connect Twitch**.
4. **Sync or Create Rewards:**
   - Open **Effects & Rewards** and click **Sync Rewards from Twitch** or **Create Missing on Twitch**.
5. **(Optional) Add OBS Overlay:**
   - Add a **Browser** source in OBS Studio pointing to `http://localhost:8765/overlay`.
   - External local overlays (such as Stream Chat Overlay) can also poll `GET http://localhost:8765/api/redemptions` for a read-only JSON feed of all incoming Channel Point redemptions.

---

## Building from Source

Requires **.NET 9 SDK**:

### Windows
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
This runs the unit tests and outputs the standalone executable to `dist\TwitchSillyRewards.exe`.

### Linux (`linux-x64`)
```bash
chmod +x build.sh Launch-TwitchSillyRewards.sh
./build.sh
```
This runs the unit tests and outputs both the standalone binary (`dist/linux/TwitchSillyRewards`) and the AppImage (`dist/TwitchSillyRewards-x86_64.AppImage`).

**Optional Linux System Utilities (for OS-level effects):**
- **Input & Window Effects (X11):** `xinput` (mouse inversion/sensitivity), `xmodmap` (disable/swap keys), `xdotool` (cursor tug; Random Inputs / Alt+Tab / Minimize / Super Key work natively via X11 XTest/EWMH/ICCCM with `xdotool`/`wtype` fallback)
- **Display Effects (X11):** `xrandr` (rotate screen 180°; Invert Colors & Grayscale work natively via XRandR gamma/CTM with `xcalib`/`nvidia-settings` fallback)
- **Audio & TTS:** `ffmpeg` (`ffplay`) or `mpv` or `pw-play`/`paplay` (sound alerts & flashbang), `espeak-ng` or `espeak` or `spd-say` (TTS), `wpctl` or `pactl` or `amixer` (mute system audio)

---

## License & Security

- **Security:** See [SECURITY.md](SECURITY.md) for how Twitch OAuth tokens, DPAPI encryption, PKCE, and streamer safety controls work.
- **License:** See [LICENSE](LICENSE) for full terms:
- **Streaming & Content:** Free to use on monetized streams/videos without credit.
- **Editing & Republishing:** You may edit and republish non-commercially (cannot be distributed or sold for money), with credit to **JustJade2007** and a link to this repository.

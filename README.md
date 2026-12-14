![Twitch Silly Rewards Banner](assets/banner.png)

# Twitch Silly Rewards (`v0.1.9`)

[![Release from Changelog](https://github.com/JustJade2007/twitchsillyrewards/actions/workflows/release.yml/badge.svg?branch=release&event=release)](https://github.com/JustJade2007/twitchsillyrewards/actions/workflows/release.yml)

A local-first Windows desktop app (**C# / .NET 9 WPF**) for Twitch Channel Point redeemable effects (18 built-in effects). Streamers can create or auto-link Twitch Channel Point rewards, customize viewer-selectable inputs, manage a local sound alert library, and auto-accept or auto-refund redemptions with helpful chat messages.

---

## Features

- **100% Local Configuration & Credentials:** All settings, sound clips, and DPAPI-encrypted OAuth tokens stay on your machine (`config.json`, `tokens.json`, `sounds/`).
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
- **Native Windows HUD & OBS Browser Source:** Click-through corner HUD plus a local OBS Browser Source at `http://localhost:8765/overlay`.
- **Emergency Stop (`Ctrl+Shift+Backspace`):** Instantly cancels all active effects and restores mouse, keyboard, audio, color filter, and display orientation.
- **Auto-Update Ready:** Integrates with [Just Jade Launcher](https://github.com/JustJade2007/Jade-s-Launcher) (`jade-project.json` + `JadeUpdater.exe`) and falls back to GitHub Releases.

---

## Quick Start

1. **Create a Twitch Developer Application** at <https://dev.twitch.tv/console/apps>:
   - **OAuth Redirect URL:** `http://localhost:8765/callback`
   - **Category:** Application Integration
2. **Launch the App:**
   - Run `Launch-TwitchSillyRewards.bat` (or `dist\TwitchSillyRewards.exe`).
3. **Connect Twitch:**
   - Open **Settings & Updates**, paste your **Client ID** (and optional **Client Secret**), and click **Save & Connect Twitch**.
4. **Sync or Create Rewards:**
   - Open **Effects & Rewards** and click **Sync Rewards from Twitch** or **Create Missing on Twitch**.
5. **(Optional) Add OBS Overlay:**
   - Add a **Browser** source in OBS Studio pointing to `http://localhost:8765/overlay`.

---

## Building from Source

Requires **.NET 9 SDK** on Windows:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This runs the unit tests and outputs the standalone executable to `dist\TwitchSillyRewards.exe`.

---

## License & Security

- **Security:** See [SECURITY.md](SECURITY.md) for how Twitch OAuth tokens, DPAPI encryption, PKCE, and streamer safety controls work.
- **License:** See [LICENSE](LICENSE) for full terms:
- **Streaming & Content:** Free to use on monetized streams/videos without credit.
- **Editing & Republishing:** You may edit and republish non-commercially (cannot be distributed or sold for money), with credit to **JustJade2007** and a link to this repository.

# Changelog

All notable changes to **Twitch Silly Rewards** will be documented in this file.

## [0.1.2] - 2026-12-13

### Fixed
- **Swap Keys:** Fixed `INPUT` / `InputUnion` Win32 struct size on 64-bit Windows (`MOUSEINPUT` + `KEYBDINPUT` + `HARDWAREINPUT`, 40 bytes) and added hardware scan-code (`MapVirtualKey`) + extended-key flags so swapped keys are reliably injected instead of dropped.
- **Twitch Auto-Fulfill & Auto-Refund:** Always attempt `FULFILLED` / `CANCELED` API calls with automatic token refresh/retry on `401` and clear Activity Log diagnostics when Twitch returns `403` for dashboard-created rewards.

## [0.1.1] - 2026-12-13

### Added
- **Blur Screen** effect (`BlurScreenEffect`) using Windows DWM blur/acrylic composition with viewer-selectable `Light` or `Heavy` intensity.
- Step-by-step Twitch Client ID setup guide in Settings with clickable link to the Twitch Developer Console (`https://dev.twitch.tv/console/apps`) and a **Copy Redirect URL** button.

### Fixed
- Fixed white-on-white `ComboBox` and dropdown item styling in dark theme (`QueueModeBox`, `HudCornerBox`, `CfgAudioModeBox`).

## [0.1.0] - 2026-12-13

### Added
- Initial `.NET 9` WPF application with dark Twitch-inspired dashboard, persistent top bar, and 5 navigation views.
- Local Twitch OAuth 2.0 PKCE/Auth-Code flow, EventSub WebSocket redemption listener, reward sync/auto-linking, and 1-click reward creation.
- Automatic redemption fulfillment (`FULFILLED`) on completion and auto-refund (`CANCELED`) with chat example messages on invalid format, disabled state, or missed offline redemptions.
- All 12 redeemable effects: Invert Mouse X/Y, Mouse DPI Chaos, Disable Key, Swap Keys, Force Random Inputs, Alt+Tab/Minimize, Sound/TTS/Mute Audio, Invert Colors/Grayscale, Rotate Screen 180°, Flashbang/Vignette/Dim Overlay, Fake Windows Error / Desktop Goose, and Caps Lock Spam / Virtual Controller.
- Viewer-chosen input parsing (e.g., `B and A`, `Title | Message | Button`, sound clip selection) with live 200-character Twitch description preview and sync.
- Slur censor (`###`) with evasion normalization and custom blocked words list.
- Sound Library manager, Native Windows click-through HUD, and local OBS Browser Source (`http://localhost:8765/overlay`).
- Global Emergency Stop hotkey (`Ctrl+Shift+Backspace`) and crash-safe state restoration.
- Just Jade Launcher (`Jade-s-Launcher`) integration (`jade-project.json`, `UpdateService`) and automated GitHub Release workflow driven by `CHANGELOG.md`.

# Changelog

All notable changes to **Twitch Silly Rewards** will be documented in this file.

## [0.1.18] - 2026-12-18

### Changed
- **Remove Desktop Goose on Linux:** Removed the Desktop Goose option from `FakePopupOrGoose` defaults, Twitch reward prompts, `ViewerInputParser`, and `FakePopupOrGooseEffect` on Linux systems (keeping custom Fake Error popups).

## [0.1.17] - 2026-12-18

### Changed
- **Disable Blur Screen on Linux:** Disabled **Blur Screen** by default, in config loading, in the UI (toggle/test/create missing), and in `BlurScreenEffect.ExecuteAsync` on Linux systems so it remains Windows-only.

## [0.1.16] - 2026-12-18

### Fixed
- **Linux Invert Colors & Grayscale:** Added `LinuxColorFilter` using native XRandR CRTC gamma ramps (`65535 - value`) for color inversion and XRandR `CTM` matrix (with `xcalib` / `nvidia-settings` fallbacks) for grayscale, replacing the semi-transparent overlay fallback.

## [0.1.15] - 2026-12-18

### Fixed
- **Linux Alt+Tab & Minimize:** Added native X11 ICCCM (`XIconifyWindow`) minimize and EWMH (`_NET_CLIENT_LIST_STACKING` + `_NET_ACTIVE_WINDOW`) window switching in `LinuxKeyInjector` (with `XTest` / `xdotool` fallbacks) so **Alt+Tab / Minimize** works reliably on Linux without requiring `xdotool`.

## [0.1.14] - 2026-12-18

### Added
- **Test Button Cooldown & Restart:** Added a 1.5-second per-effect cooldown on `TriggerTestEffectAsync` to prevent rapid-click spam, and automatically cancels/restarts any active or pending test instance of the same effect instead of stacking duplicates.

## [0.1.13] - 2026-12-18

### Fixed
- **Linux Random Inputs / Key Injection:** Added `LinuxKeyInjector` using native X11 XTest (`libXtst.so.6`) with `xdotool` and `wtype` fallbacks so **Force Random Inputs**, **Super Key Spam**, and **Alt+Tab** work out of the box on Linux without requiring `xdotool`.

## [0.1.12] - 2026-12-18

### Fixed
- **Linux HUD Always-On-Top:** Added X11 `_NET_WM_WINDOW_TYPE_NOTIFICATION`, `_NET_WM_STATE_ABOVE` / `_NET_WM_STATE_STICKY`, and `XRaiseWindow` hints in `PlatformHelper` and re-applied them on HUD show/refresh so the active effects alert stays above focused/primary windows on Linux.

## [0.1.11] - 2026-12-18

### Added
- **Cross-Platform Linux Support (`linux-x64`):** Migrated the desktop UI from WPF to **Avalonia UI 11** and multi-targeted `net9.0-windows` and `net9.0` so the app runs natively on both Windows and Linux.
- **Linux Platform & Effect Backends:** Added `LinuxInputHookManager` (`xinput`, `xmodmap`, and X11 `Ctrl+Shift+Backspace` emergency stop), `LinuxAudioBackend` (`ffplay`/`mpv`/`pw-play`/`paplay`, `espeak-ng`/`espeak`/`spd-say`, `wpctl`/`pactl`/`amixer`), `xrandr` screen rotation, `xcalib` color inversion, `xdotool` window/input actions, and `systemctl` power actions.
- **Linux Secret Encryption at Rest:** Added `SecretProtector` using Windows DPAPI on Windows and AES-256-GCM with a `0600` local key (`~/.local/share/TwitchSillyRewards/.key`) on Linux.
- **Linux Build & Release Pipeline:** Added `build.sh` and `Launch-TwitchSillyRewards.sh`, and updated `.github/workflows/release.yml` to build, test, and publish `TwitchSillyRewards.exe`, `TwitchSillyRewards-x86_64.AppImage`, and `TwitchSillyRewards-linux-x64.tar.gz` in GitHub Releases.

## [0.1.10] - 2026-12-13

### Added
- **Local Read-Only Redemptions Feed (`GET /api/redemptions`):** Exposed a local JSON endpoint on `OverlayHttpServer` (`http://localhost:<port>/api/redemptions`) so external local overlays such as Stream Chat Overlay can detect Twitch Silly Rewards and display alerts for all Twitch Channel Point redemptions.
- **All-Redemptions Ring Buffer (`RedemptionFeedService`):** Captures every incoming EventSub Channel Point redemption (up to 150 recent entries, thread-safe) regardless of whether it matches one of the 18 built-in effects or whether effects are enabled.
- **EventSub `cost` & `user_login` Capture:** Extended `RedemptionEventArgs` and `TwitchEventSubService` notification parsing to capture reward cost, viewer login, and `redeemed_at` timestamps.

## [0.1.9] - 2026-12-13

### Fixed
- **Effects & Rewards Header Layout:** Fixed `DockPanel` button docking in `MainWindow.xaml` so **Sync Rewards**, **Create Missing**, and **Remove All from Twitch** are always visible.
- **Build Script:** Automatically closes any running `TwitchSillyRewards.exe` before publishing a new `dist\TwitchSillyRewards.exe`.
- **Dependabot Linux Restore:** Added `<EnableWindowsTargeting>true</EnableWindowsTargeting>` to both `.csproj` files so Linux runners can restore `net9.0-windows` projects.

## [0.1.8] - 2026-12-13

### Added
- **Flashbang Audio & Configurable Volume:** Embedded the custom flashbang sound effect (`flashbang.mp3`) into the Flashbang overlay and added a **Volume (%)** slider (`0%`–`100%`) in the Effect Config panel.

## [0.1.7] - 2026-12-13

### Added
- **Remove Twitch Rewards:** Added **Remove** on each effect card and **Remove All from Twitch** in the **Effects & Rewards** view to delete app-managed Channel Point rewards directly from Twitch.

## [0.1.6] - 2026-12-13

### Fixed
- **Twitch Reward Text Input (`is_user_input_required`):** Enabled **Require Viewer to Enter Text** on all Twitch rewards that have viewer-selectable options (`AllowViewerChoice` or `RequireViewerInput`), both on creation and when syncing rewards.

## [0.1.5] - 2026-12-13

### Fixed
- **Fake Windows Error Button Text:** Overrode `TextBlock` foreground resources inside the fake error dialog so button text renders in crisp black instead of white-on-white.
- **Blur Screen Effect:** Replaced the opaque DWM accent blur with a tunable, mild fullscreen Gaussian blur (`Light` radius `7`, `Heavy` radius `14`) that keeps games playable and click-through.
- **Encrypted Local Credential Persistence:** Stored Twitch Client ID and Client Secret in `%LOCALAPPDATA%\TwitchSillyRewards\credentials.dat` encrypted with Windows DPAPI (`DataProtectionScope.CurrentUser`), migrating any legacy plaintext values automatically.

## [0.1.4] - 2026-12-13

### Added
- Custom **Twitch Silly Rewards** logo (`assets/logo.png`, Windows `.exe` / window icon `app.ico`) and banner (`assets/banner.png`).
- Integrated the logo into the application window/title bar and the banner into the Dashboard and `README.md`.

## [0.1.3] - 2026-12-13

### Added
- **End Stream / Turn Off PC:** Closes OBS/Streamlabs or initiates PC shutdown/sleep after a cancellable countdown.
- **Timeout a Viewer:** Times out a viewer while strictly protecting Moderators, VIPs, Subscribers, and the Broadcaster (auto-refunds with a chat message if protected).
- **Emote / Sub / Follower Only (10m):** Switches Twitch chat mode for 10 minutes and automatically restores it afterward.
- **Play Ads:** Triggers a Twitch commercial break (`30`–`180` seconds).
- **Close Game:** Targets and closes the running game process while excluding OBS, browsers, Discord, and system tools.

### Fixed
- **Force Random Inputs:** Held key presses briefly (`SendKeyPressAsync`) so games reliably register jump/crouch/reload inputs.
- **Fake Windows Error Popup:** Explicitly set black foreground/button text so it is readable on the light dialog background.
- **Windows Key Spam:** Replaced Caps Lock spam with Windows Key (`VK_LWIN`) spam.
- **Blur Screen & Overlays:** Made Blur Screen a smaller centered translucent window and enforced `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE` across all overlays so games stay clickable.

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

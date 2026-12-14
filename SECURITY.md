# Security Policy

## Local Credentials & Token Storage

- **No hardcoded secrets:** Twitch `ClientId`, `ClientSecret`, and channel settings are stored locally in `config.json` (gitignored).
- **Encrypted OAuth Tokens:** Access and refresh tokens are stored in `tokens.json` (gitignored) encrypted via Windows DPAPI (`ProtectedData.Protect` scoped to `DataProtectionScope.CurrentUser`).
- **Local-Only HTTP Listener:** The built-in OAuth callback and OBS overlay server binds strictly to `http://localhost:<port>/`.

## Streamer & System Safety Controls

- **Protected Keys:** System-critical keys (`Escape`, `LWin`, `RWin`, `Alt`, `F4`, `Delete`, `PrintScreen` by default) cannot be disabled, swapped, or triggered by viewers.
- **Global Emergency Stop:** Pressing `Ctrl+Shift+Backspace` (or clicking **Emergency Stop**) immediately clears all keyboard/mouse hooks, resets display rotation and color filters, and cancels queued/active effects.
- **Slur & Content Censor:** Viewer-supplied text in Fake Windows Error popups, TTS, HUD, and OBS overlays is filtered through `SlurCensorService` before display or speech.

## Release Integrity

- GitHub Releases can be signed with Ed25519 via [Just Jade Launcher](https://github.com/JustJade2007/Jade-s-Launcher) (`JadeAdmin.exe`) using `jade-project.json` when `JADE_SIGNING_PRIVATE_KEY` is configured in repository secrets.

## Reporting a Vulnerability

Please open a private security advisory or an issue on the repository without posting any OAuth tokens or personal credentials.

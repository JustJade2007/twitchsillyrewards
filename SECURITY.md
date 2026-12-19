# Security Policy

## Supported Versions

| Version | Supported |
|---|---|
| `0.1.x` | Yes (Active) |

---

## How Twitch Tokens & Credentials Are Handled

Twitch Silly Rewards is a **100% local-first desktop application**. There is no backend server, cloud database, relay, or telemetry.

### 1. Direct-to-Twitch Communication Only
- Your OAuth tokens and Twitch Developer credentials (`ClientId`, `ClientSecret`) are **only** sent over TLS (`HTTPS` / `WSS`) directly to official Twitch endpoints:
  - `https://id.twitch.tv/oauth2/*` (OAuth authorization, token exchange, validation, and refresh)
  - `https://api.twitch.tv/helix/*` (Channel Point rewards, redemptions, chat messages, moderation, chat settings, commercials)
  - `wss://eventsub.wss.twitch.tv/ws` (Real-time EventSub redemption listener)
- Tokens and credentials are **never** logged to Activity Log, OBS overlays, or external services.

### 2. OAuth 2.0 + PKCE (`S256`) & Local-Only Callback
- Authentication uses **OAuth 2.0 Authorization Code flow with PKCE (`S256`)** and a cryptographically random `state` parameter (`RandomNumberGenerator.GetBytes(16)`) to prevent CSRF and authorization-code interception.
- The built-in HTTP listener for OAuth callbacks (`/callback`), the OBS Browser Source (`/overlay`), and the read-only local redemptions feed (`/api/redemptions`) binds strictly to `http://localhost:<port>/` (loopback only, default port `8765`). `/api/redemptions` never exposes OAuth tokens, `ClientId`, or `ClientSecret`.

### 3. Encryption at Rest (Windows DPAPI & Linux AES-256-GCM)
All sensitive credentials and tokens are stored in your local user data folder (`%LOCALAPPDATA%\TwitchSillyRewards\` on Windows, `~/.local/share/TwitchSillyRewards/` on Linux):

| File | Contents | Protection |
|---|---|---|
| `credentials.dat` | Twitch `ClientId` and `ClientSecret` | DPAPI (`CurrentUser`) on Windows; AES-256-GCM (`0600`) on Linux |
| `tokens.json` | OAuth `AccessToken`, `RefreshToken`, `ExpiresAtUtc`, `Scopes` | DPAPI (`CurrentUser`) on Windows; AES-256-GCM (`0600`) on Linux |
| `.key` *(Linux only)* | 256-bit local encryption key | File mode `0600` (`UserRead \| UserWrite`) |
| `config.json` | Non-secret app & effect settings (`ClientId`/`ClientSecret` marked `[JsonIgnore]`) | Plaintext JSON (no secrets) |

- **Machine & User Scoped:** On Windows, DPAPI (`DataProtectionScope.CurrentUser`) prevents decryption by other user accounts or other PCs. On Linux, `.key`, `credentials.dat`, and `tokens.json` are restricted to owner-only permissions (`0600`).
- **Automatic Migration:** Any legacy plaintext `ClientId` / `ClientSecret` in an older `config.json` is automatically migrated into `credentials.dat` and stripped from `config.json`.
- **Update & Git Protection:** `jade-project.json` protects `config.json`, `tokens.json`, `sounds/`, and `logs/` during updates, and `.gitignore` excludes `config.json`, `tokens.json`, `credentials.dat`, and `.keys/` from source control.

### 4. Token Lifecycle, Validation & Refresh
- On startup and before sensitive API calls (such as fulfilling, refunding, or deleting rewards), the app checks token expiration and validates the token against `https://id.twitch.tv/oauth2/validate`.
- If a token is near expiry (within 5 minutes) or Twitch returns `401 Unauthorized`, the app automatically refreshes the token using the DPAPI-encrypted `RefreshToken` and overwrites `tokens.json` with the new encrypted tokens.

### 5. Requested OAuth Scopes
Twitch Silly Rewards only requests scopes required by its built-in features:

| Scope | Purpose |
|---|---|
| `channel:read:redemptions` | Receive real-time Channel Point redemption events and check unfulfilled redemptions |
| `channel:manage:redemptions` | Create, update, pause/unpause, delete, fulfill (`FULFILLED`), and refund (`CANCELED`) app-managed rewards |
| `user:write:chat`, `chat:edit` | Send effect notifications and invalid-format / disabled refund explanations in chat |
| `moderator:manage:banned_users` | Execute the **Timeout a Viewer** reward |
| `moderation:read`, `channel:read:vips`, `channel:read:subscriptions` | Verify and protect Moderators, VIPs, and Subscribers from being timed out |
| `moderator:manage:chat_settings` | Temporarily toggle Emote-only, Sub-only, or Follower-only chat and restore it afterward |
| `channel:edit:commercial` | Execute the **Play Ads** reward |

### 6. Disconnecting, Revoking & Rotating Compromised Tokens
- **Disconnect in App:** Clicking **Disconnect** in **Settings & Updates** stops EventSub and immediately deletes `%LOCALAPPDATA%\TwitchSillyRewards\tokens.json`.
- **Revoke on Twitch:** You can revoke app access at any time from your Twitch account's **Connections** page (<https://www.twitch.tv/settings/connections>).
- **Rotate Client Secret:** If you believe your `ClientSecret` was exposed, generate a new secret in the Twitch Developer Console (<https://dev.twitch.tv/console/apps>) and update it in **Settings & Updates**.

---

## Streamer & System Safety Controls

- **Protected Keys:** System-critical keys (`Escape`, `LWin`, `RWin`, `Alt`, `F4`, `Delete`, `PrintScreen` by default) cannot be disabled, swapped, or triggered by viewers.
- **Global Emergency Stop (`Ctrl+Shift+Backspace`):** Immediately cancels all queued/active effects, clears keyboard/mouse hooks, resets display rotation and color filters, and closes all effect overlays.
- **Crash-Safe Cleanup:** Every effect restores modified system state in `finally` blocks, and unhandled dispatcher/exit handlers force-reset hooks, Magnification color matrices, and display orientation.
- **Timeout Immunity:** The **Timeout a Viewer** effect explicitly blocks timeouts against the broadcaster, Moderators, VIPs, and Subscribers.
- **Slur & Content Censor (`###`):** Viewer-supplied text in Fake Windows Error popups, TTS speech, HUD, and OBS overlays is filtered through `SlurCensorService` (with leetspeak/spaced-evasion normalization and custom blocked words).

---

## Release Integrity

- Official GitHub Releases can be signed with Ed25519 via [Just Jade Launcher](https://github.com/JustJade2007/Jade-s-Launcher) (`JadeAdmin.exe`) using `jade-project.json` when `JADE_SIGNING_PRIVATE_KEY` is configured in repository secrets.

---

## Reporting a Vulnerability

If you discover a security vulnerability, **please do not post OAuth tokens, `ClientSecret` values, or personal credentials publicly**. Open a private GitHub Security Advisory on this repository (or contact the maintainer directly) with steps to reproduce.

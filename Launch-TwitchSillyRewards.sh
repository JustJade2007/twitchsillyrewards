#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

if [[ -x "$SCRIPT_DIR/dist/linux/TwitchSillyRewards" ]]; then
  exec "$SCRIPT_DIR/dist/linux/TwitchSillyRewards" "$@"
fi

if [[ -x "$SCRIPT_DIR/TwitchSillyRewards" ]]; then
  exec "$SCRIPT_DIR/TwitchSillyRewards" "$@"
fi

if [[ -x "$SCRIPT_DIR/dist/TwitchSillyRewards-x86_64.AppImage" ]]; then
  exec "$SCRIPT_DIR/dist/TwitchSillyRewards-x86_64.AppImage" "$@"
fi

if [[ -x "$SCRIPT_DIR/TwitchSillyRewards-x86_64.AppImage" ]]; then
  exec "$SCRIPT_DIR/TwitchSillyRewards-x86_64.AppImage" "$@"
fi

echo "Executable not found. Building Twitch Silly Rewards for Linux..."
bash "$SCRIPT_DIR/build.sh"

if [[ -x "$SCRIPT_DIR/dist/TwitchSillyRewards-x86_64.AppImage" ]]; then
  exec "$SCRIPT_DIR/dist/TwitchSillyRewards-x86_64.AppImage" "$@"
fi

if [[ -x "$SCRIPT_DIR/dist/linux/TwitchSillyRewards" ]]; then
  exec "$SCRIPT_DIR/dist/linux/TwitchSillyRewards" "$@"
fi

echo "Build failed. Please check that .NET 9 SDK is installed." >&2
exit 1

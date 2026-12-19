#!/usr/bin/env bash
set -euo pipefail

SKIP_TESTS=false
SKIP_APPIMAGE=false
VERSION=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --skip-tests)
      SKIP_TESTS=true
      shift
      ;;
    --skip-appimage)
      SKIP_APPIMAGE=true
      shift
      ;;
    --version)
      VERSION="$2"
      shift 2
      ;;
    *)
      echo "Unknown argument: $1" >&2
      exit 1
      ;;
  esac
done

echo "=== Twitch Silly Rewards (Linux x64) Build ==="

if [[ "$SKIP_TESTS" == "false" ]]; then
  echo "Running unit tests..."
  dotnet test tests/TwitchSillyRewards.Tests/TwitchSillyRewards.Tests.csproj -f net9.0 -c Release
fi

PUBLISH_ARGS=(
  publish
  src/TwitchSillyRewards/TwitchSillyRewards.csproj
  -f net9.0
  -c Release
  -r linux-x64
  --self-contained true
  -p:PublishSingleFile=true
  -p:IncludeNativeLibrariesForSelfExtract=true
  -o dist/linux
)

if [[ -n "$VERSION" ]]; then
  PUBLISH_ARGS+=("-p:Version=$VERSION")
fi

echo "Publishing standalone executable to dist/linux/TwitchSillyRewards..."
dotnet "${PUBLISH_ARGS[@]}"

rm -f dist/linux/TwitchSillyRewards.pdb
chmod +x dist/linux/TwitchSillyRewards
echo "Build complete: dist/linux/TwitchSillyRewards"

if [[ "$SKIP_APPIMAGE" == "false" ]]; then
  echo "Packaging AppImage to dist/TwitchSillyRewards-x86_64.AppImage..."
  APPDIR="dist/linux/AppDir"
  rm -rf "$APPDIR"
  mkdir -p "$APPDIR/usr/bin" "$APPDIR/usr/share/icons/hicolor/256x256/apps"

  cp dist/linux/TwitchSillyRewards "$APPDIR/usr/bin/TwitchSillyRewards"
  chmod +x "$APPDIR/usr/bin/TwitchSillyRewards"

  cp assets/logo.png "$APPDIR/twitch-silly-rewards.png"
  cp assets/logo.png "$APPDIR/usr/share/icons/hicolor/256x256/apps/twitch-silly-rewards.png"

  cat > "$APPDIR/twitch-silly-rewards.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=Twitch Silly Rewards
Comment=Local-first Twitch Channel Point redeemable effects
Exec=TwitchSillyRewards
Icon=twitch-silly-rewards
Categories=Utility;AudioVideo;
Terminal=false
EOF

  cat > "$APPDIR/AppRun" <<'EOF'
#!/usr/bin/env bash
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/TwitchSillyRewards" "$@"
EOF
  chmod +x "$APPDIR/AppRun"

  APPIMAGETOOL=""
  if command -v appimagetool >/dev/null 2>&1; then
    APPIMAGETOOL="$(command -v appimagetool)"
  elif [[ -x ".appimage-tools/appimagetool-x86_64.AppImage" ]]; then
    APPIMAGETOOL=".appimage-tools/appimagetool-x86_64.AppImage"
  else
    mkdir -p .appimage-tools
    APPIMAGETOOL=".appimage-tools/appimagetool-x86_64.AppImage"
    echo "Downloading appimagetool..."
    curl -fsSL -o "$APPIMAGETOOL" "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
    chmod +x "$APPIMAGETOOL"
  fi

  if [[ "$APPIMAGETOOL" == *.AppImage ]]; then
    ARCH=x86_64 "$APPIMAGETOOL" --appimage-extract-and-run "$APPDIR" dist/TwitchSillyRewards-x86_64.AppImage
  else
    ARCH=x86_64 "$APPIMAGETOOL" "$APPDIR" dist/TwitchSillyRewards-x86_64.AppImage
  fi

  chmod +x dist/TwitchSillyRewards-x86_64.AppImage
  rm -rf "$APPDIR"
  echo "AppImage complete: dist/TwitchSillyRewards-x86_64.AppImage"
fi

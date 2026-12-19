#!/usr/bin/env bash
set -euo pipefail

SKIP_TESTS=false
VERSION=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --skip-tests)
      SKIP_TESTS=true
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

param(
    [switch]$SkipTests,
    [string]$Version
)

$ErrorActionPreference = "Stop"

Write-Host "=== Twitch Silly Rewards Build ===" -ForegroundColor Magenta

if (-not $SkipTests) {
    Write-Host "Running unit tests..." -ForegroundColor Cyan
    dotnet test tests\TwitchSillyRewards.Tests\TwitchSillyRewards.Tests.csproj -c Release
    if ($LASTEXITCODE -ne 0) {
        throw "Unit tests failed."
    }
}

$publishArgs = @(
    "publish",
    "src\TwitchSillyRewards\TwitchSillyRewards.csproj",
    "-c", "Release",
    "-r", "win-x64",
    "--self-contained", "true",
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-o", "dist"
)

if ($Version) {
    $publishArgs += "-p:Version=$Version"
}

Write-Host "Publishing standalone executable to dist\TwitchSillyRewards.exe..." -ForegroundColor Cyan
& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) {
    throw "Publish failed."
}

if (Test-Path "dist\TwitchSillyRewards.pdb") {
    Remove-Item "dist\TwitchSillyRewards.pdb" -Force
}

Write-Host "Build complete: dist\TwitchSillyRewards.exe" -ForegroundColor Green

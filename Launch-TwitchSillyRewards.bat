@echo off
setlocal
cd /d "%~dp0"

if exist "%~dp0JadeUpdater.exe" (
    start "" "%~dp0JadeUpdater.exe"
    exit /b 0
)

if exist "%~dp0dist\JadeUpdater.exe" (
    start "" "%~dp0dist\JadeUpdater.exe"
    exit /b 0
)

if exist "%~dp0dist\TwitchSillyRewards.exe" (
    start "" "%~dp0dist\TwitchSillyRewards.exe"
    exit /b 0
)

if exist "%~dp0TwitchSillyRewards.exe" (
    start "" "%~dp0TwitchSillyRewards.exe"
    exit /b 0
)

echo Executable not found. Building Twitch Silly Rewards...
powershell -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if exist "%~dp0dist\TwitchSillyRewards.exe" (
    start "" "%~dp0dist\TwitchSillyRewards.exe"
    exit /b 0
)

echo Build failed. Please check that .NET 9 SDK is installed.
pause
exit /b 1

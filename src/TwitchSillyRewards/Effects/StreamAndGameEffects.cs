using System.Diagnostics;
using System.IO;
using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Effects;

public sealed class EndStreamOrShutdownEffect : IEffectExecutor
{
    public string EffectId => EffectIds.EndStreamOrShutdown;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        int countdown = Math.Clamp(context.Item.DurationSeconds, 3, 30);
        context.LogInfo($"Triggering {context.Item.Parsed.PowerMode} in {countdown}s (Emergency Stop to cancel)...");

        await Task.Delay(TimeSpan.FromSeconds(countdown), context.CancellationToken);

        switch (context.Item.Parsed.PowerMode)
        {
            case PowerActionMode.ShutdownPc:
                if (OperatingSystem.IsWindows())
                {
                    Process.Start(new ProcessStartInfo("shutdown", "/s /t 10 /c \"Redeemed on Twitch!\"")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                else
                {
                    Process.Start(new ProcessStartInfo("systemctl", "poweroff")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                break;

            case PowerActionMode.SleepPc:
                if (OperatingSystem.IsWindows())
                {
                    Process.Start(new ProcessStartInfo("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                else
                {
                    Process.Start(new ProcessStartInfo("systemctl", "suspend")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                break;

            case PowerActionMode.EndStream:
            default:
                string[] streamApps = ["obs64", "obs32", "obs", "Streamlabs OBS", "Streamlabs Desktop", "XSplit.Core"];
                foreach (var name in streamApps)
                {
                    foreach (var proc in Process.GetProcessesByName(name))
                    {
                        try
                        {
                            if (!proc.CloseMainWindow())
                            {
                                proc.Kill();
                            }
                        }
                        catch { }
                    }
                }
                break;
        }
    }
}

public sealed class TimeoutViewerEffect : IEffectExecutor
{
    public string EffectId => EffectIds.TimeoutViewer;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        var api = context.ApiService ?? throw new InvalidOperationException("Twitch API is not connected.");
        var targetLogin = context.Item.Parsed.TargetUsername;
        if (string.IsNullOrWhiteSpace(targetLogin))
        {
            throw new InvalidOperationException("No target username provided.");
        }

        var user = await api.GetUserByLoginAsync(targetLogin, context.CancellationToken)
            ?? throw new InvalidOperationException($"Twitch user \"@{targetLogin}\" was not found.");

        if (user.Id.Equals(context.Config.BroadcasterId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot timeout the broadcaster.");
        }

        if (await api.IsUserModeratorAsync(user.Id, context.CancellationToken))
        {
            throw new InvalidOperationException($"@{user.Login} is a Moderator and cannot be timed out.");
        }

        if (await api.IsUserVipAsync(user.Id, context.CancellationToken))
        {
            throw new InvalidOperationException($"@{user.Login} is a VIP and cannot be timed out.");
        }

        if (await api.IsUserSubscriberAsync(user.Id, context.CancellationToken))
        {
            throw new InvalidOperationException($"@{user.Login} is a Subscriber and cannot be timed out.");
        }

        var (ok, detail) = await api.TimeoutUserAsync(
            user.Id,
            context.Item.DurationSeconds,
            $"Redeemed by @{context.Item.Redemption.ViewerName}",
            context.CancellationToken);

        if (!ok)
        {
            throw new InvalidOperationException($"Twitch rejected timeout: {detail}");
        }
    }
}

public sealed class ChatModeChangeEffect : IEffectExecutor
{
    public string EffectId => EffectIds.ChatModeChange;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        var api = context.ApiService ?? throw new InvalidOperationException("Twitch API is not connected.");
        var mode = context.Item.Parsed.ChatMode;

        object enablePayload = mode switch
        {
            TwitchChatMode.EmoteOnly => new { emote_mode = true },
            TwitchChatMode.SubOnly => new { subscriber_mode = true },
            TwitchChatMode.FollowerOnly => new { follower_mode = true, follower_mode_duration = 10 },
            _ => new { emote_mode = true }
        };

        object disablePayload = mode switch
        {
            TwitchChatMode.EmoteOnly => new { emote_mode = false },
            TwitchChatMode.SubOnly => new { subscriber_mode = false },
            TwitchChatMode.FollowerOnly => new { follower_mode = false },
            _ => new { emote_mode = false }
        };

        var (ok, detail) = await api.UpdateChatSettingsAsync(enablePayload, context.CancellationToken);
        if (!ok)
        {
            throw new InvalidOperationException($"Failed to set chat mode: {detail}");
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            await api.UpdateChatSettingsAsync(disablePayload, CancellationToken.None);
        }
    }
}

public sealed class PlayAdsEffect : IEffectExecutor
{
    public string EffectId => EffectIds.PlayAds;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        var api = context.ApiService ?? throw new InvalidOperationException("Twitch API is not connected.");
        var (ok, detail) = await api.StartCommercialAsync(context.Item.Parsed.AdLengthSeconds, context.CancellationToken);
        if (!ok)
        {
            throw new InvalidOperationException($"Could not start ad break: {detail}");
        }
    }
}

public sealed class CloseGameEffect : IEffectExecutor
{
    public string EffectId => EffectIds.CloseGame;

    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "TwitchSillyRewards", "obs64", "obs32", "obs", "Streamlabs OBS", "Streamlabs Desktop",
        "discord", "discordptb", "discordcanary", "chrome", "chromium", "msedge", "firefox", "opera", "brave",
        "explorer", "devenv", "code", "windowsterminal", "powershell", "pwsh", "cmd", "conhost",
        "steam", "steamwebhelper", "epicgameslauncher", "eadesktop", "battlenet", "riotclientservices",
        "applicationframehost", "shellexperiencehost", "searchhost", "taskmgr", "svchost", "dwm",
        // Linux desktop, shell, audio, and system processes
        "systemd", "init", "bash", "zsh", "fish", "sh", "dash", "dbus-daemon", "dbus-broker",
        "Xorg", "Xwayland", "gnome-shell", "kwin_x11", "kwin_wayland", "plasmashell", "sway", "hyprland",
        "xfce4-session", "mate-session", "cinnamon", "pipewire", "wireplumber", "pulseaudio",
        "xdg-desktop-portal", "xdg-desktop-portal-gtk", "xdg-desktop-portal-kde",
        "gnome-terminal-server", "konsole", "kitty", "alacritty", "wezterm-gui", "dotnet"
    };

    private static readonly string[] KnownGamePathMarkers =
    [
        "\\steamapps\\common\\",
        "\\epic games\\",
        "\\riot games\\",
        "\\xboxgames\\",
        "\\ea games\\",
        "\\ubisoft\\",
        "\\gog galaxy\\games\\",
        "/.local/share/Steam/steamapps/common/",
        "/steamapps/common/",
        "/Games/",
        "/.wine/",
        "/proton"
    ];

    public static bool IsExcludedNonGameProcess(string processName) =>
        string.IsNullOrWhiteSpace(processName) || ExcludedProcessNames.Contains(processName);

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        await Task.Yield();
        var target = FindTargetGameProcess(context.Item.Effect.TargetGameProcessName)
            ?? throw new InvalidOperationException("No running game process was found to close.");

        context.LogInfo($"Closing game process: {target.ProcessName}");
        try
        {
            if (!target.CloseMainWindow())
            {
                target.Kill();
            }
            else if (!target.WaitForExit(2500))
            {
                target.Kill();
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to close {target.ProcessName}: {ex.Message}");
        }
    }

    private static Process? FindTargetGameProcess(string? configuredName)
    {
        if (!string.IsNullOrWhiteSpace(configuredName))
        {
            var clean = Path.GetFileNameWithoutExtension(configuredName.Trim());
            var explicitMatches = Process.GetProcessesByName(clean);
            if (explicitMatches.Length > 0)
            {
                return explicitMatches[0];
            }
        }

        var candidates = new List<(Process Proc, bool KnownGameDir, long Memory)>();
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (OperatingSystem.IsWindows() && proc.MainWindowHandle == 0)
                {
                    continue;
                }

                if (IsExcludedNonGameProcess(proc.ProcessName))
                {
                    continue;
                }

                string? path = null;
                try { path = proc.MainModule?.FileName; } catch { }

                bool inGameDir = !string.IsNullOrEmpty(path) &&
                    KnownGamePathMarkers.Any(m => path.Contains(m, StringComparison.OrdinalIgnoreCase));

                if (!OperatingSystem.IsWindows() && !inGameDir && proc.WorkingSet64 < 50 * 1024 * 1024)
                {
                    continue;
                }

                candidates.Add((proc, inGameDir, proc.WorkingSet64));
            }
            catch
            {
                // Access denied on system/protected processes
            }
        }

        return candidates
            .OrderByDescending(c => c.KnownGameDir)
            .ThenByDescending(c => c.Memory)
            .Select(c => c.Proc)
            .FirstOrDefault();
    }
}

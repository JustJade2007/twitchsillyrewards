using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace TwitchSillyRewards.Services;

public sealed class UpdateCheckSummary
{
    public bool Success { get; init; }
    public bool UpdateAvailable { get; init; }
    public string CurrentVersion { get; init; } = "0.1.0";
    public string LatestVersion { get; init; } = "0.1.0";
    public string ReleaseNotes { get; init; } = string.Empty;
    public string ReleaseUrl { get; init; } = string.Empty;
    public bool UsingJadeUpdater { get; init; }
    public string Message { get; init; } = string.Empty;
}

public sealed class UpdateService
{
    private const string Repo = "JustJade2007/twitchsillyrewards";
    private readonly HttpClient _http = new();

    public string CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "0.1.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public string? FindJadeUpdaterPath()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var baseDir = AppContext.BaseDirectory;
        var candidate = Path.Combine(baseDir, "JadeUpdater.exe");
        if (File.Exists(candidate)) return candidate;

        var parentCandidate = Path.Combine(Directory.GetParent(baseDir)?.FullName ?? baseDir, "JadeUpdater.exe");
        return File.Exists(parentCandidate) ? parentCandidate : null;
    }

    public async Task<UpdateCheckSummary> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        var jadeUpdater = FindJadeUpdaterPath();
        if (jadeUpdater != null)
        {
            try
            {
                var psi = new ProcessStartInfo(jadeUpdater, "--check --json")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    var output = await proc.StandardOutput.ReadToEndAsync(ct);
                    await proc.WaitForExitAsync(ct);
                    using var doc = JsonDocument.Parse(output);
                    var root = doc.RootElement;
                    bool available = root.TryGetProperty("updateAvailable", out var ua) && ua.GetBoolean();
                    string latest = root.TryGetProperty("latestRelease", out var lr) && lr.TryGetProperty("version", out var ver)
                        ? ver.GetString() ?? CurrentVersion
                        : CurrentVersion;

                    return new UpdateCheckSummary
                    {
                        Success = true,
                        UpdateAvailable = available,
                        CurrentVersion = CurrentVersion,
                        LatestVersion = latest,
                        UsingJadeUpdater = true,
                        ReleaseUrl = $"https://github.com/{Repo}/releases/latest",
                        Message = available ? $"Update v{latest} available via JadeUpdater." : "Up to date (verified by JadeUpdater)."
                    };
                }
            }
            catch
            {
                // Fall back to direct GitHub Releases check
            }
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
            req.Headers.Add("User-Agent", "TwitchSillyRewards");
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckSummary
                {
                    Success = false,
                    CurrentVersion = CurrentVersion,
                    Message = $"GitHub API returned {(int)resp.StatusCode}."
                };
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = (root.GetProperty("tag_name").GetString() ?? CurrentVersion).TrimStart('v', 'V');
            var body = root.TryGetProperty("body", out var b) ? b.GetString() ?? string.Empty : string.Empty;
            var htmlUrl = root.TryGetProperty("html_url", out var u) ? u.GetString() ?? string.Empty : string.Empty;

            bool newer = IsNewerSemVer(CurrentVersion, tag);
            return new UpdateCheckSummary
            {
                Success = true,
                UpdateAvailable = newer,
                CurrentVersion = CurrentVersion,
                LatestVersion = tag,
                ReleaseNotes = body,
                ReleaseUrl = htmlUrl,
                UsingJadeUpdater = false,
                Message = newer ? $"New version v{tag} is available!" : $"You are on the latest version (v{CurrentVersion})."
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckSummary
            {
                Success = false,
                CurrentVersion = CurrentVersion,
                Message = $"Update check failed: {ex.Message}"
            };
        }
    }

    public bool LaunchJadeUpdaterCommand(string args)
    {
        var path = FindJadeUpdaterPath();
        if (path == null)
        {
            return false;
        }

        Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = true });
        return true;
    }

    public static bool IsNewerSemVer(string current, string candidate)
    {
        if (!TryParseSemVer(current, out var cur) || !TryParseSemVer(candidate, out var cand))
        {
            return false;
        }

        if (cand.Major != cur.Major) return cand.Major > cur.Major;
        if (cand.Minor != cur.Minor) return cand.Minor > cur.Minor;
        return cand.Patch > cur.Patch;
    }

    private static bool TryParseSemVer(string raw, out (int Major, int Minor, int Patch) version)
    {
        version = default;
        var clean = raw.Trim().TrimStart('v', 'V').Split('-')[0];
        var parts = clean.Split('.');
        if (parts.Length < 3) return false;
        if (!int.TryParse(parts[0], out int maj) || !int.TryParse(parts[1], out int min) || !int.TryParse(parts[2], out int pat))
        {
            return false;
        }
        version = (maj, min, pat);
        return true;
    }
}

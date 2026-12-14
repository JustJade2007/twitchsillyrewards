using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Services.Twitch;

public sealed class TwitchApiService
{
    private readonly ConfigService _configService;
    private readonly TwitchAuthService _authService;
    private readonly HttpClient _http = new();

    public TwitchApiService(ConfigService configService, TwitchAuthService authService)
    {
        _configService = configService;
        _authService = authService;
    }

    private HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url, object? body = null)
    {
        var req = new HttpRequestMessage(method, url);
        var token = _authService.CurrentTokens?.AccessToken ?? string.Empty;
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("Client-Id", _configService.Current.ClientId.Trim());
        if (body != null)
        {
            var json = JsonSerializer.Serialize(body);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        return req;
    }

    public async Task<(string Id, string Login)?> GetCurrentUserAsync(CancellationToken ct = default)
    {
        using var req = CreateAuthorizedRequest(HttpMethod.Get, "https://api.twitch.tv/helix/users");
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        if (data.GetArrayLength() == 0)
        {
            return null;
        }

        var user = data[0];
        var id = user.GetProperty("id").GetString() ?? string.Empty;
        var login = user.GetProperty("login").GetString() ?? string.Empty;
        return (id, login);
    }

    public async Task<List<TwitchRewardInfo>> GetCustomRewardsAsync(bool onlyManageable = false, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        if (string.IsNullOrWhiteSpace(broadcasterId))
        {
            return [];
        }

        var url = $"https://api.twitch.tv/helix/channel_points/custom_rewards?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&only_manageable_rewards={onlyManageable.ToString().ToLowerInvariant()}";
        using var req = CreateAuthorizedRequest(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return [];
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var result = new List<TwitchRewardInfo>();
        foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            result.Add(new TwitchRewardInfo
            {
                Id = item.GetProperty("id").GetString() ?? string.Empty,
                Title = item.GetProperty("title").GetString() ?? string.Empty,
                Prompt = item.TryGetProperty("prompt", out var p) ? p.GetString() ?? string.Empty : string.Empty,
                Cost = item.GetProperty("cost").GetInt32(),
                IsEnabled = item.GetProperty("is_enabled").GetBoolean(),
                IsPaused = item.GetProperty("is_paused").GetBoolean(),
                IsUserInputRequired = item.GetProperty("is_user_input_required").GetBoolean(),
                IsAppManaged = onlyManageable
            });
        }
        return result;
    }

    public static bool ShouldRequireUserInput(EffectConfig effect) =>
        effect.AllowViewerChoice || effect.RequireViewerInput;

    public async Task<(List<TwitchRewardInfo> All, int LinkedCount)> SyncAndAutoLinkRewardsAsync(CancellationToken ct = default)
    {
        var all = await GetCustomRewardsAsync(onlyManageable: false, ct);
        var manageable = await GetCustomRewardsAsync(onlyManageable: true, ct);
        var linked = AutoLinkRewards(_configService.Current.Effects, all, manageable);
        _configService.Save();

        foreach (var effect in _configService.Current.Effects.Values.Where(e => e.IsAppManagedReward && !string.IsNullOrWhiteSpace(e.LinkedRewardId)))
        {
            var prompt = PromptBuilderService.BuildRewardPrompt(effect, _configService.Current.Sounds);
            await UpdateRewardPromptAndSettingsAsync(effect, prompt, ct);
        }

        return (all, linked);
    }

    public static int AutoLinkRewards(
        Dictionary<string, EffectConfig> effects,
        List<TwitchRewardInfo> allRewards,
        List<TwitchRewardInfo> manageableRewards)
    {
        var manageableIds = manageableRewards.Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var reward in allRewards)
        {
            reward.IsAppManaged = manageableIds.Contains(reward.Id);
        }

        int linkedCount = 0;
        var usedRewardIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Preserve existing valid links first
        foreach (var effect in effects.Values)
        {
            if (!string.IsNullOrWhiteSpace(effect.LinkedRewardId))
            {
                var existing = allRewards.FirstOrDefault(r => r.Id.Equals(effect.LinkedRewardId, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    effect.LinkedRewardTitle = existing.Title;
                    effect.IsAppManagedReward = existing.IsAppManaged;
                    usedRewardIds.Add(existing.Id);
                    linkedCount++;
                }
                else
                {
                    effect.LinkedRewardId = null;
                    effect.LinkedRewardTitle = null;
                    effect.IsAppManagedReward = false;
                }
            }
        }

        // Auto-link remaining unlinked effects by title/keywords (preferring app-managed)
        foreach (var effect in effects.Values.Where(e => string.IsNullOrWhiteSpace(e.LinkedRewardId)))
        {
            var match = FindBestMatchingReward(effect, allRewards.Where(r => !usedRewardIds.Contains(r.Id)));
            if (match != null)
            {
                effect.LinkedRewardId = match.Id;
                effect.LinkedRewardTitle = match.Title;
                effect.IsAppManagedReward = match.IsAppManaged;
                usedRewardIds.Add(match.Id);
                linkedCount++;
            }
        }

        return linkedCount;
    }

    private static TwitchRewardInfo? FindBestMatchingReward(EffectConfig effect, IEnumerable<TwitchRewardInfo> candidates)
    {
        var ordered = candidates.OrderByDescending(c => c.IsAppManaged).ToList();
        var exact = ordered.FirstOrDefault(c => c.Title.Equals(effect.DisplayName, StringComparison.OrdinalIgnoreCase));
        if (exact != null)
        {
            return exact;
        }

        foreach (var kw in effect.AutoLinkKeywords)
        {
            var hit = ordered.FirstOrDefault(c => c.Title.Contains(kw, StringComparison.OrdinalIgnoreCase));
            if (hit != null)
            {
                return hit;
            }
        }

        return null;
    }

    public async Task<TwitchRewardInfo?> CreateCustomRewardAsync(EffectConfig effect, string prompt, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        if (string.IsNullOrWhiteSpace(broadcasterId))
        {
            return null;
        }

        var url = $"https://api.twitch.tv/helix/channel_points/custom_rewards?broadcaster_id={Uri.EscapeDataString(broadcasterId)}";
        var body = new
        {
            title = effect.DisplayName.Length > 45 ? effect.DisplayName[..45] : effect.DisplayName,
            cost = Math.Max(1, effect.DefaultCost),
            prompt = PromptBuilderService.TruncateToTwitchLimit(prompt),
            is_enabled = true,
            is_user_input_required = ShouldRequireUserInput(effect),
            is_global_cooldown_enabled = effect.CooldownSeconds > 0,
            global_cooldown_seconds = Math.Max(0, effect.CooldownSeconds)
        };

        using var req = CreateAuthorizedRequest(HttpMethod.Post, url, body);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var item = doc.RootElement.GetProperty("data")[0];
        var created = new TwitchRewardInfo
        {
            Id = item.GetProperty("id").GetString() ?? string.Empty,
            Title = item.GetProperty("title").GetString() ?? string.Empty,
            Prompt = item.TryGetProperty("prompt", out var p) ? p.GetString() ?? string.Empty : string.Empty,
            Cost = item.GetProperty("cost").GetInt32(),
            IsEnabled = item.GetProperty("is_enabled").GetBoolean(),
            IsPaused = item.GetProperty("is_paused").GetBoolean(),
            IsUserInputRequired = item.GetProperty("is_user_input_required").GetBoolean(),
            IsAppManaged = true
        };

        effect.LinkedRewardId = created.Id;
        effect.LinkedRewardTitle = created.Title;
        effect.IsAppManagedReward = true;
        _configService.Save();
        return created;
    }

    public async Task<bool> UpdateRewardPromptAndSettingsAsync(EffectConfig effect, string prompt, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(effect.LinkedRewardId) || !effect.IsAppManagedReward)
        {
            return false;
        }

        var broadcasterId = _configService.Current.BroadcasterId;
        var url = $"https://api.twitch.tv/helix/channel_points/custom_rewards?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&id={Uri.EscapeDataString(effect.LinkedRewardId)}";
        var body = new
        {
            prompt = PromptBuilderService.TruncateToTwitchLimit(prompt),
            cost = Math.Max(1, effect.DefaultCost),
            is_user_input_required = ShouldRequireUserInput(effect),
            is_global_cooldown_enabled = effect.CooldownSeconds > 0,
            global_cooldown_seconds = Math.Max(0, effect.CooldownSeconds)
        };

        using var req = CreateAuthorizedRequest(HttpMethod.Patch, url, body);
        using var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<(bool Success, int StatusCode, string Detail)> DeleteCustomRewardAsync(EffectConfig effect, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        if (string.IsNullOrWhiteSpace(broadcasterId) || string.IsNullOrWhiteSpace(effect.LinkedRewardId))
        {
            return (false, 0, "Reward is not linked or Twitch is not connected.");
        }

        await _authService.EnsureValidTokenAsync(ct);

        var url = $"https://api.twitch.tv/helix/channel_points/custom_rewards?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&id={Uri.EscapeDataString(effect.LinkedRewardId)}";
        using var req = CreateAuthorizedRequest(HttpMethod.Delete, url);
        using var resp = await _http.SendAsync(req, ct);

        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized && await _authService.RefreshTokenAsync(ct))
        {
            using var retryReq = CreateAuthorizedRequest(HttpMethod.Delete, url);
            using var retryResp = await _http.SendAsync(retryReq, ct);
            if (retryResp.IsSuccessStatusCode)
            {
                ClearRewardLink(effect);
                return (true, (int)retryResp.StatusCode, string.Empty);
            }
            return (false, (int)retryResp.StatusCode, await retryResp.Content.ReadAsStringAsync(ct));
        }

        if (resp.IsSuccessStatusCode)
        {
            ClearRewardLink(effect);
            return (true, (int)resp.StatusCode, string.Empty);
        }

        return (false, (int)resp.StatusCode, await resp.Content.ReadAsStringAsync(ct));
    }

    private void ClearRewardLink(EffectConfig effect)
    {
        effect.LinkedRewardId = null;
        effect.LinkedRewardTitle = null;
        effect.IsAppManagedReward = false;
        _configService.Save();
    }

    public async Task<bool> SetRewardPausedAsync(string rewardId, bool isPaused, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        if (string.IsNullOrWhiteSpace(broadcasterId) || string.IsNullOrWhiteSpace(rewardId))
        {
            return false;
        }

        var url = $"https://api.twitch.tv/helix/channel_points/custom_rewards?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&id={Uri.EscapeDataString(rewardId)}";
        using var req = CreateAuthorizedRequest(HttpMethod.Patch, url, new { is_paused = isPaused });
        using var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<(bool Success, int StatusCode, string Detail)> UpdateRedemptionStatusAsync(string rewardId, string redemptionId, string status, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        if (string.IsNullOrWhiteSpace(broadcasterId) || string.IsNullOrWhiteSpace(rewardId) || string.IsNullOrWhiteSpace(redemptionId))
        {
            return (false, 0, "Missing broadcasterId, rewardId, or redemptionId.");
        }

        await _authService.EnsureValidTokenAsync(ct);

        var url = $"https://api.twitch.tv/helix/channel_points/custom_rewards/redemptions?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&reward_id={Uri.EscapeDataString(rewardId)}&id={Uri.EscapeDataString(redemptionId)}";
        using var req = CreateAuthorizedRequest(HttpMethod.Patch, url, new { status });
        using var resp = await _http.SendAsync(req, ct);

        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized && await _authService.RefreshTokenAsync(ct))
        {
            using var retryReq = CreateAuthorizedRequest(HttpMethod.Patch, url, new { status });
            using var retryResp = await _http.SendAsync(retryReq, ct);
            if (retryResp.IsSuccessStatusCode)
            {
                return (true, (int)retryResp.StatusCode, string.Empty);
            }
            var retryBody = await retryResp.Content.ReadAsStringAsync(ct);
            return (false, (int)retryResp.StatusCode, retryBody);
        }

        if (resp.IsSuccessStatusCode)
        {
            return (true, (int)resp.StatusCode, string.Empty);
        }

        var body = await resp.Content.ReadAsStringAsync(ct);
        return (false, (int)resp.StatusCode, body);
    }

    public async Task<List<RedemptionEventArgs>> GetUnfulfilledRedemptionsAsync(string rewardId, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        if (string.IsNullOrWhiteSpace(broadcasterId) || string.IsNullOrWhiteSpace(rewardId))
        {
            return [];
        }

        var url = $"https://api.twitch.tv/helix/channel_points/custom_rewards/redemptions?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&reward_id={Uri.EscapeDataString(rewardId)}&status=UNFULFILLED";
        using var req = CreateAuthorizedRequest(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return [];
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var list = new List<RedemptionEventArgs>();
        foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            list.Add(new RedemptionEventArgs
            {
                RedemptionId = item.GetProperty("id").GetString() ?? string.Empty,
                RewardId = rewardId,
                RewardTitle = item.GetProperty("reward").GetProperty("title").GetString() ?? string.Empty,
                ViewerName = item.GetProperty("user_name").GetString() ?? string.Empty,
                ViewerId = item.GetProperty("user_id").GetString() ?? string.Empty,
                RawUserInput = item.TryGetProperty("user_input", out var u) ? u.GetString() ?? string.Empty : string.Empty
            });
        }
        return list;
    }

    public async Task<bool> SendChatMessageAsync(string message, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        if (string.IsNullOrWhiteSpace(broadcasterId) || string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        var trimmed = message.Length > 500 ? message[..497] + "..." : message;
        var body = new
        {
            broadcaster_id = broadcasterId,
            sender_id = broadcasterId,
            message = trimmed
        };

        using var req = CreateAuthorizedRequest(HttpMethod.Post, "https://api.twitch.tv/helix/chat/messages", body);
        using var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> SubscribeEventSubRedemptionsAsync(string sessionId, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        if (string.IsNullOrWhiteSpace(broadcasterId) || string.IsNullOrWhiteSpace(sessionId))
        {
            return false;
        }

        var body = new
        {
            type = "channel.channel_points_custom_reward_redemption.add",
            version = "1",
            condition = new { broadcaster_user_id = broadcasterId },
            transport = new { method = "websocket", session_id = sessionId }
        };

        using var req = CreateAuthorizedRequest(HttpMethod.Post, "https://api.twitch.tv/helix/eventsub/subscriptions", body);
        using var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<(string Id, string Login)?> GetUserByLoginAsync(string login, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(login)) return null;
        var clean = login.Trim().TrimStart('@');
        var url = $"https://api.twitch.tv/helix/users?login={Uri.EscapeDataString(clean)}";
        using var req = CreateAuthorizedRequest(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        if (data.GetArrayLength() == 0) return null;

        var u = data[0];
        return (u.GetProperty("id").GetString() ?? string.Empty, u.GetProperty("login").GetString() ?? clean);
    }

    public async Task<bool> IsUserModeratorAsync(string userId, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        var url = $"https://api.twitch.tv/helix/moderation/moderators?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&user_id={Uri.EscapeDataString(userId)}";
        using var req = CreateAuthorizedRequest(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return false;
        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("data").GetArrayLength() > 0;
    }

    public async Task<bool> IsUserVipAsync(string userId, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        var url = $"https://api.twitch.tv/helix/channels/vips?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&user_id={Uri.EscapeDataString(userId)}";
        using var req = CreateAuthorizedRequest(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return false;
        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("data").GetArrayLength() > 0;
    }

    public async Task<bool> IsUserSubscriberAsync(string userId, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        var url = $"https://api.twitch.tv/helix/subscriptions?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&user_id={Uri.EscapeDataString(userId)}";
        using var req = CreateAuthorizedRequest(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return false;
        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("data").GetArrayLength() > 0;
    }

    public async Task<(bool Success, string Detail)> TimeoutUserAsync(string userId, int durationSeconds, string reason, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        var url = $"https://api.twitch.tv/helix/moderation/bans?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&moderator_id={Uri.EscapeDataString(broadcasterId)}";
        var body = new
        {
            data = new
            {
                user_id = userId,
                duration = Math.Clamp(durationSeconds, 1, 1209600),
                reason = string.IsNullOrWhiteSpace(reason) ? "Timed out via Channel Points" : reason
            }
        };

        using var req = CreateAuthorizedRequest(HttpMethod.Post, url, body);
        using var resp = await _http.SendAsync(req, ct);
        if (resp.IsSuccessStatusCode) return (true, string.Empty);
        return (false, await resp.Content.ReadAsStringAsync(ct));
    }

    public async Task<(bool Success, string Detail)> UpdateChatSettingsAsync(object settingsBody, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        var url = $"https://api.twitch.tv/helix/chat/settings?broadcaster_id={Uri.EscapeDataString(broadcasterId)}&moderator_id={Uri.EscapeDataString(broadcasterId)}";
        using var req = CreateAuthorizedRequest(HttpMethod.Patch, url, settingsBody);
        using var resp = await _http.SendAsync(req, ct);
        if (resp.IsSuccessStatusCode) return (true, string.Empty);
        return (false, await resp.Content.ReadAsStringAsync(ct));
    }

    public async Task<(bool Success, string Detail)> StartCommercialAsync(int lengthSeconds, CancellationToken ct = default)
    {
        var broadcasterId = _configService.Current.BroadcasterId;
        var body = new
        {
            broadcaster_id = broadcasterId,
            length = lengthSeconds
        };

        using var req = CreateAuthorizedRequest(HttpMethod.Post, "https://api.twitch.tv/helix/channels/commercial", body);
        using var resp = await _http.SendAsync(req, ct);
        if (resp.IsSuccessStatusCode) return (true, string.Empty);
        return (false, await resp.Content.ReadAsStringAsync(ct));
    }
}

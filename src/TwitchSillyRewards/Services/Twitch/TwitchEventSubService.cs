using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Services.Twitch;

public sealed class TwitchEventSubService : IDisposable
{
    private readonly TwitchApiService _apiService;
    private readonly TwitchAuthService _authService;
    private CancellationTokenSource? _cts;
    private ClientWebSocket? _ws;

    public bool IsConnected { get; private set; }
    public event Action<bool, string>? ConnectionChanged;
    public event Action<RedemptionEventArgs>? RedemptionReceived;

    public TwitchEventSubService(TwitchApiService apiService, TwitchAuthService authService)
    {
        _apiService = apiService;
        _authService = authService;
    }

    public void Start()
    {
        Stop();
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _ws?.Dispose();
        _ws = null;
        if (IsConnected)
        {
            IsConnected = false;
            ConnectionChanged?.Invoke(false, "Disconnected");
        }
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        var url = "wss://eventsub.wss.twitch.tv/ws";
        int backoffSeconds = 2;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!await _authService.EnsureValidTokenAsync(ct))
                {
                    ConnectionChanged?.Invoke(false, "Auth required");
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
                    continue;
                }

                using var ws = new ClientWebSocket();
                _ws = ws;
                await ws.ConnectAsync(new Uri(url), ct);
                backoffSeconds = 2;

                var buffer = new byte[16384];
                while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    using var ms = new System.IO.MemoryStream();
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await ws.ReceiveAsync(buffer, ct);
                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            break;
                        }
                        ms.Write(buffer, 0, result.Count);
                    } while (!result.EndOfMessage);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        break;
                    }

                    var json = Encoding.UTF8.GetString(ms.ToArray());
                    var reconnectUrl = await HandleMessageAsync(json, ct);
                    if (!string.IsNullOrEmpty(reconnectUrl))
                    {
                        url = reconnectUrl;
                        break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                IsConnected = false;
                ConnectionChanged?.Invoke(false, $"Reconnecting ({ex.Message})");
            }

            if (!ct.IsCancellationRequested)
            {
                IsConnected = false;
                await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), ct);
                backoffSeconds = Math.Min(30, backoffSeconds * 2);
                url = "wss://eventsub.wss.twitch.tv/ws";
            }
        }
    }

    private async Task<string?> HandleMessageAsync(string json, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var metadata = root.GetProperty("metadata");
        var messageType = metadata.GetProperty("message_type").GetString();
        var payload = root.GetProperty("payload");

        switch (messageType)
        {
            case "session_welcome":
            {
                var sessionId = payload.GetProperty("session").GetProperty("id").GetString() ?? string.Empty;
                var subscribed = await _apiService.SubscribeEventSubRedemptionsAsync(sessionId, ct);
                IsConnected = subscribed;
                ConnectionChanged?.Invoke(subscribed, subscribed ? "Connected (EventSub Live)" : "Subscription Failed");
                break;
            }

            case "session_reconnect":
            {
                return payload.GetProperty("session").GetProperty("reconnect_url").GetString();
            }

            case "notification":
            {
                var args = ParseRedemptionNotification(payload);
                if (args != null)
                {
                    RedemptionReceived?.Invoke(args);
                }
                break;
            }
        }

        return null;
    }

    public static RedemptionEventArgs? TryParseNotificationJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("metadata", out var metadata) ||
            !metadata.TryGetProperty("message_type", out var msgTypeProp) ||
            !string.Equals(msgTypeProp.GetString(), "notification", StringComparison.Ordinal))
        {
            return null;
        }

        if (!root.TryGetProperty("payload", out var payload))
        {
            return null;
        }

        return ParseRedemptionNotification(payload);
    }

    public static RedemptionEventArgs? ParseRedemptionNotification(JsonElement payload)
    {
        if (!payload.TryGetProperty("event", out var ev) ||
            !ev.TryGetProperty("reward", out var reward))
        {
            return null;
        }

        var redeemedAt = DateTimeOffset.UtcNow;
        if (ev.TryGetProperty("redeemed_at", out var raProp) &&
            DateTimeOffset.TryParse(
                raProp.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsedAt))
        {
            redeemedAt = parsedAt;
        }

        return new RedemptionEventArgs
        {
            RedemptionId = ev.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? string.Empty : string.Empty,
            RewardId = reward.TryGetProperty("id", out var rewardIdProp) ? rewardIdProp.GetString() ?? string.Empty : string.Empty,
            RewardTitle = reward.TryGetProperty("title", out var titleProp) ? titleProp.GetString() ?? string.Empty : string.Empty,
            RewardCost = reward.TryGetProperty("cost", out var costProp) && costProp.TryGetInt32(out var costVal) ? costVal : 0,
            ViewerId = ev.TryGetProperty("user_id", out var userIdProp) ? userIdProp.GetString() ?? string.Empty : string.Empty,
            ViewerLogin = ev.TryGetProperty("user_login", out var loginProp) ? loginProp.GetString() ?? string.Empty : string.Empty,
            ViewerName = ev.TryGetProperty("user_name", out var userNameProp) ? userNameProp.GetString() ?? string.Empty : string.Empty,
            RawUserInput = ev.TryGetProperty("user_input", out var u) ? u.GetString() ?? string.Empty : string.Empty,
            RedeemedAt = redeemedAt
        };
    }

    public void Dispose()
    {
        Stop();
    }
}

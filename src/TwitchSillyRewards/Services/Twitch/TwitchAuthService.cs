using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Services.Twitch;

public sealed class TwitchAuthService
{
    private static readonly string[] RequiredScopes =
    [
        "channel:read:redemptions",
        "channel:manage:redemptions",
        "user:write:chat",
        "chat:edit",
        "moderator:manage:banned_users",
        "channel:read:vips",
        "moderation:read",
        "channel:read:subscriptions",
        "moderator:manage:chat_settings",
        "channel:edit:commercial"
    ];

    private readonly ConfigService _configService;
    private readonly TokenStore _tokenStore;
    private readonly HttpClient _http = new();
    private TaskCompletionSource<(string? Code, string? State, string? Error)>? _pendingAuthTcs;
    private string? _expectedState;
    private string? _codeVerifier;

    public StoredTokens? CurrentTokens { get; private set; }
    public bool IsAuthenticated => CurrentTokens != null && !string.IsNullOrWhiteSpace(CurrentTokens.AccessToken);

    public event Action<bool>? AuthStateChanged;

    public TwitchAuthService(ConfigService configService, TokenStore tokenStore)
    {
        _configService = configService;
        _tokenStore = tokenStore;
        CurrentTokens = _tokenStore.Load();
    }

    public async Task<bool> EnsureValidTokenAsync(CancellationToken ct = default)
    {
        if (CurrentTokens == null || string.IsNullOrWhiteSpace(CurrentTokens.AccessToken))
        {
            return false;
        }

        if (CurrentTokens.ExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            return await ValidateTokenAsync(CurrentTokens.AccessToken, ct);
        }

        if (!string.IsNullOrWhiteSpace(CurrentTokens.RefreshToken))
        {
            return await RefreshTokenAsync(ct);
        }

        return await ValidateTokenAsync(CurrentTokens.AccessToken, ct);
    }

    public async Task<bool> ConnectInteractiveAsync(bool externalCallbackServerRunning, CancellationToken ct = default)
    {
        var cfg = _configService.Current;
        if (string.IsNullOrWhiteSpace(cfg.ClientId))
        {
            throw new InvalidOperationException("Twitch Client ID is required in Settings before connecting.");
        }

        _expectedState = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _codeVerifier = GenerateCodeVerifier();
        var codeChallenge = GenerateCodeChallenge(_codeVerifier);
        var redirectUri = $"http://localhost:{cfg.RedirectPort}/callback";
        var scopeStr = Uri.EscapeDataString(string.Join(" ", RequiredScopes));

        var authUrl =
            $"https://id.twitch.tv/oauth2/authorize" +
            $"?response_type=code" +
            $"&client_id={Uri.EscapeDataString(cfg.ClientId.Trim())}" +
            $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
            $"&scope={scopeStr}" +
            $"&state={_expectedState}" +
            $"&code_challenge={codeChallenge}" +
            $"&code_challenge_method=S256";

        _pendingAuthTcs = new TaskCompletionSource<(string?, string?, string?)>(TaskCreationOptions.RunContinuationsAsynchronously);

        HttpListener? tempListener = null;
        if (!externalCallbackServerRunning)
        {
            tempListener = new HttpListener();
            tempListener.Prefixes.Add($"http://localhost:{cfg.RedirectPort}/");
            tempListener.Start();
            _ = ListenOnceAsync(tempListener, ct);
        }

        try
        {
            Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMinutes(3));
            using var reg = timeoutCts.Token.Register(() => _pendingAuthTcs.TrySetCanceled());

            var (code, state, error) = await _pendingAuthTcs.Task;
            if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code))
            {
                return false;
            }

            if (!string.Equals(state, _expectedState, StringComparison.Ordinal))
            {
                return false;
            }

            return await ExchangeCodeForTokenAsync(code, redirectUri, ct);
        }
        finally
        {
            tempListener?.Stop();
            tempListener?.Close();
            _pendingAuthTcs = null;
        }
    }

    public bool TryCompleteCallback(string? code, string? state, string? error)
    {
        if (_pendingAuthTcs == null)
        {
            return false;
        }
        return _pendingAuthTcs.TrySetResult((code, state, error));
    }

    private async Task ListenOnceAsync(HttpListener listener, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && listener.IsListening)
            {
                var ctx = await listener.GetContextAsync();
                if (ctx.Request.Url?.AbsolutePath.Equals("/callback", StringComparison.OrdinalIgnoreCase) == true)
                {
                    var code = ctx.Request.QueryString["code"];
                    var state = ctx.Request.QueryString["state"];
                    var error = ctx.Request.QueryString["error"];

                    var html = string.IsNullOrWhiteSpace(error)
                        ? "<html><body style='background:#0E0E10;color:#EFEFF1;font-family:sans-serif;text-align:center;padding:60px'><h2>Twitch Connected!</h2><p>You can close this tab and return to Twitch Silly Rewards.</p></body></html>"
                        : $"<html><body style='background:#0E0E10;color:#FF4D4F;font-family:sans-serif;text-align:center;padding:60px'><h2>Authorization Failed</h2><p>{WebUtility.HtmlEncode(error)}</p></body></html>";

                    var bytes = Encoding.UTF8.GetBytes(html);
                    ctx.Response.ContentType = "text/html; charset=utf-8";
                    ctx.Response.ContentLength64 = bytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(bytes, ct);
                    ctx.Response.Close();

                    TryCompleteCallback(code, state, error);
                    break;
                }
                ctx.Response.StatusCode = 404;
                ctx.Response.Close();
            }
        }
        catch
        {
            // Listener stopped or cancelled
        }
    }

    private async Task<bool> ExchangeCodeForTokenAsync(string code, string redirectUri, CancellationToken ct)
    {
        var cfg = _configService.Current;
        var form = new Dictionary<string, string>
        {
            ["client_id"] = cfg.ClientId.Trim(),
            ["code"] = code,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = _codeVerifier ?? string.Empty
        };

        if (!string.IsNullOrWhiteSpace(cfg.ClientSecret))
        {
            form["client_secret"] = cfg.ClientSecret.Trim();
        }

        using var resp = await _http.PostAsync("https://id.twitch.tv/oauth2/token", new FormUrlEncodedContent(form), ct);
        if (!resp.IsSuccessStatusCode)
        {
            return false;
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        return SaveTokenResponse(json);
    }

    public async Task<bool> RefreshTokenAsync(CancellationToken ct = default)
    {
        var cfg = _configService.Current;
        if (CurrentTokens == null || string.IsNullOrWhiteSpace(CurrentTokens.RefreshToken) || string.IsNullOrWhiteSpace(cfg.ClientId))
        {
            return false;
        }

        var form = new Dictionary<string, string>
        {
            ["client_id"] = cfg.ClientId.Trim(),
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = CurrentTokens.RefreshToken
        };

        if (!string.IsNullOrWhiteSpace(cfg.ClientSecret))
        {
            form["client_secret"] = cfg.ClientSecret.Trim();
        }

        using var resp = await _http.PostAsync("https://id.twitch.tv/oauth2/token", new FormUrlEncodedContent(form), ct);
        if (!resp.IsSuccessStatusCode)
        {
            return false;
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        return SaveTokenResponse(json);
    }

    private bool SaveTokenResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("access_token", out var accessProp))
        {
            return false;
        }

        var access = accessProp.GetString() ?? string.Empty;
        var refresh = root.TryGetProperty("refresh_token", out var refProp) ? refProp.GetString() ?? string.Empty : string.Empty;
        var expiresIn = root.TryGetProperty("expires_in", out var expProp) ? expProp.GetInt32() : 3600;
        var scopes = new List<string>();
        if (root.TryGetProperty("scope", out var scopeProp) && scopeProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in scopeProp.EnumerateArray())
            {
                if (s.GetString() is { } str)
                {
                    scopes.Add(str);
                }
            }
        }

        CurrentTokens = new StoredTokens
        {
            AccessToken = access,
            RefreshToken = refresh,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(expiresIn),
            Scopes = scopes
        };
        _tokenStore.Save(CurrentTokens);
        AuthStateChanged?.Invoke(true);
        return true;
    }

    private async Task<bool> ValidateTokenAsync(string accessToken, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://id.twitch.tv/oauth2/validate");
        req.Headers.Add("Authorization", $"OAuth {accessToken}");
        using var resp = await _http.SendAsync(req, ct);
        if (resp.IsSuccessStatusCode)
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(CurrentTokens?.RefreshToken))
        {
            return await RefreshTokenAsync(ct);
        }

        return false;
    }

    public void Disconnect()
    {
        CurrentTokens = null;
        _tokenStore.Clear();
        AuthStateChanged?.Invoke(false);
    }

    private static string GenerateCodeVerifier()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Base64UrlEncode(bytes);
    }

    private static string GenerateCodeChallenge(string verifier)
    {
        var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Base64UrlEncode(bytes);
    }

    private static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}

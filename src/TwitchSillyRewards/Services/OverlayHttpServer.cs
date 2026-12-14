using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;
using TwitchSillyRewards.Services.Twitch;

namespace TwitchSillyRewards.Services;

public sealed class OverlayHttpServer : IDisposable
{
    private readonly ConfigService _configService;
    private readonly EffectQueueService _queueService;
    private readonly TwitchAuthService _authService;
    private readonly RedemptionFeedService _redemptionFeed;
    private readonly Func<bool> _isEventSubConnected;
    private readonly string _appVersion;
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;

    public bool IsRunning => _listener?.IsListening == true;

    public OverlayHttpServer(
        ConfigService configService,
        EffectQueueService queueService,
        TwitchAuthService authService,
        RedemptionFeedService redemptionFeed,
        Func<bool> isEventSubConnected,
        string appVersion)
    {
        _configService = configService;
        _queueService = queueService;
        _authService = authService;
        _redemptionFeed = redemptionFeed;
        _isEventSubConnected = isEventSubConnected;
        _appVersion = appVersion;
    }

    public void Start()
    {
        Stop();
        int port = _configService.Current.OverlayPort;
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://localhost:{port}/");
        _listener.Start();
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        try
        {
            _listener?.Stop();
            _listener?.Close();
        }
        catch
        {
            // Ignore shutdown errors
        }
        _listener = null;
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { IsListening: true })
        {
            try
            {
                var ctx = await _listener.GetContextAsync();
                _ = Task.Run(() => HandleRequestAsync(ctx), ct);
            }
            catch
            {
                if (ct.IsCancellationRequested) break;
            }
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath ?? "/";

            if (path.Equals("/callback", StringComparison.OrdinalIgnoreCase))
            {
                var code = ctx.Request.QueryString["code"];
                var state = ctx.Request.QueryString["state"];
                var error = ctx.Request.QueryString["error"];

                _authService.TryCompleteCallback(code, state, error);

                var html = string.IsNullOrWhiteSpace(error)
                    ? "<html><body style='background:#0E0E10;color:#EFEFF1;font-family:sans-serif;text-align:center;padding:60px'><h2>Twitch Connected!</h2><p>You can close this tab and return to Twitch Silly Rewards.</p></body></html>"
                    : $"<html><body style='background:#0E0E10;color:#FF4D4F;font-family:sans-serif;text-align:center;padding:60px'><h2>Authorization Failed</h2><p>{WebUtility.HtmlEncode(error)}</p></body></html>";

                await WriteResponseAsync(ctx.Response, "text/html; charset=utf-8", html);
                return;
            }

            if (path.Equals("/overlay/state", StringComparison.OrdinalIgnoreCase))
            {
                object snapshot = new { active = Array.Empty<object>(), queueCount = 0 };
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    snapshot = new
                    {
                        active = _queueService.ActiveItems.Select(a => new
                        {
                            name = a.Effect.DisplayName,
                            viewer = a.Redemption.ViewerName,
                            comment = a.Parsed.CensoredComment,
                            remaining = Math.Round(a.RemainingSeconds, 1),
                            duration = a.DurationSeconds
                        }).ToArray(),
                        queueCount = _queueService.PendingItems.Count
                    };
                });

                var json = JsonSerializer.Serialize(snapshot);
                await WriteResponseAsync(ctx.Response, "application/json; charset=utf-8", json);
                return;
            }

            if (path.Equals("/api/redemptions", StringComparison.OrdinalIgnoreCase))
            {
                if (!ctx.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    ctx.Response.Close();
                    return;
                }

                ctx.Response.StatusCode = 200;
                ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
                ctx.Response.Headers["Cache-Control"] = "no-store";

                var json = _redemptionFeed.BuildApiResponseJson(
                    _appVersion,
                    _configService.Current.BroadcasterLogin,
                    _isEventSubConnected());

                await WriteResponseAsync(ctx.Response, "application/json; charset=utf-8", json);
                return;
            }

            if (path.Equals("/overlay", StringComparison.OrdinalIgnoreCase))
            {
                await WriteResponseAsync(ctx.Response, "text/html; charset=utf-8", OverlayHtml);
                return;
            }

            ctx.Response.StatusCode = 404;
            ctx.Response.Close();
        }
        catch
        {
            try { ctx.Response.Close(); } catch { }
        }
    }

    private static async Task WriteResponseAsync(HttpListenerResponse resp, string contentType, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        resp.ContentType = contentType;
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes);
        resp.Close();
    }

    public void Dispose() => Stop();

    private const string OverlayHtml = """
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8" />
<style>
  body { margin: 0; padding: 16px; background: transparent; font-family: 'Segoe UI', sans-serif; color: #EFEFF1; }
  .stack { display: flex; flex-direction: column; gap: 10px; max-width: 360px; }
  .card {
    background: rgba(24, 24, 27, 0.88);
    border: 1px solid #9147FF;
    border-radius: 10px;
    padding: 12px 14px;
    box-shadow: 0 8px 24px rgba(0,0,0,0.45);
  }
  .row { display: flex; justify-content: space-between; align-items: center; font-weight: 700; font-size: 15px; }
  .timer { color: #00E676; font-variant-numeric: tabular-nums; }
  .meta { font-size: 12px; color: #ADADB8; margin-top: 4px; }
  .comment { font-size: 13px; color: #EFEFF1; margin-top: 4px; font-style: italic; }
  .bar-bg { height: 5px; background: #26262C; border-radius: 3px; margin-top: 8px; overflow: hidden; }
  .bar-fill { height: 100%; background: #9147FF; transition: width 0.2s linear; }
  .queue-pill {
    display: inline-block; background: rgba(24,24,27,0.85); border: 1px solid #26262C;
    border-radius: 999px; padding: 4px 10px; font-size: 12px; color: #ADADB8;
  }
</style>
</head>
<body>
<div id="root" class="stack"></div>
<script>
async function poll() {
  try {
    const res = await fetch('/overlay/state');
    const data = await res.json();
    const root = document.getElementById('root');
    root.innerHTML = '';
    for (const item of data.active) {
      const pct = item.duration > 0 ? Math.max(0, Math.min(100, (item.remaining / item.duration) * 100)) : 0;
      const card = document.createElement('div');
      card.className = 'card';
      card.innerHTML = `
        <div class="row"><span>${esc(item.name)}</span><span class="timer">${item.remaining.toFixed(1)}s</span></div>
        <div class="meta">Redeemed by @${esc(item.viewer)}</div>
        ${item.comment ? `<div class="comment">"${esc(item.comment)}"</div>` : ''}
        <div class="bar-bg"><div class="bar-fill" style="width:${pct}%"></div></div>
      `;
      root.appendChild(card);
    }
    if (data.queueCount > 0) {
      const pill = document.createElement('div');
      pill.className = 'queue-pill';
      pill.textContent = `+${data.queueCount} queued`;
      root.appendChild(pill);
    }
  } catch {}
}
function esc(s) {
  return String(s ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
}
setInterval(poll, 250);
poll();
</script>
</body>
</html>
""";
}

using System.Collections.ObjectModel;
using TwitchSillyRewards.Effects;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;
using TwitchSillyRewards.Platform;
using TwitchSillyRewards.Services.Twitch;

namespace TwitchSillyRewards.Services;

public sealed class EffectQueueService : IDisposable
{
    private readonly ConfigService _configService;
    private readonly TwitchApiService _apiService;
    private readonly SlurCensorService _censor;
    private readonly IInputHookManager _hookManager;
    private readonly EffectRegistry _registry = new();
    private readonly SemaphoreSlim _dispatchSignal = new(0);
    private readonly object _stateLock = new();
    private readonly CancellationTokenSource _serviceCts = new();
    private readonly Dictionary<string, DateTimeOffset> _lastTestTriggerUtc = new(StringComparer.OrdinalIgnoreCase);

    public TimeSpan TestCooldown { get; set; } = TimeSpan.FromSeconds(1.5);

    public ObservableCollection<QueuedEffectItem> ActiveItems { get; } = [];
    public ObservableCollection<QueuedEffectItem> PendingItems { get; } = [];
    public ObservableCollection<ActivityLogEntry> ActivityLog { get; } = [];

    public bool IsQueuePaused { get; set; }

    public event Action? StateChanged;

    public EffectQueueService(
        ConfigService configService,
        TwitchApiService apiService,
        SlurCensorService censor,
        IInputHookManager hookManager)
    {
        _configService = configService;
        _apiService = apiService;
        _censor = censor;
        _hookManager = hookManager;
        _hookManager.EmergencyStopTriggered += EmergencyStopAll;

        _ = Task.Run(() => WorkerLoopAsync(_serviceCts.Token));
        _ = Task.Run(() => CountdownLoopAsync(_serviceCts.Token));
    }

    public void Log(string level, string effectName, string viewerName, string comment, string message)
    {
        var entry = new ActivityLogEntry
        {
            Timestamp = DateTimeOffset.Now,
            Level = level,
            EffectName = effectName,
            ViewerName = viewerName,
            Comment = comment,
            Message = message
        };

        UiThread.InvokeAsync(() =>
        {
            ActivityLog.Insert(0, entry);
            while (ActivityLog.Count > 250)
            {
                ActivityLog.RemoveAt(ActivityLog.Count - 1);
            }
        });
    }

    public async Task HandleRedemptionAsync(RedemptionEventArgs args)
    {
        var cfg = _configService.Current;
        var effect = cfg.Effects.Values.FirstOrDefault(e =>
            (!string.IsNullOrWhiteSpace(e.LinkedRewardId) && e.LinkedRewardId.Equals(args.RewardId, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(args.RewardTitle) && e.DisplayName.Equals(args.RewardTitle, StringComparison.OrdinalIgnoreCase)));

        if (effect == null)
        {
            return;
        }

        // Check Master Enable & Effect Enable
        if (!cfg.MasterEnabled || !effect.Enabled)
        {
            await RefundWithMessageAsync(args, effect, cfg.RefundDisabledTemplate, "Effect disabled");
            return;
        }

        // Parse & validate viewer input
        var parseResult = ViewerInputParser.ParseForEffect(effect, args.RawUserInput, cfg, _censor);
        if (!parseResult.Success || parseResult.Value == null)
        {
            var msg = FormatTemplate(cfg.RefundInvalidFormatTemplate, args.ViewerName, effect.DisplayName, effect.DurationSeconds, parseResult.ErrorWithExample);
            await RefundWithCustomChatAsync(args, effect, msg, parseResult.ErrorWithExample);
            return;
        }

        var item = new QueuedEffectItem
        {
            Redemption = args,
            Effect = effect,
            Parsed = parseResult.Value,
            DurationSeconds = effect.DurationSeconds,
            RemainingSeconds = effect.DurationSeconds,
            Outcome = RedemptionOutcome.Queued
        };

        await UiThread.InvokeAsync(() =>
        {
            PendingItems.Add(item);
        });

        Log("Queued", effect.DisplayName, args.ViewerName, parseResult.Value.CensoredComment,
            $"Queued {effect.DisplayName} ({effect.DurationSeconds}s)");

        _dispatchSignal.Release();
        StateChanged?.Invoke();
    }

    public async Task TriggerTestEffectAsync(EffectConfig effect, string? testInput = null)
    {
        var args = new RedemptionEventArgs
        {
            RedemptionId = $"test-{Guid.NewGuid():N}",
            RewardId = effect.LinkedRewardId ?? string.Empty,
            RewardTitle = effect.DisplayName,
            ViewerName = "Streamer (Test)",
            RawUserInput = testInput ?? string.Empty,
            IsTest = true
        };

        var cfg = _configService.Current;
        var parseResult = ViewerInputParser.ParseForEffect(effect, args.RawUserInput, cfg, _censor);
        if (!parseResult.Success || parseResult.Value == null)
        {
            Log("Warning", effect.DisplayName, args.ViewerName, args.RawUserInput, $"Test input error: {parseResult.ErrorWithExample}");
            return;
        }

        lock (_stateLock)
        {
            var now = DateTimeOffset.UtcNow;
            if (_lastTestTriggerUtc.TryGetValue(effect.Id, out var last) && now - last < TestCooldown)
            {
                return;
            }
            _lastTestTriggerUtc[effect.Id] = now;
        }

        List<QueuedEffectItem> activeToRestart = [];
        bool hadPending = false;
        UiThread.Invoke(() =>
        {
            var pendingMatches = PendingItems
                .Where(x => x.Redemption.IsTest && x.Effect.Id.Equals(effect.Id, StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var p in pendingMatches)
            {
                PendingItems.Remove(p);
                hadPending = true;
            }

            activeToRestart.AddRange(ActiveItems.Where(x =>
                x.Redemption.IsTest && x.Effect.Id.Equals(effect.Id, StringComparison.OrdinalIgnoreCase)));
        });

        foreach (var active in activeToRestart)
        {
            active.Outcome = RedemptionOutcome.Refunded;
            active.CancellationSource.Cancel();
        }

        if (activeToRestart.Count > 0)
        {
            await Task.Delay(120);
        }

        var item = new QueuedEffectItem
        {
            Redemption = args,
            Effect = effect,
            Parsed = parseResult.Value,
            DurationSeconds = effect.DurationSeconds,
            RemainingSeconds = effect.DurationSeconds,
            Outcome = RedemptionOutcome.Queued
        };

        UiThread.Invoke(() => PendingItems.Add(item));
        var actionWord = (activeToRestart.Count > 0 || hadPending) ? "Restarted" : "Queued";
        Log("Test", effect.DisplayName, args.ViewerName, parseResult.Value.CensoredComment, $"{actionWord} test for {effect.DisplayName}");
        _dispatchSignal.Release();
        StateChanged?.Invoke();
    }

    public void CancelQueuedOrActive(Guid queueId)
    {
        QueuedEffectItem? target = null;
        UiThread.Invoke(() =>
        {
            target = ActiveItems.FirstOrDefault(x => x.QueueId == queueId)
                ?? PendingItems.FirstOrDefault(x => x.QueueId == queueId);

            if (target != null && PendingItems.Contains(target))
            {
                PendingItems.Remove(target);
            }
        });

        if (target != null)
        {
            target.Outcome = RedemptionOutcome.Refunded;
            target.CancellationSource.Cancel();
            if (!target.Redemption.IsTest)
            {
                _ = TryUpdateRedemptionStatusAsync(target.Effect, target.Redemption.RewardId, target.Redemption.RedemptionId, target.Redemption.ViewerName, "CANCELED");
            }
            Log("Cancelled", target.Effect.DisplayName, target.Redemption.ViewerName, target.Parsed.CensoredComment, "Cancelled by streamer");
            StateChanged?.Invoke();
        }
    }

    public void EmergencyStopAll()
    {
        List<QueuedEffectItem> toCancel = [];
        UiThread.Invoke(() =>
        {
            toCancel.AddRange(ActiveItems);
            toCancel.AddRange(PendingItems);
            PendingItems.Clear();
        });

        foreach (var item in toCancel)
        {
            item.Outcome = RedemptionOutcome.Refunded;
            item.CancellationSource.Cancel();
            if (!item.Redemption.IsTest)
            {
                _ = TryUpdateRedemptionStatusAsync(item.Effect, item.Redemption.RewardId, item.Redemption.RedemptionId, item.Redemption.ViewerName, "CANCELED");
            }
        }

        _hookManager.ResetAllModifiers();
        UiThread.InvokeAsync(ColorFilterEffect.ResetColorFilter);
        RotateScreenEffect.RestoreDisplayOrientation();

        Log("Emergency", "ALL EFFECTS", "Streamer", string.Empty, "Emergency Stop triggered! All hooks, filters, and queues reset.");
        StateChanged?.Invoke();
    }

    public async Task SweepOfflineRedemptionsAsync(CancellationToken ct = default)
    {
        var cfg = _configService.Current;
        if (!cfg.SweepOfflineRedemptionsOnStart)
        {
            return;
        }

        foreach (var effect in cfg.Effects.Values.Where(e => e.IsAppManagedReward && !string.IsNullOrWhiteSpace(e.LinkedRewardId)))
        {
            try
            {
                var unfulfilled = await _apiService.GetUnfulfilledRedemptionsAsync(effect.LinkedRewardId!, ct);
                foreach (var r in unfulfilled)
                {
                    await _apiService.UpdateRedemptionStatusAsync(r.RewardId, r.RedemptionId, "CANCELED", ct);
                    if (cfg.ChatAnnouncementsEnabled)
                    {
                        var msg = FormatTemplate(cfg.OfflineRefundTemplate, r.ViewerName, effect.DisplayName, effect.DurationSeconds, string.Empty);
                        await _apiService.SendChatMessageAsync(msg, ct);
                    }
                    Log("OfflineSweep", effect.DisplayName, r.ViewerName, _censor.Censor(r.RawUserInput), "Auto-refunded missed offline redemption.");
                }
            }
            catch
            {
                // Ignore individual reward sweep errors
            }
        }
    }

    public async Task SetAllManagedRewardsPausedAsync(bool paused)
    {
        var cfg = _configService.Current;
        foreach (var effect in cfg.Effects.Values.Where(e => e.IsAppManagedReward && !string.IsNullOrWhiteSpace(e.LinkedRewardId)))
        {
            try
            {
                await _apiService.SetRewardPausedAsync(effect.LinkedRewardId!, paused);
            }
            catch
            {
                // Best effort on shutdown/startup
            }
        }
    }

    private async Task WorkerLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _dispatchSignal.WaitAsync(250, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (IsQueuePaused)
            {
                continue;
            }

            QueuedEffectItem? next = null;
            await UiThread.InvokeAsync(() =>
            {
                if (PendingItems.Count == 0)
                {
                    return;
                }

                var mode = _configService.Current.QueueMode;
                if (mode == QueueMode.Sequential)
                {
                    if (ActiveItems.Count == 0)
                    {
                        next = PendingItems[0];
                        PendingItems.RemoveAt(0);
                    }
                }
                else
                {
                    var activeCategories = ActiveItems.Select(a => a.Effect.Category).ToHashSet();
                    next = PendingItems.FirstOrDefault(p => !activeCategories.Contains(p.Effect.Category));
                    if (next != null)
                    {
                        PendingItems.Remove(next);
                    }
                }
            });

            if (next != null)
            {
                _ = Task.Run(() => ExecuteItemAsync(next), ct);
            }
        }
    }

    private async Task ExecuteItemAsync(QueuedEffectItem item)
    {
        var executor = _registry.Get(item.Effect.Id);
        if (executor == null)
        {
            return;
        }

        item.Outcome = RedemptionOutcome.Running;
        item.StartedAt = DateTimeOffset.UtcNow;
        item.RemainingSeconds = item.DurationSeconds;

        await UiThread.InvokeAsync(() => ActiveItems.Add(item));
        StateChanged?.Invoke();

        var cfg = _configService.Current;
        if (cfg.PlayNotificationChime)
        {
            PlatformHelper.PlayNotificationChime();
        }

        if (!item.Redemption.IsTest && cfg.ChatAnnouncementsEnabled && !string.IsNullOrWhiteSpace(cfg.EffectStartTemplate))
        {
            var startMsg = FormatTemplate(cfg.EffectStartTemplate, item.Redemption.ViewerName, item.Effect.DisplayName, item.DurationSeconds, string.Empty);
            _ = _apiService.SendChatMessageAsync(startMsg);
        }

        Log("Started", item.Effect.DisplayName, item.Redemption.ViewerName, item.Parsed.CensoredComment,
            $"Running for {item.DurationSeconds}s");

        try
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_serviceCts.Token, item.CancellationSource.Token);
            var ctx = new EffectExecutionContext
            {
                Item = item,
                Config = cfg,
                HookManager = _hookManager,
                ApiService = _apiService,
                LogInfo = msg => Log("Info", item.Effect.DisplayName, item.Redemption.ViewerName, string.Empty, msg),
                CancellationToken = linkedCts.Token
            };

            await executor.ExecuteAsync(ctx);

            item.Outcome = RedemptionOutcome.Fulfilled;
            if (!item.Redemption.IsTest && item.Effect.AutoAcceptOnComplete)
            {
                bool fulfilled = await TryUpdateRedemptionStatusAsync(
                    item.Effect,
                    item.Redemption.RewardId,
                    item.Redemption.RedemptionId,
                    item.Redemption.ViewerName,
                    "FULFILLED");
                if (fulfilled)
                {
                    Log("Fulfilled", item.Effect.DisplayName, item.Redemption.ViewerName, item.Parsed.CensoredComment, "Completed and fulfilled on Twitch");
                }
            }
            else
            {
                Log("Fulfilled", item.Effect.DisplayName, item.Redemption.ViewerName, item.Parsed.CensoredComment, "Completed");
            }
        }
        catch (OperationCanceledException)
        {
            item.Outcome = RedemptionOutcome.Refunded;
        }
        catch (Exception ex)
        {
            item.Outcome = RedemptionOutcome.Failed;
            if (!item.Redemption.IsTest && item.Effect.AutoRefundOnFail)
            {
                await TryUpdateRedemptionStatusAsync(item.Effect, item.Redemption.RewardId, item.Redemption.RedemptionId, item.Redemption.ViewerName, "CANCELED");
                if (cfg.ChatAnnouncementsEnabled)
                {
                    await _apiService.SendChatMessageAsync($"@{item.Redemption.ViewerName} {ex.Message} Your points were refunded.");
                }
            }
            Log("Error", item.Effect.DisplayName, item.Redemption.ViewerName, item.Parsed.CensoredComment, $"Failed: {ex.Message}");
        }
        finally
        {
            await UiThread.InvokeAsync(() => ActiveItems.Remove(item));
            StateChanged?.Invoke();
            _dispatchSignal.Release();
        }
    }

    private async Task CountdownLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(200, ct);
                bool hasActive = false;
                await UiThread.InvokeAsync(() =>
                {
                    foreach (var active in ActiveItems)
                    {
                        hasActive = true;
                        if (active.StartedAt.HasValue)
                        {
                            var elapsed = (DateTimeOffset.UtcNow - active.StartedAt.Value).TotalSeconds;
                            active.RemainingSeconds = Math.Max(0, active.DurationSeconds - elapsed);
                        }
                    }
                });

                if (hasActive)
                {
                    StateChanged?.Invoke();
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RefundWithMessageAsync(RedemptionEventArgs args, EffectConfig effect, string template, string reason)
    {
        var msg = FormatTemplate(template, args.ViewerName, effect.DisplayName, effect.DurationSeconds, reason);
        await RefundWithCustomChatAsync(args, effect, msg, reason);
    }

    private async Task RefundWithCustomChatAsync(RedemptionEventArgs args, EffectConfig effect, string chatMessage, string logReason)
    {
        if (!args.IsTest)
        {
            await TryUpdateRedemptionStatusAsync(effect, args.RewardId, args.RedemptionId, args.ViewerName, "CANCELED");
        }

        if (!args.IsTest && _configService.Current.ChatAnnouncementsEnabled)
        {
            await _apiService.SendChatMessageAsync(chatMessage);
        }

        Log("Refunded", effect.DisplayName, args.ViewerName, _censor.Censor(args.RawUserInput), logReason);
    }

    private async Task<bool> TryUpdateRedemptionStatusAsync(EffectConfig effect, string rewardId, string redemptionId, string viewerName, string status)
    {
        var (success, statusCode, detail) = await _apiService.UpdateRedemptionStatusAsync(rewardId, redemptionId, status);
        if (success)
        {
            return true;
        }

        if (statusCode == 403)
        {
            Log("Warning", effect.DisplayName, viewerName, string.Empty,
                $"Twitch rejected {status} (403 Forbidden). Twitch only lets the app fulfill/refund rewards created by this app — click 'Create' on this effect to replace Dashboard rewards.");
        }
        else
        {
            Log("Warning", effect.DisplayName, viewerName, string.Empty,
                $"Twitch {status} failed (HTTP {statusCode}): {detail}");
        }

        return false;
    }

    private static string FormatTemplate(string template, string user, string effect, int duration, string error)
    {
        return template
            .Replace("{user}", user, StringComparison.OrdinalIgnoreCase)
            .Replace("{effect}", effect, StringComparison.OrdinalIgnoreCase)
            .Replace("{duration}", duration.ToString(), StringComparison.OrdinalIgnoreCase)
            .Replace("{error}", error, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        _hookManager.EmergencyStopTriggered -= EmergencyStopAll;
        _serviceCts.Cancel();
        _dispatchSignal.Dispose();
    }
}

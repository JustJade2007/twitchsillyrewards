namespace TwitchSillyRewards.Models;

public enum RedemptionOutcome
{
    Pending,
    Queued,
    Running,
    Fulfilled,
    Refunded,
    Failed
}

public sealed class TwitchRewardInfo
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Prompt { get; set; } = string.Empty;
    public int Cost { get; set; }
    public bool IsEnabled { get; set; }
    public bool IsPaused { get; set; }
    public bool IsUserInputRequired { get; set; }
    public bool IsAppManaged { get; set; }
}

public sealed class RedemptionEventArgs
{
    public string RedemptionId { get; set; } = string.Empty;
    public string RewardId { get; set; } = string.Empty;
    public string RewardTitle { get; set; } = string.Empty;
    public int RewardCost { get; set; }
    public string ViewerName { get; set; } = string.Empty;
    public string ViewerLogin { get; set; } = string.Empty;
    public string ViewerId { get; set; } = string.Empty;
    public string RawUserInput { get; set; } = string.Empty;
    public DateTimeOffset RedeemedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsTest { get; set; }
}

public sealed class ParsedEffectRequest
{
    public MouseAxisMode AxisMode { get; set; } = MouseAxisMode.Both;
    public List<int> TargetVirtualKeys { get; set; } = [];
    public List<string> TargetKeyNames { get; set; } = [];
    public int SwapKeyA { get; set; }
    public int SwapKeyB { get; set; }
    public string SwapKeyAName { get; set; } = string.Empty;
    public string SwapKeyBName { get; set; } = string.Empty;

    public WindowDisruptMode WindowMode { get; set; } = WindowDisruptMode.Minimize;
    public AudioEffectMode AudioAction { get; set; } = AudioEffectMode.SoundOnly;
    public SoundClipConfig? SelectedSound { get; set; }
    public string TtsText { get; set; } = string.Empty;

    public ColorFilterMode ColorMode { get; set; } = ColorFilterMode.Invert;
    public ScreenOverlayMode OverlayMode { get; set; } = ScreenOverlayMode.Flashbang;
    public BlurIntensityMode BlurMode { get; set; } = BlurIntensityMode.Heavy;
    public PopupMode PopupMode { get; set; } = PopupMode.FakeError;

    public string ErrorTitle { get; set; } = "System Warning";
    public string ErrorMessage { get; set; } = "An unexpected skill issue occurred.";
    public string ErrorButton { get; set; } = "OK";
    public string CensoredComment { get; set; } = string.Empty;

    public PowerActionMode PowerMode { get; set; } = PowerActionMode.EndStream;
    public string TargetUsername { get; set; } = string.Empty;
    public TwitchChatMode ChatMode { get; set; } = TwitchChatMode.EmoteOnly;
    public int AdLengthSeconds { get; set; } = 60;
}

public sealed class QueuedEffectItem
{
    public Guid QueueId { get; } = Guid.NewGuid();
    public RedemptionEventArgs Redemption { get; init; } = new();
    public EffectConfig Effect { get; init; } = new();
    public ParsedEffectRequest Parsed { get; init; } = new();
    public int DurationSeconds { get; init; }
    public DateTimeOffset EnqueuedAt { get; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public double RemainingSeconds { get; set; }
    public RedemptionOutcome Outcome { get; set; } = RedemptionOutcome.Queued;
    public CancellationTokenSource CancellationSource { get; } = new();
}

public sealed class ActivityLogEntry
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public string Level { get; init; } = "Info";
    public string EffectName { get; init; } = string.Empty;
    public string ViewerName { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

using System.Text.Json.Serialization;

namespace TwitchSillyRewards.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum QueueMode
{
    Sequential,
    CategoryParallel
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum HudCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight
}

public sealed class SoundClipConfig
{
    public string Name { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public int VolumePercent { get; set; } = 100;
}

public sealed class AppConfig
{
    [JsonIgnore]
    public string ClientId { get; set; } = string.Empty;

    [JsonIgnore]
    public string ClientSecret { get; set; } = string.Empty;

    public int RedirectPort { get; set; } = 8765;
    public string BroadcasterId { get; set; } = string.Empty;
    public string BroadcasterLogin { get; set; } = string.Empty;

    public bool MasterEnabled { get; set; } = true;
    public bool PauseRewardsOnClose { get; set; } = true;
    public bool SweepOfflineRedemptionsOnStart { get; set; } = true;
    public QueueMode QueueMode { get; set; } = QueueMode.Sequential;
    public string EmergencyStopHotkey { get; set; } = "Ctrl+Shift+Backspace";

    public int OverlayPort { get; set; } = 8765;
    public bool NativeHudEnabled { get; set; } = true;
    public HudCorner NativeHudCorner { get; set; } = HudCorner.TopRight;
    public double NativeHudScale { get; set; } = 1.0;
    public bool PlayNotificationChime { get; set; } = true;

    public bool ChatAnnouncementsEnabled { get; set; } = true;
    public string RefundDisabledTemplate { get; set; } = "@{user} \"{effect}\" is currently disabled — your points were refunded!";
    public string RefundInvalidFormatTemplate { get; set; } = "@{user} {error} Your points were refunded.";
    public string EffectStartTemplate { get; set; } = "@{user} triggered \"{effect}\" for {duration}s!";
    public string EffectEndTemplate { get; set; } = "\"{effect}\" triggered by @{user} has ended.";
    public string OfflineRefundTemplate { get; set; } = "@{user} \"{effect}\" was redeemed while the app was offline — your points were refunded!";

    public List<string> ProtectedKeys { get; set; } =
    [
        "Escape", "LWin", "RWin", "Alt", "LAlt", "RAlt", "F4", "Delete", "PrintScreen"
    ];

    public List<string> CustomBlockedWords { get; set; } = [];
    public List<SoundClipConfig> Sounds { get; set; } = [];
    public Dictionary<string, EffectConfig> Effects { get; set; } = EffectDefaults.CreateDefaultEffects();
}

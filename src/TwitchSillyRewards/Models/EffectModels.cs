using System.Text.Json.Serialization;

namespace TwitchSillyRewards.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EffectCategory
{
    Mouse,
    Keyboard,
    Window,
    Audio,
    Display,
    Chaos
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MouseAxisMode
{
    Both,
    X,
    Y
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WindowDisruptMode
{
    Minimize,
    AltTab
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AudioEffectMode
{
    ViewerChoice,
    SoundOnly,
    TtsOnly,
    MuteOnly
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ColorFilterMode
{
    Invert,
    Grayscale
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScreenOverlayMode
{
    Flashbang,
    Vignette,
    Dim
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BlurIntensityMode
{
    Heavy,
    Light
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PopupMode
{
    FakeError,
    DesktopGoose
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChaosMode
{
    WinKeySpam,
    VirtualController
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PowerActionMode
{
    EndStream,
    ShutdownPc,
    SleepPc,
    ViewerChoice
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TwitchChatMode
{
    EmoteOnly,
    SubOnly,
    FollowerOnly
}

public static class EffectIds
{
    public const string InvertMouse = "invert-mouse";
    public const string MouseSensitivityChaos = "mouse-sensitivity-chaos";
    public const string DisableKey = "disable-key";
    public const string SwapKeys = "swap-keys";
    public const string RandomInputs = "random-inputs";
    public const string WindowDisrupt = "window-disrupt";
    public const string AudioChaos = "audio-chaos";
    public const string ColorFilter = "color-filter";
    public const string RotateScreen = "rotate-screen";
    public const string ScreenOverlay = "screen-overlay";
    public const string BlurScreen = "blur-screen";
    public const string FakePopupOrGoose = "fake-popup-or-goose";
    public const string CapsLockOrController = "capslock-or-controller";
    public const string EndStreamOrShutdown = "end-stream-or-shutdown";
    public const string TimeoutViewer = "timeout-viewer";
    public const string ChatModeChange = "chat-mode-change";
    public const string PlayAds = "play-ads";
    public const string CloseGame = "close-game";
}

public sealed class EffectConfig
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public EffectCategory Category { get; set; }
    public bool Enabled { get; set; } = true;

    public string? LinkedRewardId { get; set; }
    public string? LinkedRewardTitle { get; set; }
    public bool IsAppManagedReward { get; set; }
    public List<string> AutoLinkKeywords { get; set; } = [];

    public int DefaultCost { get; set; } = 500;
    public int CooldownSeconds { get; set; } = 60;
    public int DurationSeconds { get; set; } = 30;
    public bool AllowViewerChoice { get; set; } = true;
    public bool RequireViewerInput { get; set; }
    public bool AutoAcceptOnComplete { get; set; } = true;
    public bool AutoRefundOnFail { get; set; } = true;

    // Mouse options
    public MouseAxisMode AxisMode { get; set; } = MouseAxisMode.Both;
    public double MinMultiplier { get; set; } = 0.25;
    public double MaxMultiplier { get; set; } = 3.0;
    public int IntervalMs { get; set; } = 1500;

    // Keyboard options
    public string DefaultKey { get; set; } = "Space";
    public string DefaultSwapKeyA { get; set; } = "W";
    public string DefaultSwapKeyB { get; set; } = "S";
    public string DefaultRandomKeys { get; set; } = "Space, R, C";

    // Window options
    public WindowDisruptMode WindowMode { get; set; } = WindowDisruptMode.Minimize;
    public int RepeatCount { get; set; } = 1;

    // Audio options
    public AudioEffectMode AudioMode { get; set; } = AudioEffectMode.ViewerChoice;
    public int VolumePercent { get; set; } = 85;
    public int MaxTtsLength { get; set; } = 180;

    // Display options
    public ColorFilterMode ColorMode { get; set; } = ColorFilterMode.Invert;
    public ScreenOverlayMode OverlayMode { get; set; } = ScreenOverlayMode.Flashbang;
    public double OverlayOpacity { get; set; } = 0.85;
    public BlurIntensityMode BlurMode { get; set; } = BlurIntensityMode.Heavy;

    // Popup / Goose options
    public PopupMode PopupMode { get; set; } = PopupMode.FakeError;
    public string DefaultErrorTitle { get; set; } = "System Warning";
    public string DefaultErrorMessage { get; set; } = "An unexpected skill issue occurred.";
    public string DefaultErrorButton { get; set; } = "OK";

    // Chaos & Stream/Game options
    public ChaosMode ChaosMode { get; set; } = ChaosMode.WinKeySpam;
    public PowerActionMode PowerMode { get; set; } = PowerActionMode.EndStream;
    public TwitchChatMode ChatMode { get; set; } = TwitchChatMode.EmoteOnly;
    public int AdLengthSeconds { get; set; } = 60;
    public string TargetGameProcessName { get; set; } = string.Empty;
}

public static class EffectDefaults
{
    public static Dictionary<string, EffectConfig> CreateDefaultEffects()
    {
        var list = new List<EffectConfig>
        {
            new()
            {
                Id = EffectIds.InvertMouse,
                DisplayName = "Invert Mouse X/Y",
                Description = "Inverts mouse movement axes.",
                Category = EffectCategory.Mouse,
                DurationSeconds = 60,
                DefaultCost = 500,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                AxisMode = MouseAxisMode.Both,
                AutoLinkKeywords = ["invert mouse", "invert", "mouse x", "mouse y"]
            },
            new()
            {
                Id = EffectIds.MouseSensitivityChaos,
                DisplayName = "Mouse DPI Chaos",
                Description = "Randomly spikes or drops mouse sensitivity.",
                Category = EffectCategory.Mouse,
                DurationSeconds = 30,
                DefaultCost = 400,
                AllowViewerChoice = false,
                MinMultiplier = 0.25,
                MaxMultiplier = 3.0,
                IntervalMs = 1500,
                AutoLinkKeywords = ["dpi", "sensitivity", "sens", "mouse speed"]
            },
            new()
            {
                Id = EffectIds.DisableKey,
                DisplayName = "Disable a Key",
                Description = "Temporarily blocks a keyboard key.",
                Category = EffectCategory.Keyboard,
                DurationSeconds = 30,
                DefaultCost = 500,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                DefaultKey = "Space",
                AutoLinkKeywords = ["disable key", "block key", "no space", "lock key"]
            },
            new()
            {
                Id = EffectIds.SwapKeys,
                DisplayName = "Swap Keys",
                Description = "Swaps two keyboard keys (e.g. B and A).",
                Category = EffectCategory.Keyboard,
                DurationSeconds = 30,
                DefaultCost = 600,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                DefaultSwapKeyA = "W",
                DefaultSwapKeyB = "S",
                AutoLinkKeywords = ["swap", "swap keys", "swap movement"]
            },
            new()
            {
                Id = EffectIds.RandomInputs,
                DisplayName = "Force Random Inputs",
                Description = "Randomly presses keys like jump, crouch, or reload.",
                Category = EffectCategory.Keyboard,
                DurationSeconds = 25,
                DefaultCost = 500,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                DefaultRandomKeys = "Space, R, C",
                IntervalMs = 1800,
                AutoLinkKeywords = ["random input", "force jump", "random key"]
            },
            new()
            {
                Id = EffectIds.WindowDisrupt,
                DisplayName = "Alt+Tab / Minimize",
                Description = "Minimizes the active window or triggers Alt+Tab.",
                Category = EffectCategory.Window,
                DurationSeconds = 3,
                DefaultCost = 800,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                WindowMode = WindowDisruptMode.Minimize,
                AutoLinkKeywords = ["alt+tab", "alt tab", "minimize"]
            },
            new()
            {
                Id = EffectIds.AudioChaos,
                DisplayName = "Sound / TTS / Mute",
                Description = "Plays a sound alert, reads TTS, or mutes audio.",
                Category = EffectCategory.Audio,
                DurationSeconds = 15,
                DefaultCost = 350,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                AudioMode = AudioEffectMode.ViewerChoice,
                VolumePercent = 85,
                MaxTtsLength = 180,
                AutoLinkKeywords = ["sound", "tts", "mute", "audio", "alert"]
            },
            new()
            {
                Id = EffectIds.ColorFilter,
                DisplayName = "Invert Colors / Grayscale",
                Description = "Applies a fullscreen color invert or grayscale filter.",
                Category = EffectCategory.Display,
                DurationSeconds = 30,
                DefaultCost = 400,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                ColorMode = ColorFilterMode.Invert,
                AutoLinkKeywords = ["invert color", "grayscale", "color filter"]
            },
            new()
            {
                Id = EffectIds.RotateScreen,
                DisplayName = "Rotate Screen 180°",
                Description = "Flips the primary display upside down temporarily.",
                Category = EffectCategory.Display,
                DurationSeconds = 20,
                DefaultCost = 1000,
                AllowViewerChoice = false,
                AutoLinkKeywords = ["rotate", "180", "upside down", "flip screen"]
            },
            new()
            {
                Id = EffectIds.ScreenOverlay,
                DisplayName = "Flashbang / Vignette / Dim",
                Description = "Overlays a flashbang, dark vignette, or screen dim.",
                Category = EffectCategory.Display,
                DurationSeconds = 10,
                DefaultCost = 450,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                OverlayMode = ScreenOverlayMode.Flashbang,
                OverlayOpacity = 0.85,
                AutoLinkKeywords = ["flashbang", "vignette", "brightness", "dim"]
            },
            new()
            {
                Id = EffectIds.BlurScreen,
                DisplayName = "Blur Screen",
                Description = OperatingSystem.IsWindows()
                    ? "Blurs the entire screen in real time."
                    : "Blurs the entire screen in real time (Windows only).",
                Category = EffectCategory.Display,
                Enabled = OperatingSystem.IsWindows(),
                DurationSeconds = 15,
                DefaultCost = 450,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                BlurMode = BlurIntensityMode.Heavy,
                AutoLinkKeywords = ["blur", "blur screen", "frosted", "blind"]
            },
            new()
            {
                Id = EffectIds.FakePopupOrGoose,
                DisplayName = OperatingSystem.IsWindows() ? "Fake Error / Desktop Goose" : "Fake Error Popup",
                Description = OperatingSystem.IsWindows()
                    ? "Spawns a custom Windows error popup or desktop goose."
                    : "Spawns a custom fake error popup.",
                Category = EffectCategory.Chaos,
                DurationSeconds = 20,
                DefaultCost = 600,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                PopupMode = PopupMode.FakeError,
                AutoLinkKeywords = OperatingSystem.IsWindows()
                    ? ["error", "popup", "goose", "desktop goose"]
                    : ["error", "popup"]
            },
            new()
            {
                Id = EffectIds.CapsLockOrController,
                DisplayName = "Windows Key Spam / Controller",
                Description = "Repeatedly presses the Windows key or cycles virtual controller.",
                Category = EffectCategory.Chaos,
                DurationSeconds = 20,
                DefaultCost = 400,
                AllowViewerChoice = false,
                ChaosMode = ChaosMode.WinKeySpam,
                IntervalMs = 450,
                AutoLinkKeywords = ["windows key", "win key", "start menu", "controller", "disconnect"]
            },
            new()
            {
                Id = EffectIds.EndStreamOrShutdown,
                DisplayName = "End Stream / Turn Off PC",
                Description = "Closes OBS/Streamlabs or shuts down the PC after a 5s countdown.",
                Category = EffectCategory.Chaos,
                Enabled = false,
                DurationSeconds = 5,
                DefaultCost = 50000,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                PowerMode = PowerActionMode.EndStream,
                AutoLinkKeywords = ["end stream", "shutdown", "turn off pc", "stop stream"]
            },
            new()
            {
                Id = EffectIds.TimeoutViewer,
                DisplayName = "Timeout a Viewer",
                Description = "Times out a viewer (never affects VIPs, Mods, or Subs).",
                Category = EffectCategory.Chaos,
                DurationSeconds = 60,
                DefaultCost = 2000,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                AutoLinkKeywords = ["timeout", "mute viewer", "banish"]
            },
            new()
            {
                Id = EffectIds.ChatModeChange,
                DisplayName = "Emote / Sub / Follower Only (10m)",
                Description = "Switches Twitch chat to Emote-only, Sub-only, or Follower-only for 10 minutes.",
                Category = EffectCategory.Chaos,
                DurationSeconds = 600,
                DefaultCost = 1500,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                ChatMode = TwitchChatMode.EmoteOnly,
                AutoLinkKeywords = ["emote only", "emoji only", "sub only", "follower only"]
            },
            new()
            {
                Id = EffectIds.PlayAds,
                DisplayName = "Play Ads",
                Description = "Runs a Twitch commercial break on the channel.",
                Category = EffectCategory.Chaos,
                DurationSeconds = 60,
                DefaultCost = 1000,
                AllowViewerChoice = true,
                RequireViewerInput = true,
                AdLengthSeconds = 60,
                AutoLinkKeywords = ["play ads", "run ads", "commercial", "ad break"]
            },
            new()
            {
                Id = EffectIds.CloseGame,
                DisplayName = "Close Game",
                Description = "Closes the currently running game (never closes OBS or browsers).",
                Category = EffectCategory.Window,
                DurationSeconds = 3,
                DefaultCost = 5000,
                AllowViewerChoice = false,
                AutoLinkKeywords = ["close game", "alt f4", "quit game", "kill game"]
            }
        };

        return list.ToDictionary(e => e.Id, e => e, StringComparer.OrdinalIgnoreCase);
    }
}

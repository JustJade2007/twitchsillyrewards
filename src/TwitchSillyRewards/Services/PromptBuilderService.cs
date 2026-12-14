using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Services;

public static class PromptBuilderService
{
    public const int TwitchMaxPromptLength = 200;

    public static string BuildRewardPrompt(EffectConfig effect, IReadOnlyList<SoundClipConfig> sounds)
    {
        string raw = effect.Id switch
        {
            EffectIds.InvertMouse => effect.AllowViewerChoice
                ? $"Inverts mouse for {effect.DurationSeconds}s. Type: X, Y, or Both (Ex: Both)"
                : $"Inverts mouse axes for {effect.DurationSeconds}s.",

            EffectIds.MouseSensitivityChaos => $"Randomly changes mouse sensitivity for {effect.DurationSeconds}s.",

            EffectIds.DisableKey => effect.AllowViewerChoice
                ? $"Disables a key for {effect.DurationSeconds}s. Format: <Key> (Ex: Space or R)"
                : $"Disables {effect.DefaultKey} for {effect.DurationSeconds}s.",

            EffectIds.SwapKeys => effect.AllowViewerChoice
                ? $"Swaps 2 keys for {effect.DurationSeconds}s. Format: <Key1> and <Key2> (Ex: B and A)"
                : $"Swaps {effect.DefaultSwapKeyA} and {effect.DefaultSwapKeyB} for {effect.DurationSeconds}s.",

            EffectIds.RandomInputs => effect.AllowViewerChoice
                ? $"Forces random key presses for {effect.DurationSeconds}s. Format: <K1>, <K2> (Ex: Space, R, C)"
                : $"Forces random key presses ({effect.DefaultRandomKeys}) for {effect.DurationSeconds}s.",

            EffectIds.WindowDisrupt => effect.AllowViewerChoice
                ? "Minimizes game or Alt+Tabs. Type: Minimize or AltTab (Ex: AltTab)"
                : $"Triggers {effect.WindowMode} on the active window.",

            EffectIds.AudioChaos => BuildAudioPrompt(effect, sounds),

            EffectIds.ColorFilter => effect.AllowViewerChoice
                ? $"Changes screen colors for {effect.DurationSeconds}s. Type: Invert or Grayscale"
                : $"Applies {effect.ColorMode} filter for {effect.DurationSeconds}s.",

            EffectIds.RotateScreen => $"Flips the screen 180 degrees for {effect.DurationSeconds}s.",

            EffectIds.ScreenOverlay => effect.AllowViewerChoice
                ? $"Screen effect for {effect.DurationSeconds}s. Type: Flashbang, Vignette, or Dim"
                : $"Applies {effect.OverlayMode} overlay for {effect.DurationSeconds}s.",

            EffectIds.BlurScreen => effect.AllowViewerChoice
                ? $"Blurs the screen for {effect.DurationSeconds}s. Type: Light or Heavy (Ex: Heavy)"
                : $"Blurs the screen ({effect.BlurMode}) for {effect.DurationSeconds}s.",

            EffectIds.FakePopupOrGoose => effect.AllowViewerChoice
                ? "Spawns a fake error or goose! Format: Title | Message | Button (or type goose)"
                : effect.PopupMode == PopupMode.DesktopGoose
                    ? $"Spawns a Desktop Goose for {effect.DurationSeconds}s."
                    : "Spawns a fake Windows error popup.",

            EffectIds.CapsLockOrController => effect.ChaosMode == ChaosMode.CapsLockSpam
                ? $"Rapidly spams Caps Lock for {effect.DurationSeconds}s."
                : $"Cycles virtual controller connection for {effect.DurationSeconds}s.",

            _ => effect.Description
        };

        return TruncateToTwitchLimit(raw);
    }

    private static string BuildAudioPrompt(EffectConfig effect, IReadOnlyList<SoundClipConfig> sounds)
    {
        var soundList = sounds.Count > 0
            ? string.Join(", ", sounds.Select(s => s.Name))
            : "none yet";

        return effect.AudioMode switch
        {
            AudioEffectMode.MuteOnly => $"Mutes stream PC audio for {effect.DurationSeconds}s.",
            AudioEffectMode.TtsOnly => "Reads your message via TTS. Format: <Message> (Ex: Watch out!)",
            AudioEffectMode.SoundOnly => $"Plays a sound! Pick one: {soundList}",
            _ => $"Audio chaos! Sounds: {soundList} | Or: mute | tts <msg>"
        };
    }

    public static string TruncateToTwitchLimit(string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= TwitchMaxPromptLength)
        {
            return text;
        }

        return text[..(TwitchMaxPromptLength - 3)] + "...";
    }
}

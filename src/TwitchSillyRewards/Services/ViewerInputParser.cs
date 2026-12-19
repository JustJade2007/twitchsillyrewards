using System.Text.RegularExpressions;
using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Services;

public sealed class ParseResult<T>
{
    public bool Success { get; init; }
    public T? Value { get; init; }
    public string ErrorWithExample { get; init; } = string.Empty;

    public static ParseResult<T> Ok(T value) => new() { Success = true, Value = value };
    public static ParseResult<T> Fail(string error) => new() { Success = false, ErrorWithExample = error };
}

public static partial class ViewerInputParser
{
    private static readonly Dictionary<string, (int Vk, string Display)> KeyMap = new(StringComparer.OrdinalIgnoreCase)
    {
        // Letters A-Z
        ["A"] = (0x41, "A"), ["B"] = (0x42, "B"), ["C"] = (0x43, "C"), ["D"] = (0x44, "D"),
        ["E"] = (0x45, "E"), ["F"] = (0x46, "F"), ["G"] = (0x47, "G"), ["H"] = (0x48, "H"),
        ["I"] = (0x49, "I"), ["J"] = (0x4A, "J"), ["K"] = (0x4B, "K"), ["L"] = (0x4C, "L"),
        ["M"] = (0x4D, "M"), ["N"] = (0x4E, "N"), ["O"] = (0x4F, "O"), ["P"] = (0x50, "P"),
        ["Q"] = (0x51, "Q"), ["R"] = (0x52, "R"), ["S"] = (0x53, "S"), ["T"] = (0x54, "T"),
        ["U"] = (0x55, "U"), ["V"] = (0x56, "V"), ["W"] = (0x57, "W"), ["X"] = (0x58, "X"),
        ["Y"] = (0x59, "Y"), ["Z"] = (0x5A, "Z"),

        // Digits 0-9
        ["0"] = (0x30, "0"), ["1"] = (0x31, "1"), ["2"] = (0x32, "2"), ["3"] = (0x33, "3"), ["4"] = (0x34, "4"),
        ["5"] = (0x35, "5"), ["6"] = (0x36, "6"), ["7"] = (0x37, "7"), ["8"] = (0x38, "8"), ["9"] = (0x39, "9"),

        // Common game/control keys
        ["SPACE"] = (0x20, "Space"), ["SPACEBAR"] = (0x20, "Space"),
        ["SHIFT"] = (0xA0, "Shift"), ["LSHIFT"] = (0xA0, "LShift"), ["RSHIFT"] = (0xA1, "RShift"),
        ["CTRL"] = (0xA2, "Ctrl"), ["CONTROL"] = (0xA2, "Ctrl"), ["LCTRL"] = (0xA2, "LCtrl"), ["RCTRL"] = (0xA3, "RCtrl"),
        ["ALT"] = (0xA4, "Alt"), ["LALT"] = (0xA4, "LAlt"), ["RALT"] = (0xA5, "RAlt"),
        ["TAB"] = (0x09, "Tab"),
        ["ENTER"] = (0x0D, "Enter"), ["RETURN"] = (0x0D, "Enter"),
        ["BACKSPACE"] = (0x08, "Backspace"),
        ["CAPSLOCK"] = (0x14, "CapsLock"), ["CAPS"] = (0x14, "CapsLock"),
        ["ESC"] = (0x1B, "Escape"), ["ESCAPE"] = (0x1B, "Escape"),
        ["UP"] = (0x26, "Up"), ["DOWN"] = (0x28, "Down"), ["LEFT"] = (0x25, "Left"), ["RIGHT"] = (0x27, "Right"),
        ["INSERT"] = (0x2D, "Insert"), ["DELETE"] = (0x2E, "Delete"), ["DEL"] = (0x2E, "Delete"),
        ["HOME"] = (0x24, "Home"), ["END"] = (0x23, "End"),
        ["PAGEUP"] = (0x21, "PageUp"), ["PAGEDOWN"] = (0x22, "PageDown"),
        ["LWIN"] = (0x5B, "LWin"), ["RWIN"] = (0x5C, "RWin"), ["WIN"] = (0x5B, "LWin"),
        ["PRINTSCREEN"] = (0x2C, "PrintScreen"),

        // Function keys
        ["F1"] = (0x70, "F1"), ["F2"] = (0x71, "F2"), ["F3"] = (0x72, "F3"), ["F4"] = (0x73, "F4"),
        ["F5"] = (0x74, "F5"), ["F6"] = (0x75, "F6"), ["F7"] = (0x76, "F7"), ["F8"] = (0x77, "F8"),
        ["F9"] = (0x78, "F9"), ["F10"] = (0x79, "F10"), ["F11"] = (0x7A, "F11"), ["F12"] = (0x7B, "F12")
    };

    public static bool TryResolveKey(string? token, IEnumerable<string>? protectedKeys, out int vk, out string display, out bool isProtected)
    {
        vk = 0;
        display = string.Empty;
        isProtected = false;

        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var cleaned = token.Trim().Trim('"', '\'', '.', '!');
        if (!KeyMap.TryGetValue(cleaned, out var found))
        {
            return false;
        }

        if (protectedKeys != null)
        {
            foreach (var p in protectedKeys)
            {
                if (KeyMap.TryGetValue(p.Trim(), out var pFound) && pFound.Vk == found.Vk)
                {
                    isProtected = true;
                    display = found.Display;
                    return false;
                }
            }
        }

        vk = found.Vk;
        display = found.Display;
        return true;
    }

    public static ParseResult<ParsedEffectRequest> ParseForEffect(
        EffectConfig effect,
        string? rawInput,
        AppConfig config,
        SlurCensorService censor)
    {
        var input = (rawInput ?? string.Empty).Trim();
        var censored = censor.Censor(input);

        return effect.Id switch
        {
            EffectIds.InvertMouse => ParseInvertMouse(effect, input, censored),
            EffectIds.DisableKey => ParseDisableKey(effect, input, config.ProtectedKeys, censored),
            EffectIds.SwapKeys => ParseSwapKeys(effect, input, config.ProtectedKeys, censored),
            EffectIds.RandomInputs => ParseRandomInputs(effect, input, config.ProtectedKeys, censored),
            EffectIds.WindowDisrupt => ParseWindowDisrupt(effect, input, censored),
            EffectIds.AudioChaos => ParseAudio(effect, input, config.Sounds, censor, censored),
            EffectIds.ColorFilter => ParseColorFilter(effect, input, censored),
            EffectIds.ScreenOverlay => ParseScreenOverlay(effect, input, censored),
            EffectIds.BlurScreen => ParseBlurScreen(effect, input, censored),
            EffectIds.FakePopupOrGoose => ParseFakePopupOrGoose(effect, input, censor, censored),
            EffectIds.EndStreamOrShutdown => ParseEndStreamOrShutdown(effect, input, censored),
            EffectIds.TimeoutViewer => ParseTimeoutViewer(input, censored),
            EffectIds.ChatModeChange => ParseChatModeChange(effect, input, censored),
            EffectIds.PlayAds => ParsePlayAds(effect, input, censored),
            _ => ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest { CensoredComment = censored })
        };
    }

    private static ParseResult<ParsedEffectRequest> ParseInvertMouse(EffectConfig effect, string input, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                AxisMode = effect.AxisMode,
                CensoredComment = censored
            });
        }

        var norm = input.Trim().ToLowerInvariant();
        MouseAxisMode? mode = norm switch
        {
            "x" or "horizontal" => MouseAxisMode.X,
            "y" or "vertical" => MouseAxisMode.Y,
            "both" or "xy" or "all" => MouseAxisMode.Both,
            _ => null
        };

        if (mode == null)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid axis. Format: X, Y, or Both (Example: \"Both\" or \"X\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            AxisMode = mode.Value,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseDisableKey(EffectConfig effect, string input, IEnumerable<string> protectedKeys, string censored)
    {
        var raw = (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
            ? effect.DefaultKey
            : input;

        if (string.IsNullOrWhiteSpace(raw) && effect.RequireViewerInput)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Missing key. Format: <Key> (Example: \"Space\" or \"R\")");
        }

        if (!TryResolveKey(raw, protectedKeys, out var vk, out var display, out var isProtected))
        {
            if (isProtected)
            {
                return ParseResult<ParsedEffectRequest>.Fail($"\"{display}\" is a protected key. Format: <Key> (Example: \"Space\" or \"R\")");
            }
            return ParseResult<ParsedEffectRequest>.Fail("Invalid key. Format: <Key> (Example: \"Space\" or \"R\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            TargetVirtualKeys = [vk],
            TargetKeyNames = [display],
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseSwapKeys(EffectConfig effect, string input, IEnumerable<string> protectedKeys, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            if (effect.AllowViewerChoice && effect.RequireViewerInput && string.IsNullOrWhiteSpace(input))
            {
                return ParseResult<ParsedEffectRequest>.Fail("Missing keys. Format: <Key1> and <Key2> (Example: \"B and A\" or \"W and S\")");
            }

            TryResolveKey(effect.DefaultSwapKeyA, protectedKeys, out var defVkA, out var defDispA, out _);
            TryResolveKey(effect.DefaultSwapKeyB, protectedKeys, out var defVkB, out var defDispB, out _);
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                SwapKeyA = defVkA,
                SwapKeyB = defVkB,
                SwapKeyAName = defDispA,
                SwapKeyBName = defDispB,
                CensoredComment = censored
            });
        }

        var parts = SwapSeparatorRegex().Split(input.Trim())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToArray();

        if (parts.Length != 2)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid format. Format: <Key1> and <Key2> (Example: \"B and A\" or \"W and S\")");
        }

        bool okA = TryResolveKey(parts[0], protectedKeys, out var vkA, out var dispA, out var protA);
        bool okB = TryResolveKey(parts[1], protectedKeys, out var vkB, out var dispB, out var protB);
        if (!okA || !okB)
        {
            if (protA || protB)
            {
                return ParseResult<ParsedEffectRequest>.Fail("One of those keys is protected. Format: <Key1> and <Key2> (Example: \"B and A\" or \"W and S\")");
            }
            return ParseResult<ParsedEffectRequest>.Fail("Invalid key name. Format: <Key1> and <Key2> (Example: \"B and A\" or \"W and S\")");
        }

        if (vkA == vkB)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Keys must be different. Format: <Key1> and <Key2> (Example: \"B and A\" or \"W and S\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            SwapKeyA = vkA,
            SwapKeyB = vkB,
            SwapKeyAName = dispA,
            SwapKeyBName = dispB,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseRandomInputs(EffectConfig effect, string input, IEnumerable<string> protectedKeys, string censored)
    {
        var raw = (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
            ? effect.DefaultRandomKeys
            : input;

        var parts = ListSeparatorRegex().Split(raw.Trim())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToArray();

        if (parts.Length == 0)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid format. Format: <Key1>, <Key2> (Example: \"Space, R, C\")");
        }

        var vks = new List<int>();
        var names = new List<string>();
        foreach (var part in parts)
        {
            if (!TryResolveKey(part, protectedKeys, out var vk, out var disp, out var isProtected))
            {
                var reason = isProtected ? $"\"{disp}\" is protected." : $"Unknown key \"{part}\".";
                return ParseResult<ParsedEffectRequest>.Fail($"{reason} Format: <Key1>, <Key2> (Example: \"Space, R, C\")");
            }

            if (!vks.Contains(vk))
            {
                vks.Add(vk);
                names.Add(disp);
            }
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            TargetVirtualKeys = vks,
            TargetKeyNames = names,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseWindowDisrupt(EffectConfig effect, string input, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                WindowMode = effect.WindowMode,
                CensoredComment = censored
            });
        }

        var norm = input.Trim().ToLowerInvariant().Replace("-", "").Replace(" ", "");
        WindowDisruptMode? mode = norm switch
        {
            "minimize" or "min" => WindowDisruptMode.Minimize,
            "alttab" or "tab" => WindowDisruptMode.AltTab,
            _ => null
        };

        if (mode == null)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid mode. Format: Minimize or AltTab (Example: \"AltTab\" or \"Minimize\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            WindowMode = mode.Value,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseAudio(
        EffectConfig effect,
        string input,
        List<SoundClipConfig> sounds,
        SlurCensorService censor,
        string censored)
    {
        var soundNamesList = sounds.Count > 0
            ? string.Join(", ", sounds.Select(s => s.Name))
            : "none configured";

        if (effect.AudioMode == AudioEffectMode.MuteOnly)
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                AudioAction = AudioEffectMode.MuteOnly,
                CensoredComment = censored
            });
        }

        if (effect.AudioMode == AudioEffectMode.TtsOnly)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return ParseResult<ParsedEffectRequest>.Fail("Missing TTS message. Format: <Message> (Example: \"Watch out behind you!\")");
            }

            var tts = TruncateTts(censor.Censor(input), effect.MaxTtsLength);
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                AudioAction = AudioEffectMode.TtsOnly,
                TtsText = tts,
                CensoredComment = tts
            });
        }

        if (effect.AudioMode == AudioEffectMode.SoundOnly)
        {
            if (sounds.Count == 0)
            {
                return ParseResult<ParsedEffectRequest>.Fail("No sound clips are configured on this stream yet.");
            }

            var match = FindSound(sounds, input);
            if (match == null)
            {
                var example = sounds[0].Name;
                return ParseResult<ParsedEffectRequest>.Fail($"Unknown sound. Available sounds: {soundNamesList} (Example: \"{example}\")");
            }

            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                AudioAction = AudioEffectMode.SoundOnly,
                SelectedSound = match,
                CensoredComment = censored
            });
        }

        // ViewerChoice mode: supports "mute", "tts <message>", or "<soundName>"
        if (string.IsNullOrWhiteSpace(input))
        {
            var exampleSound = sounds.Count > 0 ? sounds[0].Name : "tts hello";
            return ParseResult<ParsedEffectRequest>.Fail(
                $"Missing choice. Format: <sound>, mute, or tts <message>. Available sounds: {soundNamesList} (Example: \"{exampleSound}\")");
        }

        var trimmed = input.Trim();
        if (trimmed.Equals("mute", StringComparison.OrdinalIgnoreCase))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                AudioAction = AudioEffectMode.MuteOnly,
                CensoredComment = censored
            });
        }

        if (trimmed.StartsWith("tts ", StringComparison.OrdinalIgnoreCase))
        {
            var msg = trimmed[4..].Trim();
            if (string.IsNullOrWhiteSpace(msg))
            {
                return ParseResult<ParsedEffectRequest>.Fail("Missing TTS text. Format: tts <message> (Example: \"tts behind you!\")");
            }

            var tts = TruncateTts(censor.Censor(msg), effect.MaxTtsLength);
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                AudioAction = AudioEffectMode.TtsOnly,
                TtsText = tts,
                CensoredComment = tts
            });
        }

        var clip = FindSound(sounds, trimmed);
        if (clip != null)
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                AudioAction = AudioEffectMode.SoundOnly,
                SelectedSound = clip,
                CensoredComment = censored
            });
        }

        var ex = sounds.Count > 0 ? sounds[0].Name : "tts hello";
        return ParseResult<ParsedEffectRequest>.Fail(
            $"Unknown audio option. Available sounds: {soundNamesList} | Or use \"mute\" or \"tts <message>\" (Example: \"{ex}\")");
    }

    private static SoundClipConfig? FindSound(List<SoundClipConfig> sounds, string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var cleaned = input.Trim().Trim('"', '\'');
        return sounds.FirstOrDefault(s => s.Name.Equals(cleaned, StringComparison.OrdinalIgnoreCase));
    }

    private static string TruncateTts(string text, int maxLen)
    {
        if (maxLen <= 0 || text.Length <= maxLen)
        {
            return text;
        }
        return text[..maxLen];
    }

    private static ParseResult<ParsedEffectRequest> ParseColorFilter(EffectConfig effect, string input, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                ColorMode = effect.ColorMode,
                CensoredComment = censored
            });
        }

        var norm = input.Trim().ToLowerInvariant();
        ColorFilterMode? mode = norm switch
        {
            "invert" or "inverted" or "negative" => ColorFilterMode.Invert,
            "grayscale" or "greyscale" or "gray" or "grey" or "bw" => ColorFilterMode.Grayscale,
            _ => null
        };

        if (mode == null)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid filter. Format: Invert or Grayscale (Example: \"Invert\" or \"Grayscale\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            ColorMode = mode.Value,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseScreenOverlay(EffectConfig effect, string input, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                OverlayMode = effect.OverlayMode,
                CensoredComment = censored
            });
        }

        var norm = input.Trim().ToLowerInvariant();
        ScreenOverlayMode? mode = norm switch
        {
            "flashbang" or "flash" => ScreenOverlayMode.Flashbang,
            "vignette" or "tunnel" => ScreenOverlayMode.Vignette,
            "dim" or "dark" or "brightness" => ScreenOverlayMode.Dim,
            _ => null
        };

        if (mode == null)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid overlay. Format: Flashbang, Vignette, or Dim (Example: \"Flashbang\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            OverlayMode = mode.Value,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseBlurScreen(EffectConfig effect, string input, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                BlurMode = effect.BlurMode,
                CensoredComment = censored
            });
        }

        var norm = input.Trim().ToLowerInvariant();
        BlurIntensityMode? mode = norm switch
        {
            "heavy" or "strong" or "max" => BlurIntensityMode.Heavy,
            "light" or "soft" or "mild" => BlurIntensityMode.Light,
            _ => null
        };

        if (mode == null)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid blur mode. Format: Light or Heavy (Example: \"Heavy\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            BlurMode = mode.Value,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseFakePopupOrGoose(
        EffectConfig effect,
        string input,
        SlurCensorService censor,
        string censored)
    {
        if (OperatingSystem.IsWindows() && effect.PopupMode == PopupMode.DesktopGoose && (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input)))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                PopupMode = PopupMode.DesktopGoose,
                CensoredComment = censored
            });
        }

        if (effect.AllowViewerChoice && input.Trim().Equals("goose", StringComparison.OrdinalIgnoreCase))
        {
            if (!OperatingSystem.IsWindows())
            {
                return ParseResult<ParsedEffectRequest>.Fail("Desktop Goose is only available on Windows. Format: Title | Message | Button (Example: \"Error | Skill issue detected | OK\")");
            }

            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                PopupMode = PopupMode.DesktopGoose,
                CensoredComment = censored
            });
        }

        if (string.IsNullOrWhiteSpace(input))
        {
            if (effect.RequireViewerInput)
            {
                return ParseResult<ParsedEffectRequest>.Fail("Missing popup text. Format: Title | Message | Button (Example: \"Windows Error | Skill issue detected | OK\")");
            }

            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                PopupMode = effect.PopupMode,
                ErrorTitle = censor.Censor(effect.DefaultErrorTitle),
                ErrorMessage = censor.Censor(effect.DefaultErrorMessage),
                ErrorButton = censor.Censor(effect.DefaultErrorButton),
                CensoredComment = censored
            });
        }

        var separator = input.Contains('|') ? '|' : ';';
        var segments = input.Split(separator).Select(s => s.Trim()).ToArray();
        if (segments.Length != 3 || segments.Any(string.IsNullOrWhiteSpace))
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid format. Format: Title | Message | Button (Example: \"Windows Error | Skill issue detected | OK\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            PopupMode = PopupMode.FakeError,
            ErrorTitle = censor.Censor(segments[0]),
            ErrorMessage = censor.Censor(segments[1]),
            ErrorButton = censor.Censor(segments[2]),
            CensoredComment = censored
        });
    }

    [GeneratedRegex(@"^[A-Za-z0-9_]{2,25}$", RegexOptions.Compiled)]
    private static partial Regex TwitchUsernameRegex();

    private static ParseResult<ParsedEffectRequest> ParseEndStreamOrShutdown(EffectConfig effect, string input, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            var resolved = effect.PowerMode == PowerActionMode.ViewerChoice ? PowerActionMode.EndStream : effect.PowerMode;
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                PowerMode = resolved,
                CensoredComment = censored
            });
        }

        var norm = input.Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "");
        PowerActionMode? mode = norm switch
        {
            "endstream" or "stream" or "obs" or "stopstream" => PowerActionMode.EndStream,
            "shutdown" or "turnoff" or "turnoffpc" or "pc" => PowerActionMode.ShutdownPc,
            "sleep" => PowerActionMode.SleepPc,
            _ => null
        };

        if (mode == null)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid option. Format: EndStream or Shutdown (Example: \"EndStream\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            PowerMode = mode.Value,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseTimeoutViewer(string input, string censored)
    {
        var username = input.Trim().TrimStart('@');
        if (string.IsNullOrWhiteSpace(username) || !TwitchUsernameRegex().IsMatch(username))
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid username. Format: <username> (Example: \"someviewer\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            TargetUsername = username,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParseChatModeChange(EffectConfig effect, string input, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                ChatMode = effect.ChatMode,
                CensoredComment = censored
            });
        }

        var norm = input.Trim().ToLowerInvariant().Replace("-", "").Replace(" ", "");
        TwitchChatMode? mode = norm switch
        {
            "emote" or "emotes" or "emoji" or "emojis" or "emoteonly" or "emojionly" => TwitchChatMode.EmoteOnly,
            "sub" or "subs" or "subscriber" or "subonly" or "subscriberonly" => TwitchChatMode.SubOnly,
            "follow" or "follower" or "followers" or "followonly" or "followeronly" => TwitchChatMode.FollowerOnly,
            _ => null
        };

        if (mode == null)
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid chat mode. Format: Emote, Sub, or Follower (Example: \"Emote\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            ChatMode = mode.Value,
            CensoredComment = censored
        });
    }

    private static ParseResult<ParsedEffectRequest> ParsePlayAds(EffectConfig effect, string input, string censored)
    {
        if (!effect.AllowViewerChoice || string.IsNullOrWhiteSpace(input))
        {
            return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
            {
                AdLengthSeconds = effect.AdLengthSeconds,
                CensoredComment = censored
            });
        }

        var digits = new string(input.Where(char.IsDigit).ToArray());
        if (!int.TryParse(digits, out int len) || len is not (30 or 60 or 90 or 120 or 150 or 180))
        {
            return ParseResult<ParsedEffectRequest>.Fail("Invalid ad length. Format: 30, 60, 90, 120, 150, or 180 (Example: \"60\")");
        }

        return ParseResult<ParsedEffectRequest>.Ok(new ParsedEffectRequest
        {
            AdLengthSeconds = len,
            CensoredComment = censored
        });
    }

    [GeneratedRegex(@"\s*(?:<->|->|,|/|\band\b|\bwith\b|\s+)\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SwapSeparatorRegex();

    [GeneratedRegex(@"\s*(?:,|/|\band\b|\s+)\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ListSeparatorRegex();
}

namespace TwitchSillyRewards.Platform;

public static class LinuxKeyMap
{
    private static readonly Dictionary<int, string> VkToKeysym = new()
    {
        [0x08] = "BackSpace",
        [0x09] = "Tab",
        [0x0D] = "Return",
        [0x10] = "Shift_L",
        [0x11] = "Control_L",
        [0x12] = "Alt_L",
        [0x13] = "Pause",
        [0x14] = "Caps_Lock",
        [0x1B] = "Escape",
        [0x20] = "space",
        [0x21] = "Prior",
        [0x22] = "Next",
        [0x23] = "End",
        [0x24] = "Home",
        [0x25] = "Left",
        [0x26] = "Up",
        [0x27] = "Right",
        [0x28] = "Down",
        [0x2C] = "Print",
        [0x2D] = "Insert",
        [0x2E] = "Delete",
        [0x5B] = "Super_L",
        [0x5C] = "Super_R",
        [0x70] = "F1",
        [0x71] = "F2",
        [0x72] = "F3",
        [0x73] = "F4",
        [0x74] = "F5",
        [0x75] = "F6",
        [0x76] = "F7",
        [0x77] = "F8",
        [0x78] = "F9",
        [0x79] = "F10",
        [0x7A] = "F11",
        [0x7B] = "F12",
        [0xA0] = "Shift_L",
        [0xA1] = "Shift_R",
        [0xA2] = "Control_L",
        [0xA3] = "Control_R",
        [0xA4] = "Alt_L",
        [0xA5] = "Alt_R",
        [0xBA] = "semicolon",
        [0xBB] = "equal",
        [0xBC] = "comma",
        [0xBD] = "minus",
        [0xBE] = "period",
        [0xBF] = "slash",
        [0xC0] = "grave",
        [0xDB] = "bracketleft",
        [0xDC] = "backslash",
        [0xDD] = "bracketright",
        [0xDE] = "apostrophe"
    };

    public static string? ToX11Keysym(int vk)
    {
        if (VkToKeysym.TryGetValue(vk, out var mapped))
        {
            return mapped;
        }

        if (vk is >= 0x41 and <= 0x5A) // A-Z
        {
            return ((char)('a' + (vk - 0x41))).ToString();
        }

        if (vk is >= 0x30 and <= 0x39) // 0-9
        {
            return ((char)vk).ToString();
        }

        return null;
    }
}

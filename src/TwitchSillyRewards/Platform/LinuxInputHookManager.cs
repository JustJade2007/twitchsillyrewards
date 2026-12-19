using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using TwitchSillyRewards.Native;

namespace TwitchSillyRewards.Platform;

public sealed partial class LinuxInputHookManager : IInputHookManager
{
    private readonly object _lock = new();
    private readonly HashSet<int> _blockedKeys = [];
    private readonly Dictionary<int, int> _swappedKeys = [];
    private readonly Dictionary<int, string> _savedKeycodeLines = [];
    private readonly Dictionary<string, string> _savedMouseMatrices = [];
    private readonly Dictionary<string, string> _savedAccelSpeeds = [];

    private bool _invertX;
    private bool _invertY;
    private double _mouseMultiplier = 1.0;

    private Thread? _hotkeyThread;
    private volatile bool _hotkeyRunning;
    private nint _hotkeyDisplay;

    public event Action? EmergencyStopTriggered;

    public void EnsureHooksInstalled()
    {
        if (OperatingSystem.IsWindows() || _hotkeyRunning)
        {
            return;
        }

        var displayEnv = Environment.GetEnvironmentVariable("DISPLAY");
        if (string.IsNullOrWhiteSpace(displayEnv))
        {
            return;
        }

        _hotkeyRunning = true;
        _hotkeyThread = new Thread(RunX11EmergencyHotkeyLoop)
        {
            IsBackground = true,
            Name = "LinuxEmergencyHotkey"
        };
        _hotkeyThread.Start();
    }

    public void SetMouseInversion(bool invertX, bool invertY)
    {
        lock (_lock)
        {
            _invertX = invertX;
            _invertY = invertY;
        }

        _ = ApplyMouseMatrixAsync();
    }

    public void SetMouseMultiplier(double multiplier)
    {
        var clamped = Math.Clamp(multiplier, 0.1, 5.0);
        lock (_lock)
        {
            _mouseMultiplier = clamped;
        }

        _ = ApplyMouseSpeedAsync(clamped);
    }

    public void AddBlockedKey(int vk)
    {
        lock (_lock)
        {
            if (!_blockedKeys.Add(vk))
            {
                return;
            }
        }

        _ = ApplyKeyboardMappingsAsync();
    }

    public void RemoveBlockedKey(int vk)
    {
        lock (_lock)
        {
            _blockedKeys.Remove(vk);
        }

        _ = ApplyKeyboardMappingsAsync();
    }

    public void SetSwappedKeys(int vkA, int vkB)
    {
        lock (_lock)
        {
            _swappedKeys[vkA] = vkB;
            _swappedKeys[vkB] = vkA;
        }

        _ = ApplyKeyboardMappingsAsync();
    }

    public void RemoveSwappedKeys(int vkA, int vkB)
    {
        lock (_lock)
        {
            _swappedKeys.Remove(vkA);
            _swappedKeys.Remove(vkB);
        }

        _ = ApplyKeyboardMappingsAsync();
    }

    public void ResetAllModifiers()
    {
        List<string> keycodeLinesToRestore;
        Dictionary<string, string> matricesToRestore;
        Dictionary<string, string> accelsToRestore;

        lock (_lock)
        {
            _invertX = false;
            _invertY = false;
            _mouseMultiplier = 1.0;
            _blockedKeys.Clear();
            _swappedKeys.Clear();

            keycodeLinesToRestore = _savedKeycodeLines.Values.ToList();
            _savedKeycodeLines.Clear();

            matricesToRestore = new Dictionary<string, string>(_savedMouseMatrices);
            _savedMouseMatrices.Clear();

            accelsToRestore = new Dictionary<string, string>(_savedAccelSpeeds);
            _savedAccelSpeeds.Clear();
        }

        if (OperatingSystem.IsWindows())
        {
            return;
        }

        if (keycodeLinesToRestore.Count > 0 && PlatformHelper.IsCommandAvailable("xmodmap"))
        {
            foreach (var line in keycodeLinesToRestore)
            {
                RunSyncBestEffort("xmodmap", ["-e", line]);
            }
        }

        if ((matricesToRestore.Count > 0 || accelsToRestore.Count > 0) && PlatformHelper.IsCommandAvailable("xinput"))
        {
            foreach (var (id, val) in matricesToRestore)
            {
                var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 9)
                {
                    RunSyncBestEffort("xinput", ["set-prop", id, "Coordinate Transformation Matrix", .. parts]);
                }
            }

            foreach (var (id, val) in accelsToRestore)
            {
                RunSyncBestEffort("xinput", ["set-prop", id, "libinput Accel Speed", val]);
            }
        }
    }

    public void Dispose()
    {
        _hotkeyRunning = false;
        ResetAllModifiers();
    }

    private async Task ApplyMouseMatrixAsync()
    {
        if (OperatingSystem.IsWindows() || !PlatformHelper.IsCommandAvailable("xinput"))
        {
            return;
        }

        bool invX;
        bool invY;
        lock (_lock)
        {
            invX = _invertX;
            invY = _invertY;
        }

        try
        {
            var deviceIds = await GetPointerDeviceIdsAsync();
            foreach (var id in deviceIds)
            {
                if (!invX && !invY)
                {
                    string? saved = null;
                    lock (_lock)
                    {
                        if (_savedMouseMatrices.TryGetValue(id, out saved))
                        {
                            _savedMouseMatrices.Remove(id);
                        }
                    }

                    var parts = (saved ?? "1 0 0 0 1 0 0 0 1").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 9)
                    {
                        await PlatformHelper.RunCommandAsync("xinput", ["set-prop", id, "Coordinate Transformation Matrix", .. parts]);
                    }
                    continue;
                }

                lock (_lock)
                {
                    if (!_savedMouseMatrices.ContainsKey(id))
                    {
                        _savedMouseMatrices[id] = "1 0 0 0 1 0 0 0 1";
                    }
                }

                string sx = invX ? "-1" : "1";
                string sy = invY ? "-1" : "1";
                string tx = invX ? "1" : "0";
                string ty = invY ? "1" : "0";
                await PlatformHelper.RunCommandAsync(
                    "xinput",
                    ["set-prop", id, "Coordinate Transformation Matrix", sx, "0", tx, "0", sy, ty, "0", "0", "1"]);
            }
        }
        catch
        {
            // Best effort on X11; Wayland does not expose xinput matrices
        }
    }

    private async Task ApplyMouseSpeedAsync(double multiplier)
    {
        if (OperatingSystem.IsWindows() || !PlatformHelper.IsCommandAvailable("xinput"))
        {
            return;
        }

        try
        {
            var deviceIds = await GetPointerDeviceIdsAsync();
            double accel = Math.Clamp((multiplier - 1.0) * 0.5, -0.9, 0.9);
            string accelStr = accel.ToString("0.00", CultureInfo.InvariantCulture);

            foreach (var id in deviceIds)
            {
                lock (_lock)
                {
                    if (!_savedAccelSpeeds.ContainsKey(id))
                    {
                        _savedAccelSpeeds[id] = "0";
                    }
                }

                await PlatformHelper.RunCommandAsync("xinput", ["set-prop", id, "libinput Accel Speed", accelStr]);
            }
        }
        catch
        {
            // Ignore when device does not support libinput Accel Speed
        }
    }

    private static async Task<List<string>> GetPointerDeviceIdsAsync()
    {
        var (code, stdout, _) = await PlatformHelper.RunCommandAsync("xinput", ["list"]);
        var ids = new List<string>();
        if (code != 0 || string.IsNullOrWhiteSpace(stdout))
        {
            return ids;
        }

        foreach (var line in stdout.Split('\n'))
        {
            if (!line.Contains("slave  pointer", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("XTEST", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var match = IdRegex().Match(line);
            if (match.Success)
            {
                ids.Add(match.Groups[1].Value);
            }
        }

        return ids;
    }

    private async Task ApplyKeyboardMappingsAsync()
    {
        if (OperatingSystem.IsWindows() || !PlatformHelper.IsCommandAvailable("xmodmap"))
        {
            return;
        }

        HashSet<int> blocked;
        Dictionary<int, int> swapped;
        lock (_lock)
        {
            blocked = [.. _blockedKeys];
            swapped = new Dictionary<int, int>(_swappedKeys);
        }

        try
        {
            var (code, stdout, _) = await PlatformHelper.RunCommandAsync("xmodmap", ["-pke"]);
            if (code != 0)
            {
                return;
            }

            var keycodeBySym = new Dictionary<string, (int Keycode, string FullLine)>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawLine in stdout.Split('\n'))
            {
                var line = rawLine.Trim();
                var m = KeycodeLineRegex().Match(line);
                if (!m.Success) continue;

                int kc = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                var syms = m.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (syms.Length > 0 && !keycodeBySym.ContainsKey(syms[0]))
                {
                    keycodeBySym[syms[0]] = (kc, line);
                }
            }

            // Restore any previously modified keycodes first if no longer active
            List<string> toRestore = [];
            lock (_lock)
            {
                foreach (var (kc, origLine) in _savedKeycodeLines.ToList())
                {
                    bool stillBlocked = blocked.Any(vk =>
                        LinuxKeyMap.ToX11Keysym(vk) is { } sym &&
                        keycodeBySym.TryGetValue(sym, out var info) &&
                        info.Keycode == kc);
                    bool stillSwapped = swapped.Keys.Any(vk =>
                        LinuxKeyMap.ToX11Keysym(vk) is { } sym &&
                        keycodeBySym.TryGetValue(sym, out var info) &&
                        info.Keycode == kc);

                    if (!stillBlocked && !stillSwapped)
                    {
                        toRestore.Add(origLine);
                        _savedKeycodeLines.Remove(kc);
                    }
                }
            }

            foreach (var line in toRestore)
            {
                await PlatformHelper.RunCommandAsync("xmodmap", ["-e", line]);
            }

            foreach (var vk in blocked)
            {
                var sym = LinuxKeyMap.ToX11Keysym(vk);
                if (sym == null || !keycodeBySym.TryGetValue(sym, out var info)) continue;

                lock (_lock)
                {
                    _savedKeycodeLines.TryAdd(info.Keycode, info.FullLine);
                }

                await PlatformHelper.RunCommandAsync("xmodmap", ["-e", $"keycode {info.Keycode} = NoSymbol"]);
            }

            foreach (var (vkFrom, vkTo) in swapped)
            {
                var symFrom = LinuxKeyMap.ToX11Keysym(vkFrom);
                var symTo = LinuxKeyMap.ToX11Keysym(vkTo);
                if (symFrom == null || symTo == null) continue;
                if (!keycodeBySym.TryGetValue(symFrom, out var infoFrom)) continue;

                lock (_lock)
                {
                    _savedKeycodeLines.TryAdd(infoFrom.Keycode, infoFrom.FullLine);
                }

                await PlatformHelper.RunCommandAsync("xmodmap", ["-e", $"keycode {infoFrom.Keycode} = {symTo}"]);
            }
        }
        catch
        {
            // Best effort on X11
        }
    }

    private static void RunSyncBestEffort(string cmd, IEnumerable<string> args)
    {
        try
        {
            PlatformHelper.RunCommandAsync(cmd, args, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch { }
    }

    private void RunX11EmergencyHotkeyLoop()
    {
        try
        {
            _hotkeyDisplay = XOpenDisplay(nint.Zero);
            if (_hotkeyDisplay == nint.Zero)
            {
                return;
            }

            var root = XDefaultRootWindow(_hotkeyDisplay);
            int keycode = XKeysymToKeycode(_hotkeyDisplay, 0xFF08); // XK_BackSpace
            if (keycode == 0)
            {
                return;
            }

            // ControlMask = 4, ShiftMask = 1; grab with LockMask (2) and Mod2Mask (16) variants
            uint baseMods = 4u | 1u;
            uint[] extraMasks = [0u, 2u, 16u, 18u];
            foreach (var extra in extraMasks)
            {
                XGrabKey(_hotkeyDisplay, keycode, baseMods | extra, root, true, 1, 1);
            }

            var ev = Marshal.AllocHGlobal(192);
            try
            {
                while (_hotkeyRunning)
                {
                    if (XPending(_hotkeyDisplay) > 0)
                    {
                        XNextEvent(_hotkeyDisplay, ev);
                        int type = Marshal.ReadInt32(ev, 0);
                        if (type == 2) // KeyPress
                        {
                            EmergencyStopTriggered?.Invoke();
                        }
                    }
                    else
                    {
                        Thread.Sleep(40);
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(ev);
                XCloseDisplay(_hotkeyDisplay);
                _hotkeyDisplay = nint.Zero;
            }
        }
        catch
        {
            // Ignore if X11 is unavailable (e.g. Wayland or headless)
        }
    }

    [GeneratedRegex(@"id=(\d+)")]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"^keycode\s+(\d+)\s*=\s*(.+)$")]
    private static partial Regex KeycodeLineRegex();

    [DllImport("libX11.so.6")]
    private static extern nint XOpenDisplay(nint display);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(nint display);

    [DllImport("libX11.so.6")]
    private static extern nint XDefaultRootWindow(nint display);

    [DllImport("libX11.so.6")]
    private static extern int XKeysymToKeycode(nint display, nuint keysym);

    [DllImport("libX11.so.6")]
    private static extern int XGrabKey(nint display, int keycode, uint modifiers, nint grabWindow, bool ownerEvents, int pointerMode, int keyboardMode);

    [DllImport("libX11.so.6")]
    private static extern int XPending(nint display);

    [DllImport("libX11.so.6")]
    private static extern int XNextEvent(nint display, nint eventReturn);
}

#if WINDOWS
using System.Diagnostics;
using System.Runtime.InteropServices;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Services;

namespace TwitchSillyRewards.Native;

public sealed class GlobalInputHookManager : IInputHookManager
{
    private readonly object _lock = new();
    private nint _keyboardHook;
    private nint _mouseHook;
    private NativeInterop.LowLevelProc? _keyboardProc;
    private NativeInterop.LowLevelProc? _mouseProc;

    private bool _invertX;
    private bool _invertY;
    private double _mouseMultiplier = 1.0;
    private bool _hasLastCursor;
    private int _lastCursorX;
    private int _lastCursorY;
    private bool _isSettingCursor;

    private readonly HashSet<int> _blockedKeys = [];
    private readonly Dictionary<int, int> _swappedKeys = [];

    public event Action? EmergencyStopTriggered;

    public void EnsureHooksInstalled()
    {
        UiThread.Invoke(() =>
        {
            if (_keyboardHook != 0 && _mouseHook != 0)
            {
                return;
            }

            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;
            nint hMod = NativeInterop.GetModuleHandle(curModule?.ModuleName);

            _keyboardProc ??= KeyboardHookCallback;
            _mouseProc ??= MouseHookCallback;

            if (_keyboardHook == 0)
            {
                _keyboardHook = NativeInterop.SetWindowsHookEx(NativeInterop.WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
            }

            if (_mouseHook == 0)
            {
                _mouseHook = NativeInterop.SetWindowsHookEx(NativeInterop.WH_MOUSE_LL, _mouseProc, hMod, 0);
            }
        });
    }

    public void SetMouseInversion(bool invertX, bool invertY)
    {
        lock (_lock)
        {
            _invertX = invertX;
            _invertY = invertY;
            _hasLastCursor = false;
        }
    }

    public void SetMouseMultiplier(double multiplier)
    {
        lock (_lock)
        {
            _mouseMultiplier = Math.Clamp(multiplier, 0.1, 5.0);
            _hasLastCursor = false;
        }
    }

    public void AddBlockedKey(int vk)
    {
        lock (_lock)
        {
            _blockedKeys.Add(vk);
        }
    }

    public void RemoveBlockedKey(int vk)
    {
        lock (_lock)
        {
            _blockedKeys.Remove(vk);
        }
    }

    public void SetSwappedKeys(int vkA, int vkB)
    {
        lock (_lock)
        {
            _swappedKeys[vkA] = vkB;
            _swappedKeys[vkB] = vkA;
        }
    }

    public void RemoveSwappedKeys(int vkA, int vkB)
    {
        lock (_lock)
        {
            _swappedKeys.Remove(vkA);
            _swappedKeys.Remove(vkB);
        }
    }

    public void ResetAllModifiers()
    {
        lock (_lock)
        {
            _invertX = false;
            _invertY = false;
            _mouseMultiplier = 1.0;
            _hasLastCursor = false;
            _blockedKeys.Clear();
            _swappedKeys.Clear();
        }
    }

    private nint KeyboardHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<NativeInterop.KBDLLHOOKSTRUCT>(lParam);

            // Never intercept our own injected keys
            if (info.dwExtraInfo == NativeInterop.InjectedTag)
            {
                return NativeInterop.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
            }

            int vk = (int)info.vkCode;
            bool isKeyDown = wParam == NativeInterop.WM_KEYDOWN || wParam == NativeInterop.WM_SYSKEYDOWN;
            bool isKeyUp = wParam == NativeInterop.WM_KEYUP || wParam == NativeInterop.WM_SYSKEYUP;

            // Global Emergency Stop: Ctrl + Shift + Backspace
            if (isKeyDown && vk == 0x08) // Backspace
            {
                bool ctrl = (NativeInterop.GetAsyncKeyState(0x11) & 0x8000) != 0;
                bool shift = (NativeInterop.GetAsyncKeyState(0x10) & 0x8000) != 0;
                if (ctrl && shift)
                {
                    ResetAllModifiers();
                    Task.Run(() => EmergencyStopTriggered?.Invoke());
                    return 1;
                }
            }

            bool blocked;
            int swappedTarget = 0;
            bool hasSwap;

            lock (_lock)
            {
                blocked = _blockedKeys.Contains(vk);
                hasSwap = _swappedKeys.TryGetValue(vk, out swappedTarget);
            }

            if (blocked)
            {
                return 1;
            }

            if (hasSwap && (isKeyDown || isKeyUp))
            {
                NativeInterop.SendKeyState(swappedTarget, isKeyDown);
                return 1;
            }
        }

        return NativeInterop.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private nint MouseHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0 && wParam == NativeInterop.WM_MOUSEMOVE)
        {
            var info = Marshal.PtrToStructure<NativeInterop.MSLLHOOKSTRUCT>(lParam);
            if (_isSettingCursor || info.dwExtraInfo == NativeInterop.InjectedTag)
            {
                return NativeInterop.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            }

            bool invertX;
            bool invertY;
            double mult;
            lock (_lock)
            {
                invertX = _invertX;
                invertY = _invertY;
                mult = _mouseMultiplier;
            }

            if (invertX || invertY || Math.Abs(mult - 1.0) > 0.01)
            {
                if (!_hasLastCursor)
                {
                    _lastCursorX = info.pt.x;
                    _lastCursorY = info.pt.y;
                    _hasLastCursor = true;
                    return NativeInterop.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                }

                int dx = info.pt.x - _lastCursorX;
                int dy = info.pt.y - _lastCursorY;

                if (dx != 0 || dy != 0)
                {
                    double newDx = (invertX ? -dx : dx) * mult;
                    double newDy = (invertY ? -dy : dy) * mult;

                    int targetX = _lastCursorX + (int)Math.Round(newDx);
                    int targetY = _lastCursorY + (int)Math.Round(newDy);

                    int screenW = System.Windows.Forms.SystemInformation.VirtualScreen.Width;
                    int screenH = System.Windows.Forms.SystemInformation.VirtualScreen.Height;
                    int screenL = System.Windows.Forms.SystemInformation.VirtualScreen.Left;
                    int screenT = System.Windows.Forms.SystemInformation.VirtualScreen.Top;

                    targetX = Math.Clamp(targetX, screenL, screenL + screenW - 1);
                    targetY = Math.Clamp(targetY, screenT, screenT + screenH - 1);

                    _lastCursorX = targetX;
                    _lastCursorY = targetY;

                    _isSettingCursor = true;
                    try
                    {
                        NativeInterop.SetCursorPos(targetX, targetY);
                    }
                    finally
                    {
                        _isSettingCursor = false;
                    }
                    return 1;
                }
            }
        }

        return NativeInterop.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        ResetAllModifiers();
        if (_keyboardHook != 0)
        {
            NativeInterop.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = 0;
        }
        if (_mouseHook != 0)
        {
            NativeInterop.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = 0;
        }
    }
}
#endif

#if !WINDOWS
using System.Runtime.InteropServices;

namespace TwitchSillyRewards.Platform;

public static class LinuxKeyInjector
{
    public static async Task<bool> SendKeyPressAsync(int vk, int holdMs, CancellationToken ct)
    {
        var sym = LinuxKeyMap.ToX11Keysym(vk);
        if (string.IsNullOrWhiteSpace(sym))
        {
            return false;
        }

        if (await TrySendXTestKeyAsync(sym, holdMs, ct))
        {
            return true;
        }

        if (PlatformHelper.IsCommandAvailable("xdotool"))
        {
            var (downCode, _, _) = await PlatformHelper.RunCommandAsync("xdotool", ["keydown", sym], ct);
            try
            {
                await Task.Delay(holdMs, ct);
            }
            finally
            {
                await PlatformHelper.RunCommandAsync("xdotool", ["keyup", sym], CancellationToken.None);
            }
            return downCode == 0;
        }

        if (PlatformHelper.IsCommandAvailable("wtype"))
        {
            var (code, _, _) = await PlatformHelper.RunCommandAsync("wtype", ["-k", sym], ct);
            return code == 0;
        }

        return false;
    }

    public static async Task<bool> SendAltTabAsync(CancellationToken ct)
    {
        if (await TrySendXTestChordAsync("Alt_L", "Tab", 60, ct))
        {
            return true;
        }

        if (PlatformHelper.IsCommandAvailable("xdotool"))
        {
            var (code, _, _) = await PlatformHelper.RunCommandAsync("xdotool", ["key", "alt+Tab"], ct);
            return code == 0;
        }

        return false;
    }

    private static async Task<bool> TrySendXTestKeyAsync(string keysymName, int holdMs, CancellationToken ct)
    {
        nint display = nint.Zero;
        uint keycode = 0;

        try
        {
            display = XOpenDisplay(nint.Zero);
            if (display == nint.Zero)
            {
                return false;
            }

            nuint keysym = XStringToKeysym(keysymName);
            if (keysym == 0)
            {
                return false;
            }

            keycode = XKeysymToKeycode(display, keysym);
            if (keycode == 0)
            {
                return false;
            }

            XTestFakeKeyEvent(display, keycode, true, 0);
            XFlush(display);
            XCloseDisplay(display);
            display = nint.Zero;
        }
        catch
        {
            if (display != nint.Zero)
            {
                try { XCloseDisplay(display); } catch { }
            }
            return false;
        }

        try
        {
            await Task.Delay(holdMs, ct);
            return true;
        }
        finally
        {
            try
            {
                var upDisplay = XOpenDisplay(nint.Zero);
                if (upDisplay != nint.Zero)
                {
                    try
                    {
                        XTestFakeKeyEvent(upDisplay, keycode, false, 0);
                        XFlush(upDisplay);
                    }
                    finally
                    {
                        XCloseDisplay(upDisplay);
                    }
                }
            }
            catch { }
        }
    }

    private static async Task<bool> TrySendXTestChordAsync(string modKeysymName, string keyKeysymName, int holdMs, CancellationToken ct)
    {
        nint display = nint.Zero;
        uint modCode = 0;
        uint keyCode = 0;

        try
        {
            display = XOpenDisplay(nint.Zero);
            if (display == nint.Zero)
            {
                return false;
            }

            nuint modSym = XStringToKeysym(modKeysymName);
            nuint keySym = XStringToKeysym(keyKeysymName);
            if (modSym == 0 || keySym == 0)
            {
                return false;
            }

            modCode = XKeysymToKeycode(display, modSym);
            keyCode = XKeysymToKeycode(display, keySym);
            if (modCode == 0 || keyCode == 0)
            {
                return false;
            }

            XTestFakeKeyEvent(display, modCode, true, 0);
            XTestFakeKeyEvent(display, keyCode, true, 0);
            XFlush(display);
            XCloseDisplay(display);
            display = nint.Zero;
        }
        catch
        {
            if (display != nint.Zero)
            {
                try { XCloseDisplay(display); } catch { }
            }
            return false;
        }

        try
        {
            await Task.Delay(holdMs, ct);
            return true;
        }
        finally
        {
            try
            {
                var upDisplay = XOpenDisplay(nint.Zero);
                if (upDisplay != nint.Zero)
                {
                    try
                    {
                        XTestFakeKeyEvent(upDisplay, keyCode, false, 0);
                        XTestFakeKeyEvent(upDisplay, modCode, false, 0);
                        XFlush(upDisplay);
                    }
                    finally
                    {
                        XCloseDisplay(upDisplay);
                    }
                }
            }
            catch { }
        }
    }

    [DllImport("libX11.so.6")]
    private static extern nint XOpenDisplay(nint display);

    [DllImport("libX11.so.6")]
    private static extern int XFlush(nint display);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(nint display);

    [DllImport("libX11.so.6")]
    private static extern nuint XStringToKeysym([MarshalAs(UnmanagedType.LPStr)] string str);

    [DllImport("libX11.so.6")]
    private static extern uint XKeysymToKeycode(nint display, nuint keysym);

    [DllImport("libXtst.so.6")]
    private static extern int XTestFakeKeyEvent(nint display, uint keycode, bool isPress, nuint delay);
}
#endif

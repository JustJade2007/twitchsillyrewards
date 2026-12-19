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

    public static async Task<bool> MinimizeActiveWindowAsync(CancellationToken ct)
    {
        if (TryX11MinimizeActiveWindow())
        {
            return true;
        }

        if (PlatformHelper.IsCommandAvailable("xdotool"))
        {
            var (code, _, _) = await PlatformHelper.RunCommandAsync("xdotool", ["getactivewindow", "windowminimize"], ct);
            return code == 0;
        }

        return false;
    }

    public static async Task<bool> SendAltTabAsync(CancellationToken ct)
    {
        if (TryX11SwitchToPreviousWindow())
        {
            return true;
        }

        if (await TrySendXTestChordAsync("Alt_L", "Tab", 100, ct))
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

    private static bool TryX11MinimizeActiveWindow()
    {
        try
        {
            var display = XOpenDisplay(nint.Zero);
            if (display == nint.Zero)
            {
                return false;
            }

            try
            {
                var root = XDefaultRootWindow(display);
                var activeAtom = XInternAtom(display, "_NET_ACTIVE_WINDOW", true);
                if (root == nint.Zero || activeAtom == nint.Zero)
                {
                    return false;
                }

                var activeWin = GetWindowPropertySingle(display, root, activeAtom);
                if (activeWin == nint.Zero)
                {
                    return false;
                }

                int screen = XDefaultScreen(display);
                int status = XIconifyWindow(display, activeWin, screen);
                XFlush(display);
                return status != 0;
            }
            finally
            {
                XCloseDisplay(display);
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool TryX11SwitchToPreviousWindow()
    {
        try
        {
            var display = XOpenDisplay(nint.Zero);
            if (display == nint.Zero)
            {
                return false;
            }

            try
            {
                var root = XDefaultRootWindow(display);
                var activeAtom = XInternAtom(display, "_NET_ACTIVE_WINDOW", true);
                var stackingAtom = XInternAtom(display, "_NET_CLIENT_LIST_STACKING", true);
                if (root == nint.Zero || activeAtom == nint.Zero || stackingAtom == nint.Zero)
                {
                    return false;
                }

                var activeWin = GetWindowPropertySingle(display, root, activeAtom);
                var clients = GetWindowPropertyList(display, root, stackingAtom);
                if (clients.Length < 2)
                {
                    return false;
                }

                var typeAtom = XInternAtom(display, "_NET_WM_WINDOW_TYPE", true);
                var desktopType = XInternAtom(display, "_NET_WM_WINDOW_TYPE_DESKTOP", true);
                var dockType = XInternAtom(display, "_NET_WM_WINDOW_TYPE_DOCK", true);
                var notifType = XInternAtom(display, "_NET_WM_WINDOW_TYPE_NOTIFICATION", true);
                var splashType = XInternAtom(display, "_NET_WM_WINDOW_TYPE_SPLASH", true);
                var wmStateAtom = XInternAtom(display, "_NET_WM_STATE", true);
                var skipTaskbarAtom = XInternAtom(display, "_NET_WM_STATE_SKIP_TASKBAR", true);

                nint target = nint.Zero;
                for (int i = clients.Length - 1; i >= 0; i--)
                {
                    var win = clients[i];
                    if (win == nint.Zero || win == activeWin)
                    {
                        continue;
                    }

                    if (typeAtom != nint.Zero)
                    {
                        var types = GetWindowPropertyList(display, win, typeAtom);
                        if (types.Any(t => t == desktopType || t == dockType || t == notifType || t == splashType))
                        {
                            continue;
                        }
                    }

                    if (wmStateAtom != nint.Zero && skipTaskbarAtom != nint.Zero)
                    {
                        var states = GetWindowPropertyList(display, win, wmStateAtom);
                        if (states.Contains(skipTaskbarAtom))
                        {
                            continue;
                        }
                    }

                    target = win;
                    break;
                }

                if (target == nint.Zero)
                {
                    return false;
                }

                SendActiveWindowMessage(display, root, target, activeAtom, activeWin);
                XRaiseWindow(display, target);
                XFlush(display);
                return true;
            }
            finally
            {
                XCloseDisplay(display);
            }
        }
        catch
        {
            return false;
        }
    }

    private static void SendActiveWindowMessage(nint display, nint root, nint target, nint activeAtom, nint currentActive)
    {
        var ev = Marshal.AllocHGlobal(192);
        try
        {
            for (int i = 0; i < 192; i += 8)
            {
                Marshal.WriteInt64(ev, i, 0);
            }

            Marshal.WriteInt32(ev, 0, 33);                // type = ClientMessage
            Marshal.WriteInt32(ev, 16, 1);                // send_event = True
            Marshal.WriteIntPtr(ev, 24, display);         // display
            Marshal.WriteIntPtr(ev, 32, target);          // window
            Marshal.WriteIntPtr(ev, 40, activeAtom);      // message_type = _NET_ACTIVE_WINDOW
            Marshal.WriteInt32(ev, 48, 32);               // format = 32
            Marshal.WriteIntPtr(ev, 56, (nint)2);         // data.l[0] = source indication (2 = pager/switcher)
            Marshal.WriteIntPtr(ev, 64, nint.Zero);       // data.l[1] = timestamp (CurrentTime)
            Marshal.WriteIntPtr(ev, 72, currentActive);   // data.l[2] = requestor's currently active window

            // SubstructureRedirectMask | SubstructureNotifyMask = 0x180000
            XSendEvent(display, root, false, 0x180000, ev);
        }
        finally
        {
            Marshal.FreeHGlobal(ev);
        }
    }

    private static nint GetWindowPropertySingle(nint display, nint window, nint property)
    {
        var list = GetWindowPropertyList(display, window, property);
        return list.Length > 0 ? list[0] : nint.Zero;
    }

    private static nint[] GetWindowPropertyList(nint display, nint window, nint property)
    {
        nint propPtr = nint.Zero;
        try
        {
            // AnyPropertyType = 0
            int res = XGetWindowProperty(
                display,
                window,
                property,
                0,
                1024,
                false,
                nint.Zero,
                out _,
                out int actualFormat,
                out nuint nitems,
                out _,
                out propPtr);

            if (res != 0 || propPtr == nint.Zero || actualFormat != 32 || nitems == 0)
            {
                return [];
            }

            int count = (int)Math.Min(nitems, 1024);
            var items = new nint[count];
            for (int i = 0; i < count; i++)
            {
                items[i] = Marshal.ReadIntPtr(propPtr, i * nint.Size);
            }
            return items;
        }
        finally
        {
            if (propPtr != nint.Zero)
            {
                XFree(propPtr);
            }
        }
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
            XFlush(display);
            await Task.Delay(35, ct);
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
                        XFlush(upDisplay);
                        Thread.Sleep(35);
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
    private static extern nint XDefaultRootWindow(nint display);

    [DllImport("libX11.so.6")]
    private static extern int XDefaultScreen(nint display);

    [DllImport("libX11.so.6")]
    private static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPStr)] string atomName, bool onlyIfExists);

    [DllImport("libX11.so.6")]
    private static extern int XGetWindowProperty(
        nint display,
        nint window,
        nint property,
        nint longOffset,
        nint longLength,
        bool delete,
        nint reqType,
        out nint actualTypeReturn,
        out int actualFormatReturn,
        out nuint nitemsReturn,
        out nuint bytesAfterReturn,
        out nint propReturn);

    [DllImport("libX11.so.6")]
    private static extern int XFree(nint data);

    [DllImport("libX11.so.6")]
    private static extern int XIconifyWindow(nint display, nint window, int screenNumber);

    [DllImport("libX11.so.6")]
    private static extern int XRaiseWindow(nint display, nint window);

    [DllImport("libX11.so.6")]
    private static extern int XSendEvent(nint display, nint window, bool propagate, nint eventMask, nint eventSend);

    [DllImport("libX11.so.6")]
    private static extern nuint XStringToKeysym([MarshalAs(UnmanagedType.LPStr)] string str);

    [DllImport("libX11.so.6")]
    private static extern uint XKeysymToKeycode(nint display, nuint keysym);

    [DllImport("libXtst.so.6")]
    private static extern int XTestFakeKeyEvent(nint display, uint keycode, bool isPress, nuint delay);
}
#endif

using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Controls;
#if WINDOWS
using TwitchSillyRewards.Native;
#endif

namespace TwitchSillyRewards.Platform;

public static partial class PlatformHelper
{
    public static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return;
        }

        var psi = new ProcessStartInfo("xdg-open")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add(url);
        Process.Start(psi);
    }

    public static async Task<(int ExitCode, string StdOut, string StdErr)> RunCommandAsync(
        string fileName,
        IEnumerable<string> args,
        CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi);
        if (proc == null)
        {
            return (-1, string.Empty, $"Failed to start {fileName}");
        }

        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);

        try
        {
            await proc.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            throw;
        }

        return (proc.ExitCode, await outTask, await errTask);
    }

    public static bool IsCommandAvailable(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var dirs = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!OperatingSystem.IsWindows())
        {
            foreach (var extra in new[] { "/usr/bin", "/bin", "/usr/local/bin" })
            {
                if (!dirs.Contains(extra, StringComparer.Ordinal))
                {
                    dirs.Add(extra);
                }
            }
        }

        foreach (var dir in dirs)
        {
            var full = Path.Combine(dir, command);
            if (File.Exists(full))
            {
                return true;
            }

            if (OperatingSystem.IsWindows() && File.Exists(full + ".exe"))
            {
                return true;
            }
        }

        return false;
    }

    public static void PlayNotificationChime()
    {
#if WINDOWS
        try
        {
            System.Media.SystemSounds.Asterisk.Play();
        }
        catch { }
#else
        _ = Task.Run(async () =>
        {
            try
            {
                if (IsCommandAvailable("canberra-gtk-play"))
                {
                    await RunCommandAsync("canberra-gtk-play", ["-i", "message"], CancellationToken.None);
                }
                else if (IsCommandAvailable("paplay") && File.Exists("/usr/share/sounds/freedesktop/stereo/message.oga"))
                {
                    await RunCommandAsync("paplay", ["/usr/share/sounds/freedesktop/stereo/message.oga"], CancellationToken.None);
                }
            }
            catch { }
        });
#endif
    }

    public static void PlayAlertBeep()
    {
#if WINDOWS
        try
        {
            System.Media.SystemSounds.Hand.Play();
        }
        catch { }
#else
        _ = Task.Run(async () =>
        {
            try
            {
                if (IsCommandAvailable("canberra-gtk-play"))
                {
                    await RunCommandAsync("canberra-gtk-play", ["-i", "dialog-error"], CancellationToken.None);
                }
            }
            catch { }
        });
#endif
    }

    public static void SetWindowClickThrough(Window window, bool excludeFromCapture = false)
    {
        var handle = window.TryGetPlatformHandle()?.Handle ?? 0;
        if (handle == 0)
        {
            return;
        }

#if WINDOWS
        int exStyle = NativeInterop.GetWindowLong(handle, NativeInterop.GWL_EXSTYLE);
        NativeInterop.SetWindowLong(
            handle,
            NativeInterop.GWL_EXSTYLE,
            exStyle | NativeInterop.WS_EX_LAYERED | NativeInterop.WS_EX_TRANSPARENT | NativeInterop.WS_EX_NOACTIVATE | NativeInterop.WS_EX_TOOLWINDOW);

        if (excludeFromCapture)
        {
            NativeInterop.SetWindowDisplayAffinity(handle, NativeInterop.WDA_EXCLUDEFROMCAPTURE);
        }
#else
        try
        {
            var display = XOpenDisplay(nint.Zero);
            if (display == nint.Zero)
            {
                return;
            }

            try
            {
                // ShapeInput = 2, ShapeSet = 0, Unsorted = 0, 0 rectangles => click-through on X11
                XShapeCombineRectangles(display, handle, 2, 0, 0, nint.Zero, 0, 0, 0);
                ApplyLinuxOverlayHints(display, handle);
                XFlush(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }
        catch
        {
            // Ignore on Wayland or when libXext is not installed
        }
#endif
    }

    public static void EnsureWindowAlwaysOnTop(Window window)
    {
#if !WINDOWS
        var handle = window.TryGetPlatformHandle()?.Handle ?? 0;
        if (handle == 0)
        {
            return;
        }

        try
        {
            var display = XOpenDisplay(nint.Zero);
            if (display == nint.Zero)
            {
                return;
            }

            try
            {
                var wmState = XInternAtom(display, "_NET_WM_STATE", false);
                var above = XInternAtom(display, "_NET_WM_STATE_ABOVE", false);
                var sticky = XInternAtom(display, "_NET_WM_STATE_STICKY", false);
                if (wmState != nint.Zero && above != nint.Zero)
                {
                    SendNetWmStateMessage(display, handle, wmState, 1, above, sticky);
                }

                XRaiseWindow(display, handle);
                XFlush(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }
        catch
        {
            // Ignore on Wayland or headless
        }
#endif
    }

#if !WINDOWS
    private static void ApplyLinuxOverlayHints(nint display, nint window)
    {
        var windowTypeAtom = XInternAtom(display, "_NET_WM_WINDOW_TYPE", false);
        var notificationType = XInternAtom(display, "_NET_WM_WINDOW_TYPE_NOTIFICATION", false);
        if (windowTypeAtom != nint.Zero && notificationType != nint.Zero)
        {
            // XA_ATOM = 4, format = 32, PropModeReplace = 0
            nint[] typeAtoms = [notificationType];
            XChangeProperty(display, window, windowTypeAtom, (nint)4, 32, 0, typeAtoms, typeAtoms.Length);
        }

        var wmState = XInternAtom(display, "_NET_WM_STATE", false);
        var above = XInternAtom(display, "_NET_WM_STATE_ABOVE", false);
        var sticky = XInternAtom(display, "_NET_WM_STATE_STICKY", false);
        var skipTaskbar = XInternAtom(display, "_NET_WM_STATE_SKIP_TASKBAR", false);
        var skipPager = XInternAtom(display, "_NET_WM_STATE_SKIP_PAGER", false);

        if (wmState != nint.Zero && above != nint.Zero)
        {
            nint[] stateAtoms = [above, sticky, skipTaskbar, skipPager];
            XChangeProperty(display, window, wmState, (nint)4, 32, 0, stateAtoms, stateAtoms.Length);

            // _NET_WM_STATE_ADD = 1
            SendNetWmStateMessage(display, window, wmState, 1, above, sticky);
            SendNetWmStateMessage(display, window, wmState, 1, skipTaskbar, skipPager);
        }

        XRaiseWindow(display, window);
    }

    private static void SendNetWmStateMessage(nint display, nint window, nint wmStateAtom, long action, nint atom1, nint atom2)
    {
        var root = XDefaultRootWindow(display);
        if (root == nint.Zero)
        {
            return;
        }

        var ev = Marshal.AllocHGlobal(192);
        try
        {
            for (int i = 0; i < 192; i += 8)
            {
                Marshal.WriteInt64(ev, i, 0);
            }

            // LP64 XClientMessageEvent layout
            Marshal.WriteInt32(ev, 0, 33);                // type = ClientMessage
            Marshal.WriteInt32(ev, 16, 1);                // send_event = True
            Marshal.WriteIntPtr(ev, 24, display);         // display
            Marshal.WriteIntPtr(ev, 32, window);          // window
            Marshal.WriteIntPtr(ev, 40, wmStateAtom);     // message_type
            Marshal.WriteInt32(ev, 48, 32);               // format = 32
            Marshal.WriteIntPtr(ev, 56, (nint)action);    // data.l[0] = action
            Marshal.WriteIntPtr(ev, 64, atom1);           // data.l[1]
            Marshal.WriteIntPtr(ev, 72, atom2);           // data.l[2]
            Marshal.WriteIntPtr(ev, 80, (nint)1);         // data.l[3] = source indication (normal app)

            // SubstructureRedirectMask | SubstructureNotifyMask = 0x180000
            XSendEvent(display, root, false, 0x180000, ev);
        }
        finally
        {
            Marshal.FreeHGlobal(ev);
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
    private static extern nint XInternAtom(nint display, string atomName, bool onlyIfExists);

    [DllImport("libX11.so.6")]
    private static extern int XChangeProperty(
        nint display,
        nint window,
        nint property,
        nint type,
        int format,
        int mode,
        nint[] data,
        int nelements);

    [DllImport("libX11.so.6")]
    private static extern int XSendEvent(
        nint display,
        nint window,
        bool propagate,
        nint eventMask,
        nint eventSend);

    [DllImport("libX11.so.6")]
    private static extern int XRaiseWindow(nint display, nint window);

    [DllImport("libXext.so.6")]
    private static extern void XShapeCombineRectangles(
        nint display,
        nint dest,
        int destKind,
        int xOff,
        int yOff,
        nint rectangles,
        int nRects,
        int op,
        int ordering);
#endif
}

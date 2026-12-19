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

#if !WINDOWS
    [DllImport("libX11.so.6")]
    private static extern nint XOpenDisplay(nint display);

    [DllImport("libX11.so.6")]
    private static extern int XFlush(nint display);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(nint display);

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

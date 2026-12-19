#if !WINDOWS
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace TwitchSillyRewards.Platform;

public static partial class LinuxColorFilter
{
    private static readonly object LockObj = new();
    private static readonly Dictionary<nint, (ushort[] R, ushort[] G, ushort[] B)> SavedGammas = [];
    private static readonly Dictionary<nint, nint[]> SavedCtms = [];
    private static bool _xcalibInverted;
    private static string? _savedNvidiaVibrance;

    public static async Task<bool> ApplyInvertAsync(CancellationToken ct)
    {
        if (TryApplyXRandRInvert())
        {
            return true;
        }

        if (PlatformHelper.IsCommandAvailable("xcalib"))
        {
            var (code, _, _) = await PlatformHelper.RunCommandAsync("xcalib", ["-invert", "-alter"], ct);
            if (code == 0)
            {
                lock (LockObj)
                {
                    _xcalibInverted = true;
                }
                return true;
            }
        }

        return false;
    }

    public static async Task<bool> ApplyGrayscaleAsync(CancellationToken ct)
    {
        if (TryApplyXRandRGrayscale())
        {
            return true;
        }

        if (PlatformHelper.IsCommandAvailable("nvidia-settings"))
        {
            var (qCode, qOut, _) = await PlatformHelper.RunCommandAsync("nvidia-settings", ["-t", "-q", "DigitalVibrance"], ct);
            if (qCode == 0 && !string.IsNullOrWhiteSpace(qOut))
            {
                var prev = qOut.Trim().Split('\n')[0].Trim();
                var (sCode, _, _) = await PlatformHelper.RunCommandAsync("nvidia-settings", ["-a", "DigitalVibrance=-1024"], ct);
                if (sCode == 0)
                {
                    lock (LockObj)
                    {
                        _savedNvidiaVibrance ??= prev;
                    }
                    return true;
                }
            }
        }

        return false;
    }

    public static void Reset()
    {
        Dictionary<nint, (ushort[] R, ushort[] G, ushort[] B)> gammasToRestore;
        Dictionary<nint, nint[]> ctmsToRestore;
        bool undoXcalib;
        string? nvidiaToRestore;

        lock (LockObj)
        {
            gammasToRestore = new Dictionary<nint, (ushort[], ushort[], ushort[])>(SavedGammas);
            SavedGammas.Clear();

            ctmsToRestore = new Dictionary<nint, nint[]>(SavedCtms);
            SavedCtms.Clear();

            undoXcalib = _xcalibInverted;
            _xcalibInverted = false;

            nvidiaToRestore = _savedNvidiaVibrance;
            _savedNvidiaVibrance = null;
        }

        if (gammasToRestore.Count > 0 || ctmsToRestore.Count > 0)
        {
            try
            {
                var display = XOpenDisplay(nint.Zero);
                if (display != nint.Zero)
                {
                    try
                    {
                        foreach (var (crtc, (r, g, b)) in gammasToRestore)
                        {
                            SetCrtcGamma(display, crtc, r, g, b);
                        }

                        var ctmAtom = XInternAtom(display, "CTM", true);
                        if (ctmAtom != nint.Zero)
                        {
                            foreach (var (output, origCtm) in ctmsToRestore)
                            {
                                SetOutputCtm(display, output, ctmAtom, origCtm);
                            }
                        }

                        XFlush(display);
                    }
                    finally
                    {
                        XCloseDisplay(display);
                    }
                }
            }
            catch { }
        }

        if (undoXcalib && PlatformHelper.IsCommandAvailable("xcalib"))
        {
            try
            {
                PlatformHelper.RunCommandAsync("xcalib", ["-invert", "-alter"], CancellationToken.None).GetAwaiter().GetResult();
            }
            catch { }
        }

        if (!string.IsNullOrWhiteSpace(nvidiaToRestore) && PlatformHelper.IsCommandAvailable("nvidia-settings"))
        {
            try
            {
                PlatformHelper.RunCommandAsync("nvidia-settings", ["-a", $"DigitalVibrance={nvidiaToRestore}"], CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch { }
        }
    }

    private static bool TryApplyXRandRInvert()
    {
        try
        {
            var display = XOpenDisplay(nint.Zero);
            if (display == nint.Zero) return false;

            try
            {
                var root = XDefaultRootWindow(display);
                var resPtr = XRRGetScreenResourcesCurrent(display, root);
                if (resPtr == nint.Zero) return false;

                bool appliedAny = false;
                try
                {
                    int ncrtc = Marshal.ReadInt32(resPtr, 16);
                    nint crtcsPtr = Marshal.ReadIntPtr(resPtr, 24);
                    for (int i = 0; i < ncrtc; i++)
                    {
                        nint crtc = Marshal.ReadIntPtr(crtcsPtr, i * nint.Size);
                        int size = XRRGetCrtcGammaSize(display, crtc);
                        if (size <= 0) continue;

                        var gammaPtr = XRRGetCrtcGamma(display, crtc);
                        if (gammaPtr == nint.Zero) continue;

                        try
                        {
                            int gSize = Marshal.ReadInt32(gammaPtr, 0);
                            if (gSize <= 0) continue;

                            nint rPtr = Marshal.ReadIntPtr(gammaPtr, 8);
                            nint gPtr = Marshal.ReadIntPtr(gammaPtr, 16);
                            nint bPtr = Marshal.ReadIntPtr(gammaPtr, 24);

                            var origR = new ushort[gSize];
                            var origG = new ushort[gSize];
                            var origB = new ushort[gSize];
                            Marshal.Copy(rPtr, (short[])(object)origR, 0, gSize);
                            Marshal.Copy(gPtr, (short[])(object)origG, 0, gSize);
                            Marshal.Copy(bPtr, (short[])(object)origB, 0, gSize);

                            lock (LockObj)
                            {
                                SavedGammas.TryAdd(crtc, (origR, origG, origB));
                            }

                            var invR = new ushort[gSize];
                            var invG = new ushort[gSize];
                            var invB = new ushort[gSize];
                            for (int j = 0; j < gSize; j++)
                            {
                                invR[j] = (ushort)(65535 - origR[j]);
                                invG[j] = (ushort)(65535 - origG[j]);
                                invB[j] = (ushort)(65535 - origB[j]);
                            }

                            SetCrtcGamma(display, crtc, invR, invG, invB);
                            appliedAny = true;
                        }
                        finally
                        {
                            XRRFreeGamma(gammaPtr);
                        }
                    }

                    if (appliedAny)
                    {
                        XFlush(display);
                    }
                }
                finally
                {
                    XRRFreeScreenResources(resPtr);
                }

                return appliedAny;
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

    private static bool TryApplyXRandRGrayscale()
    {
        try
        {
            var display = XOpenDisplay(nint.Zero);
            if (display == nint.Zero) return false;

            try
            {
                var ctmAtom = XInternAtom(display, "CTM", true);
                if (ctmAtom == nint.Zero) return false;

                var root = XDefaultRootWindow(display);
                var resPtr = XRRGetScreenResourcesCurrent(display, root);
                if (resPtr == nint.Zero) return false;

                bool appliedAny = false;
                try
                {
                    int noutput = Marshal.ReadInt32(resPtr, 32);
                    nint outputsPtr = Marshal.ReadIntPtr(resPtr, 40);

                    var grayCtm = BuildGrayscaleCtmWords();

                    for (int i = 0; i < noutput; i++)
                    {
                        nint output = Marshal.ReadIntPtr(outputsPtr, i * nint.Size);
                        nint propPtr = nint.Zero;
                        try
                        {
                            int res = XRRGetOutputProperty(
                                display, output, ctmAtom, 0, 18, false, false, nint.Zero,
                                out _, out int actualFormat, out nuint nitems, out _, out propPtr);

                            if (res != 0 || propPtr == nint.Zero || actualFormat != 32 || nitems != 18)
                            {
                                continue;
                            }

                            var orig = new nint[18];
                            for (int j = 0; j < 18; j++)
                            {
                                orig[j] = Marshal.ReadIntPtr(propPtr, j * nint.Size);
                            }

                            lock (LockObj)
                            {
                                SavedCtms.TryAdd(output, orig);
                            }

                            SetOutputCtm(display, output, ctmAtom, grayCtm);
                            appliedAny = true;
                        }
                        finally
                        {
                            if (propPtr != nint.Zero)
                            {
                                XFree(propPtr);
                            }
                        }
                    }

                    if (appliedAny)
                    {
                        XFlush(display);
                    }
                }
                finally
                {
                    XRRFreeScreenResources(resPtr);
                }

                return appliedAny;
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

    private static nint[] BuildGrayscaleCtmWords()
    {
        // BT.601 luma coefficients encoded as S31.32 fixed-point (9 values -> 18 32-bit words)
        double[] matrix =
        [
            0.299, 0.587, 0.114,
            0.299, 0.587, 0.114,
            0.299, 0.587, 0.114
        ];

        var words = new nint[18];
        for (int i = 0; i < 9; i++)
        {
            long fixedVal = (long)Math.Round(matrix[i] * (1L << 32));
            words[i * 2] = (nint)(uint)(fixedVal >> 32);
            words[i * 2 + 1] = (nint)(uint)(fixedVal & 0xFFFFFFFFL);
        }
        return words;
    }

    private static void SetCrtcGamma(nint display, nint crtc, ushort[] r, ushort[] g, ushort[] b)
    {
        var gammaPtr = XRRAllocGamma(r.Length);
        if (gammaPtr == nint.Zero) return;

        try
        {
            nint rPtr = Marshal.ReadIntPtr(gammaPtr, 8);
            nint gPtr = Marshal.ReadIntPtr(gammaPtr, 16);
            nint bPtr = Marshal.ReadIntPtr(gammaPtr, 24);
            Marshal.Copy((short[])(object)r, 0, rPtr, r.Length);
            Marshal.Copy((short[])(object)g, 0, gPtr, g.Length);
            Marshal.Copy((short[])(object)b, 0, bPtr, b.Length);
            XRRSetCrtcGamma(display, crtc, gammaPtr);
        }
        finally
        {
            XRRFreeGamma(gammaPtr);
        }
    }

    private static void SetOutputCtm(nint display, nint output, nint ctmAtom, nint[] words)
    {
        // XA_INTEGER = 19, format = 32, PropModeReplace = 0
        XRRChangeOutputProperty(display, output, ctmAtom, (nint)19, 32, 0, words, words.Length);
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
    private static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPStr)] string atomName, bool onlyIfExists);

    [DllImport("libX11.so.6")]
    private static extern int XFree(nint data);

    [DllImport("libXrandr.so.2")]
    private static extern nint XRRGetScreenResourcesCurrent(nint display, nint window);

    [DllImport("libXrandr.so.2")]
    private static extern void XRRFreeScreenResources(nint resources);

    [DllImport("libXrandr.so.2")]
    private static extern int XRRGetCrtcGammaSize(nint display, nint crtc);

    [DllImport("libXrandr.so.2")]
    private static extern nint XRRGetCrtcGamma(nint display, nint crtc);

    [DllImport("libXrandr.so.2")]
    private static extern nint XRRAllocGamma(int size);

    [DllImport("libXrandr.so.2")]
    private static extern void XRRSetCrtcGamma(nint display, nint crtc, nint gamma);

    [DllImport("libXrandr.so.2")]
    private static extern void XRRFreeGamma(nint gamma);

    [DllImport("libXrandr.so.2")]
    private static extern int XRRGetOutputProperty(
        nint display,
        nint output,
        nint property,
        nint offset,
        nint length,
        bool delete,
        bool pending,
        nint reqType,
        out nint actualType,
        out int actualFormat,
        out nuint nitems,
        out nuint bytesAfter,
        out nint prop);

    [DllImport("libXrandr.so.2")]
    private static extern void XRRChangeOutputProperty(
        nint display,
        nint output,
        nint property,
        nint type,
        int format,
        int mode,
        nint[] data,
        int nelements);
}
#endif

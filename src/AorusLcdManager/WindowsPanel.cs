using AorusLcd.Diagnostics;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AorusLcdManager;

internal sealed class WindowsPanel : IPanelTransport
{
    internal static bool BoardPresent() => ModeQuery.BoardPresent();

    internal Screen Access(Screen? screen) => WithPanelLock(() =>
    {
        var controller = new ModeControl(this);
        return screen.HasValue ? controller.Apply(screen.Value) : controller.Read();
    });

    // Uploads a payload prepared by LcdMediaEncoder.PrepareUpload and leaves the panel in GIF mode.
    internal static GifUploadResult Upload(LcdPayload payload, IProgress<(int Page, int Pages)> progress)
    {
        GifUpload.Validate(payload);
        EnsureBusAvailable();
        return WithPanelLock(() => ModeQuery.WithSession(transfer =>
            new GifUpload(new SessionLink(transfer)).Run(payload, progress)));
    }

    // Selects the feed widgets, saves the configuration and returns the state the feed must preserve.
    internal static string PrepareFeed()
    {
        EnsureBusAvailable();
        return WithPanelLock(() => ModeQuery.WithSession(transfer => LcdFeed.Prepare(new SessionLink(transfer))));
    }

    internal static void HideReadings()
    {
        EnsureBusAvailable();
        WithPanelLock(() => ModeQuery.WithSession(transfer =>
        {
            LcdFeed.HideReadings(new SessionLink(transfer));
            return true;
        }));
    }

    internal static void SendFirstFeed(string state, GpuSample sample) => WithPanelLock(() => ModeQuery.WithSession(transfer =>
    {
        LcdFeed.SendFirst(new SessionLink(transfer), state, sample);
        return true;
    }));

    // Returns false, sending nothing, while another LCD operation such as an upload holds the panel.
    internal static bool TrySendFeed(GpuSample sample)
    {
        using var bus = new Mutex(false, @"Local\AorusLcdManager.ModeControl");
        bool held;
        try { held = bus.WaitOne(0); }
        catch (AbandonedMutexException)
        {
            bus.ReleaseMutex();
            throw new InvalidOperationException("A previous LCD operation ended unexpectedly. Check the screen before trying again.");
        }
        if (!held)
            return false;
        try
        {
            ModeQuery.WithSession(transfer =>
            {
                LcdFeed.Send(new SessionLink(transfer), sample);
                return true;
            });
            return true;
        }
        finally { bus.ReleaseMutex(); }
    }

    private sealed class SessionLink(Func<byte[], bool, ModeQuery.Result> transfer) : IPanelLink
    {
        public byte[] Read(byte[] frame) => RequireReply(transfer(frame, true));

        public void Write(byte[] frame)
        {
            int status = transfer(frame, false).WriteStatus;
            if (status != 0)
                throw new InvalidOperationException($"NVIDIA status {status}.");
        }

        public void CheckBus() => EnsureBusAvailable();
        public void Wait(int milliseconds) => Thread.Sleep(milliseconds);
    }

    private static T WithPanelLock<T>(Func<T> operation)
    {
        using var bus = new Mutex(false, @"Local\AorusLcdManager.ModeControl");
        bool held;
        try { held = bus.WaitOne(0); }
        catch (AbandonedMutexException)
        {
            bus.ReleaseMutex();
            throw new InvalidOperationException("A previous LCD operation ended unexpectedly. Check the screen before trying again.");
        }

        if (!held)
            throw new InvalidOperationException("Another AORUS LCD Manager operation is in progress.");

        try { return operation(); }
        finally { bus.ReleaseMutex(); }
    }

    public byte[] ReadFirmware()
    {
        EnsureBusAvailable();
        return RequireReply(ModeQuery.ReadFirmware());
    }

    public byte[] ReadMode()
    {
        EnsureBusAvailable();
        byte[] frame = new byte[256];
        new byte[] { 0xDE, 0xCB, 0x55, 0xAC, 0x38 }.CopyTo(frame, 0);
        return RequireReply(ModeQuery.ReadOnce(frame));
    }

    public void Select(Screen screen)
    {
        EnsureBusAvailable();
        int status = ModeQuery.SelectScreen((byte)screen);
        if (status != 0)
            throw new InvalidOperationException($"Selection returned NVIDIA status {status}. Check the panel before trying again.");
    }

    private static byte[] RequireReply(ModeQuery.Result result)
    {
        if (result.WriteStatus != 0)
            throw new InvalidOperationException($"LCD query write returned NVIDIA status {result.WriteStatus}.");
        if (result.ReadStatus != 0)
            throw new InvalidOperationException($"LCD query read returned NVIDIA status {result.ReadStatus}.");
        return result.Reply;
    }

    private static void EnsureBusAvailable()
    {
        string conflict = FindBusConflict();
        if (conflict != null)
            throw new InvalidOperationException(conflict);
    }

    internal static string FindBusConflict()
    {
        var (desktop, background) = FindOpenRgbProcesses();
        bool service = IsOpenRgbServiceActive() || background;
        if (desktop && service)
            return "Close the OpenRGB desktop app and stop its Windows service before accessing the panel.";
        if (service)
            return "Stop the OpenRGB Windows service before accessing the panel.";
        if (desktop)
            return "Close the OpenRGB desktop app before accessing the panel.";
        if (HasProcess("GCC") || HasProcess("AorusLcd") || HasProcess("AorusLcdService") ||
            HasProcess("RGBFusion") || HasProcess("rgbctrl"))
            return "Close other GPU lighting and LCD tools before accessing the panel.";
        return null;
    }

    private static (bool Desktop, bool Background) FindOpenRgbProcesses()
    {
        Process[] processes = Process.GetProcessesByName("OpenRGB");
        try
        {
            var sessions = processes.Select(process => process.SessionId).ToArray();
            return (sessions.Any(session => session != 0), sessions.Contains(0));
        }
        finally
        {
            foreach (Process process in processes)
                process.Dispose();
        }
    }

    private static bool HasProcess(string name)
    {
        Process[] processes = Process.GetProcessesByName(name);
        foreach (Process process in processes)
            process.Dispose();
        return processes.Length != 0;
    }

    private static bool IsOpenRgbServiceActive()
    {
        const int connect = 1, queryStatus = 4, serviceNotInstalled = 1060, stopped = 1;
        nint manager = OpenSCManager(null, null, connect);
        if (manager == 0)
            throw new InvalidOperationException("Could not check Windows service status.");
        try
        {
            nint service = OpenService(manager, "OpenRGB", queryStatus);
            if (service == 0)
            {
                if (Marshal.GetLastWin32Error() == serviceNotInstalled)
                    return false;
                throw new InvalidOperationException("Could not check the OpenRGB service.");
            }
            try
            {
                if (!QueryServiceStatus(service, out ServiceStatus status))
                    throw new InvalidOperationException("Could not read the OpenRGB service state.");
                return status.State != stopped;
            }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint Type, State, Controls, Win32ExitCode, ServiceExitCode, CheckPoint, WaitHint;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenSCManager(string machine, string database, int access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenService(nint manager, string name, int access);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(nint service, out ServiceStatus status);

    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(nint handle);
}

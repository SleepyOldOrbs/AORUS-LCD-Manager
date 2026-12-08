using AorusLcd.Diagnostics;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace AorusLcdManager;

internal record struct GpuSample(uint? TemperatureCelsius, uint? ClockMegahertz, uint? LoadPercent, double? PowerWatts,
    uint? MemoryClockMegahertz = null, uint? MemoryLoadPercent = null);

internal sealed class NvidiaMonitor : IDisposable
{
    private const string Library = "nvml.dll";
    private const uint InstantPower = 186;
    private nint device;

    internal NvidiaMonitor()
    {
        Check(nvmlInit_v2(), "initialize NVIDIA monitoring");
        try
        {
            Check(nvmlDeviceGetCount_v2(out uint count), "list NVIDIA adapters");
            for (uint i = 0; i < count; i++)
            {
                Check(nvmlDeviceGetHandleByIndex_v2(i, out nint candidate), "open an NVIDIA adapter");
                Check(nvmlDeviceGetPciInfo_v3(candidate, out PciInfo pci), "read NVIDIA PCI IDs");
                if (pci.Device != ModeQuery.TargetDevice || pci.Subsystem != ModeQuery.TargetSubsystem)
                    continue;
                if (device != 0)
                    throw new InvalidOperationException("More than one matching graphics card was found.");
                device = candidate;
            }
            if (device == 0)
                throw new InvalidOperationException("The RTX 5080 MASTER ICE was not found.");
        }
        catch
        {
            nvmlShutdown();
            throw;
        }
    }

    internal GpuSample Sample()
    {
        ObjectDisposedException.ThrowIf(device == 0, this);
        uint? temperature = nvmlDeviceGetTemperature(device, 0, out uint degrees) == 0 ? degrees : null;
        uint? clock = nvmlDeviceGetClockInfo(device, 0, out uint megahertz) == 0 ? megahertz : null;
        bool utilized = nvmlDeviceGetUtilizationRates(device, out Utilization utilization) == 0;
        uint? load = utilized ? utilization.Gpu : null;
        uint? memoryLoad = utilized ? utilization.Memory : null;
        // NVML_CLOCK_MEM is 2.
        uint? memoryClock = nvmlDeviceGetClockInfo(device, 2, out uint memoryMegahertz) == 0 ? memoryMegahertz : null;
        var power = new FieldValue { FieldId = InstantPower };
        var result = nvmlDeviceGetFieldValues(device, 1, ref power);
        // NVML_VALUE_TYPE_UNSIGNED_INT is 1. The instant-power field uses milliwatts.
        double? watts = result == 0 && power.Status == 0 && power.Type == 1 ? (uint)power.Raw / 1000.0 : null;
        return new GpuSample(temperature, clock, load, watts, memoryClock, memoryLoad);
    }

    public void Dispose()
    {
        if (device == 0) return;
        device = 0;
        nvmlShutdown();
    }

    private static void Check(int status, string operation)
    {
        if (status != 0)
            throw new InvalidOperationException($"Could not {operation} (NVML status {status}).");
    }

    // nvmlPciInfo_t with the legacy and current PCI ID strings in their native layout.
    [StructLayout(LayoutKind.Explicit, Size = 68)]
    private struct PciInfo
    {
        [FieldOffset(28)] public uint Device;
        [FieldOffset(32)] public uint Subsystem;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct FieldValue
    {
        [FieldOffset(0)] public uint FieldId;
        [FieldOffset(24)] public uint Type;
        [FieldOffset(28)] public int Status;
        [FieldOffset(32)] public ulong Raw;
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlInit_v2();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlShutdown();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetCount_v2(out uint count);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetPciInfo_v3(nint device, out PciInfo pci);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetTemperature(nint device, uint sensor, out uint celsius);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetClockInfo(nint device, uint clock, out uint megahertz);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetUtilizationRates(nint device, out Utilization utilization);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetFieldValues(nint device, int count, ref FieldValue field);
}

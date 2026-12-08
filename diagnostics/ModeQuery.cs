using System;
using System.Runtime.InteropServices;

namespace AorusLcd.Diagnostics
{
    // NVAPI access for the verified legacy RTX 5080 MASTER ICE endpoint.
    public static partial class ModeQuery
    {
        internal const uint TargetDevice = 0x2C0210DE;
        internal const uint TargetSubsystem = 0x418C1458;

        [DllImport("nvapi64.dll", CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr nvapi_QueryInterface(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Status();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Enumerate(IntPtr handles, out uint count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetPci(IntPtr gpu, out uint device, out uint subsystem, out uint revision, out uint extension);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Transfer(IntPtr gpu, ref Info packet, ref ulong extra);

        [StructLayout(LayoutKind.Explicit, Size = 64)]
        private struct Info
        {
            [FieldOffset(0)] public uint Version;
            [FieldOffset(9)] public byte Address;
            [FieldOffset(32)] public IntPtr Data;
            [FieldOffset(40)] public uint Length;
            [FieldOffset(44)] public uint DeprecatedSpeed;
            [FieldOffset(48)] public uint Speed;
            [FieldOffset(52)] public byte Port;
            [FieldOffset(56)] public uint UsePort;
        }

        private static T Bind<T>(uint id) where T : class
        {
            IntPtr address = nvapi_QueryInterface(id);
            if (address == IntPtr.Zero) throw new InvalidOperationException("Required driver function unavailable.");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        private static void Check(int status)
        {
            if (status != 0) throw new InvalidOperationException("NVAPI preflight status " + status);
        }

        private static IntPtr FindBoard(IntPtr handles, Enumerate enumerate, GetPci pci)
        {
            uint count;
            Check(enumerate(handles, out count));
            if (count > 64) throw new InvalidOperationException("Invalid adapter count.");
            IntPtr match = IntPtr.Zero;
            for (int i = 0; i < count; i++)
            {
                IntPtr gpu = Marshal.ReadIntPtr(handles, i * IntPtr.Size);
                uint device, subsystem, revision, extension;
                Check(pci(gpu, out device, out subsystem, out revision, out extension));
                if (device != TargetDevice || subsystem != TargetSubsystem) continue;
                if (match != IntPtr.Zero) throw new InvalidOperationException("Multiple matching GPUs.");
                match = gpu;
            }
            return match;
        }

        public sealed class Result
        {
            public int WriteStatus { get; internal set; }
            public int? ReadStatus { get; internal set; }
            public byte[] Reply { get; internal set; }
        }

        public static Result ReadOnce(byte[] frame)
        {
            byte[] prefix = { 0xDE, 0xCB, 0x55, 0xAC, 0x38 };
            if (frame == null || frame.Length != 256 || IntPtr.Size != 8)
                throw new ArgumentException("Expected a legacy mode request and a 64-bit process.");
            for (int i = 0; i < frame.Length; i++)
                if (frame[i] != (i < prefix.Length ? prefix[i] : 0))
                    throw new ArgumentException("Only the fixed mode query is permitted.");

            return Exchange(frame, true);
        }

        internal static bool BoardPresent()
        {
            return WithBoard(gpu => gpu != IntPtr.Zero);
        }

        internal static Result ReadFirmware()
        {
            var frame = new byte[256];
            new byte[] { 0xD6, 0xCB, 0x55, 0xAC, 0x38 }.CopyTo(frame, 0);
            return Exchange(frame, true);
        }

        internal static int SelectScreen(byte mode)
        {
            if (mode != 0x02 && mode != 0x06 && mode != 0x0B)
                throw new ArgumentException("Only the three verified modes can be selected.");
            var frame = new byte[256];
            new byte[] { 0xE5, 0xCB, 0x55, 0xAC, 0x38, mode }.CopyTo(frame, 0);
            return Exchange(frame, false).WriteStatus;
        }

        private static T WithBoard<T>(Func<IntPtr, T> operation)
        {
            if (IntPtr.Size != 8) throw new PlatformNotSupportedException("64-bit NVIDIA driver required.");
            var init = Bind<Status>(0x0150E828);
            var unload = Bind<Status>(0xD22BDD7E);
            var enumerate = Bind<Enumerate>(0xE5AC921F);
            var pci = Bind<GetPci>(0x2DDFB66E);
            Check(init());
            IntPtr handles = IntPtr.Zero;
            try
            {
                handles = Marshal.AllocHGlobal(64 * IntPtr.Size);
                return operation(FindBoard(handles, enumerate, pci));
            }
            finally
            {
                Marshal.FreeHGlobal(handles);
                unload();
            }
        }

        private static Result Exchange(byte[] frame, bool readReply)
        {
            return WithBoard(gpu => TransferFrame(gpu, frame, readReply));
        }

        private static Result TransferFrame(IntPtr gpu, byte[] frame, bool readReply)
        {
            if (gpu == IntPtr.Zero) throw new InvalidOperationException("Target GPU absent.");
            var write = Bind<Transfer>(0x283AC65A);
            var read = readReply ? Bind<Transfer>(0x4D7B0709) : null;
            IntPtr data = Marshal.AllocHGlobal(frame.Length);
            try
            {
                Marshal.Copy(frame, 0, data, frame.Length);
                var request = new Info { Version = 0x30040, Address = 0xC2, Data = data,
                    Length = 256, DeprecatedSpeed = 65535, Speed = 6, Port = 1, UsePort = 1 };
                var response = request;
                response.Length = 4;
                ulong extra = 0;
                var result = new Result();
                result.WriteStatus = write(gpu, ref request, ref extra);
                if (result.WriteStatus != 0 || read == null) return result;
                Marshal.WriteInt32(data, 0);
                extra = 0;
                result.ReadStatus = read(gpu, ref response, ref extra);
                if (result.ReadStatus == 0)
                {
                    result.Reply = new byte[4];
                    Marshal.Copy(data, result.Reply, 0, 4);
                }
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(data);
            }
        }
    }
}

using System;
using System.Runtime.InteropServices;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// The graphics memory this program uses and may use, asked from Windows (IDXGIAdapter3.QueryVideoMemoryInfo): Unity's own
    /// counters for it are empty in a released game. Above what Windows allows, it moves things to slower memory and the game
    /// stutters. Null where it cannot be read (an old Windows, another system).
    /// </summary>
    public static class VideoMemory
    {
        // Places in the interfaces' method tables, fixed by DXGI.
        private const int QueryInterface = 0, GetDesc1 = 10, EnumAdapters1 = 12, QueryVideoMemoryInfo = 14;

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters(IntPtr self, uint index, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Query(IntPtr self, ref Guid id, out IntPtr result);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Describe(IntPtr self, out Description description);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int MemoryInfo(IntPtr self, uint node, int group, out Info info);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Description
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
            public uint Vendor, Device, SubSystem, Revision;
            public UIntPtr DedicatedVideo, DedicatedSystem, SharedSystem;
            public uint LuidLow;
            public int LuidHigh;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Info
        {
            public ulong Budget, Usage, AvailableForReservation, Reservation;
        }

        /// <param name="vendor">The card the game draws with (Unity's SystemInfo.graphicsDeviceVendorID and graphicsDeviceID).</param>
        public static (long Used, long Allowed)? Read(int vendor, int device)
        {
            var factory = IntPtr.Zero;
            try
            {
                var factoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                var adapter3Id = new Guid("645967a4-1392-4310-a798-8053ce3e93fd");
                if (CreateDXGIFactory1(ref factoryId, out factory) < 0) return null;
                (long Used, long Allowed)? found = null;
                for (uint i = 0; Method<EnumAdapters>(factory, EnumAdapters1)(factory, i, out var adapter) >= 0; i++)
                {
                    try
                    {
                        if (Method<Describe>(adapter, GetDesc1)(adapter, out var about) < 0
                            || about.Vendor != unchecked((uint)vendor) || about.Device != unchecked((uint)device)
                            || Method<Query>(adapter, QueryInterface)(adapter, ref adapter3Id, out var adapter3) < 0) continue;
                        try
                        {
                            // Two cards of one model: the one the game uses is the one with something in it.
                            if (Method<MemoryInfo>(adapter3, QueryVideoMemoryInfo)(adapter3, 0, 0, out var info) >= 0
                                && (found == null || (long)info.Usage > found.Value.Used)) found = ((long)info.Usage, (long)info.Budget);
                        }
                        finally { Marshal.Release(adapter3); }
                    }
                    finally { Marshal.Release(adapter); }
                }
                return found;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is MarshalDirectiveException || ex is NotSupportedException)
            {
                return null;
            }
            finally
            {
                if (factory != IntPtr.Zero) Marshal.Release(factory);
            }
        }

        private static T Method<T>(IntPtr instance, int place) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), place * IntPtr.Size));
    }
}

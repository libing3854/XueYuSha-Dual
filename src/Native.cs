using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Xys {
internal static class Native {
    // All structures use the Windows x64 ABI. See tests for size checks.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Entry { public IntPtr Device; public uint Type; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Registration {
        public ushort Page, Usage;
        public uint Flags;
        public IntPtr Window;
    }
    [DllImport("user32.dll", SetLastError=true)]
    internal static extern uint GetRawInputDeviceList([Out] Entry[] items, ref uint n, uint size);
    [DllImport("user32.dll", SetLastError=true)]
    internal static extern bool RegisterRawInputDevices(Registration[] items, uint n, uint size);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    internal static extern uint GetRawInputDeviceInfo(IntPtr device, uint cmd, IntPtr data, ref uint size);
    [DllImport("user32.dll")]
    internal static extern uint GetRawInputData(IntPtr input, uint cmd, IntPtr data, ref uint size, uint header);

    // HIDP_CAPS and HIDP_VALUE_CAPS. The range union starts at offset 56.
    [StructLayout(LayoutKind.Explicit, Size=64)]
    internal struct Caps {
        [FieldOffset(4)] public ushort ReportSize;
        [FieldOffset(48)] public ushort ValueCount;
    }
    [StructLayout(LayoutKind.Explicit, Size=72)]
    internal struct Value {
        [FieldOffset(0)] public ushort Page;
        [FieldOffset(2)] public byte Report;
        [FieldOffset(6)] public ushort Link;
        [FieldOffset(12)] public byte Range;
        [FieldOffset(18)] public ushort Bits;
        [FieldOffset(40)] public int Min;
        [FieldOffset(44)] public int Max;
        [FieldOffset(56)] public ushort First;
        [FieldOffset(58)] public ushort Last;
        public bool Match(int page, int usage, byte id) {
            return Page == page && Report == id && (First == usage || (Range != 0 && First < usage && Last >= usage));
        }
    }
    internal const int Success = 0x110000;
    [DllImport("hid.dll")] internal static extern int HidP_GetCaps(IntPtr data, out Caps caps);
    [DllImport("hid.dll")] internal static extern int HidP_GetValueCaps(int type,[Out] Value[] values, ref ushort count,IntPtr data);
    [DllImport("hid.dll")] internal static extern int HidP_GetUsageValue(int type,ushort page,ushort link,ushort usage,
        out uint value,IntPtr data,IntPtr report,uint length);
    [DllImport("hid.dll")] internal static extern int HidP_GetUsages(int type,ushort page,ushort link,
        [Out] ushort[] usages,ref uint count,IntPtr data,IntPtr report,uint length);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Pen {
        public uint Type, Id, Frame, Flags;
        public IntPtr Device, Window;
        public Point Pixel, Hi, PixelRaw, HiRaw;
        public uint Time, History;
        public int Input;
        public uint Keys;
        public ulong Performance;
        public uint Change, Padding, PenFlags, Mask, Pressure, Rotation;
        public int TiltX, TiltY;
    }
    [DllImport("user32.dll")] internal static extern bool GetPointerPenInfo(uint id, out Pen pen);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr window,int id,uint mod,uint vk);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window,int id);
    [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(Point p, uint flags);
    [DllImport("shcore.dll")] internal static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    internal struct Display {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Description;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Key;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    internal static extern bool EnumDisplayDevices(string name,uint index,ref Display display,uint flags);
}
}


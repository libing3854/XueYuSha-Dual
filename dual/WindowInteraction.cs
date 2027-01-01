using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Xys.Dual {
// Only read foreground interaction flags. No window titles or keyboard state.
internal static class WindowInteraction {
    [StructLayout(LayoutKind.Sequential)]
    internal struct GuiInfo {
        internal uint Size,Flags;
        internal IntPtr Active,Focus,Capture,MenuOwner,MoveSize,Caret;
        internal Win.Bounds CaretRect;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseInput {
        internal uint Type,AlignmentPadding; // x64 INPUT union starts at byte 8
        internal int X,Y;
        internal uint Data,Flags,Time;
        internal UIntPtr Extra;
    }
    // These are single, caller-owned structs, valid only during the call.
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int button);
    internal static bool AnyMouseButton() {
        return HeldMouseButtons()!=0 || GetAsyncKeyState(4)<0 || GetAsyncKeyState(5)<0 || GetAsyncKeyState(6)<0;
    }
    internal static int HeldMouseButtons() {
        // VK_LBUTTON and VK_RBUTTON only. Ignore the low (press history) bit.
        return (GetAsyncKeyState(1)<0?1:0) | (GetAsyncKeyState(2)<0?2:0);
    }
    [DllImport("user32.dll")] static extern uint SendInput(uint count,ref MouseInput input,int size);
    internal const uint OwnTag=0x58595336;
    internal static uint ForegroundFlags(uint thread=0) {
        var info=new GuiInfo { Size=(uint)Marshal.SizeOf(typeof(GuiInfo)) };
        return GetGUIThreadInfo(thread,ref info)?info.Flags:0;
    }
    // Never emit an entire click. Only replace the physical down withheld for
    // a verified handoff. Subsequent drag and release are ordinary mouse events.
    internal static bool Button(int button,bool down) {
        if(button!=1 && button!=2) return false;
        var input=new MouseInput { Type=0,Flags=button==1?(down?2u:4u):(down?8u:16u),Extra=new UIntPtr(OwnTag) };
        return SendInput(1,ref input,Marshal.SizeOf(typeof(MouseInput)))==1;
    }
    internal static IntPtr Target(Point p,uint exclude) {
        IntPtr window=Win.WindowFromPoint(p);
        uint pid;
        if(window==IntPtr.Zero || Win.GetWindowThreadProcessId(window,out pid)==0 || pid==exclude ||
           !Win.IsWindowVisible(window) || !Win.IsWindowEnabled(window)) return IntPtr.Zero;
        IntPtr root=Win.GetAncestor(window,2);
        if(root==IntPtr.Zero || Win.IsIconic(root) || !Win.IsWindowEnabled(root)) return IntPtr.Zero;
        return window;
    }
}
}

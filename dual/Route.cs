using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace Xys.Dual {
internal static class Win {
    [DllImport("user32.dll",EntryPoint="GetClassLongPtrW")] internal static extern UIntPtr GetClassLongPtr(IntPtr h,int index);
    [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool GetCursorPos(out Point cursor);
    [DllImport("wtsapi32.dll")] internal static extern bool WTSRegisterSessionNotification(IntPtr window,uint flags);
    [DllImport("wtsapi32.dll")] internal static extern bool WTSUnRegisterSessionNotification(IntPtr window);
    [DllImport("user32.dll")] internal static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] internal static extern int GetMessageTime();
    [DllImport("user32.dll")] internal static extern int GetSystemMetrics(int index);
    internal delegate IntPtr MouseProc(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll",SetLastError=true)] internal static extern IntPtr SetWindowsHookEx(int kind,MouseProc proc,IntPtr module,uint thread);
    [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr msg,IntPtr data);
    [DllImport("kernel32.dll")] internal static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr h,uint kind);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h,IntPtr order,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int length);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] internal static extern bool ScreenToClient(IntPtr h,ref Point p);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr h,ref Point p);
    [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr h,out Bounds r);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool PostMessage(IntPtr h,int msg,IntPtr flags,IntPtr coordinates);
    [StructLayout(LayoutKind.Sequential)] internal struct Bounds { public int L,T,R,B; }
}
internal enum Mode { Practice, NativeKrita, Client, NativePen, Desktop, Switched, Remember }
internal struct Stroke {
    public Point At;
    public int Message;
    public short Wheel;
    public int Button { get { return Message==0x201 || Message==0x202 ? 1 : Message==0x204 || Message==0x205 ? 2 : 0; } }
    public bool Down { get { return Message==0x201 || Message==0x204; } }
}
internal sealed class Gate : IDisposable {
    readonly Rectangle area;
    readonly bool extended;
    readonly Win.MouseProc callback;
    IntPtr handle;
    readonly long until;
    readonly Queue<Stroke> pending=new Queue<Stroke>(256);
    int suppressed;
    public string FaultReason { get; private set; }
    public bool Fault { get { return FaultReason!=null; } }
    public void Fail(string reason) { if(!Fault) FaultReason=reason; }
    readonly Func<int,bool,bool> sendButton;
    public bool ReleaseFailed { get; private set; }
    public int MissedMoves,MissedPresses;
    public int Matched, Hardware;
    public long LastPen;
    public bool Reverse;
    public long LastSuppressed;
    public NativeSwitch Switch;
    public readonly InputHealth Health=new InputHealth();
    public bool Suspended { get; private set; }
    bool positioning,disposed;
    public bool TransferPress(Point p,int button,uint exclude) {
        if(observeOnly || Suspended || Fault || Switch==null || p!=Switch.Anchor || !Switch.Pending(button,Sample.Now)) return false;
        Point cursor;
        if(!Win.GetCursorPos(out cursor) || !Switch.CanTransferFrom(cursor)) return false;
        var target=WindowInteraction.Target(p,exclude);
        if(target==IntPtr.Zero || !Switch.Pending(button,Sample.Now) || !ReturnMouse(p)) return false;
        if(!Win.GetCursorPos(out cursor) || cursor!=p) return false;
        var hit=WindowInteraction.Target(cursor,exclude);
        // Query the actual cursor again after the window lookup. The pen
        // driver can move it independently while the lookup is in progress.
        return Win.GetCursorPos(out cursor) && CompletePress(p,cursor,target,hit,button,Sample.Now);
    }
    internal bool CompletePress(Point expected,Point actual,IntPtr target,IntPtr hit,int button,long now) {
        if(observeOnly || Suspended || Fault || now>=until || Switch==null || !Switch.Parked || expected!=Switch.Anchor ||
           actual!=expected || target==IntPtr.Zero || target!=hit || !Switch.Pending(button,now)) return false;
        if(sendButton(button,true)) return true;
        MissedPresses++;
        return false;
    }
    public void ReleaseTransfer(int button) {
        if(observeOnly) return;
        // The corresponding down was accepted. Never silently discard a
        // failed up, retry it against another window or block the next real up.
        if(sendButton(button,false)) return;
        ReleaseFailed=true;
        FaultReason="模拟松开失败，请松开鼠标并检查拖动状态";
    }
    // Movement alone tolerates a small offset within the primary display.
    public bool RestoreRemembered(Point p) {
        Point before,after;
        if(!observeOnly || Suspended || Fault || Switch==null || p!=Switch.Anchor || Switch.Drawing(Sample.Now) ||
           !Win.GetCursorPos(out before) || !area.Contains(before) || WindowInteraction.AnyMouseButton()) return false;
        if(Win.SetCursorPos(p.X,p.Y) && Win.GetCursorPos(out after) && Switch.MovementMatches(p,after)) return true;
        MissedMoves++;
        return false;
    }
    public bool ReturnMouse(Point p) {
        if(Suspended || Fault || Sample.Now>=until || handle==IntPtr.Zero || Switch==null || p!=Switch.Anchor) return false;
        positioning=true;
        try {
            Point actual;
            if(Win.SetCursorPos(p.X,p.Y) && Win.GetCursorPos(out actual) && Switch.MovementMatches(p,actual)) return true;
            MissedMoves++;
            return false;
        } finally { positioning=false; }
    }
    internal bool Switched(Stroke e,int flags,uint tag,long now) {
        if(observeOnly || Suspended || Fault || (positioning && e.Message==512) || now>=until) return false;
        if(!Switch.Filter(e,flags,tag,now,Health)) { Hardware++; return false; }
        Matched++; LastSuppressed=now; return true;
    }
    readonly bool observeOnly;
    public Gate(Rectangle screen,bool compatibility,long deadline,Func<int,bool,bool> sender=null,bool passive=false) {
        observeOnly=passive;
        sendButton=sender ?? WindowInteraction.Button;
        area=screen; extended=compatibility; until=deadline;
        callback=Observe;
    }
    public bool Start() {
        if(disposed || Fault || handle!=IntPtr.Zero) return false;
        if(observeOnly) { Suspended=false; return true; }
        handle=Win.SetWindowsHookEx(14,callback,Win.GetModuleHandle(null),0);
        if(handle!=IntPtr.Zero) Suspended=false;
        return handle!=IntPtr.Zero;
    }
    public bool PauseIdle(long now,bool gap=false) {
        if(disposed || Fault || Switch==null) return false;
        if(gap) {
            if(!Switch.CanYieldNative(now) || !Health.CanYield) return false;
        } else if(Switch.Busy(now) || Health.PendingButtons || Health.Check(now,false)!=null) return false;
        Suspended=true;
        if(handle!=IntPtr.Zero && !Win.UnhookWindowsHookEx(handle)) return false;
        handle=IntPtr.Zero;
        if(gap && !Health.RetireGap()) return false;
        Switch.PauseIdle(gap);
        Health.ClearIdle();
        return true;
    }
    // In the opt-in reverse mode use only Raw Input to move the application cursor.
    // The hook has no device handle. Never treat an injected pen event as a mouse delta.
    internal bool Physical(int message,int flags,uint tag,long now) {
        if(observeOnly || Suspended || !Reverse || Fault || now>=until || (flags&1)!=0 || (tag&0xffffff00u)==0xff515700u) return false;
        if(message!=512 && message!=513 && message!=514 && message!=516 && message!=517 && message!=522) return false;
        Health.Record(false,message,now);
        Matched++; LastSuppressed=now;
        return true;
    }
    // Forward mode never filters hardware movement.
    internal bool Filter(Stroke e,int flags,uint tag,long now) {
        if(observeOnly || Suspended || Fault || now>=until || (flags&1)==0) return false;
        bool pen=(tag&0xffffff80u)==0xff515700u;
        bool touch=(tag&0xffffff80u)==0xff515780u;
        int b=e.Button;
        bool release=b!=0 && !e.Down && (suppressed&b)!=0;
        if(touch || (!pen && !extended && !release)) return false;
        if(b==0 && e.Message!=0x200) return false;
        if(!area.Contains(e.At)) {
            if(b==0 || e.Down || (suppressed&b)==0) return false;
        }
        // A release matching a press from before activation must reach Windows.
        if(b!=0 && !e.Down && (suppressed&b)==0) return false;
        if(pending.Count>=512) { Fail("输入队列已满"); return false; }
        bool duplicate=e.Down && (suppressed&b)!=0;
        if(e.Down) suppressed|=b; else suppressed&=~b;
        if(!duplicate) pending.Enqueue(e);
        Matched++; LastPen=now;
        return true;
    }
    IntPtr Observe(int code,IntPtr message,IntPtr data) {
        try {
            if(code==0) {
                int flags=Marshal.ReadInt32(data,12);
                if(Switch!=null) {
                    var e=new Stroke { At=new Point(Marshal.ReadInt32(data,0),Marshal.ReadInt32(data,4)),Message=message.ToInt32() };
                    if(Switched(e,flags,unchecked((uint)Marshal.ReadInt32(data,24)),Sample.Now)) return new IntPtr(1);
                } else if(Reverse) {
                    if(Physical(message.ToInt32(),flags,unchecked((uint)Marshal.ReadInt32(data,24)),Sample.Now))
                        return new IntPtr(1);
                } else if((flags&1)==0) Hardware++;
                else {
                    var e=new Stroke { At=new Point(Marshal.ReadInt32(data,0),Marshal.ReadInt32(data,4)),Message=message.ToInt32() };
                    if(Filter(e,flags,unchecked((uint)Marshal.ReadInt32(data,24)),Sample.Now)) return new IntPtr(1);
                }
            }
        } catch { Fail("鼠标钩子回调异常"); }
        return Win.CallNextHookEx(IntPtr.Zero,code,message,data);
    }
    public bool Next(out Stroke e) {
        if(pending.Count!=0) { e=pending.Dequeue(); return true; }
        e=new Stroke(); return false;
    }
    public void Dispose() {
        if(disposed) return;
        disposed=true;
        Suspended=true;
        if(handle!=IntPtr.Zero) {
            Win.UnhookWindowsHookEx(handle);
            if(Switch!=null) Switch.Finish(ReleaseTransfer);
        }
        handle=IntPtr.Zero; pending.Clear();
    }
}

// Desktop mode picks a receiver for each action, then pins it for a drag.
// The optional fixed route retains the previous per-window restrictions.
internal sealed class ClientRoute : IDisposable {
    IntPtr root,held,hover,clickWindow;
    uint process,hoverPid,clickPid;
    readonly Rectangle desktop;
    readonly uint excludedPid;
    readonly Predicate<uint> allowProcess;
    bool Automatic { get { return desktop.Width>0; } }
    int buttons,clickButton;
    Point last,clickPoint;
    long clickTime,menuUntil;
    public int Posted,Scrolls,Presses,Outside,MenuPosts,Error,Switches,Rejected;
    public bool MenuActive { get { return Sample.Now<menuUntil; } }
    public bool Failed;
    public ClientRoute(IntPtr target,uint pid) { root=target; process=pid; }
    public ClientRoute(Rectangle main,uint ignore,Predicate<uint> allowed=null) {
        if(main.Width<1 || main.Height<1) throw new ArgumentException("Invalid screen");
        desktop=main; excludedPid=ignore; allowProcess=allowed;
    }
    public bool Valid { get { return Automatic || RootAvailable; } }
    bool RootAvailable {
        get { return root!=IntPtr.Zero && Pid(root)==process && Win.IsWindowVisible(root) && !Win.IsIconic(root); }
    }
    static uint Pid(IntPtr h) {
        uint id;
        return h!=IntPtr.Zero && Win.GetWindowThreadProcessId(h,out id)!=0 ? id : 0;
    }
    void Leave() {
        if(hover!=IntPtr.Zero && Pid(hover)==hoverPid)
            Win.PostMessage(hover,0x2a3,IntPtr.Zero,IntPtr.Zero);
        hover=IntPtr.Zero; hoverPid=0;
    }
    bool Resolve(IntPtr h,Point at) {
        if(!desktop.Contains(at) || h==IntPtr.Zero) return false;
        uint pid=Pid(h);
        if(pid==0 || pid==excludedPid || (allowProcess!=null && !allowProcess(pid))) return false;
        IntPtr top=Win.GetAncestor(h,2);
        if(top==IntPtr.Zero || Pid(top)!=pid) return false;
        if(top!=root || pid!=process) {
            if(root!=IntPtr.Zero) Switches++;
            root=top; process=pid;
        }
        return true;
    }
    int ButtonMessage(Stroke e,IntPtr h) {
        if(!Automatic || !e.Down) return e.Message;
        long now=Sample.Now;
        bool twice=h==clickWindow && process==clickPid && clickButton==e.Button &&
            now-clickTime<=Win.GetDoubleClickTime() &&
            Math.Abs(e.At.X-clickPoint.X)*2<=Win.GetSystemMetrics(36) &&
            Math.Abs(e.At.Y-clickPoint.Y)*2<=Win.GetSystemMetrics(37) &&
            (Win.GetClassLongPtr(h,-26).ToUInt64()&8)!=0;
        clickWindow=twice?IntPtr.Zero:h;
        clickPid=process; clickPoint=e.At; clickTime=now; clickButton=e.Button;
        return twice ? e.Message+2 : e.Message;
    }
    public bool TryCenter(Rectangle area,out Point p) {
        p=Point.Empty;
        Win.Bounds r;
        if(!Valid || !Win.GetClientRect(root,out r) || !Win.ClientToScreen(root,ref p)) return false;
        var overlap=Rectangle.Intersect(new Rectangle(p,new Size(r.R,r.B)),area);
        if(overlap.IsEmpty || overlap.Width<=0 || overlap.Height<=0) return false;
        p=new Point(overlap.X+overlap.Width/2,overlap.Y+overlap.Height/2);
        return true;
    }
    bool Belongs(IntPtr h) {
        uint pid;
        if(h==IntPtr.Zero || Win.GetWindowThreadProcessId(h,out pid)==0 || pid!=process) return false;
        IntPtr top=Win.GetAncestor(h,2);
        if(top==root) return true;
        if(!MenuActive || top==IntPtr.Zero) return false;
        // Only menu windows from the same process and the selected owner qualify.
        var cls=new System.Text.StringBuilder(96);
        Win.GetClassName(top,cls,cls.Capacity);
        string name=cls.ToString();
        if(name!="#32768" && !name.StartsWith("Chrome_WidgetWin_",StringComparison.Ordinal) &&
           !name.StartsWith("WindowsForms10.",StringComparison.Ordinal) && name!="MozillaDropShadowWindowClass") return false;
        return Win.GetAncestor(top,3)==root || Win.GetWindow(top,4)==root;
    }
    static bool Local(IntPtr h,Point pt,bool dragging,out Point p) {
        p=pt;
        Win.Bounds r;
        if(!Win.ScreenToClient(h,ref p) || p.X<short.MinValue || p.X>short.MaxValue ||
           p.Y<short.MinValue || p.Y>short.MaxValue) return false;
        return dragging || (Win.GetClientRect(h,out r) && p.X>=0 && p.X<r.R && p.Y>=0 && p.Y<r.B);
    }
    static IntPtr Pack(Point p) { return new IntPtr((p.X&65535)|((p.Y&65535)<<16)); }
    public void Dispatch(Stroke e) {
        if(Failed) return;
        if(e.Button!=0 && !e.Down && (buttons&e.Button)==0) return;
        bool dragging=held!=IntPtr.Zero;
        IntPtr h=dragging?held:Win.WindowFromPoint(e.At);
        if(Automatic && !dragging) {
            if(!Resolve(h,e.At)) { Outside++; Leave(); return; }
        } else if(!Automatic && Pid(root)!=0 && Pid(root)!=process) {
            Error=1400; Failed=true; return;
        }
        Point pt;
        if(!RootAvailable || !Belongs(h) || !Win.IsWindowVisible(h) || !Win.IsWindowEnabled(h) ||
           !Win.IsWindowEnabled(Win.GetAncestor(h,2)) || !Local(h,e.At,Automatic && dragging,out pt)) {
            Outside++;
            if(dragging) Release();
            if(Automatic) Leave();
            return;
        }
        if(Automatic && e.Message==522 && (Win.WindowFromPoint(e.At)!=h || Pid(h)!=process ||
           e.At.X<short.MinValue || e.At.X>short.MaxValue || e.At.Y<short.MinValue || e.At.Y>short.MaxValue)) {
            Outside++; return;
        }
        if(Automatic && hover!=h) Leave();
        int next=e.Down ? buttons|e.Button : buttons&~e.Button;
        int flags=e.Message==522 ? next|((int)e.Wheel<<16) : next;
        if(!Win.PostMessage(h,ButtonMessage(e,h),new IntPtr(flags),Pack(e.Message==522?e.At:pt))) {
            Error=Marshal.GetLastWin32Error();
            if(Automatic && (Error==5 || Error==1400)) {
                Rejected++; clickWindow=IntPtr.Zero; Release(); Leave(); return;
            }
            if(Error==1400 && h!=root) { Outside++; Release(); return; }
            Failed=true; return;
        }
        if(Automatic) { hover=h; hoverPid=process; }
        if(e.Message==0x205) menuUntil=Sample.Now+12000;
        if(Win.GetAncestor(h,2)!=root || (Automatic && MenuActive && Win.GetWindow(root,4)!=IntPtr.Zero)) {
            MenuPosts++; menuUntil=Sample.Now+12000;
        } else if(e.Message==0x201) menuUntil=0;
        if(e.Down) Presses++;
        if(e.Message==522) Scrolls++;
        buttons=next; last=pt; held=buttons==0?IntPtr.Zero:h; Posted++;
    }
    void Release() {
        if(held!=IntPtr.Zero && Belongs(held)) {
            if((buttons&1)!=0) Win.PostMessage(held,0x202,new IntPtr(buttons&2),Pack(last));
            if((buttons&2)!=0) Win.PostMessage(held,0x205,IntPtr.Zero,Pack(last));
        }
        buttons=0; held=IntPtr.Zero;
    }
    public void Dispose() { Release(); Leave(); }
}
}

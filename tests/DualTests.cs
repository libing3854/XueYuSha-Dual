using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace Xys.Dual {
internal sealed class TestTarget : Form {
    public int Presses,Releases,Drags,WheelDelta;
    public bool ProbeMenu;
    public uint MenuFlags;
    [DllImport("user32.dll")] static extern bool EndMenu();
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x117 && ProbeMenu) {
            uint pid;
            var owner=Win.GetWindowThreadProcessId(Handle,out pid);
            MenuFlags=WindowInteraction.ForegroundFlags(owner);
            BeginInvoke(new Action(()=>{ if(ProbeMenu) EndMenu(); }));
        }
        if(m.Msg==0x201) { Presses++; return; }
        if(m.Msg==522) { WheelDelta+=unchecked((short)(m.WParam.ToInt64()>>16)); return; }
        if(m.Msg==0x202) { Releases++; return; }
        if(m.Msg==0x200 && m.WParam.ToInt32()==1) { Drags++; return; }
        base.WndProc(ref m);
    }
}
// Compiled into the test executable only. No input registration. The fixture
// uses a passive gate with no hook and read-only display/device enumeration.
internal sealed partial class Panel {
    internal void VerifyPanel(Action<bool,string> checkResult) {
        checkResult(mode==Mode.Switched && !targets.Visible && modes.Items.Count==2 && !broader.Checked,"safe default and no window picker");
        broader.Checked=true;
        modes.SelectedIndex=1;
        checkResult(remember && !broader.Checked && !strict.Enabled && !targets.Visible,"passive selection resets consent");
        advanced.Checked=true;
        checkResult(modes.Items.Count==7,"legacy routes in advanced options");
        advanced.Checked=false;
        modes.SelectedIndex=1;
        var fake=new Device {Id="046D:1234"};
        fake.Mouse(0,0,0,1024,120,primary.Size); MouseReport(fake);
        checkResult(logitech==null,"wheel cannot select receiver");
        fake.Mouse(1,0,0,0,0,primary.Size); MouseReport(fake);
        checkResult(logitech==fake,"relative packet confirms receiver");
        ForgetDevices();
        if(screen==null || !reader.Scan()) { Console.WriteLine("SKIP desktop hold integration: no extended tablet or raw devices"); return; }
        foreach(var d in reader.Devices.Values) if(!d.Pen && d.Logitech) { logitech=d; break; }
        if(logitech==null || WindowInteraction.AnyMouseButton()) { Console.WriteLine("SKIP desktop hold integration: receiver or buttons"); return; }
        var baseline=DisplayState.Capture(primary,screen.Area,reader,logitech);
        checkResult(baseline!=null,"desktop hold real layout baseline");
        review=new LayoutReview(baseline);
        gate=new Gate(screen.Area,false,SessionEnd,null,true) {
            Switch=new NativeSwitch(primary,screen.Area,primary.Location,logitech.Handle)
        };
        hot=true;
        DesktopUnavailable();
        checkResult(gate!=null && gate.Suspended && review.WaitingDesktop,"cursor read failure pauses instead of stopping");
        System.Threading.Thread.Sleep(195);
        CheckLayout(Sample.Now);
        checkResult(gate!=null && gate.Suspended && review.Active,"one real scan insufficient");
        System.Threading.Thread.Sleep(175);
        CheckLayout(Sample.Now);
        checkResult(gate!=null && !gate.Suspended && !review.Active && gate.Switch.Transfers==0,"passive resume after two stable reads");
        DesktopUnavailable();
        var lockMessage=Message.Create(Handle,0x2b1,new IntPtr(7),IntPtr.Zero);
        WndProc(ref lockMessage);
        checkResult(gate==null && review==null && !hot,"lock cancels pending desktop recovery");
        // Simulate an application launch gap. Gate is passive even though the
        // panel exercises the Switched branch. No hook or click is installed.
        modes.SelectedIndex=0;
        review=new LayoutReview(baseline);
        gate=new Gate(screen.Area,false,SessionEnd,null,true) {
            Switch=new NativeSwitch(primary,screen.Area,primary.Location,logitech.Handle)
        };
        hot=true;
        var same=gate;
        var t=Sample.Now;
        gate.Health.Record(false,512,t-510);
        gate.Health.Record(false,512,t-330);
        InputMismatch(gate.Health.Check(t,false));
        checkResult(gate==same && gate.Suspended && review.WaitingMouse && mousePauses==1,"system gap pauses same session");
        System.Threading.Thread.Sleep(140);
        logitech.Mouse(1,0,0,0,0,primary.Size);
        checkResult(!review.Movement(logitech,logitech,Sample.Now,0,new Point(4,4),false),"one raw report cannot resume");
        System.Threading.Thread.Sleep(22);
        logitech.Mouse(1,0,0,0,0,primary.Size);
        checkResult(review.Movement(logitech,logitech,Sample.Now,0,new Point(5,6),false) && gate.Suspended,"fresh movement allows review only");
        System.Threading.Thread.Sleep(70);
        CheckLayout(Sample.Now);
        checkResult(gate==same && gate.Suspended,"layout check after mouse gap requires two samples");
        System.Threading.Thread.Sleep(180);
        CheckLayout(Sample.Now);
        checkResult(gate==same && !same.Suspended && same.Switch.Transfers==0 && same.Switch.Returns==0 &&
            same.Health.Check(Sample.Now,false)==null,"no stale input replay on passive resume");
        t=Sample.Now;
        gate.Health.Record(true,512,t-359);
        gate.Health.Record(true,512,t-230);
        InputMismatch(gate.Health.Check(t,false));
        checkResult(gate==same && gate.Suspended && review.WaitingMouse && mousePauses==2,"359 ms raw-only movement waits safely");
        var cancel=Message.Create(Handle,0x312,new IntPtr(HotId),IntPtr.Zero);
        WndProc(ref cancel);
        checkResult(gate==null && !hot && review==null,"F10 ends repeated review");
    }
}
internal static class DualTests {
    static int n;
    static void Check(bool ok,string text) {
        if(!ok) { Console.WriteLine("FAIL "+text); Environment.Exit(1); }
        n++;
    }
    static Stroke At(int msg,int x=3000,int y=450) {
        return new Stroke {Message=msg,At=new Point(x,y)};
    }
    static void Switching() {
        Rectangle main=new Rectangle(0,0,2560,1440), tablet=new Rectangle(2560,0,1920,1200);
        var mouse=new Device { Handle=new IntPtr(15) };
        var s=new NativeSwitch(main,tablet,new Point(20,30),mouse.Handle);
        int moves=0,delta=0;
        Point actual=Point.Empty;
        Func<Point,bool> warp=p=>{ moves++; actual=p; return true; };
        Action<Stroke> send=e=>{ Check(e.Message==522,"only wheel can be posted"); delta+=e.Wheel; };
        const uint pen=0xff515700;
        using(var g=new Gate(tablet,false,5000){ Reverse=true, Switch=s }) {
            foreach(int msg in new[]{512,513,514,513,514,516,517,522})
                Check(!g.Switched(At(msg,124,99),0,0,100),"native mouse "+msg);
            Check(s.Presses==3 && g.Matched==0 && s.Anchor==new Point(124,99),"no replacement clicks");
            Check(g.Switched(At(512),1,0,110),"suppress short hover during handoff");
            s.Sync(s.Anchor,4,200,warp);
            s.Sync(s.Anchor,0,320,warp);
            Check(!g.Switched(At(512),1,0,350) && s.Parked,"pen hover takes system pointer after menu closes");
            Check(!g.Switched(At(513),0,pen,351) && s.Drawing(351),"pen down passes");
            Check(g.Switched(At(512),0,0,360),"mouse movement parked during pen contact");
            mouse.Mouse(12,-10,0,0,0,main.Size); s.Raw(mouse,361,warp,send);
            Check(moves==0 && s.Anchor==new Point(136,89),"drawing protects pointer");
            Check(g.Switched(At(513),0,0,370),"mouse cannot draw on wrong display");
            Check(g.Switched(At(522),0,0,371),"redirect wheel");
            mouse.Mouse(0,0,0,1024,-120,main.Size);
            s.Raw(mouse,372,warp,send); s.Raw(mouse,373,warp,send);
            Check(moves==0 && delta==-120,"wheel once with no focus handoff");
            Check(!g.Switched(At(514),1,pen,380) && !s.Drawing(380),"pen release passes");
            Check(g.Switched(At(514,100),0,0,381),"withheld button release stays paired");
            Check(g.Switched(At(512),0,0,390),"request handoff");
            s.Raw(new Device{Handle=new IntPtr(17),DX=100},390,warp,send);
            s.Raw(new Device{Handle=mouse.Handle,Pen=true,DX=100},390,warp,send);
            s.Raw(new Device{Handle=mouse.Handle,Absolute=true,DX=100},390,warp,send);
            Check(moves==0 && s.Parked,"foreign, pen and absolute packets cannot claim cursor");
            mouse.Mouse(3,1,0,0,0,main.Size); s.Raw(mouse,391,warp,send);
            Check(actual==new Point(139,90) && moves==1 && !s.Parked,"return to stored physical position");
            Check(!g.Switched(At(513,139,90),0,0,392),"first aligned click native");
            Check(g.Switched(At(512),1,pen,700) && g.Switched(At(513),1,pen,701),"protect native drag");
            Check(!g.Switched(At(514,180),0,0,702) && g.Switched(At(514),1,pen,710),"drag release paired");
            s.Observe(new Point(3100,750));
            Check(s.Parked && g.Switched(At(516),0,0,715) && g.Switched(At(517),0,0,716),"driver warp without hook");
            s.Contact(true,720);
            Check(s.Drawing(730) && !s.Drawing(980),"pressure expires on lost sample");
            Check(g.Switched(At(512),0,0,990),"pending transfer");
            s.Raw(mouse,1200,warp,send);
            Check(moves==1 && s.Parked,"stale raw cannot warp");
            Check(g.Switched(At(512),0,0,1210),"prepare rapid handoff");
            g.Switched(At(513),1,pen,1211); g.Switched(At(514),1,pen,1212);
            s.Raw(mouse,1213,warp,send);
            Check(moves==1 && s.Parked,"new pen press cancels older transfer");
            Check(!g.Switched(At(513),0,0,5000),"deadline opens input");
            foreach(int msg in new[]{0x207,0x208,0x20b,0x20c})
                Check(!g.Switched(At(msg),0,0,1300),"parked middle/side button passes "+msg);
            Check(g.Switched(At(512),0,0,1310) && !g.Fault,"switched route survives middle button");
        }
    }
    static void ClickRecovery() {
        var main=new Rectangle(0,0,2560,1440);
        var tablet=new Rectangle(2560,0,1920,1200);
        var start=new Point(180,600);
        var mouse=new Device {Handle=new IntPtr(28)};
        var s=new NativeSwitch(main,tablet,start,mouse.Handle);
        int wheels=0;
        // Reproduce the 0.7.2 symptom with an injected pen-down and no matching up.
        s.Filter(At(513),1,0,100);
        Check(s.Filter(At(513),0,0,200) && s.Filter(At(514),0,0,210),"protect the first click during pen contact");
        Check(s.Filter(At(522),0,0,220),"wheel routing stays independent");
        mouse.Mouse(0,0,0,1024,-120,main.Size);
        s.Raw(mouse,221,p=>false,e=>wheels++);
        Check(wheels==1 && s.Drawing(221),"wheel works despite lost pen up");
        Check(!s.NeedsButtonCheck(699) && s.NeedsButtonCheck(700),"allow a short gap in pen reports");
        s.Reconcile(700,1,0);
        Check(s.Drawing(700),"do not unlock when Windows confirms a held button");
        s.Contact(true,800);
        s.Reconcile(900,0,0);
        Check(s.Drawing(900) && s.Recovered==0,"fresh pen contact remains protected");
        s.Reconcile(1100,0,0);
        Check(!s.Drawing(1100) && s.Recovered==1,"lost release repaired without synthetic click");
        var actual=new Point(501,720);
        s.Sync(actual,0,1110,p=>{throw new Exception("unexpected warp");});
        Check(!s.Parked && s.Anchor==actual,"resync in primary even if actual cursor differs from marker");
        s.Observe(new Point(3000,600));
        Check(!s.Filter(At(513,502,720),0,0,1120) && !s.Parked,"first real main click passes before next sync");
        Check(!s.Filter(At(514,502,720),0,0,1130),"matching up passes");
        s.Observe(new Point(3000,600));
        s.Filter(At(516),0,0,1200);
        s.Reconcile(1500,0,2);
        Check(s.Filter(At(517),0,0,1510),"still-held physical button keeps paired release");
        s.Filter(At(513),0,0,1600);
        s.Reconcile(1900,0,0);
        Check(!s.Filter(At(516,300,600),0,0,1910),"lost withheld up does not block next right click");
        s.Filter(At(517,300,600),0,0,1920);
        s=new NativeSwitch(main,tablet,start,mouse.Handle);
        for(int i=0;i<5;i++) {
            s.Contact(true,2000+i*100);
            s.Filter(At(513),0,0,2010+i*100); s.Filter(At(514),0,0,2020+i*100);
        }
        Check(s.Cooldowns==0,"confirmed drawing does not count towards failure limit");
        s.Contact(false,2600);
        Action<int> miss=t=>{s.Filter(At(513),0,0,t);s.Filter(At(514),0,0,t+20);};
        miss(2800); miss(3000); miss(8000);
        Check(s.Cooldowns==0,"isolated failures expire");
        miss(8300);
        s.Filter(At(513,111),0,0,8420); s.Filter(At(514,111),0,0,8430);
        miss(8600); miss(8800);
        Check(s.Cooldowns==0,"native click resets failed handoff count");
        miss(9000);
        Check(s.Cooldowns==1 && s.Transfers==0,"three consecutive failures pause transfer instead of stopping");
        for(int t=9100;t<11000;t+=150) miss(t);
        Check(s.Cooldowns==1,"clicks inside cooldown cannot extend or restart it");
        Check(s.CoolingDown(11019) && !s.CoolingDown(11020),"pause ends at exactly two seconds");
        Check(s.Filter(At(513),0,0,11015) && !s.Pending(1,11021) &&
            s.Filter(At(514),0,0,11030),"a held click from cooldown must not replay after expiry");
        Check(s.Filter(At(513),0,0,11040) && s.Pending(1,11041),"fresh down can transfer after original deadline");
        s.Filter(At(514),0,0,11050);
        s.Filter(At(513,111),0,0,11100); s.Filter(At(514,111),0,0,11120);
        miss(11500); miss(11700); miss(11900);
        Check(s.Cooldowns==2,"failed count resets and cooldown can repeat");
        int chances=0;
        for(int i=1;i<=240;i++) {
            long t=11900L+i*250;
            s.Filter(At(513),0,0,t);
            if(s.Pending(1,t+1)) chances++;
            s.Filter(At(514),0,0,t+20);
        }
        Check(chances>0 && s.Cooldowns>2,"one minute of repeated parked clicks still gets transfer opportunities");
        Check(!s.Filter(At(513,110),0,0,72000) && !s.Filter(At(514,110),0,0,72010),
            "native main clicks survive repeated cooldown");
    }
    static void MenuContention() {
        var s=new NativeSwitch(new Rectangle(0,0,2560,1440),new Rectangle(2560,0,1920,1200),
            new Point(200,120),new IntPtr(12));
        int warps=0;
        s.Filter(At(516,200),0,0,1000); s.Filter(At(517,200),0,0,1020);
        for(int i=0;i<10;i++) s.Sync(At(512).At,4,1030+i*15,p=>{warps++;return true;});
        Check(!s.Conflict && s.Parked && warps==4,"menu contention yields without stopping session");
        Check(!s.Filter(At(513,250),0,0,1200) && !s.Filter(At(514,250),0,0,1210),
            "next primary click stays native after contention");
    }
    static void TransferSafety() {
        var main=new Rectangle(0,0,2560,1440);
        var tablet=new Rectangle(2560,0,1920,1200);
        Point edge=new Point(2559,400),across=new Point(2560,400),nearby=new Point(2558,400);
        var mouse=new Device {Handle=new IntPtr(15)};
        var s=new NativeSwitch(main,tablet,edge,mouse.Handle);
        int downs=0,ups=0;
        bool accept=false;
        IntPtr target=new IntPtr(33);
        Func<int,bool,bool> send=(button,down)=>{
            if(down) downs++; else ups++;
            return accept;
        };
        // Only a recording delegate can run here. No real hook, warp or click.
        using(var gate=new Gate(tablet,false,Panel.SessionEnd,send) {Switch=s}) {
            Check(s.MovementMatches(edge,nearby) && s.MovementMatches(edge,new Point(2557,402)) &&
                !s.MovementMatches(edge,across) && !s.MovementMatches(edge,new Point(2556,400)),
                "movement tolerance cannot cross a display boundary");
            s.Filter(At(513),0,0,1000);
            Check(!gate.CompletePress(edge,across,target,target,1,1001),"block one pixel across display");
            Check(!gate.CompletePress(edge,nearby,target,target,1,1001),"press requires exact pixel on same display");
            Check(!gate.CompletePress(edge,edge,target,new IntPtr(34),1,1001),"block changed window");
            Check(!gate.CompletePress(edge,edge,IntPtr.Zero,IntPtr.Zero,1,1001),"block missing window");
            Check(!gate.CompletePress(edge,edge,target,target,1,1061) && downs==0,"recheck deadline before sending");
            Check(!gate.CompletePress(edge,edge,target,target,1,1002) && !gate.Fault &&
                gate.MissedPresses==1 && downs==1,"refused down drops just this operation");
            s.Filter(At(514),0,0,1010);
            accept=true;
            mouse.Mouse(0,0,0,1,0,main.Size);
            s.Filter(At(513),0,0,1100);
            s.TryPress(mouse,1101,edge,(at,b)=>gate.CompletePress(at,at,target,target,b,1101),gate.ReleaseTransfer);
            Check(downs==2 && s.TransferredButton==1,"exact verified handoff");
            accept=false;
            s.Finish(gate.ReleaseTransfer);
            s.Finish(gate.ReleaseTransfer);
            Check(ups==1 && gate.Fault && gate.ReleaseFailed && gate.FaultReason.Contains("松开"),
                "failed release at stop is visible and not retried");
            Check(!gate.Switched(At(513),0,0,1200) && !gate.Switched(At(514),0,0,1210),
                "release failure immediately opens native input");
        }
        s=new NativeSwitch(main,tablet,edge,mouse.Handle);
        using(var gate=new Gate(tablet,false,Panel.SessionEnd,send) {Switch=s}) {
            s.Filter(At(513),0,0,2000);
            s.TryPress(mouse,2001,edge,(at,b)=>{s.Filter(At(514),0,0,2002);return true;},gate.ReleaseTransfer);
            Check(gate.ReleaseFailed && ups==2 && s.TransferredButton==0,
                "reentrant physical release failure also fails open");
        }
    }
    static void WindowOwnership() {
        Check(Marshal.SizeOf(typeof(WindowInteraction.GuiInfo))==72 &&
            Marshal.OffsetOf(typeof(WindowInteraction.GuiInfo),"CaretRect").ToInt32()==56,"x64 GUI thread structure");
        Check(Marshal.SizeOf(typeof(WindowInteraction.MouseInput))==40 &&
            Marshal.OffsetOf(typeof(WindowInteraction.MouseInput),"X").ToInt32()==8 &&
            Marshal.OffsetOf(typeof(WindowInteraction.MouseInput),"Flags").ToInt32()==20 &&
            Marshal.OffsetOf(typeof(WindowInteraction.MouseInput),"Extra").ToInt32()==32,"x64 mouse structure");
        Rectangle main=new Rectangle(0,0,2560,1440),tablet=new Rectangle(-1920,0,1920,1200);
        var mouse=new Device { Handle=new IntPtr(23) };
        var anchor=new Point(71,95);
        var remote=new Point(-310,350);
        var s=new NativeSwitch(main,tablet,anchor,mouse.Handle);
        int warps=0,downs=0;
        Func<Point,bool> warp=p=>{ warps++; return p==s.Anchor; };
        Func<Point,int,bool> press=(p,b)=>{ downs++; return p==s.Anchor && (b==1 || b==2); };
        Func<int,int,bool> physical=(msg,t)=>s.Filter(At(msg,remote.X,remote.Y),0,0,t);
        s.Observe(remote);
        Check(physical(513,20),"parked press withheld from drawing screen");
        Check(s.CanTransferFrom(remote) && !s.CanTransferFrom(new Point(211,300)) &&
              !s.CanTransferFrom(new Point(3010,250)),"never redirect from another desktop location");
        mouse.Mouse(0,0,0,1,0,main.Size);
        int releases=0;
        Action<int> release=b=>{ releases++; };
        s.TryPress(mouse,21,anchor,press,release); s.TryPress(mouse,22,anchor,press,release);
        Check(downs==1 && s.Transfers==1 && !s.Parked && s.Blocked==0,"one transfer per physical button");
        Check(!s.Filter(At(513,71,95),1,WindowInteraction.OwnTag,23) && s.Protected(500),"own input cannot acquire pen");
        s.Sync(remote,2,600,warp);
        Check(warps==1 && s.Repairs==1 && !s.Parked,"correct external warp during window drag");
        Check(!s.Filter(At(512,81,105),0,0,610) && !s.Filter(At(514,81,105),0,0,620),"native drag and release");
        mouse.Mouse(0,0,0,2,0,main.Size);
        s.Observe(remote);
        Check(physical(516,1200),"parked right down");
        mouse.Mouse(0,0,0,4,0,main.Size);
        s.TryPress(mouse,1201,s.Anchor,press,release);
        Check(!s.Filter(At(517,81,105),0,0,1240) && downs==2,"native right release");
        mouse.Mouse(0,0,0,8,0,main.Size);
        Check(s.Filter(At(512,-310),1,0,2000),"custom popup grace beyond 180 ms");
        s.Sync(s.Anchor,16,2100,warp);
        s.Sync(remote,16,5000,warp);
        Check(s.Protected(5000) && warps==2,"native menu retained past timeout");
        s.Sync(s.Anchor,0,5010,warp);
        Check(!s.Protected(5010),"closing menu releases ownership");
        s.Observe(remote);
        foreach(string reason in new[]{"missing marker","moved marker","expired","release","new stroke","wrong device","press during stroke"}) {
            if(reason=="press during stroke") s.Contact(true,5100);
            physical(513,5100);
            mouse.Mouse(0,0,0,1,0,main.Size);
            if(reason=="release") physical(514,5101);
            if(reason=="new stroke") s.Contact(true,5101);
            if(reason=="press during stroke") s.Contact(false,5101);
            Point? visible=reason=="missing marker"?null:reason=="moved marker"?(Point?)anchor:s.Anchor;
            s.TryPress(reason=="wrong device"?new Device{Handle=new IntPtr(14),LastFlags=1,Buttons=1}:mouse,
                reason=="expired"?5200:5102,visible,press,release);
            Check(downs==2,"no parked press on "+reason);
            if(reason!="release") physical(514,5210);
            mouse.Mouse(0,0,0,2,0,main.Size);
            s.Contact(false,5212);
        }
        s.Contact(true,5300);
        Point before=s.Anchor;
        for(int i=0;i<50;i++) {
            mouse.Mouse(2,1,0,0,0,main.Size);
            s.Raw(mouse,5301+i,warp,e=>{throw new Exception("unexpected message");});
        }
        Check(s.Anchor==new Point(before.X+100,before.Y+50) && warps==2,"no lost coalesced deltas while drawing");
        s.Contact(false,5400);
        s.Sync(s.Anchor,0,5401,warp);
        s.Filter(At(513,200,150),0,0,5402);
        for(int i=0;i<5;i++) s.Sync(remote,2,5410+i*12,warp);
        Check(s.Conflict && warps==6,"contention limit");
        s.Finish(release);
        Check(releases==0,"no extra release after real up or ordinary drag");
        s=new NativeSwitch(main,tablet,anchor,mouse.Handle);
        s.Observe(remote); physical(513,7000); mouse.Mouse(0,0,0,1,0,main.Size);
        s.TryPress(mouse,7001,anchor,(p,b)=>{ physical(514,7002); return true; },release);
        Check(releases==1 && s.TransferredButton==0,"reentrant physical up releases once");
        physical(513,7100);
        s.TryPress(mouse,7101,anchor,press,release);
        Check(s.TransferredButton==1,"replacement drag tracked");
        s.Finish(release); s.Finish(release);
        Check(releases==2 && s.TransferredButton==0,"stop during replacement drag");
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string file,int index,int width,int height,out IntPtr handle,out uint id,uint count,uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
    static void Stability() {
        var stale=new InputHealth();
        stale.Record(true,512,1000);
        stale.Record(false,512,1200);
        Check(stale.Check(1660,false)==null && stale.Check(601200,false)==null,"0.7.4 stale timestamp regression");
        foreach(bool raw in new[]{false,true}) {
            var h=new InputHealth();
            h.Record(raw,512,1200);
            for(int i=1200;i<=601200;i+=10)
                if(h.Check(i,false)!=null) throw new Exception("idle timer accumulated a missed movement");
            Check(h.IgnoredBursts==1,"one unmatched move counted once in ten minutes");
            h.Record(raw,512,602000);
            h.Record(raw,512,602150);
            int limit=raw?350:450;
            Check(h.Check(602000+limit-1,false)==null && h.Check(602000+limit,false)!=null,
                "continued one-way movement is not ignored");
            h=new InputHealth();
            h.Record(raw,513,1000);
            h.Record(!raw,512,1005);
            Check(h.Check(1000+limit,false)!=null,"movement does not conceal missing down");
            h=new InputHealth();
            h.Record(raw,514,1000);
            h.Record(!raw,514,1010);
            h.Record(raw,522,1011);
            Check(h.Check(2000,false)!=null,"wheel is separate from button stream");
            h=new InputHealth();
            h.Record(raw,512,1000,true);
            Check(h.Check(1500,true)!=null,"unpaired movement while dragging fails open");
            h.Record(!raw,512,1501,true);
            Check(h.Check(1501,true)!=null,"late movement cannot mask a drag fault");
            h=new InputHealth();
            h.Record(raw,513,1000);
            h.Record(raw,514,1001);
            h.Record(raw,513,1002);
            h.Record(!raw,513,1003);
            Check(h.PendingButtons,"first raw press cannot authorize a newer press");
            h.Record(!raw,514,1004);
            h.Record(!raw,513,1005);
            Check(!h.PendingButtons && h.Check(2000,false)==null,"ordered presses drain");
            for(int i=0;i<33;i++) h.Record(raw,513,2000+i);
            Check(h.Check(2033,false)!=null,"bounded button queue fails open");
        }
        var pair=new InputHealth();
        for(int i=0;i<5000;i++) {
            pair.Record(false,512,1000+i);
            if(i%10==0) pair.Record(true,512,1000+i);
            if(pair.Check(1000+i,false)!=null) throw new Exception("coalesced input");
        }
        Check(pair.Check(8000,false)==null,"coalesced input and idle");
        pair.Record(false,513,9000);
        pair.Record(false,514,9001);
        pair.Record(true,514,9002);
        Check(pair.Check(9500,false)!=null,"reversed button sequence not accepted");
        var layout=new LayoutReview("A");
        layout.Begin(1000);
        layout.Begin(1050);
        Check(!layout.Due(1100) && layout.Due(1300),"coalesce layout signals");
        Check(layout.Sample("A",1300)==ReviewResult.Wait,"need two samples");
        Check(layout.Sample("A",1500)==ReviewResult.Resume,"unchanged layout resumes");
        layout.Begin(2000);
        layout.Sample("A",2200);
        layout.Cancel();
        Check(!layout.Active && !layout.Due(2400) && layout.Sample("A",2400)!=ReviewResult.Resume,
            "F10 invalidates pending checks");
        layout.Begin(3000);
        Check(layout.Sample("B",3250)==ReviewResult.Stop,"real change stops");
        layout.Begin(4000);
        Check(layout.Sample(null,4300)==ReviewResult.Stop,"unknown layout stops");
        layout.Begin(5000);
        layout.Begin(6900);
        Check(layout.Expired(7100),"repeated notifications do not extend the timeout");
    }
    static void LayoutAndPause() {
        var path=typeof(DisplayState.Path);
        var mode=typeof(DisplayState.DisplayMode);
        Check(Marshal.SizeOf(path)==72 && Marshal.OffsetOf(path,"SourceMode").ToInt32()==12 &&
            Marshal.OffsetOf(path,"TargetAdapter").ToInt32()==20 && Marshal.OffsetOf(path,"Rotation").ToInt32()==40 &&
            Marshal.OffsetOf(path,"Scaling").ToInt32()==44 &&
            Marshal.OffsetOf(path,"Available").ToInt32()==60 && Marshal.OffsetOf(path,"Flags").ToInt32()==68,"x64 DISPLAYCONFIG_PATH_INFO");
        Check(Marshal.SizeOf(mode)==64 && Marshal.OffsetOf(mode,"Adapter").ToInt32()==8 &&
            Marshal.OffsetOf(mode,"Width").ToInt32()==16 && Marshal.OffsetOf(mode,"X").ToInt32()==28 &&
            Marshal.OffsetOf(mode,"Y").ToInt32()==32,"x64 DISPLAYCONFIG_MODE_INFO");
        var a=new DisplayState.Path {SourceAdapter=7,TargetAdapter=7,TargetId=12,Available=1,Flags=1,Rotation=1};
        var b=a; b.SourceMode=1; b.SourceId=1; b.TargetId=13;
        var m=new DisplayState.DisplayMode {Kind=1,Width=1920,Height=1080,Adapter=7};
        var modes=new[]{m,m}; modes[1].Id=1; modes[1].X=-1920;
        var paths=new[]{a,b};
        Func<string> read=()=>DisplayState.Describe(paths,2,modes,2);
        var original=read();
        Check(original!=null && DisplayState.Describe(new[]{b,a},2,modes,2)==original,"enumeration order ignored");
        Check(DisplayState.Describe(paths,3,modes,2)==null && DisplayState.Describe(paths,2,modes,3)==null &&
            DisplayState.Describe(paths,2,modes,1)==null,"path and mode bounds");
        paths[1].Rotation=3;
        Check(read()!=null && read()!=original,"180 degree rotation detected");
        paths[1]=b; paths[1].TargetId++;
        Check(read()!=original,"replacement output detected");
        paths[1]=b; modes[1].X=1920;
        Check(read()!=original,"negative origin changed");
        modes[1].Kind=2;
        Check(read()==null,"target union is not a source");
        paths[1].SourceMode=uint.MaxValue;
        Check(read()==null,"missing mode index");

        var main=new Rectangle(0,0,2560,1440);
        var tablet=new Rectangle(2560,0,1920,1200);
        var mouse=new Device {Handle=new IntPtr(9)};
        var point=new Point(300,450);
        var s=new NativeSwitch(main,tablet,point,mouse.Handle);
        int sends=0;
        using(var g=new Gate(tablet,false,Panel.SessionEnd,(k,d)=>{sends++;return true;}){Switch=s}) {
            g.Switched(At(512),0,0,100);
            g.Switched(At(522),0,0,102);
            Check(g.PauseIdle(110) && g.Suspended,"idle pause");
            foreach(int msg in new[]{512,513,514,522}) Check(!g.Switched(At(msg),0,0,115),"pause passes "+msg);
            mouse.Mouse(5,6,0,1024,120,main.Size);
            s.Raw(mouse,120,p=>{sends++;return true;},e=>sends++);
            Check(s.Anchor==point && sends==0 && g.Health.Check(900,false)==null,"pause forgets stale requests");
            Check(!g.CompletePress(point,point,new IntPtr(2),new IntPtr(2),1,130) && sends==0,"no transfer in review");
            g.Dispose();
            Check(!g.PauseIdle(140) && !g.Switched(At(513),0,0,150),"disposed gate stays inert");
        }
        s=new NativeSwitch(main,tablet,point,mouse.Handle);
        using(var g=new Gate(tablet,false,Panel.SessionEnd){Switch=s}) {
            s.Contact(true,100);
            Check(!g.PauseIdle(101),"pen contact blocks review");
            s.Contact(false,102);
            g.Switched(At(513,300,450),0,0,106);
            g.Health.Record(true,513,107);
            Check(!g.PauseIdle(110),"held drag blocks review");
            g.Switched(At(514,300,450),0,0,111);
            Check(!g.PauseIdle(112),"unconfirmed up blocks review");
            g.Health.Record(true,514,113);
            Check(g.PauseIdle(114),"released button allows review");
        }
    }
    static void SessionChecks() {
        string name=@"Local\XysTest-"+Guid.NewGuid().ToString("N");
        using(var first=new InstanceSignal(name)) {
            Check(first.First && !first.Requested(),"first instance idle");
            using(var other=new InstanceSignal(name))
                Check(!other.First && first.Requested() && !first.Requested(),"duplicate requests one wake");
        }
        using(var next=new InstanceSignal(name)) Check(next.First,"instance released on exit");
        var log=new SessionLog(System.IO.Path.Combine(Application.ExecutablePath,"invalid.txt"));
        log.Add("launch"); log.FlushOnExit();
        Check(log.Failed && log.Snapshot().Contains(Panel.VersionLabel+" run="),"read-only session diagnostics");
        for(int i=0;i<130;i++) log.Add("summary="+i);
        log.FlushOnExit();
        var lines=log.Snapshot().Split(new[]{Environment.NewLine},StringSplitOptions.None);
        Check(lines.Length==128 && lines[0].EndsWith("summary=2") && lines[127].EndsWith("summary=129"),"bounded memory log");
    }
    static void DesktopRecovery() {
        var review=new LayoutReview("A");
        review.Begin(1000,true);
        Check(review.WaitingDesktop && review.RetryUnavailable(1180) && !review.Due(1300),"desktop temporarily unavailable");
        Check(review.Sample("A",1500)==ReviewResult.Wait,"first good desktop sample");
        Check(review.RetryUnavailable(1700) && review.Sample("A",2000)==ReviewResult.Wait,"interrupted sample resets");
        Check(review.Sample("A",2200)==ReviewResult.Resume && !review.Active,"desktop recovery");
        review.Begin(3000,true);
        review.Begin(32000);
        Check(!review.RetryUnavailable(33000) && review.Sample("A",33100)==ReviewResult.Stop,"bounded hold across repeated notices");
        review.Begin(34000,true);
        review.Cancel();
        Check(!review.RetryUnavailable(34200) && review.Sample("A",34300)==ReviewResult.Stop,"F10 prevents wait restart");
        review.Begin(35000,true);
        Check(review.Sample("B",35500)==ReviewResult.Stop,"desktop changed during wait");
        review.Begin(36000);
        Check(!review.RetryUnavailable(36200),"ordinary review never extends deadline");
        var unknown=new LayoutReview(null);
        unknown.Begin(37000,true);
        Check(unknown.Sample(null,37300)==ReviewResult.Stop,"unknown baseline never resumes");
    }
    static void RememberRules() {
        Rectangle main=new Rectangle(0,0,2560,1440),tablet=new Rectangle(-1920,0,1920,1200);
        var mouse=new Device {Handle=new IntPtr(23),Id="046D:1234"};
        var s=new NativeSwitch(main,tablet,new Point(10,60),mouse.Handle);
        var off=new Point(-100,200);
        int calls=0;
        Func<Point,bool> move=p=>{ calls++; return true; };
        mouse.Mouse(2,4,0,0,0,main.Size);
        Check(!s.RememberMove(mouse,new Point(25,70),1000,0,true,move) && s.Anchor==new Point(25,70),"native movement counted once");
        Check(!s.RememberMove(mouse,off,1010,0,false,move),"no positive pen release");
        Check(!s.RememberMove(mouse,off,1020,1,true,move),"held buttons block return");
        s.Contact(true,1030,true);
        Check(!s.RememberMove(mouse,off,9000,0,true,move) && s.Drawing(9000),"strict contact keeps blocking until release");
        s.Contact(false,9010,true);
        mouse.Mouse(2,4,0,1024,120,main.Size);
        Check(!s.RememberMove(mouse,off,9020,0,true,move),"wheel does not switch");
        mouse.Mouse(2,4,0,1,0,main.Size);
        Check(!s.RememberMove(mouse,off,9030,0,true,move),"button does not switch");
        mouse.Mouse(2,4,0,2,0,main.Size);
        Check(!s.RememberMove(mouse,off,9040,0,true,move),"release does not switch");
        mouse.Mouse(2,4,0,0,0,main.Size);
        Check(!s.RememberMove(mouse,new Point(3000,200),9050,0,true,move) && calls==0,"unbound screen ignored");
        s.ReturnPercent=50;
        Check(!s.RememberMove(mouse,off,9060,0,true,p=>false) && s.Anchor==new Point(25,70),"position failure retains anchor");
        Check(s.RememberMove(mouse,off,9070,0,true,move) && calls==1 && s.Anchor==new Point(26,72),"negative origin and scaled first delta");
        mouse.Handle=new IntPtr(24);
        Check(!s.RememberMove(mouse,off,9080,0,true,move) && calls==1,"different mouse rejected");
        using(var g=new Gate(tablet,false,Panel.SessionEnd,(k,down)=>{calls++;return true;},true){Switch=s}) {
            Check(g.Start() && g.PauseIdle(9090) && g.Start(),"passive lifecycle without hook");
            Check(!g.Switched(At(513,-50,48),0,0,9100) && !g.Filter(At(513,-50,48),1,0xff515700,9100),
                "passive mode refuses all withholding");
            g.ReleaseTransfer(1);
            Check(!g.TransferPress(s.Anchor,1,0) && calls==1,"passive path cannot send clicks");
        }
        s=new NativeSwitch(main,tablet,off,mouse.Handle);
        var start=s.Anchor;
        s.MarkerPercent=25; s.Contact(true,100,true);
        mouse.Mouse(1,-1,0,0,0,main.Size);
        for(int i=0;i<4;i++) s.Raw(mouse,110+i,move,e=>calls++);
        Check(s.Anchor==new Point(start.X+1,start.Y-1) && calls==1,"fractional marker deltas retained without warping");
        foreach(int step in new[]{8,4,2,1}) {
            var h=new InputHealth();
            for(int t=1000;t<11000;t+=step) {
                h.Record(false,512,t);
                h.Record(true,512,t);
                if(t%80==0 && h.Check(t,false)!=null) throw new Exception("rate check");
            }
            Check(h.Check(15000,false)==null && h.IgnoredBursts==0,"paired stream and delayed checks "+1000/step+" Hz");
        }
    }
    static void BindingsAndPens() {
        var book=new PenSources();
        var a=new Device {Pen=true}; var b=new Device {Pen=true};
        a.Data.Update(.3,.4,.8,null,null,"接触");
        Check(book.Update(a,true) && book.Verified==a,"active contact verified");
        b.Data.Update(.4,.5,0,null,null,"悬停");
        Check(book.Update(b,false) && book.Holding(Sample.Now,true) && book.Holding(Sample.Now,false),"unrelated hover cannot clear contact");
        Check(!book.Update(a,false) && book.Holding(Sample.Now+5000,true),"stale HID report ignored");
        b.Data.Update(.4,.5,.4,null,null,"接触"); book.Update(b,false);
        a.Data.Update(.3,.4,0,null,null,"悬停"); book.Update(a,false);
        Check(!book.Holding(Sample.Now,true) && book.Holding(b.Data.Stamp,false),"verified mode isolates source");
        book.Clear();
        Check(book.Verified==null && !book.Holding(Sample.Now,false),"device reset clears pressure");
        var main=new MonitorInfo {Id="main",Name="primary",Main=true,InterfacePath="demo-m"};
        var pen=new MonitorInfo {Id="HAT1",Name="tablet",InterfacePath="demo-t"};
        var twin=new MonitorInfo {Id="HAT1",Name="tablet",InterfacePath="demo-t2"};
        var screens=new System.Collections.Generic.List<MonitorInfo>{main,pen,twin};
        Check(Bindings.CanBind(true,pen,false) && Bindings.CanBind(false,main,false) &&
            !Bindings.CanBind(false,pen,false) && !Bindings.CanBind(true,pen,true),"bind only while stopped and on compatible screen");
        var all=new Rectangle(-1920,0,4480,1440);
        var box=new Rectangle(0,0,340,129);
        var left=Devices.Fit(new Rectangle(-1920,0,1920,1200),all,box);
        var right=Devices.Fit(new Rectangle(0,0,2560,1440),all,box);
        Check(left.Right<right.Left && left.Width<right.Width && box.Contains(left) && box.Contains(right),"screen diagram keeps negative coordinates");
        string path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N")+".tmp");
        try {
            var config=new Bindings(path);
            Check(config.Tablet(screens)==null,"ambiguous tablets require selection");
            config.Display=Bindings.ScreenKey(twin); config.Strict=true; config.ReturnPercent=45;
            Check(config.Save() && config.Save(),"atomic binding update");
            var loaded=new Bindings(path);
            Check(loaded.Load() && loaded.Tablet(screens)==twin && loaded.Strict && loaded.ReturnPercent==45,"settings restored");
            string data=System.IO.File.ReadAllText(path);
            Check(!data.Contains("demo-") && !data.Contains("enabled"),"no device paths or consent stored");
            screens.Remove(twin);
            Check(loaded.Tablet(screens)==null,"unplugged tablet never falls back silently");
        } finally { if(System.IO.File.Exists(path)) System.IO.File.Delete(path); }
    }
    static void LaunchGap() {
        var health=new InputHealth();
        health.Record(false,512,1000);
        health.Record(false,512,1150);
        Check(health.Check(1449,false)==null && health.Check(1450,false).Contains("移动") &&
            health.RetireGap() && health.Check(3000,false)==null,"system-only movement gap can be reviewed once");
        Check(!health.RetireGap(),"cannot consume same timeout twice");
        health.Record(false,522,3000);
        Check(health.Check(3450,false).Contains("滚轮") && health.RetireGap(),"no outstanding wheel replay");
        health.Record(true,522,4000);
        Check(health.Check(4350,false)!=null && health.RetireGap(),"opposite stream loss allows passive review");
        health=new InputHealth();
        health.Record(false,512,1000,true);
        Check(health.Check(1450,true)!=null,"held drag triggers fail-open assessment");
        var main=new Rectangle(0,0,2560,1440);
        var tablet=new Rectangle(2560,0,1920,1200);
        var s=new NativeSwitch(main,tablet,main.Location,new IntPtr(8));
        health=new InputHealth();
        foreach(int msg in new[]{513,514,513,514}) {
            Check(!s.Filter(At(msg,200,120),0,0,1000,health),"native app launch delivery");
        }
        Check(health.Check(1450,false).Contains("按键") && health.RetireGap() && !health.PendingButtons &&
            !s.MouseHeld && s.Transfers==0,"fully passed native double-click with missing raw reports");
        foreach(int msg in new[]{513,514,516,517}) {
            health=new InputHealth();
            health.Record(false,msg,1000,false,false);
            Check(health.Check(1500,false)!=null && !health.RetireGap(),"unverified button cannot reset");
            health=new InputHealth();
            health.Record(true,msg,1000);
            Check(health.Check(1500,false)!=null && !health.RetireGap(),"unpaired raw button cannot reset");
        }
        health=new InputHealth();
        s.Filter(At(513),0,0,1700,health);
        s.Filter(At(514),0,0,1720,health);
        Check(health.Check(2200,false)!=null && !health.RetireGap(),"withheld sequence cannot reset");
        health=new InputHealth();
        health.Record(false,513,1000,false,true);
        health.Record(false,517,1020,false,true);
        Check(health.Check(1600,false)!=null && !health.RetireGap(),"mismatched native pair");
        var r=new LayoutReview("same");
        var d=new Device {Handle=new IntPtr(8)};
        var other=new Device {Handle=new IntPtr(8)};
        r.Begin(1000,false,true);
        d.Mouse(5,1,0,0,0,main.Size);
        var a=new Point(100,100); var b=new Point(102,100);
        Check(!r.Due(5000) && !r.Movement(d,d,1050,0,a,false) && !r.Movement(d,d,1200,150,a,false) &&
            !r.Movement(d,d,1250,-1,a,false) && !r.Movement(other,d,1300,0,a,false),"discard stale, uncertain and other sources");
        Check(!r.Movement(d,d,1310,0,a,false) && !r.Movement(d,d,1320,10,b,false),"queued duplicate cannot validate stream");
        Check(!r.Movement(d,d,1370,0,a,false),"unchanged system cursor cannot validate stream");
        d.Mouse(1,1,0,1024,120,main.Size);
        Check(!r.Movement(d,d,1400,0,b,false),"wheel cannot count as evidence");
        d.Mouse(1,1,0,0,0,main.Size);
        Check(!r.Movement(d,d,1510,0,a,false) && r.Movement(d,d,1530,0,b,false) && !r.Due(1550) &&
            r.Sample("same",1600)==ReviewResult.Wait,"new reports start two-phase verification");
        Check(r.RetryUnavailable(1660) && r.WaitingMouse && !r.Due(2200),"desktop change invalidates mouse samples");
        r.Cancel();
        Check(!r.Movement(d,d,2300,0,b,false) && r.Sample("same",2400)==ReviewResult.Stop,"F10 never restarts after mouse gap");
        r.Begin(3000,false,true);
        r.Begin(32000);
        Check(r.Expired(33000) && !r.Movement(d,d,33000,0,b,false),"bounded wait for mouse recovery");
    }
    static void Regression082() {
        var main=new Rectangle(0,0,2560,1440);
        var tablet=new Rectangle(2560,0,1920,1200);
        var m=new Device {Handle=new IntPtr(5)};
        var a=new Point(50,50); var b=new Point(150,50);
        int sends=0;
        using(var g=new Gate(tablet,false,Panel.SessionEnd,(key,down)=>{sends++;return true;}) {
            Switch=new NativeSwitch(main,tablet,a,m.Handle) }) {
            Check(!g.Switched(At(513,50,50),0,0,1000),"native press left to Windows");
            Check(g.Health.Check(1461,true).Contains("按键 461ms") && g.PauseIdle(1461,true),
                "461 ms native down gap enters fail-open review");
            Check(g.Suspended && !g.Switched(At(514,50,50),0,0,1500) && sends==0,
                "native release passes during suspension without simulated up");
            Check(!g.Health.PendingButtons && g.Health.Check(5000,false)==null,"no stale native press in new session");
        }
        using(var g=new Gate(tablet,false,Panel.SessionEnd){Switch=new NativeSwitch(main,tablet,a,m.Handle)}) {
            g.Switched(At(513,50,50),0,0,1000);
            g.Health.Record(true,513,1001);
            g.Switched(At(514,50,50),0,0,1010);
            Check(g.Health.Check(1471,false)!=null && g.PauseIdle(1471,true),"native system release can yield");
        }
        using(var g=new Gate(tablet,false,Panel.SessionEnd){Switch=new NativeSwitch(main,tablet,a,m.Handle)}) {
            g.Health.Record(true,512,1000);
            g.Health.Record(true,512,1120);
            Check(g.Health.Check(1359,false).Contains("移动 359ms") && g.PauseIdle(1359,true) && g.Suspended,
                "359 ms raw movement gap enters fail-open review");
        }
        foreach(bool raw in new[]{false,true}) {
            var h=new InputHealth();
            h.Record(raw,512,1000,false);
            h.Record(false,513,1300,false,true);
            h.Record(true,513,1301);
            Check(h.Check(1461,true)==null && h.IgnoredBursts==1,"later button does not turn idle move into a drag");
        }
        using(var g=new Gate(tablet,false,Panel.SessionEnd){Switch=new NativeSwitch(main,tablet,a,m.Handle)}) {
            g.Switched(At(513),0,0,1000);
            Check(g.Health.Check(1461,true)!=null && !g.PauseIdle(1461,true),"withheld press cannot take native recovery");
        }
        using(var g=new Gate(tablet,false,Panel.SessionEnd){Switch=new NativeSwitch(main,tablet,a,m.Handle)}) {
            g.Switch.Contact(true,1000,true);
            g.Health.Record(true,512,1000); g.Health.Record(true,512,1120);
            Check(g.Health.Check(1359,false)!=null && !g.PauseIdle(1359,true),"no auto-rearm from active stroke");
        }
        var r=new LayoutReview("stable");
        m.Mouse(3,0,0,0,0,main.Size);
        r.Begin(1000,false,true,2);
        Check(!r.Movement(m,m,1200,0,a,true) && !r.Movement(m,m,1320,0,a,false) &&
              !r.Movement(m,m,1350,0,b,false) && r.Movement(m,m,1450,0,b,false),"wait for release and fresh motion");
        Check(r.Sample("stable",1510)==ReviewResult.Wait && !r.Movement(m,m,1530,0,b,true) &&
            r.WaitingMouse && !r.Due(1800),"new button cancels pending rearm");
        var limit=new GapLimit();
        Check(limit.Allow(1000) && limit.Allow(2000) && limit.Allow(3000) && !limit.Allow(30999) &&
            limit.Allow(31000) && limit.Attempts==1,"bounded recovery attempts with fixed window");
    }
    static void Model() {
        Regression082();
        LaunchGap();
        DesktopRecovery();
        RememberRules();
        BindingsAndPens();
        LayoutAndPause();
        SessionChecks();
        Stability();
        ClickRecovery();
        MenuContention();
        TransferSafety();
        // Classic System.Drawing interprets ICO's 0 width (256) as a small frame.
        // Ask the same Windows extractor as the shell for the large PNG resource.
        IntPtr large;
        uint iconId;
        Check(PrivateExtractIcons(Application.ExecutablePath,0,256,256,out large,out iconId,1,0)==1 &&
              large!=IntPtr.Zero,"shell icon resource");
        try {
            using(var high=Icon.FromHandle(large)) Check(high.Width==256 && high.Height==256,"shell icon 256");
        } finally { DestroyIcon(large); }
        foreach(int side in new[]{16,20,24,28,32,40,48,64,96,128}) {
            using(var logo=TrayHost.LoadLogo(new Size(side,side))) {
                Check(logo.Width==side && logo.Height==side,"embedded app icon "+side);
                if(side<=64) using(var rendered=logo.ToBitmap()) {
                    var arrow=rendered.GetPixel(side/4,side/2);
                    var pen=rendered.GetPixel(side*7/10,side/2);
                    Check(arrow.G>arrow.R && pen.R>pen.G && rendered.GetPixel(side/2,side/3).A>230
                        && rendered.GetPixel(0,0).A<50,"icon colors and transparency "+side);
                }
            }
        }
        var mainArea=new Rectangle(-1920,20,1920,1160);
        var badge=ShortcutBadge.Placement(mainArea,1.25f);
        Check(mainArea.Contains(badge) && badge.Left==-1905 && badge.Height==110,"left edge uses working area and primary DPI");
        using(var unlimited=new Gate(new Rectangle(2560,0,1920,1200),false,Panel.SessionEnd){ Reverse=true }) {
            Check(unlimited.Physical(512,0,0,Sample.Now+60001),"still enabled beyond one minute");
            Check(unlimited.Physical(512,0,0,Sample.Now+86400000L),"no session deadline after one day");
            unlimited.Fail("test");
            Check(!unlimited.Physical(512,0,0,Sample.Now+86400001L),"fault still opens unlimited session");
        }
        WindowOwnership();
        Switching();
        Rectangle r=new Rectangle(2560,0,1920,1200);
        const uint tag=0xff515700;
        using(var g=new Gate(r,false,100)) {
            Check(!g.Filter(At(512),0,0,2),"native move");
            Check(!g.Filter(At(513),0,tag,2),"physical button");
            Check(!g.Filter(At(512),1,0,2),"unmarked");
            Check(!g.Filter(At(512,25),1,tag,2),"main monitor");
            Check(!g.Filter(At(512),1,tag|128,2),"touch");
            Check(!g.Filter(At(522),1,tag,2),"wheel");
            Check(!g.Filter(At(514),1,tag,2),"pre-existing drag");
            Check(g.Filter(At(513),1,tag,2),"press");
            Check(g.Filter(At(513),1,tag,3),"duplicate");
            Check(g.Filter(At(512),1,tag,3),"move");
            Check(g.Filter(At(514,20),1,0,4),"paired outside release");
            Check(!g.Filter(At(512),1,tag,100),"deadline");
            Stroke e;
            Check(g.Next(out e) && e.Message==513,"queued press");
            Check(g.Next(out e) && e.Message==512,"queued move");
            Check(g.Next(out e) && e.Message==514,"queued up");
            Check(!g.Next(out e),"no duplicate");
        }
        using(var g=new Gate(r,true,100)) {
            Check(g.Filter(At(512),1,0,1),"compatibility");
            for(int i=0;i<512;i++) g.Filter(At(512),1,0,1);
            Check(g.Fault && !g.Filter(At(513),1,tag,1),"queue overflow fail open");
        }
        using(var g=new Gate(r,false,100){ Reverse=true }) {
            Check(!g.Physical(512,1,0,1),"Huion unmarked move passes");
            Check(!g.Physical(513,0,tag,1),"native pen passes");
            Check(g.Physical(512,0,0,1) && g.Physical(522,0,0,2),"route movement and wheel");
            Check(!g.Physical(512,0,0,100),"time limit");
            foreach(int msg in new[]{0x207,0x208,0x20b,0x20c})
                Check(!g.Physical(msg,0,0,3),"legacy middle/side button passes "+msg);
            Check(g.Physical(512,0,0,4) && !g.Fault,"legacy route survives middle button");
        }
        var packets=new System.Collections.Generic.List<Stroke>();
        var mouse=new Device {Handle=new IntPtr(23)};
        var seat=new MouseSeat(new Rectangle(0,0,2560,1440),new Point(200,300),mouse.Handle);
        foreach(int flags in new[]{16,32,64,128,256,512}) {
            mouse.Mouse(0,0,0,flags,0,new Size(2560,1440));
            seat.Accept(mouse,packets.Add);
        }
        Check(packets.Count==0 && mouse.Buttons==0,"middle and both side buttons remain native without duplicate clicks");
        Check(!seat.Accept(new Device {Handle=mouse.Handle,Pen=true},packets.Add),"ignore pen");
        Check(!seat.Accept(new Device {Handle=new IntPtr(24)},packets.Add),"ignore another mouse");
        mouse.Mouse(20,-4,0,1,0,new Size(2560,1440));
        seat.Accept(mouse,packets.Add);
        Check(seat.Position==new Point(220,296) && packets.Count==2 && packets[1].Down,"independent press");
        for(int i=0;i<5000;i++) {
            var pen=new Device {Pen=true,DX=i,DY=i};
            seat.Accept(pen,packets.Add);
        }
        Check(seat.Position==new Point(220,296) && packets.Count==2,"5000 pen samples cannot move independent cursor");
        mouse.Mouse(99999,-9999,0,2|1024,-120,new Size(2560,1440));
        seat.Accept(mouse,packets.Add);
        Check(seat.Position==new Point(2559,0) && packets[3].Message==514 && packets[4].Wheel==-120,"release and signed wheel");
        Console.WriteLine("PASS "+n+" filter checks, no hook installed");
    }
    static Point Ready(Form f) {
        f.Show(); Application.DoEvents();
        Point p=f.PointToScreen(new Point(50,50));
        for(int i=0;i<30 && Win.WindowFromPoint(p)!=f.Handle;i++) {
            System.Threading.Thread.Sleep(15); Application.DoEvents();
        }
        Check(Win.WindowFromPoint(p)==f.Handle,"test window unobstructed");
        return p;
    }
    static TestTarget MakeWindow(int x,int y) {
        return new TestTarget { TopMost=true,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
            Location=new Point(x,y),ClientSize=new Size(205,140),Text="雪玉纱 · 自动选窗自测" };
    }
    static void Peer(string prefix) {
        using(var ready=System.Threading.EventWaitHandle.OpenExisting(prefix+"ready"))
        using(var done=System.Threading.EventWaitHandle.OpenExisting(prefix+"done"))
        using(var ack=System.Threading.EventWaitHandle.OpenExisting(prefix+"ack"))
        using(var peer=MakeWindow(Screen.PrimaryScreen.Bounds.Width/2+20,Screen.PrimaryScreen.Bounds.Height/2-80)) {
            Ready(peer); ready.Set();
            long until=Sample.Now+5000;
            while(!done.WaitOne(5) && Sample.Now<until) {
                Application.DoEvents();
                if(peer.Presses==1 && peer.Releases==1 && peer.WheelDelta==-120) ack.Set();
            }
        }
    }
    static void AutomaticWindows() {
        Rectangle primary=Screen.PrimaryScreen.Bounds;
        int x=primary.Width/2, y=primary.Height/2-80;
        uint self=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        using(var a=MakeWindow(x-250,y))
        using(var b=MakeWindow(x+20,y))
        using(var r=new ClientRoute(primary,0,pid=>pid==self)) {
            Point p=Ready(a), q=Ready(b);
            Action<int,Point> send=(m,at)=>r.Dispatch(At(m,at.X,at.Y));
            send(513,p); send(512,q); send(514,q);
            Application.DoEvents();
            Check(a.Presses==1 && a.Drags==1 && a.Releases==1 && b.Releases==0,"drag stays with first receiver across windows");
            r.Dispatch(new Stroke{Message=522,At=q,Wheel=120});
            send(513,q); send(514,q); Application.DoEvents();
            Check(b.Presses==1 && b.Releases==1 && b.WheelDelta==120 && r.Switches==1,"auto switch and scroll");
            send(513,q); b.Close(); Application.DoEvents(); send(514,p); Application.DoEvents();
            Check(r.Valid && !r.Failed && a.Releases==1,"closing mid-drag does not forward release");
            Point other=new Point(p.X+45,p.Y);
            send(513,other); send(514,other); Application.DoEvents();
            Check(a.Presses==2 && a.Releases==2,"recover on next window without restart");
            using(var ignored=new ClientRoute(primary,self)) {
                ignored.Dispatch(At(513,p.X,p.Y)); ignored.Dispatch(At(514,p.X,p.Y));
                Check(ignored.Posted==0 && ignored.Outside==1,"ignore own UI and unpaired release");
            }
            using(var clipped=new ClientRoute(new Rectangle(0,0,1,1),0,pid=>pid==self)) {
                clipped.Dispatch(At(513,p.X,p.Y));
                Check(clipped.Posted==0 && clipped.Outside==1,"no routing outside primary");
            }
            // Use a separate copy of the test executable. Only these two processes
            // are eligible; a window from any other application is never targeted.
            string key=@"Local\XysTest-"+Guid.NewGuid().ToString("N");
            var reset=System.Threading.EventResetMode.ManualReset;
            using(var ready=new System.Threading.EventWaitHandle(false,reset,key+"ready"))
            using(var done=new System.Threading.EventWaitHandle(false,reset,key+"done"))
            using(var ack=new System.Threading.EventWaitHandle(false,reset,key+"ack"))
            using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                FileName=Application.ExecutablePath, Arguments="--peer "+key, UseShellExecute=false, CreateNoWindow=true
            })) {
                try {
                    Check(ready.WaitOne(4000),"child UI started");
                    uint id=(uint)child.Id;
                    using(var pair=new ClientRoute(primary,0,pid=>pid==self || pid==id)) {
                        pair.Dispatch(At(512,p.X,p.Y));
                        pair.Dispatch(At(513,q.X,q.Y));
                        pair.Dispatch(At(514,q.X,q.Y));
                        pair.Dispatch(new Stroke{Message=522,At=q,Wheel=-120});
                        Check(ack.WaitOne(2000),"second process observed click and scroll");
                        pair.Dispatch(new Stroke{Message=522,At=p,Wheel=120});
                        Application.DoEvents();
                        Check(a.WheelDelta==120 && pair.Switches==2,"return to first process");
                    }
                } finally { done.Set(); child.WaitForExit(1000); }
            }
        }
        Console.WriteLine("PASS dynamic target, drag capture, closed window, cross-process click and wheel");
    }
    static void RealControls() {
        Rectangle main=Screen.PrimaryScreen.Bounds;
        uint self=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        using(var f=MakeWindow(main.Width/2-240,main.Height/2-90))
        using(var next=MakeWindow(main.Width/2+20,main.Height/2-90))
        using(var open=new Button {Text="打开测试窗口",Bounds=new Rectangle(12,15,170,48)})
        using(var tick=new CheckBox {Text="接收点击",Bounds=new Rectangle(12,15,160,48)})
        using(var route=new ClientRoute(main,0,pid=>pid==self)) {
            Ready(f);
            f.Controls.Add(open); next.Controls.Add(tick);
            open.Click+=(sender,args)=>next.Show();
            Application.DoEvents();
            Action<Control> click=control=>{
                var p=control.PointToScreen(new Point(10,18));
                Check(Win.WindowFromPoint(p)==control.Handle,"hit real child control");
                route.Dispatch(At(512,p.X,p.Y)); route.Dispatch(At(513,p.X,p.Y)); route.Dispatch(At(514,p.X,p.Y));
                Application.DoEvents();
            };
            click(open);
            Check(next.Visible,"real WinForms button opened another window");
            click(tick);
            Check(tick.Checked && route.Switches==1,"real check box changed in second window");
        }
        Console.WriteLine("PASS standard button action and check box transition");
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l);
    static void CaptionWindows() {
        var main=Screen.PrimaryScreen.WorkingArea;
        int x=main.Left+main.Width/2-240,y=main.Top+main.Height/2-120;
        using(var a=MakeWindow(x,y))
        using(var b=MakeWindow(x+120,y+70)) {
            a.Width=b.Width=420;
            Ready(a); Ready(b);
            var overlap=b.PointToScreen(new Point(40,25));
            Check(Win.WindowFromPoint(overlap)==b.Handle,"second window covers first");
            var s=new NativeSwitch(main,Rectangle.Empty,overlap,new IntPtr(15));
            Point exposed=a.PointToScreen(new Point(35,35));
            Check(WindowInteraction.Target(exposed,0)==a.Handle && WindowInteraction.Target(exposed,
                (uint)System.Diagnostics.Process.GetCurrentProcess().Id)==IntPtr.Zero,"handoff target excludes own process");
            WindowInteraction.ForegroundFlags();
            Check(!s.Filter(At(513,exposed.X,exposed.Y),0,0,10) &&
                  !s.Filter(At(514,exposed.X,exposed.Y),0,0,11),"exposed window receives original click path");
            Check(SendMessage(a.Handle,0x21,a.Handle,new IntPtr((513<<16)|1)).ToInt32()==1,"window requests mouse activation");
            // Establish a self-window baseline without injecting input into the desktop.
            a.BringToFront(); Application.DoEvents();
            Check(Win.WindowFromPoint(overlap)==a.Handle,"self window Z order reversed");
            var hits=new System.Collections.Generic.HashSet<int>();
            for(int cy=a.Top;cy<a.PointToScreen(Point.Empty).Y;cy+=2) {
                for(int cx=a.Right-1;cx>a.Left;cx-=3) {
                    var pt=new IntPtr(unchecked((cy<<16)|(cx&65535)));
                    int ht=SendMessage(a.Handle,0x84,IntPtr.Zero,pt).ToInt32();
                    if((ht==8 || ht==9 || ht==20 || ht==2) && hits.Add(ht)) {
                        Check(!s.Filter(At(513,cx,cy),0,0,20) && !s.Filter(At(514,cx,cy),0,0,21),
                              "native caption hit passed "+ht);
                        Check(WindowInteraction.Target(new Point(cx,cy),0)==a.Handle,"caption target resolved "+ht);
                    }
                }
            }
            Console.WriteLine("Caption HT codes: "+String.Join(",",hits));
            Check(hits.Count==4,"title, minimize, maximize, close hit areas");
            using(var menu=new ContextMenu(new[]{new MenuItem("测试菜单")}))
            using(var timeout=new Timer {Interval=500}) {
                a.ProbeMenu=true;
                timeout.Tick+=(sender,args)=>{ if(a.ProbeMenu) SendMessage(a.Handle,0x1f,IntPtr.Zero,IntPtr.Zero); };
                timeout.Start();
                try { menu.Show(a,new Point(20,25)); }
                finally { a.ProbeMenu=false; timeout.Stop(); }
                Console.WriteLine("Self popup flags="+a.MenuFlags);
                Check((a.MenuFlags&0x1c)!=0,"actual self popup is reported by GUI thread");
                uint pid;
                var owner=Win.GetWindowThreadProcessId(a.Handle,out pid);
                Check((WindowInteraction.ForegroundFlags(owner)&0x1c)==0,"actual self popup leaves menu mode");
            }
            // WM_SYSCOMMAND only to this disposable form, never used by the application.
            Action<int> command=id=>{ SendMessage(a.Handle,0x112,new IntPtr(id),IntPtr.Zero); Application.DoEvents(); };
            command(0xf030); Check(a.WindowState==FormWindowState.Maximized,"self maximize");
            command(0xf120); Check(a.WindowState==FormWindowState.Normal,"self restore");
            command(0xf020); Check(a.WindowState==FormWindowState.Minimized,"self minimize");
            command(0xf120); command(0xf060); Check(!a.Visible,"self close");
        }
    }
    static void TrayWindows() {
        // No raw input, hotkey registration or hook. Use only the panel's own UI.
        using(var panel=new Panel(true)) {
            panel.Show(); Application.DoEvents();
            panel.AttachTray(false);
            panel.FormClosing+=(sender,e)=>Console.WriteLine("Panel close="+e.CloseReason+" canceled="+e.Cancel);
            IntPtr handle=panel.Handle;
            var tray=panel.Tray;
            Check(tray.Visible && !tray.Menu.Items[1].Enabled && tray.Badge==null,"idle tray and no running badge");
            SendMessage(handle,0x112,new IntPtr(0xf060),IntPtr.Zero); Application.DoEvents();
            Check(!panel.IsDisposed && !panel.Visible && tray.Visible && panel.Handle==handle,"close to tray preserves panel HWND");
            tray.Menu.Items[0].PerformClick(); Application.DoEvents();
            Check(panel.Visible && panel.WindowState==FormWindowState.Normal && panel.Handle==handle,"restore panel from tray");
            tray.SetRunning(true); Application.DoEvents();
            var badge=tray.Badge;
            tray.SetReview(true,true);
            Check(badge.StateText.Contains("请移动鼠标"),"signal recovery prompt");
            tray.SetReview(true);
            Check(!tray.Menu.Items[5].Enabled && badge.StateText.Contains("原生输入"),"review indicator and export interlock");
            tray.SetReview(false);
            Check(badge.StateText=="双光标运行中","return from review");
            Check(badge.Visible && badge.TopMost && !badge.ShowInTaskbar &&
                Screen.PrimaryScreen.WorkingArea.Contains(badge.Bounds),"topmost badge stays inside primary desktop");
            tray.SetRunning(true);
            Check(tray.Badge==badge && tray.Menu.Items[1].Enabled,"single badge per session");
            badge.SetProtection(false,true);
            Check(badge.StateText.Contains("转交暂停"),"paused handoff remains visible");
            badge.SetProtection(true,true);
            Check(badge.StateText.Contains("落笔保护"),"drawing takes precedence over handoff pause");
            badge.SetProtection(false,false);
            Check(badge.StateText=="双光标运行中","badge restores live status");
            SendMessage(handle,0x112,new IntPtr(0xf060),IntPtr.Zero); Application.DoEvents();
            Check(!panel.Visible && badge.Visible && tray.Visible,"close leaves running indicator intact");
            TrayClickThrough(badge);
            tray.Menu.Items[1].PerformClick(); Application.DoEvents();
            Check(badge.IsDisposed && tray.Badge==null && !tray.Menu.Items[1].Enabled && tray.Visible,"stop removes indicator only");
            Check(tray.Menu.Items[5].Enabled,"stopped diagnostic export");
            tray.SetRunning(true,true); Application.DoEvents();
            var second=tray.Badge;
            Check(second.StateText.Contains("先移动"),"passive reminder visible");
            second.SetProtection(true);
            Check(second.StateText.Contains("请抬笔"),"passive reminder avoids claiming clicks blocked");
            tray.Menu.Items[3].PerformClick(); Application.DoEvents();
            Check(panel.IsDisposed && second.IsDisposed && panel.Tray==null,"quit from tray disposes panel and badge");
        }
        Console.WriteLine("PASS tray close / restore / stop / exit and badge click-through");
    }
    static void CancelReviewWindow() {
        // Seed only a paused session on an isolated preview window. No hook,
        // timer, hotkey registration, real raw device or global key input.
        using(var panel=new Panel(true)) {
            panel.Show(); Application.DoEvents();
            var tablet=new Rectangle(2560,0,1920,1200);
            using(var gate=new Gate(tablet,false,Panel.SessionEnd)) {
                gate.Switch=new NativeSwitch(new Rectangle(0,0,2560,1440),tablet,new Point(5,5),new IntPtr(9));
                var review=new LayoutReview("initial");
                review.Begin(1000);
                Check(gate.PauseIdle(1000) && review.Sample("initial",1200)==ReviewResult.Wait,"paused before second sample");
                var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                Func<string,System.Reflection.FieldInfo> field=name=>typeof(Panel).GetField(name,flags);
                field("review").SetValue(panel,review);
                field("gate").SetValue(panel,gate);
                field("hot").SetValue(panel,true);
                int id=(int)typeof(Panel).GetField("HotId",
                    System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetRawConstantValue();
                SendMessage(panel.Handle,0x312,new IntPtr(id),new IntPtr(0x790003));
                Check(!review.Active && field("gate").GetValue(panel)==null && !((bool)field("hot").GetValue(panel)),
                    "F10 message retires suspended session");
                Check(review.Sample("initial",1400)==ReviewResult.Stop,"late sample after F10 cannot resume");
            }
        }
    }
    static void ExitShortcut() {
        // Register briefly on an isolated test panel. Deliver WM_HOTKEY to our own
        // window only, without simulating any keyboard input.
        using(var panel=new Panel(true)) {
            panel.Show(); Application.DoEvents();
            if(!panel.AttachTray(true)) {
                Console.WriteLine("SKIP Ctrl+Alt+F9 unavailable, tray exit remains available");
                return;
            }
            var hwnd=panel.Handle;
            SendMessage(hwnd,0x112,new IntPtr(0xf060),IntPtr.Zero);
            Check(!panel.Visible && panel.Tray.Visible,"hotkey recipient hidden in tray");
            SendMessage(hwnd,0x312,new IntPtr(Panel.ExitId),new IntPtr(0x780003));
            Application.DoEvents();
            Check(panel.IsDisposed && panel.Tray==null,"quit hotkey message closes hidden form");
        }
        using(var f=new Form()) {
            bool available=Native.RegisterHotKey(f.Handle,Panel.ExitId,0x4003,0x78);
            if(available) Native.UnregisterHotKey(f.Handle,Panel.ExitId);
            Check(available,"Ctrl+Alt+F9 released after exit");
        }
    }
    static void TrayClickThrough(ShortcutBadge badge) {
        using(var below=MakeWindow(badge.Left,badge.Top)) {
            below.FormBorderStyle=FormBorderStyle.None;
            below.Bounds=badge.Bounds;
            below.Show(); Application.DoEvents();
            Win.SetWindowPos(badge.Handle,new IntPtr(-1),0,0,0,0,0x13);
            Application.DoEvents();
            var inside=new Point(badge.Left+badge.Width/2,badge.Top+badge.Height/2);
            Check(Win.WindowFromPoint(inside)==below.Handle,"hint does not intercept test window");
        }
    }
    [STAThread] static void Main(string[] args) {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        if(args.Length==2 && args[0]=="--peer") {
            Application.EnableVisualStyles();
            Peer(args[1]); return;
        }
        Model();
        if(Array.IndexOf(args,"--windows")<0) return;
        Check(!String.IsNullOrEmpty(DisplayState.Active()),"active desktop display paths");
        var displays=MonitorInfo.Enumerate();
        Check(displays.Count>0 && displays.TrueForAll(s=>s.Scale>0 && !String.IsNullOrEmpty(s.InterfacePath)),
            "monitor identity and scale readable");
        var tablet=displays.Find(s=>s.Tablet && !s.Main);
        if(tablet!=null) using(var reader=new Reader()) {
            var mouse=new Device {Handle=new IntPtr(10)};
            reader.Devices.Add(mouse.Handle,mouse);
            Func<string> read=()=>DisplayState.Capture(Screen.PrimaryScreen.Bounds,tablet.Area,reader,mouse);
            var original=read();
            Check(original!=null && original==read(),"unchanged primary and tablet paths");
            reader.Devices.Add(new IntPtr(11),new Device {Handle=new IntPtr(11),Pen=true});
            Check(original!=read(),"pen identity set changed");
            reader.Devices[mouse.Handle]=new Device {Handle=mouse.Handle};
            Check(read()==null,"mouse handle reuse rejected");
        } else Console.WriteLine("SKIP no extended tablet monitor");
        Application.EnableVisualStyles();
        using(var f=new TestTarget { TopMost=true,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                Location=new Point(Screen.PrimaryScreen.Bounds.Width/2-150,Screen.PrimaryScreen.Bounds.Height/2-90),ClientSize=new Size(300,180),Text="雪玉纱 · 自测窗口" }) {
            f.Show(); Application.DoEvents();
            var p=f.PointToScreen(new Point(80,60));
            for(int i=0;i<25 && Win.WindowFromPoint(p)!=f.Handle;i++) {
                Application.DoEvents(); System.Threading.Thread.Sleep(20);
            }
            Console.WriteLine("no interactive hit="+(Win.WindowFromPoint(p)==IntPtr.Zero)+" located="+f.Bounds.Contains(p));
            Console.WriteLine("target visible="+Win.IsWindowVisible(f.Handle)+" hit="+(Win.WindowFromPoint(p)==f.Handle));
            uint pid;
            Win.GetWindowThreadProcessId(f.Handle,out pid);
            using(var r=new ClientRoute(f.Handle,pid)) {
                r.Dispatch(At(513,p.X,p.Y));
                r.Dispatch(At(512,p.X+55,p.Y));
                r.Dispatch(At(514,p.X+90,p.Y));
                Application.DoEvents();
                Console.WriteLine("posted="+r.Posted+" failed="+r.Failed+" press="+f.Presses+" drag="+f.Drags+" released="+f.Releases);
                Check(f.Presses==1 && f.Drags==1 && f.Releases==1,"real window received drag");
                var mouse=new Device { Handle=new IntPtr(23) };
                var seat=new MouseSeat(Screen.PrimaryScreen.Bounds,p,mouse.Handle);
                mouse.Mouse(0,0,0,1024,-120,Screen.PrimaryScreen.Bounds.Size);
                seat.Accept(mouse,r.Dispatch);
                Application.DoEvents();
                Check(f.WheelDelta==-120 && r.Presses==1 && r.Scrolls==1 && r.Outside==0,"target received independent wheel");
                using(var marker=new Marker {MouseShape=true,Location=p}) {
                    marker.Show(); Application.DoEvents();
                    r.Dispatch(new Stroke {Message=522,Wheel=120,At=p});
                    Application.DoEvents();
                    Check(f.WheelDelta==0,"click-through marker");
                    r.Dispatch(At(516,p.X,p.Y));
                    r.Dispatch(At(517,p.X,p.Y));
                    Check(r.MenuActive,"right click enables owned menu");
                    using(var popup=new TestTarget {FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                            Location=new Point(p.X-35,p.Y-30),ClientSize=new Size(160,140),TopMost=true,ShowInTaskbar=false}) {
                        popup.Show(f);
                        Application.DoEvents();
                        marker.RaiseMarker();
                        Application.DoEvents();
                        Check(Win.WindowFromPoint(p)==popup.Handle,"marker stays transparent above popup");
                        r.Dispatch(At(513,p.X,p.Y)); r.Dispatch(At(514,p.X,p.Y));
                        Application.DoEvents();
                        Check(popup.Presses==1 && popup.Releases==1 && r.MenuPosts==2,"owned popup receives press and release");
                    }
                    Application.DoEvents();
                }
                f.Enabled=false;
                r.Dispatch(At(513,p.X,p.Y));
                Check(r.Valid && !r.Failed,"temporarily disabled target does not terminate");
                f.Enabled=true;
                r.Dispatch(At(513,p.X,p.Y));
            }
            Application.DoEvents();
            Check(f.Releases==2 && f.Presses==2,"stop releases held button");
            using(var wrong=new ClientRoute(f.Handle,pid+1)) {
                wrong.Dispatch(At(513,p.X,p.Y));
                Check(wrong.Posted==0 && wrong.Failed,"PID mismatch");
            }
            Console.WriteLine("PASS own HWND press / drag / release / stop / PID lock");
        }
        using(var p=new Pad(new Rectangle(150,150,500,300))) {
            p.Show(); Application.DoEvents();
            Point q=p.PointToScreen(new Point(50,100));
            p.Draw(At(513,q.X,q.Y),0.1); p.Draw(At(512,q.X+120,q.Y),0.9); p.Draw(At(514,q.X+120,q.Y),0);
            using(var b=new Bitmap(p.Width,p.Height)) {
                p.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                Check(p.Strokes==1 && p.Points==2 && b.GetPixel(100,100).G>180,"stroke raster");
            }
        }
        AutomaticWindows();
        RealControls();
        CaptionWindows();
        TrayWindows();
        using(var panel=new Panel(true)) {
            panel.Show(); Application.DoEvents();
            panel.VerifyPanel(Check);
        }
        CancelReviewWindow();
        ExitShortcut();
        Console.WriteLine("PASS "+n+" total");
    }
}
}

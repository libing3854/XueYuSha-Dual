using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Linq;
using System.Windows.Forms;

namespace Xys {
internal static class Tests {
    static int checks;
    static void Check(bool ok,string message) {
        if(!ok) { Console.WriteLine("FAIL "+message); Environment.Exit(1); }
        checks++;
    }
    // hid.dll writes to this test's memory only. No device handle or output report is used.
    [DllImport("hid.dll")] static extern int HidP_InitializeReportForID(int type,byte id,IntPtr caps,IntPtr report,uint size);
    [DllImport("hid.dll")] static extern int HidP_SetUsageValue(int type,ushort page,ushort link,ushort usage,
        uint value,IntPtr caps,IntPtr report,uint size);
    static void Feed(Device d,IntPtr p,ushort page,ushort usage,uint v) {
        var field=d.Values.First(c=>c.Match(page,usage,10));
        Check(HidP_SetUsageValue(0,page,field.Link,usage,v,d.Descriptor,p,d.Caps.ReportSize)==Native.Success,"set usage "+usage);
    }
    static void HuionTest(Device d) {
        uint size=d.Caps.ReportSize;
        IntPtr p=Marshal.AllocHGlobal((int)size);
        try {
            Check(HidP_InitializeReportForID(0,10,d.Descriptor,p,size)==Native.Success,"init report");
            Feed(d,p,1,48,32767); Feed(d,p,1,49,0);
            Feed(d,p,13,61,226); Feed(d,p,13,62,60);
            foreach(uint v in new uint[]{0,1,8192,16383,12}) {
                Feed(d,p,13,48,v); d.Hid(p,size);
                Check(d.Data.Force==v/16383.0,"pressure");
                Check(d.U==1 && d.V==0,"absolute edges");
                Check(d.Data.TiltX==-30 && d.Data.TiltY==60,"tilt");
            }
            Check(d.Data.Peak==1,"peak");
            d.Hid(p,size-1);
            Check(d.Data.Count==5,"reject short");
            Console.WriteLine("PASS Huion 256C:2017 in-memory HID report using live descriptor");
        } finally { Marshal.FreeHGlobal(p); }
    }
    [STAThread] static void Main() {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Check(Marshal.SizeOf(typeof(Native.Pen))==120,"pen ABI");
        Check(Marshal.OffsetOf(typeof(Native.Pen),"Pressure").ToInt32()==104,"pressure offset");
        Check(Marshal.SizeOf(typeof(Native.Entry))==16 && Marshal.SizeOf(typeof(Native.Registration))==16,"raw ABI");
        Check(Marshal.SizeOf(typeof(Native.Value))==72 && Marshal.SizeOf(typeof(Native.Caps))==64,"HID ABI");
        var rect=new Rectangle(-1920,-120,1920,1200);
        Check(Sample.Map(rect,0,0)==rect.Location,"negative origin");
        Check(Sample.Map(rect,1,1)==new Point(-1,1079),"inclusive end");
        Check(Sample.Map(rect,-10,12)==new Point(-1920,1079),"clamp");
        Check(Sample.Map(new Rectangle(2560,0,1920,1200),1,1)==new Point(4479,1199),"Kamvas");
        var s=new Sample();
        s.Pointer(new Native.Pen { Pressure=512,Mask=0 });
        Check(!s.Force.HasValue && !s.Peak.HasValue,"mask");
        s.Pointer(new Native.Pen { Pressure=512,Mask=5,TiltX=-30,PenFlags=1 });
        Check(s.Force==.5 && s.TiltX==-30 && !s.TiltY.HasValue,"pointer axes");
        s.Compare(s.Stamp+50,0x400);
        s.Compare(s.Stamp+51,1);
        s.Compare(s.Stamp+1,4);
        Check(s.Overlap==2 && s.Wheels==1 && s.Clicks==1,"overlap boundary");
        s.ResetStats();
        Check(s.Overlap==0 && s.Wheels==0 && s.Clicks==0 && s.Peak==null,"reset");
        Check(Device.Signed(255,8,true)==-1 && Device.Signed(255,8,false)==255,"signed fields");
        var m=new Device(); var other=new Device();
        m.Mouse(1500,-2200,0,0x501,120,rect.Size);
        Check(m.U==1 && m.V==0 && other.U==.5 && other.Data.Count==0,"isolation");
        Check(m.Buttons==17 && m.Wheel==120,"buttons");
        m.Mouse(0,65535,1,0x202,0,rect.Size);
        Check(m.Buttons==0 && m.V==1 && m.U==0,"release");
        for(int i=0;i<1000000;i++) m.Mouse(i%2==0?1:-1,0,0,0,0,rect.Size);
        Check(m.Data.Count==1000002 && m.U==0,"million mouse packets");
        using(var f=new Form())
        using(var r=new Reader()) {
            r.Start(f.Handle);
            Check(!r.Status.Contains("错误"),"registration");
            Check(r.Scan() && r.Scan(),"enumerate");
            var tablet=r.Devices.Values.FirstOrDefault(d=>d.Pen && d.Id=="256C:2017" && d.Values.Any(c=>c.Match(13,48,10) && c.Max==16383));
            if(tablet!=null) HuionTest(tablet); else Console.WriteLine("SKIP local tablet descriptor missing");
        }
        Console.WriteLine("PASS "+checks+" checks");
    }
}
}


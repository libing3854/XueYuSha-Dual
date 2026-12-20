using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Xys {
// Passive correlation test. All events are forwarded. Keep categories and totals only.
internal class SourceProbe : Form {
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int kind,Callback proc,IntPtr module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr msg,IntPtr data);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string s);
    delegate IntPtr Callback(int code,IntPtr msg,IntPtr data);
    Callback callback;
    IntPtr hook;
    readonly Reader reader=new Reader();
    readonly Timer timer=new Timer();
    readonly long start=Sample.Now;
    Rectangle screen;
    long stamp;
    Point point;
    int[] counts=new int[128];
    long penPackets,changes,correlated,contact;
    Point last;
    IntPtr Observe(int code,IntPtr msg,IntPtr data) {
        if(code==0) {
            int flags=Marshal.ReadInt32(data,12);
            uint extra=(uint)Marshal.ReadInt32(data,24);
            Point p=new Point(Marshal.ReadInt32(data,0),Marshal.ReadInt32(data,4));
            int category=(extra&0xffffff80u)==0xff515700u?1:extra==0?0:2;
            int key=category+((flags&1)!=0?4:0)+(msg.ToInt32()==512?0:8)+(screen.Contains(p)?16:0);
            if(stamp!=0 && Sample.Now-stamp<60) {
                key+=32;
                if(Math.Abs(p.X-point.X)<60 && Math.Abs(p.Y-point.Y)<60) key+=64;
            }
            counts[key]++;
        }
        return CallNextHookEx(IntPtr.Zero,code,msg,data);
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==255 && reader!=null) {
            var d=reader.Input(m.LParam,screen.Size);
            if(d!=null && d.Pen && d.Data.Count>0) {
                stamp=Sample.Now; point=Sample.Map(screen,d.U,d.V); penPackets++;
                if(d.Data.Force>0) contact++;
            }
        }
        base.WndProc(ref m);
    }
    void Save() {
        var lines=new List<string> {"hook="+(hook!=IntPtr.Zero)+" pen="+penPackets+" positive="+contact+" changes="+changes+" aligned="+correlated};
        for(int i=0;i<128;i++) if(counts[i]!=0) lines.Add("type="+(i&3)+" injected="+((i&4)!=0)+" button="+((i&8)!=0)+
            " tablet="+((i&16)!=0)+" recent="+((i&32)!=0)+" near="+((i&64)!=0)+" n="+counts[i]);
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"source-report.txt"),lines);
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    [STAThread] static void Main() {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        using(var form=new SourceProbe()) form.RunProbe();
    }
    void RunProbe() {
        var target=MonitorInfo.Enumerate().FirstOrDefault(m=>m.Tablet);
        if(target==null) return;
        screen=target.Area;
        Opacity=0; ShowInTaskbar=false;
        reader.Start(Handle); reader.Scan();
        callback=Observe; hook=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
        try {
            long next=0;
            timer.Interval=32;
            timer.Tick+=(s,e)=>{
                long now=Sample.Now;
                Point cursor=Cursor.Position;
                if(cursor!=last && stamp!=0 && now-stamp<60) {
                    changes++;
                    if(Math.Abs(cursor.X-point.X)<60 && Math.Abs(cursor.Y-point.Y)<60) correlated++;
                }
                last=cursor;
                if(now>=next) { Save(); next=now+2000; }
                if(now-start>150000 || (contact>30 && now-stamp>4000)) Close();
            };
            timer.Start(); Application.Run(this);
        } finally {
            UnhookWindowsHookEx(hook);
            timer.Dispose(); reader.Dispose(); Save();
        }
    }
}
}

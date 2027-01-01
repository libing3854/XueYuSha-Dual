using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.IO;
using System.Text;

namespace Xys {
internal sealed class MonitorInfo {
    public Rectangle Area;
    public string Id,Name,Port;
    internal string InterfacePath; // In-memory equality only, excluded from diagnostics.
    public bool Main;
    public uint Scale;
    public bool Tablet { get { return Id.StartsWith("HAT") || Name.ToLowerInvariant().Contains("kamvas"); } }
    public string Label { get { return Name+(Main?"  ·  主屏":""); } }
    public string Resolution { get { return Area.Width+" × "+Area.Height+"    "+(Scale==0?"DPI 未知":Scale+"%"); } }
    public override string ToString() { return Port+"  "+Id+" "+Label+"  "+Resolution+"  ("+Area.X+", "+Area.Y+")"; }
    public static List<MonitorInfo> Enumerate() {
        var result=new List<MonitorInfo>();
        foreach(var s in Screen.AllScreens) {
            var m=new MonitorInfo { Area=s.Bounds,Port=s.DeviceName.Replace(@"\\.\",""),Main=s.Primary };
            uint dpi,y;
            if(Native.GetDpiForMonitor(Native.MonitorFromPoint(m.Area.Location,2),0,out dpi,out y)==0)
                m.Scale=(uint)Math.Round(dpi/96.0*100);
            var dd=new Native.Display { Size=Marshal.SizeOf(typeof(Native.Display)) };
            m.Name=m.Id=m.Port;
            if(Native.EnumDisplayDevices(s.DeviceName,0,ref dd,1)) {
                string[] ids=dd.Id.Split('#');
                if(ids.Length>=3) {
                    m.InterfacePath=dd.Id;
                    m.Name=m.Id=ids[1];
                    try {
                        var edid=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\DISPLAY\"+
                            ids[1]+@"\"+ids[2]+@"\Device Parameters","EDID",null) as byte[];
                        if(edid!=null && edid.Length>=128)
                            for(int i=54;i<126;i+=18)
                                if(edid[i]==0 && edid[i+1]==0 && edid[i+3]==252)
                                    m.Name=Encoding.ASCII.GetString(edid,i+5,13).Trim('\0',' ','\n','\r');
                    } catch(UnauthorizedAccessException) {} catch(System.Security.SecurityException) {}
                }
            }
            result.Add(m);
        }
        result.Sort((a,b)=>b.Main.CompareTo(a.Main));
        return result;
    }
}

internal sealed class Prefs {
    public string Mouse="",Pen="",MouseScreen="",PenScreen="";
    public int Size=8,PenSize=8,MouseColor=0,PenColor=1;
    public string Warning="";
    static string PathName { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"settings.ini"); } }
    public void Load() {
        try {
            if(!File.Exists(PathName)) return;
            foreach(string line in File.ReadAllLines(PathName)) {
                var kv=line.Split('=');
                if(kv.Length!=2 || kv[1].Length>64) continue;
                string v=kv[1];
                int i;
                switch(kv[0]) {
                    case "mouse": Mouse=v; break;
                    case "pen": Pen=v; break;
                    case "mouseScreen": MouseScreen=v; break;
                    case "penScreen": PenScreen=v; break;
                    case "size": if(int.TryParse(v,out i) && i>=4 && i<=16) Size=i; break;
                    case "penSize": if(int.TryParse(v,out i) && i>=4 && i<=16) PenSize=i; break;
                    case "mouseColor": if(int.TryParse(v,out i) && i>=0 && i<5) MouseColor=i; break;
                    case "penColor": if(int.TryParse(v,out i) && i>=0 && i<5) PenColor=i; break;
                }
            }
        } catch(Exception e) { Warning="配置读取失败 "+e.GetType().Name; }
    }
    public void Save() {
        try {
            string temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllLines(temp,new[]{"mouse="+Mouse,"pen="+Pen,"mouseScreen="+MouseScreen,"penScreen="+PenScreen,
                "size="+Size,"penSize="+PenSize,"mouseColor="+MouseColor,"penColor="+PenColor});
            if(File.Exists(PathName)) File.Replace(temp,PathName,null);
            else File.Move(temp,PathName);
            Warning="";
        } catch(Exception e) { Warning="未能保存配置 "+e.GetType().Name; }
    }
}
}

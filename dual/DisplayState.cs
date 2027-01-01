using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Xys.Dual {
internal static class DisplayState {
    // x64 DISPLAYCONFIG_PATH_INFO. LUID is two DWORDs aligned on 4.
    [StructLayout(LayoutKind.Explicit,Size=72)]
    internal struct Path {
        [FieldOffset(0)] public long SourceAdapter;
        [FieldOffset(8)] public uint SourceId;
        [FieldOffset(12)] public uint SourceMode;
        [FieldOffset(20)] public long TargetAdapter;
        [FieldOffset(28)] public uint TargetId;
        // Target starts at 20. Output technology precedes rotation at 36.
        [FieldOffset(40)] public uint Rotation;
        [FieldOffset(44)] public uint Scaling;
        [FieldOffset(60)] public int Available;
        [FieldOffset(68)] public uint Flags;
    }
    // DISPLAYCONFIG_MODE_INFO union: read only the source variant.
    [StructLayout(LayoutKind.Explicit,Size=64)]
    internal struct DisplayMode {
        [FieldOffset(0)] public uint Kind;
        [FieldOffset(4)] public uint Id;
        [FieldOffset(8)] public long Adapter;
        [FieldOffset(16)] public uint Width;
        [FieldOffset(20)] public uint Height;
        [FieldOffset(28)] public int X;
        [FieldOffset(32)] public int Y;
    }
    const uint ActivePaths=2;
    [DllImport("user32.dll")]
    static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
    [DllImport("user32.dll")]
    static extern int QueryDisplayConfig(uint flags,ref uint paths,[Out] Path[] p,ref uint modes,
        [Out] DisplayMode[] m,IntPtr topology);

    internal static string Describe(Path[] paths,uint count,DisplayMode[] modes,uint length) {
        if(count==0 || count>paths.Length || length>modes.Length) return null;
        var rows=new List<string>();
        for(int i=0;i<count;i++) {
            var p=paths[i];
            if(p.SourceMode>=length || (p.Flags&1)==0 || p.Available==0 || p.Rotation<1 || p.Rotation>4) return null;
            var m=modes[p.SourceMode];
            if(m.Kind!=1 || m.Id!=p.SourceId || m.Adapter!=p.SourceAdapter || m.Width==0 || m.Height==0) return null;
            rows.Add(String.Join("/",p.SourceAdapter,p.SourceId,p.TargetAdapter,p.TargetId,
                p.Rotation,p.Scaling,m.X,m.Y,m.Width,m.Height));
        }
        rows.Sort(StringComparer.Ordinal);
        return String.Join(";",rows);
    }
    internal static string Active() {
        // Caller owns both bounded managed arrays for the duration of the call.
        for(int attempt=0;attempt<3;attempt++) {
            uint n,k;
            if(GetDisplayConfigBufferSizes(ActivePaths,out n,out k)!=0 || n==0 || k==0 || n>128 || k>512) return null;
            var paths=new Path[n]; var modes=new DisplayMode[k];
            int result=QueryDisplayConfig(ActivePaths,ref n,paths,ref k,modes,IntPtr.Zero);
            if(result==122) continue;
            return result==0?Describe(paths,n,modes,k):null;
        }
        return null;
    }
    // Comparison only. Never log device identities, handles or display paths.
    internal static string Capture(Rectangle main,Rectangle tablet,Reader reader,Device mouse) {
        try {
            Device current;
            if(mouse==null || !reader.Devices.TryGetValue(mouse.Handle,out current) || current!=mouse) return null;
            string paths=Active();
            if(paths==null) return null;
            bool primary=false,pen=false;
            var rows=new List<string>();
            foreach(var s in MonitorInfo.Enumerate()) {
                if(s.Scale==0 || s.Area.IsEmpty || String.IsNullOrEmpty(s.InterfacePath)) return null;
                primary|=s.Main && s.Area==main;
                pen|=!s.Main && s.Tablet && s.Area==tablet;
                rows.Add(String.Join("/",s.Port,s.Main,s.InterfacePath,s.Area,s.Scale));
            }
            if(!primary || !pen) return null;
            foreach(var d in reader.Devices.Values)
                if(d==mouse || d.Pen) rows.Add(d.Handle.ToString()+"/"+d.Key);
            rows.Sort(StringComparer.Ordinal);
            return paths+"|"+String.Join(";",rows);
        } catch(Exception) { return null; }
    }
}
}

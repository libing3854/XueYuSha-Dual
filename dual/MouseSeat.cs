using System;
using System.Drawing;

namespace Xys.Dual {
// The position is owned exclusively by the selected relative HID device.
// Never copy Cursor.Position or a pen coordinate into this state.
internal sealed class MouseSeat {
    readonly Rectangle area;
    readonly IntPtr source;
    public Point Position { get; private set; }
    public long LastRaw;
    public int Reports;
    bool dirty;
    public MouseSeat(Rectangle monitor,Point start,IntPtr handle) {
        area=monitor; Position=start; source=handle;
    }
    public bool Accept(Device d,Action<Stroke> output) {
        if(d.Handle!=source || d.Pen || d.Absolute) return false;
        LastRaw=d.Data.Stamp; Reports++;
        if(d.DX!=0 || d.DY!=0) {
            Position=new Point((int)Math.Min(area.Right-1,Math.Max(area.X,(long)Position.X+d.DX)),
                (int)Math.Min(area.Bottom-1,Math.Max(area.Y,(long)Position.Y+d.DY)));
            dirty=true;
        }
        int f=d.LastFlags;
        if((f&0x40f)==0) return true;
        Flush(output);
        if((f&1)!=0) output(new Stroke{Message=513,At=Position});
        if((f&2)!=0) output(new Stroke{Message=514,At=Position});
        if((f&4)!=0) output(new Stroke{Message=516,At=Position});
        if((f&8)!=0) output(new Stroke{Message=517,At=Position});
        if((f&1024)!=0) output(new Stroke{Message=522,At=Position,Wheel=d.LastWheel});
        return true;
    }
    public void Flush(Action<Stroke> output) {
        if(!dirty) return;
        dirty=false;
        output(new Stroke{Message=512,At=Position});
    }
}
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Xys.Dual {
internal sealed class Devices : Control {
    public string MouseName="请移动罗技鼠标",PenName="悬停并轻压验笔",Detail="物理接口和虚拟笔分别识别";
    public double Pressure;
    public long MouseAt,PenAt;
    public bool EnabledRoute;
    public List<MonitorInfo> Screens=new List<MonitorInfo>();
    public MonitorInfo Tablet;
    public Action<bool,MonitorInfo> Bind;
    int drag=-1;
    readonly Color rose=Color.FromArgb(255,149,182),mint=Color.FromArgb(104,231,207);
    public Devices() { DoubleBuffered=true; BackColor=Color.FromArgb(30,36,50); }
    internal static Rectangle Fit(Rectangle area,Rectangle all,Rectangle box) {
        double scale=Math.Min(box.Width/(double)Math.Max(1,all.Width),box.Height/(double)Math.Max(1,all.Height));
        return new Rectangle(box.X+(int)((box.Width-all.Width*scale)/2+(area.X-all.X)*scale),
            box.Y+(int)((box.Height-all.Height*scale)/2+(area.Y-all.Y)*scale),
            Math.Max(1,(int)(area.Width*scale)-4),Math.Max(1,(int)(area.Height*scale)-4));
    }
    Rectangle BoundsFor(MonitorInfo m) {
        var all=m.Area;
        foreach(var s in Screens) all=Rectangle.Union(all,s.Area);
        return Fit(m.Area,all,new Rectangle(18,33,346,130));
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if(EnabledRoute || e.Button!=MouseButtons.Left || e.X<388) return;
        drag=e.Y<96?0:1; Capture=true; Cursor=Cursors.Hand;
    }
    protected override void OnMouseCaptureChanged(EventArgs e) {
        base.OnMouseCaptureChanged(e);
        if(!Capture) { drag=-1; Cursor=Cursors.Default; }
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        int source=drag;
        drag=-1; Capture=false; Cursor=Cursors.Default;
        if(source>=0 && !EnabledRoute && Bind!=null)
            foreach(var m in Screens) if(BoundsFor(m).Contains(e.Location)) { Bind(source==1,m); break; }
        base.OnMouseUp(e);
    }
    void Label(Graphics g,string text,Rectangle r,Color c,bool center=false) {
        TextRenderer.DrawText(g,text,Font,r,c,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
            TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|(center?TextFormatFlags.HorizontalCenter:0));
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Color dim=Color.FromArgb(173,189,213);
        Label(g,"显示器布局",new Rectangle(14,5,290,24),dim);
        foreach(var m in Screens) {
            var r=BoundsFor(m);
            var c=m.Main?rose:m==Tablet?mint:dim;
            using(var tint=new SolidBrush(Color.FromArgb(24,c)))
            using(var outline=new Pen(c,1.5f)) { g.FillRectangle(tint,r); g.DrawRectangle(outline,r); }
            if(r.Height>=20) Label(g,m.Main?"主屏   ·   鼠标":m==Tablet?"绘王   ·   数位笔":m.Name,
                new Rectangle(r.X,r.Y+r.Height/2-(r.Height>=48?24:10),r.Width,21),c,true);
            if(r.Height>=48) Label(g,m.Area.Width+"×"+m.Area.Height+"  "+m.Scale+"%",
                new Rectangle(r.X,r.Y+r.Height/2,r.Width,22),ForeColor,true);
        }
        Label(g,EnabledRoute?"运行中已锁定绑定":"从右侧拖动设备到对应屏幕",new Rectangle(14,164,359,24),dim);
        using(var pen=new Pen(Color.FromArgb(56,68,86))) {
            g.DrawLine(pen,380,12,380,180); g.DrawLine(pen,398,91,Width-16,91);
        }
        for(int i=0;i<2;i++) {
            int y=i==0?10:100;
            long at=i==0?MouseAt:PenAt;
            bool active=at!=0 && Sample.Now-at<650;
            Color c=i==0?rose:mint;
            using(var brush=new SolidBrush(active?c:Color.SlateGray)) g.FillEllipse(brush,402,y+7,9,9);
            Label(g,(i==0?"鼠标":"数位笔")+(active?"    正在输入":at==0?"    待识别":"    空闲"),
                new Rectangle(418,y,224,23),c);
            Label(g,i==0?MouseName:PenName,new Rectangle(398,y+24,322,23),ForeColor);
            Label(g,i==0?"罗技相对移动   /   系统速度不变":Detail,new Rectangle(398,y+47,323,22),dim);
        }
        g.FillRectangle(Brushes.DarkSlateGray,402,176,300,4);
        using(var b=new SolidBrush(mint)) g.FillRectangle(b,402,176,(int)(300*Sample.Unit(Pressure)),4);
    }
}
}

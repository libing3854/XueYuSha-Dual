using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Xys {
internal sealed partial class Dashboard {
    static Color Hex(int c) { return Color.FromArgb(255,Color.FromArgb(c)); }
    static readonly Color Bg=Hex(0x10121a),Card=Hex(0x1b1f2c),Line=Hex(0x303749),White=Hex(0xeff2fa),
        Dim=Hex(0xa0aac2),Mint=Hex(0x61e5c1),Lilac=Hex(0xb6a1ff),Gold=Hex(0xffca81);
    readonly Color[] colors={Mint,Lilac,Gold,Hex(0x65bcff),Hex(0xff848d)};
    float Zoom { get { return Math.Min(ClientSize.Width/1040f,ClientSize.Height/740f); } }
    Point Logical(Point p) {
        float z=Zoom;
        return new Point((int)((p.X-(ClientSize.Width-1040*z)/2)/z),(int)((p.Y-(ClientSize.Height-740*z)/2)/z));
    }
    static string Percent(double? v) { return v.HasValue?v.Value.ToString(v>0 && v<0.001?"0.000%":"0.0%"):"—"; }
    static void Box(Graphics g,Rectangle r,Color c,int radius) {
        int d=Math.Min(Math.Min(radius*2,r.Width),r.Height);
        if(d<1) return;
        using(var b=new SolidBrush(c))
        using(var path=new GraphicsPath()) {
            path.AddArc(r.X,r.Y,d,d,180,90);
            path.AddArc(r.Right-d,r.Y,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            path.AddArc(r.X,r.Bottom-d,d,d,90,90);
            path.CloseFigure(); g.FillPath(b,path);
        }
    }
    static void Write(Graphics g,string text,int x,int y,int size,Color c,int width,bool bold=false,bool center=false) {
        using(var f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var b=new SolidBrush(c))
        using(var fmt=new StringFormat { FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter,
            Alignment=center?StringAlignment.Center:StringAlignment.Near,LineAlignment=StringAlignment.Center })
            g.DrawString(text,f,b,new RectangleF(x,y,width,size+12),fmt);
    }
    static void ButtonFace(Graphics g,Rectangle r,string label,bool active=false) {
        Box(g,r,active?Mint:Line,9);
        Write(g,label,r.Left,r.Top+(r.Height-27)/2,15,active?Bg:White,r.Width,true,true);
    }
    static void Dot(Graphics g,Point pt,Color color,int r,bool pen) {
        using(var b=new SolidBrush(color))
        using(var outline=new Pen(Bg,2)) {
            if(pen) {
                g.FillEllipse(b,pt.X-r,pt.Y-r,2*r,2*r);
                g.DrawEllipse(outline,pt.X-r,pt.Y-r,2*r,2*r);
            } else {
                var shape=new[]{pt,new Point(pt.X+r*2,pt.Y+r),new Point(pt.X+r,pt.Y+r+1),new Point(pt.X+r,pt.Y+r*2)};
                g.FillPolygon(b,shape); g.DrawPolygon(outline,shape);
            }
        }
    }
    void DeviceCard(Graphics g,Device d,bool isPen,Rectangle r,MonitorInfo sc,Color c) {
        Box(g,r,Card,16);
        int x=r.X+19,y=r.Y+14;
        Dot(g,new Point(x+(isPen?9:0),y+(isPen?16:7)),c,9,isPen);
        Write(g,isPen?"数位笔":"鼠标",x+29,y,18,White,100,true);
        string state=paused?"暂停":d==null?"离线":d.Data.Live?"活跃":d.Packets==0?"待输入":"空闲";
        Write(g,state,x+197,y+3,13,d!=null && d.Data.Live && !paused?c:Dim,60,true,true);
        Write(g,"⌄",x+267,y-2,22,Dim,24);
        bool auto=(isPen?prefs.Pen:prefs.Mouse)=="";
        Write(g,TitleOf(d)+(auto?"    自动":"    已锁定"),x,y+36,15,c,288,true);
        if(d!=null) {
            var q=d.Data;
            string a=d.Data.Count==0?"等待有效坐标":d.Absolute || isPen?
                String.Format("X  {0:0.00%}     Y  {1:0.00%}",d.U,d.V):"ΔX  "+d.DX+"      ΔY  "+d.DY;
            Write(g,a,x,y+66,14,White,290);
            string more=isPen?q.State+"    倾斜  "+(q.TiltX.HasValue?q.TiltX.ToString():"—")+" / "+(q.TiltY.HasValue?q.TiltY.ToString():"—"):
                "按键  "+Convert.ToString(d.Buttons,2).PadLeft(5,'0')+"    滚轮  "+d.Wheel;
            Write(g,more,x,y+92,13,Dim,290);
        } else Write(g,"点击选择可用接口",x,y+70,14,Dim,285);
        Write(g,"→  "+sc.Name,x,y+126,14,White,172);
        Write(g,(d==null?"—":d.Packets.ToString("N0"))+" 包",x+180,y+126,13,Dim,110,false,true);
    }
    void LayoutPreview(Graphics g,Color a,Color b) {
        Box(g,diagram,Card,16);
        Write(g,"屏幕映射预览",392,121,18,White,228,true);
        Write(g,"仅面板内模拟位置，不改变系统操作",722,124,14,Gold,278);
        var all=screens.Select(s=>s.Area).Aggregate(Rectangle.Union);
        double scale=Math.Min(584.0/all.Width,192.0/all.Height);
        int left=691-(int)(all.Width*scale)/2,top=267-(int)(all.Height*scale)/2;
        targets.Clear();
        foreach(var s in screens) {
            Rectangle r=new Rectangle(left+(int)((s.Area.X-all.X)*scale)+4,top+(int)((s.Area.Y-all.Y)*scale)+4,
                Math.Max(2,(int)(s.Area.Width*scale)-8),Math.Max(2,(int)(s.Area.Height*scale)-8));
            targets.Add(r);
            Box(g,r,s==mouseScreen?a:s==penScreen?b:Line,11);
            Box(g,Rectangle.Inflate(r,-2,-2),Hex(0x23293a),10);
            if(r.Height>78) {
                Write(g,s.Label,r.X+4,r.Y+12,15,White,r.Width-8,true,true);
                Write(g,s.Resolution,r.X+4,r.Bottom-39,13,Dim,r.Width-8,false,true);
            }
            if(s==mouseScreen && mouse!=null && mouse.Data.Count>0) Dot(g,Sample.Map(r,mouse.U,mouse.V),a,prefs.Size,false);
            if(s==penScreen && pen!=null && pen.Data.Count>0) Dot(g,Sample.Map(r,pen.U,pen.V),b,prefs.PenSize,true);
        }
        Write(g,"鼠标推算    "+PositionOf(mouse,mouseScreen),392,378,14,a,285,true);
        Write(g,"笔映射    "+PositionOf(pen,penScreen),707,378,14,b,282,true);
        Box(g,new Rectangle(390,419,602,50),Bg,10);
        var pos=Cursor.Position;
        Write(g,"Windows 共享指针",406,431,14,Dim,151);
        Write(g,paused?"暂停":pos.X+" ,  "+pos.Y,564,429,16,White,145,true);
        Write(g,"拖动左侧设备卡片到屏幕可改映射",748,431,13,Dim,234);
    }
    static string PositionOf(Device d,MonitorInfo sc) {
        if(d==null || d.Data.Count==0) return "—";
        var p=Sample.Map(sc.Area,d.U,d.V);
        return p.X+" ,  "+p.Y;
    }
    static void Gauge(Graphics g,string label,Sample q,int y,Color c) {
        Write(g,label,392,y,14,White,110,true);
        Box(g,new Rectangle(508,y+9,248,9),Line,4);
        if(q.Force.HasValue) Box(g,new Rectangle(508,y+9,(int)(248*q.Force.Value),9),c,4);
        Write(g,Percent(q.Force),770,y,14,c,81,true);
        Write(g,"峰值  "+Percent(q.Peak),864,y,14,Dim,126);
    }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); Render(e.Graphics); }
    void Render(Graphics g) {
        g.Clear(Bg);
        if(screens.Count==0 || Zoom<=0) return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.TranslateTransform((ClientSize.Width-1040*Zoom)/2,(ClientSize.Height-740*Zoom)/2);
        g.ScaleTransform(Zoom,Zoom);
        Color a=colors[prefs.MouseColor],b=colors[prefs.PenColor];
        Box(g,new Rectangle(28,24,46,46),Line,13);
        Dot(g,new Point(38,34),Mint,11,false); Dot(g,new Point(60,54),Lilac,7,true);
        Write(g,"雪玉纱",87,18,25,White,110,true);
        Write(g,"双光标助手    /    0.1.0",89,53,13,Dim,240);
        Write(g,paused?"●  已暂停，保留上次读数":"●  只读监测    ·    系统输入保持原样",504,33,15,paused?Gold:Mint,299,true);
        ButtonFace(g,toggle,paused?"继续采样":"暂停采样",true);
        ButtonFace(g,quit,"退出");
        DeviceCard(g,mouse,false,mouseCard,mouseScreen,a);
        DeviceCard(g,pen,true,penCard,penScreen,b);
        LayoutPreview(g,a,b);
        Box(g,pad,Card,16);
        Write(g,"压感检测",392,520,18,White,111,true);
        Write(g,"将笔移到此处，轻压后逐渐加力",515,523,14,Dim,360);
        ButtonFace(g,reset,"重置统计");
        Gauge(g,"原始 HID",pen==null?new Sample():pen.Data,561,b);
        Gauge(g,"窗口笔消息",ink,598,Mint);
        Write(g,ink.Count==0?(pen!=null && pen.Data.Count>0?
            "有笔压后 50 ms 内    ·    鼠标包  "+pen.Data.Overlap+"     滚轮  "+pen.Data.Wheels+"     按下  "+pen.Data.Clicks:
            "窗口笔消息只在本窗口接收。横线表示未收到有效压感。"):
            "窗口笔  "+ink.State+"    ("+ink.X+", "+ink.Y+")    倾斜  "+(ink.TiltX.HasValue?ink.TiltX+"°":"—")+" / "+
            (ink.TiltY.HasValue?ink.TiltY+"°":"—")+"    ·    "+ink.Count+" 条",392,638,13,Dim,598);
        Write(g,"接口与诊断",29,512,17,White,280,true);
        Write(g,"点击设备卡片选择接口、颜色与大小",29,549,14,Dim,320);
        Write(g,prefs.Warning!=""?prefs.Warning:reader.Status.Contains("错误")?"注册异常，请打开诊断":notice,29,577,14,Gold,320);
        ButtonFace(g,info,"查看诊断");
        ButtonFace(g,rescan,"刷新设备");
        Write(g,(toggleKey?"Ctrl + Alt + F11   暂停 / 继续":"暂停热键未注册")+"       "+(exitKey?"Ctrl + Alt + F12   退出":"退出热键未注册"),28,695,13,Dim,590);
        Write(g,"最小化至托盘    ·    关闭窗口即退出",740,695,13,Dim,275);
    }
}
}

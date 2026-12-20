using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Xys.Dual {
internal sealed class Devices : Control {
    public string MouseName="移动罗技鼠标以识别",PenName="等待笔输入",Primary="",Secondary="";
    public long MouseAt,PenAt;
    public bool Reverse,EnabledRoute,Switched;
    public Devices() { DoubleBuffered=true; BackColor=Color.FromArgb(30,36,50); }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        string[] titles={"用户","指针","输入设备","操作位置","活动"};
        int[] col={14,90,150,388,572};
        for(int i=0;i<5;i++) TextRenderer.DrawText(g,titles[i],Font,new Point(col[i],8),Color.LightSteelBlue);
        for(int i=0;i<2;i++) {
            int y=39+48*i;
            bool pen=i==1;
            Color accent=pen?Color.FromArgb(83,227,214):Color.FromArgb(244,126,164);
            using(var b=new SolidBrush(accent))
            using(var outline=new Pen(accent,2)) {
                g.DrawLine(Pens.SlateGray,14,y-3,628,y-3);
                g.FillRectangle(b,15,y+5,50,31);
                TextRenderer.DrawText(g,pen?"02":"01",Font,new Point(28,y+10),BackColor);
                if(pen) {
                    g.DrawLine(outline,98,y+28,114,y+12);
                    g.DrawLine(outline,101,y+31,117,y+15);
                    g.DrawLine(outline,114,y+12,117,y+15);
                    g.FillEllipse(b,95,y+29,5,5);
                } else {
                    g.DrawEllipse(outline,96,y+8,19,26);
                    g.DrawLine(outline,105,y+9,105,y+18);
                }
                TextRenderer.DrawText(g,pen?PenName:MouseName,Font,new Rectangle(150,y+10,231,25),ForeColor,
                    TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
                string screen=pen?Secondary:Primary;
                if(EnabledRoute) screen=(Switched?"切换 · ":pen==Reverse?"原生 · ":"独立 · ")+screen;
                TextRenderer.DrawText(g,screen,Font,new Rectangle(388,y+10,172,25),accent,TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
                long stamp=pen?PenAt:MouseAt;
                g.FillEllipse(stamp!=0 && Sample.Now-stamp<550?Brushes.Orange:Brushes.SlateGray,586,y+14,13,13);
            }
        }
    }
}
}

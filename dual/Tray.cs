using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Xys.Dual {
// A separate no-activate, click-through window. Hiding the panel never changes
// the HWND which receives raw input and emergency hotkeys.
internal sealed class ShortcutBadge : Form {
    bool protecting,paused,reviewing,waitMouse;
    internal bool Remember;
    internal void SetReview(bool active,bool mouse=false) {
        reviewing=active;
        waitMouse=active && mouse;
        Invalidate();
    }
    internal string StateText {
        get { return waitMouse?"原生 · 请移动鼠标":reviewing?"复核中 · 原生输入":Remember?(protecting?"仅记位置 · 请抬笔":"仅记位置 · 先移动"):
            protecting?"落笔保护 · 暂停点击":paused?"转交暂停 · 可移动":"双光标运行中"; }
    }
    internal void SetProtection(bool active,bool cooldown=false) {
        if(protecting==active && paused==cooldown) return;
        protecting=active;
        paused=cooldown;
        Invalidate();
    }
    readonly bool exitKey;
    readonly float scale;
    internal static Rectangle Placement(Rectangle work,float scale) {
        int width=Math.Min(work.Width,(int)Math.Round(156*scale));
        int height=Math.Min(work.Height,(int)Math.Round(88*scale));
        int inset=Math.Min(work.Width-width,(int)Math.Round(12*scale));
        return new Rectangle(work.Left+inset,work.Top+(work.Height-height)/2,width,height);
    }
    internal ShortcutBadge(bool exitAvailable) {
        exitKey=exitAvailable;
        var main=Screen.PrimaryScreen;
        uint dpi,y;
        scale=Native.GetDpiForMonitor(Native.MonitorFromPoint(main.Bounds.Location,2),0,out dpi,out y)==0 && dpi>0?dpi/96f:1f;
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false; TopMost=true; DoubleBuffered=true;
        StartPosition=FormStartPosition.Manual;
        Bounds=Placement(main.WorkingArea,scale);
        BackColor=Color.FromArgb(22,28,41);
        Opacity=0.95;
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var p=base.CreateParams; p.ExStyle|=0x080800a0; return p; }
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var mint=new SolidBrush(reviewing?Color.LightSkyBlue:protecting?Color.LightSalmon:paused?Color.Khaki:Color.FromArgb(103,236,207)))
        using(var line=new Pen(Color.FromArgb(64,83,102)))
        using(var title=new Font("Microsoft YaHei UI",13,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var label=new Font("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var key=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel)) {
            g.DrawRectangle(line,0,0,155,87);
            g.FillEllipse(mint,12,14,8,8);
            g.DrawString(StateText,title,mint,26,7);
            if(!reviewing && !protecting && !paused && !Remember)
                g.DrawString(Panel.VersionNumber,label,Brushes.LightSteelBlue,111,8);
            g.DrawLine(line,12,33,144,33);
            g.DrawString("退出",label,Brushes.WhiteSmoke,10,39);
            if(exitKey) g.DrawString("Ctrl + Alt + F9",key,Brushes.White,46,38);
            else g.DrawString("右键托盘图标",label,Brushes.White,46,39);
            g.DrawString("恢复",label,Brushes.LightSteelBlue,10,61);
            g.DrawString("Ctrl + Alt + F10",key,Brushes.LightSteelBlue,46,60);
        }
    }
}

internal sealed class TrayHost : IDisposable {
    readonly NotifyIcon icon;
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly Icon logo;
    readonly ToolStripItem stopItem;
    readonly ToolStripItem export;
    readonly bool exitKey;
    internal ShortcutBadge Badge { get; private set; }
    internal bool Visible { get { return icon.Visible; } }
    internal ContextMenuStrip Menu { get { return menu; } }
    internal static Icon LoadLogo(Size size) {
        using(var stream=typeof(TrayHost).Assembly.GetManifestResourceStream("Xys.Icon"))
            return new Icon(stream,size);
    }
    internal TrayHost(bool exitAvailable,Action open,Action stop,Action quit,Action save) {
        exitKey=exitAvailable;
        logo=LoadLogo(SystemInformation.SmallIconSize);
        menu.Items.Add("打开主面板",null,(o,e)=>open());
        stopItem=menu.Items.Add("停止双光标，恢复原生输入",null,(o,e)=>stop());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出雪玉纱",null,(o,e)=>quit());
        menu.Items.Add(new ToolStripSeparator());
        export=menu.Items.Add("导出本次诊断（停止后可用）",null,(o,e)=>save());
        icon=new NotifyIcon { Icon=logo,ContextMenuStrip=menu };
        icon.MouseDoubleClick+=(o,e)=>{ if(e.Button==MouseButtons.Left) open(); };
        SetRunning(false);
        icon.Visible=true;
    }
    internal void SetRunning(bool running,bool remember=false) {
        icon.Text=Panel.VersionLabel+(running?(remember?" · 仅记位置":" · 双光标运行中"):" · 原生输入");
        stopItem.Enabled=running;
        export.Enabled=!running;
        if(running && Badge==null) {
            Badge=new ShortcutBadge(exitKey){Remember=remember};
            Badge.Show();
        } else if(!running && Badge!=null) {
            Badge.Dispose(); Badge=null;
        }
    }
    internal void SetReview(bool active,bool mouse=false) {
        icon.Text=Panel.VersionLabel+(active?(mouse?" · 原生输入，请移动罗技鼠标":" · 复核中，原生输入"):Badge!=null && Badge.Remember?" · 仅记位置":" · 双光标运行中");
        if(Badge!=null) Badge.SetReview(active,mouse);
    }
    internal void NotifyStop(string reason) {
        icon.Text=Panel.VersionLabel+" · "+reason.Substring(0,Math.Min(38,reason.Length));
        icon.ShowBalloonTip(4500,"双光标已停止 · "+reason,"原生输入已恢复。双击托盘图标可重新开启。",ToolTipIcon.Warning);
    }
    internal void NotifyRecovery() {
        icon.ShowBalloonTip(2000,"转交暂停两秒","抬笔后可移动鼠标切回主屏。暂停期间的点击不会补发或延长暂停。",ToolTipIcon.Warning);
    }
    public void Dispose() {
        if(Badge!=null) { Badge.Dispose(); Badge=null; }
        icon.Visible=false; icon.Dispose(); menu.Dispose(); logo.Dispose();
    }
}
}

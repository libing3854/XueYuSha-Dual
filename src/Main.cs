using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Reflection;

[assembly:AssemblyTitle("雪玉纱 · 双光标助手")]
[assembly:AssemblyVersion("0.1.0.0")]
[assembly:AssemblyFileVersion("0.1.0.0")]
namespace Xys {
internal static class Program {
    [STAThread] static void Main(string[] args) {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        using(var f=new Dashboard(args.Contains("--smoke"),args.Contains("--verify"))) Application.Run(f);
    }
}

internal sealed partial class Dashboard : Form {
    readonly Reader reader=new Reader();
    readonly Prefs prefs=new Prefs();
    readonly Timer timer=new Timer();
    readonly bool smoke;
    bool verify;
    long reportAt;
    readonly long start=Sample.Now;
    readonly Queue<string> log=new Queue<string>();
    List<MonitorInfo> screens=new List<MonitorInfo>();
    MonitorInfo mouseScreen,penScreen;
    Device mouse,pen;
    Sample ink=new Sample();
    NotifyIcon tray;
    bool paused,exitKey,toggleKey;
    long scanAt,refreshAt;
    string notice="";
    ContextMenuStrip popup;
    int drag=-1;
    Point origin;
    bool moved;
    Rectangle mouseCard=new Rectangle(28,106,324,184),penCard=new Rectangle(28,306,324,184);
    Rectangle diagram=new Rectangle(370,106,642,384),pad=new Rectangle(370,506,642,173);
    Rectangle quit=new Rectangle(920,26,92,40),toggle=new Rectangle(808,26,98,40);
    Rectangle info=new Rectangle(28,618,154,40),rescan=new Rectangle(194,618,158,40);
    Rectangle reset=new Rectangle(904,520,90,32);
    List<Rectangle> targets=new List<Rectangle>();

    public Dashboard(bool test,bool check) {
        smoke=test;
        Text="雪玉纱 · 双光标助手";
        BackColor=Bg;
        AutoScaleMode=AutoScaleMode.None;
        DoubleBuffered=true;
        SetStyle(ControlStyles.ResizeRedraw,true);
        StartPosition=FormStartPosition.CenterScreen;
        var work=Screen.PrimaryScreen.WorkingArea;
        ClientSize=new Size(Math.Min(1040,work.Width-18),Math.Min(740,work.Height-60));
        MinimumSize=new Size(700,530);
        if(smoke) { ShowInTaskbar=false; Opacity=0; }
        else prefs.Load();
        verify=check && !smoke;
        if(verify) {
            var tablet=MonitorInfo.Enumerate().Find(s=>s.Tablet);
            if(tablet!=null) {
                StartPosition=FormStartPosition.Manual;
                Location=new Point(tablet.Area.Left+(tablet.Area.Width-Width)/2,tablet.Area.Top+48);
            }
            Text+="   ·   两分钟验笔";
        }
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        timer.Interval=33;
        timer.Tick+=Tick;
    }
    protected override bool ShowWithoutActivation { get { return smoke; } }
    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        if(!smoke) {
            exitKey=Native.RegisterHotKey(Handle,1,0x4003,0x7b);
            toggleKey=Native.RegisterHotKey(Handle,2,0x4003,0x7a);
            var menu=new ContextMenuStrip();
            menu.Items.Add("打开面板",null,(o,a)=>Restore());
            menu.Items.Add("暂停 / 继续采样",null,(o,a)=>Toggle());
            menu.Items.Add("退出",null,(o,a)=>Close());
            tray=new NotifyIcon { Text=Text,Icon=Icon,Visible=true,ContextMenuStrip=menu };
            tray.DoubleClick+=(o,a)=>Restore();
        }
        reader.Start(Handle);
        Scan();
        timer.Start();
    }
    void Restore() { Show(); WindowState=FormWindowState.Normal; Activate(); }
    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        if(tray!=null && WindowState==FormWindowState.Minimized) Hide();
    }
    protected override void OnFormClosed(FormClosedEventArgs e) {
        if(verify) Report();
        timer.Dispose();
        if(exitKey) Native.UnregisterHotKey(Handle,1);
        if(toggleKey) Native.UnregisterHotKey(Handle,2);
        if(popup!=null) popup.Dispose();
        if(tray!=null) { tray.Visible=false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
        reader.Dispose();
        base.OnFormClosed(e);
    }
    void Log(string s) {
        notice=s;
        if(log.Count>=12) log.Dequeue();
        log.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"  "+s);
    }
    void Toggle() {
        paused=!paused;
        if(!paused) { Scan(); foreach(var d in reader.Devices.Values) d.Buttons=0; }
        Log(paused?"已暂停采样":"已继续采样");
        Invalidate();
    }
    static Device SelectDevice(IEnumerable<Device> devices,bool isPen,string key) {
        var list=devices.Where(d=>d.Pen==isPen);
        if(key!="") return list.FirstOrDefault(d=>d.Key==key);
        return list.OrderByDescending(d=>d.Data.Stamp).ThenByDescending(d=>isPen?d.Huion:d.Logitech).FirstOrDefault();
    }
    void Scan() {
        scanAt=0;
        if(!reader.Scan()) { scanAt=Sample.Now+1500; Log("枚举失败，将重试"); return; }
        screens=MonitorInfo.Enumerate();
        if(screens.Count==0) { scanAt=Sample.Now+1500; return; }
        mouseScreen=screens.Find(s=>s.Id==prefs.MouseScreen) ?? screens[0];
        penScreen=screens.Find(s=>s.Id==prefs.PenScreen) ?? screens.Find(s=>s.Tablet) ?? screens.Last();
        mouse=SelectDevice(reader.Devices.Values,false,prefs.Mouse);
        pen=SelectDevice(reader.Devices.Values,true,prefs.Pen);
        Log("发现 "+reader.Devices.Count+" 个输入接口，"+screens.Count+" 块屏幕");
        Invalidate();
    }
    protected override void WndProc(ref Message m) {
        switch(m.Msg) {
            case 0x0312:
                if(m.WParam.ToInt32()==1) Close();
                else if(m.WParam.ToInt32()==2) Toggle();
                return;
            case 0x2e0:
                if(m.LParam!=IntPtr.Zero && WindowState==FormWindowState.Normal) {
                    var ptr=m.LParam;
                    Bounds=Rectangle.FromLTRB(System.Runtime.InteropServices.Marshal.ReadInt32(ptr,0),
                        System.Runtime.InteropServices.Marshal.ReadInt32(ptr,4),
                        System.Runtime.InteropServices.Marshal.ReadInt32(ptr,8),
                        System.Runtime.InteropServices.Marshal.ReadInt32(ptr,12));
                }
                scanAt=Sample.Now+450;
                break;
            case 0xfe: case 0x7e: case 0x219:
                scanAt=Sample.Now+450;
                break;
            case 0xff:
                if(!paused && mouseScreen!=null) {
                    var d=reader.Input(m.LParam,mouseScreen.Area.Size);
                    if(d!=null) {
                        if(d.Pen && prefs.Pen=="" && d.Data.Count>0 &&
                            (pen==null || !pen.Data.Live || d.Huion || !pen.Huion)) pen=d;
                        if(!d.Pen && prefs.Mouse=="" && (!d.Absolute || mouse==null) &&
                            (mouse==null || d.Logitech || !mouse.Logitech || !mouse.Data.Live)) mouse=d;
                        if(d==mouse && !d.Absolute && pen!=null) pen.Data.Compare(d.Data.Stamp,d.LastFlags);
                    }
                }
                break;
            case 0x245: case 0x246: case 0x247:
                Native.Pen p;
                if(!paused && Native.GetPointerPenInfo((uint)(m.WParam.ToInt64()&0xffff),out p))
                    ink.Pointer(p);
                break;
        }
        base.WndProc(ref m);
    }
    static string RangeOf(Sample s) {
        return "  样本 "+s.Count+"  最低正压力 "+Percent(s.LowestPositive)+"  峰值 "+Percent(s.Peak)+
            "  同期鼠标包 "+s.Overlap+" / 滚轮 "+s.Wheels+" / 按下 "+s.Clicks;
    }
    void Report() {
        try {
            var lines=new List<string> { "窗口笔"+RangeOf(ink),"快捷键 退出="+exitKey+" 暂停="+toggleKey,reader.Status };
            foreach(var d in reader.Devices.Values.Where(d=>d.Pen))
                lines.Add(TitleOf(d)+"  包 "+d.Packets+RangeOf(d.Data));
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"verify.txt"),lines);
        } catch(Exception e) { verify=false; Log("验笔摘要写入失败 "+e.GetType().Name); }
    }
    string Summary() {
        return Probe.Summary(reader)+"\r\n窗口笔消息  "+ink.Count+"    压感峰值  "+Percent(ink.Peak)+
            "\r\n"+String.Join("\r\n",reader.Devices.Values.Where(d=>d.Pen).Select(d=>TitleOf(d)+RangeOf(d.Data)))+
            "\r\n\r\n"+String.Join("\r\n",log)+"\r\n"+prefs.Warning;
    }
    void Diagnose() {
        using(var dialog=new Form { Text="只读诊断  ·  本次会话快照",BackColor=Bg,ClientSize=new Size(660,570),StartPosition=FormStartPosition.CenterParent })
        using(var box=new TextBox { Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None,
               Text=Summary(),Font=new Font("Microsoft YaHei UI",10),BackColor=Card,ForeColor=White,Dock=DockStyle.Fill }) {
            dialog.Padding=new Padding(16);
            dialog.Controls.Add(box);
            dialog.ShowDialog(this);
        }
    }
    void Tick(object sender,EventArgs e) {
        long now=Sample.Now;
        if(verify && now>=reportAt) {
            Report(); reportAt=now+3000;
            if(now-start>=120000) { Close(); return; }
        }
        if(scanAt>0 && now>=scanAt) Scan();
        if(smoke && now-start>=3800) {
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            using(var b=new Bitmap(ClientSize.Width,ClientSize.Height))
            using(var g=Graphics.FromImage(b)) {
                Render(g); b.Save(Path.Combine(dir,"preview.png"));
            }
            File.WriteAllText(Path.Combine(dir,"smoke.txt"),Summary());
            Close(); return;
        }
        if(!Visible || paused || now<refreshAt) return;
        refreshAt=now+((ink.Live || (mouse!=null && mouse.Data.Live) || (pen!=null && pen.Data.Live))?32:200);
        Invalidate();
    }
    static string TitleOf(Device d) {
        if(d==null) return "未连接";
        if(d.Id.Contains("/")) return (d.Collection!=""?"虚拟 "+d.Collection:d.Id)+"  "+d.Key.Substring(0,4);
        return (d.Huion?"绘王  ":d.Logitech?"罗技  ":"")+d.Id;
    }
    void Options(bool isPen,Point where) {
        if(popup!=null) popup.Dispose();
        popup=new ContextMenuStrip { Font=Font };
        string key=isPen?prefs.Pen:prefs.Mouse;
        Action<string> select=k=>{ if(isPen) prefs.Pen=k; else prefs.Mouse=k; prefs.Save(); Scan(); };
        popup.Items.Add(new ToolStripMenuItem("自动跟随活跃接口",null,(s,e)=>select("")) { Checked=key=="" });
        foreach(var d in reader.Devices.Values.Where(d=>d.Pen==isPen))
            popup.Items.Add(new ToolStripMenuItem(TitleOf(d)+"   ·   "+d.Packets+" 包",null,(s,e)=>select(d.Key)) { Checked=key==d.Key });
        popup.Items.Add(new ToolStripSeparator());
        var output=new ToolStripMenuItem("映射预览屏幕");
        output.DropDownItems.Add("自动选择",null,(s,e)=>Bind(isPen,""));
        foreach(var sc in screens) output.DropDownItems.Add(sc.Label,null,(s,e)=>Bind(isPen,sc.Id));
        popup.Items.Add(output);
        var palette=new ToolStripMenuItem("预览标记颜色");
        string[] names={"薄荷绿","浅紫","琥珀","天空蓝","珊瑚红"};
        for(int i=0;i<colors.Length;i++) {
            int k=i;
            palette.DropDownItems.Add(names[k],null,(s,e)=>{ if(isPen) prefs.PenColor=k; else prefs.MouseColor=k; prefs.Save(); Invalidate(); });
        }
        popup.Items.Add(palette);
        var size=new ToolStripMenuItem("预览标记半径");
        foreach(int r in new[]{5,8,12,16})
            size.DropDownItems.Add(r+" px",null,(s,e)=>{ if(isPen) prefs.PenSize=r; else prefs.Size=r; prefs.Save(); Invalidate(); });
        popup.Items.Add(size);
        popup.Show(this,where);
    }
    void Bind(bool isPen,string id) {
        if(isPen) prefs.PenScreen=id; else prefs.MouseScreen=id;
        prefs.Save(); Scan(); Log("已更新预览映射");
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left) return;
        origin=Logical(e.Location);
        drag=mouseCard.Contains(origin)?0:penCard.Contains(origin)?1:-1;
        moved=false;
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        var p=Logical(e.Location);
        if(e.Button==MouseButtons.Left && drag>=0 && (Math.Abs(origin.X-p.X)+Math.Abs(origin.Y-p.Y)>8)) moved=true;
        Cursor=moved && drag>=0?Cursors.SizeAll:
            new[]{mouseCard,penCard,quit,toggle,info,rescan,reset}.Any(r=>r.Contains(p))?Cursors.Hand:Cursors.Default;
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left) return;
        Point p=Logical(e.Location);
        int was=drag;
        drag=-1;
        if(was>=0) {
            if(!moved) Options(was==1,e.Location);
            else {
                int i=targets.FindIndex(r=>r.Contains(p));
                if(i>=0 && i<screens.Count) Bind(was==1,screens[i].Id);
            }
        } else if(quit.Contains(p) && quit.Contains(origin)) Close();
        else if(toggle.Contains(p) && toggle.Contains(origin)) Toggle();
        else if(info.Contains(p) && info.Contains(origin)) Diagnose();
        else if(rescan.Contains(p) && rescan.Contains(origin)) Scan();
        else if(reset.Contains(p) && reset.Contains(origin)) {
            ink.ResetStats();
            foreach(var d in reader.Devices.Values) d.Data.ResetStats();
            Invalidate();
        }
    }
}
}

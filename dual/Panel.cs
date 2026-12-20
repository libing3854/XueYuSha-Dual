using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Reflection;

[assembly:AssemblyTitle("雪玉纱 · 双光标分离实验")]
[assembly:AssemblyVersion("0.7.3.0")]
namespace Xys.Dual {
internal sealed class Target {
    public string Name;
    public IntPtr Handle;
    public uint Pid;
    public override string ToString() { return Name+"    ·    "+Pid; }
}
internal sealed class Marker : Form {
    public bool MouseShape;
    public void RaiseMarker() {
        if(Visible && IsHandleCreated)
            Win.SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
    }
    public Marker() {
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true;
        BackColor=TransparencyKey=Color.Magenta;
        StartPosition=FormStartPosition.Manual; Size=new Size(29,29);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var cp=base.CreateParams; cp.ExStyle|=0x080800a0; return cp; }
    }
    protected override void OnPaint(PaintEventArgs e) {
        if(MouseShape) {
            var a=new[]{new Point(1,1),new Point(3,23),new Point(9,17),new Point(15,27),new Point(20,24),new Point(14,14),new Point(23,13)};
            e.Graphics.FillPolygon(Brushes.HotPink,a);
            e.Graphics.DrawPolygon(Pens.Black,a);
            return;
        }
        e.Graphics.DrawEllipse(Pens.Black,4,4,20,20);
        e.Graphics.DrawEllipse(Pens.Aqua,5,5,18,18);
        e.Graphics.FillEllipse(Brushes.Aqua,12,12,5,5);
    }

}
internal sealed class Pad : Form {
    Bitmap bitmap;
    bool down;
    Point last;
    float radius;
    public int Strokes,Points;
    public Pad(Rectangle bounds) {
        Text="雪玉纱 · 临时试画区";
        FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual;
        Bounds=bounds; BackColor=Color.FromArgb(23,30,44); DoubleBuffered=true;
        bitmap=new Bitmap(bounds.Width,bounds.Height);
        using(var g=Graphics.FromImage(bitmap)) {
            g.Clear(BackColor);
            for(int i=0;i<bounds.Width;i+=40)
                for(int j=0;j<bounds.Height;j+=40) g.FillRectangle(Brushes.DarkSlateGray,i,j,2,2);
            using(var f=new Font("Microsoft YaHei UI",14))
                g.DrawString("雪玉纱    /    副屏试画区      ·      请在这里画线，同时在主屏操作鼠标      ·      Ctrl + Alt + F10 恢复，试画不保存",f,Brushes.LightSteelBlue,26,24);
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnPaint(PaintEventArgs e) { e.Graphics.DrawImageUnscaled(bitmap,0,0); }
    public void Draw(Stroke s,double? force) {
        Point p=PointToClient(s.At);
        if(s.Message==0x202) { down=false; return; }
        if(!ClientRectangle.Contains(p)) { down=false; return; }
        if(s.Message==0x201 && !down) { down=true; last=p; Strokes++; }
        if(!down) return;
        radius=force>0 ? 1+(float)Math.Sqrt(force.Value)*12 : 3;
        using(var g=Graphics.FromImage(bitmap))
        using(var pen=new Pen(Color.Turquoise,radius*2)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            pen.StartCap=pen.EndCap=LineCap.Round;
            g.DrawLine(pen,last,p);
            g.FillEllipse(Brushes.Turquoise,p.X-radius,p.Y-radius,2*radius,2*radius);
        }
        var region=Rectangle.FromLTRB(Math.Min(last.X,p.X),Math.Min(last.Y,p.Y),Math.Max(last.X,p.X)+1,Math.Max(last.Y,p.Y)+1);
        region.Inflate(16,16); Invalidate(region);
        Points++; last=p;
    }
    protected override void Dispose(bool disposing) {
        if(disposing && bitmap!=null) { bitmap.Dispose(); bitmap=null; }
        base.Dispose(disposing);
    }
}

internal sealed class Panel : Form {
    readonly ComboBox modes=new ComboBox(),targets=new ComboBox();
    readonly Label quitHint=new Label();
    readonly Icon logo=TrayHost.LoadLogo(SystemInformation.IconSize);
    internal TrayHost Tray { get; private set; }
    bool quitting,exitHot;
    readonly CheckBox broader=new CheckBox();
    readonly Label status=new Label(),hint=new Label();
    readonly Button switcher=new Button(),refresh=new Button();
    readonly Timer timer=new Timer();
    readonly Color mint=Color.FromArgb(103,236,207);
    readonly Reader reader=new Reader();
    readonly Devices devices=new Devices();
    readonly Label warning=new Label();
    readonly Label destination=new Label(),scope=new Label();
    readonly Timer activity=new Timer();
    Rectangle primary;
    Device logitech;
    MouseSeat seat;
    long unmatchedAt,invalidAt,raiseAt,missingHookAt;
    string fault="";
    bool switched { get { return mode==Mode.Switched; } }
    bool automatic { get { return switched || mode==Mode.Desktop; } }
    bool reverse { get { return automatic || mode==Mode.NativePen; } }
    MonitorInfo screen;
    Gate gate;
    ClientRoute route;
    Marker marker;
    Pad pad;
    Mode mode;
    long updateAt,forceAt;
    double? pressure;
    bool hot,stopping;
    int lastCount;
    bool check;
    const int HotId=77;
    internal const int ExitId=78;
    internal const long SessionEnd=long.MaxValue;

    [STAThread] static void Main(string[] args) {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        using(var p=new Panel(args.Contains("--preview"))) {
            p.check=args.Contains("--check");
            if(args.Contains("--preview")) {
                p.Opacity=0; p.ShowInTaskbar=false;
                p.Show(); Application.DoEvents();
                using(var b=new Bitmap(p.Width,p.Height)) {
                    p.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                    b.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dual.png"));
                }
                using(var badge=new ShortcutBadge(true))
                using(var b=new Bitmap(badge.Width,badge.Height)) {
                    badge.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                    b.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"shortcuts.png"));
                    badge.SetProtection(true);
                    badge.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                    b.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"protection.png"));
                }
                return;
            }
            Application.Run(p);
        }
    }
    public Panel(bool preview=false) {
        Icon=logo;
        Text="雪玉纱 · 双光标助手    0.7.3   实验版";
        Font=new Font("Microsoft YaHei UI",10);
        AutoScaleMode=AutoScaleMode.None;
        BackColor=Color.FromArgb(20,24,35); ForeColor=Color.WhiteSmoke;
        ClientSize=new Size(688,654);
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        StartPosition=FormStartPosition.Manual;
        var main=Screen.PrimaryScreen.WorkingArea;
        Location=new Point(main.X+(main.Width-Width)/2,main.Y+(main.Height-Height)/2);
        Add(new Label {Font=new Font(Font.FontFamily,15,FontStyle.Bold),ForeColor=mint},"雪玉纱    /    双光标助手",22,14,352,38);
        Add(new Label {ForeColor=Color.LightSteelBlue},"橙灯表示有输入      ·      实验版  0.7.3",400,21,270,28);
        Add(devices,"",22,60,644,137);
        Add(new Label(),"交互模式",24,221,94,31);
        Add(modes,"",126,217,538,34);
        modes.Items.AddRange(new object[]{"试画区    ·    笔控制临时画布","原生 Krita    ·    过滤绘王模拟鼠标","独立笔    ·    普通点击和拖动（无压感）","固定窗口    ·    只操作一个主屏应用","后台选窗    ·    仅操作窗口内容区（旧版）","原生切换    ·    鼠标操作主屏窗口，笔操作绘王屏"});
        Add(destination,"目标窗口",24,267,94,32);
        Add(scope,"主屏   /   自动跟随粉色指针",126,267,418,32);
        scope.ForeColor=mint;
        Add(targets,"",126,263,418,34);
        Add(refresh,"重新检测",554,262,110,32);
        Add(hint,"",24,307,640,55); hint.ForeColor=Color.LightSteelBlue;
        Add(broader,"",24,367,640,30);
        Add(warning,"",24,404,640,55); warning.ForeColor=Color.LightSalmon;
        Add(new Label {ForeColor=mint},"持续运行",24,464,110,30);
        Add(new Label(),"Ctrl + Alt + F10   恢复输入",148,464,255,30);
        Add(quitHint,"Ctrl + Alt + F9   退出助手",418,464,246,30);
        Add(switcher,"开启双光标",24,510,640,45);
        switcher.Font=new Font(Font,FontStyle.Bold); switcher.BackColor=mint; switcher.ForeColor=BackColor;
        Add(status,"未开启，系统输入正常。",24,572,640,77);
        modes.SelectedIndexChanged+=(s,e)=>Reload();
        refresh.Click+=(s,e)=>Reload();
        switcher.Click+=(s,e)=>{ if(gate!=null) Stop("手动恢复"); else Start(); };
        modes.SelectedIndex=(int)Mode.Switched;
        Shown+=(s,e)=>{
            if(preview) return;
            AttachTray(true);
            reader.Start(Handle); reader.Scan();
            activity.Interval=180; activity.Tick+=(o,a)=>devices.Invalidate();
            VisibleChanged+=(o,a)=>activity.Enabled=Visible;
            activity.Enabled=Visible;
        };
        timer.Interval=10;
        timer.Tick+=(s,e)=>Drain();
        FormClosing+=(s,e)=>{
            if(!quitting && e.CloseReason==CloseReason.UserClosing && Tray!=null && Tray.Visible) {
                e.Cancel=true;
                Hide();
                return;
            }
            quitting=true;
            Stop("退出");
            ReleaseExitKey();
        };
    }
    internal bool AttachTray(bool registerExit) {
        if(Tray!=null) return exitHot;
        exitHot=registerExit && Native.RegisterHotKey(Handle,ExitId,0x4003,0x78);
        if(!exitHot) quitHint.Text="F9 组合键被占用，请从托盘退出";
        Tray=new TrayHost(exitHot,OpenPanel,()=>Stop("托盘停止"),Quit);
        return exitHot;
    }
    void OpenPanel() {
        if(quitting) return;
        if(!Visible) Show();
        WindowState=FormWindowState.Normal;
        Activate();
    }
    void Quit() {
        if(quitting) return;
        quitting=true;
        Close();
    }
    void ReleaseExitKey() {
        if(exitHot && IsHandleCreated) Native.UnregisterHotKey(Handle,ExitId);
        exitHot=false;
    }
    void Add(Control c,string label,int x,int y,int w,int h) {
        c.Text=label; c.SetBounds(x,y,w,h);
        if(c is ComboBox) {
            ((ComboBox)c).DropDownStyle=ComboBoxStyle.DropDownList;
            ((ComboBox)c).FlatStyle=FlatStyle.Flat; c.BackColor=Color.FromArgb(44,52,73); c.ForeColor=ForeColor;
        }
        if(c is Button) { ((Button)c).FlatStyle=FlatStyle.Flat; c.BackColor=Color.FromArgb(40,47,65); }
        Controls.Add(c);
    }
    void Reload() {
        mode=(Mode)modes.SelectedIndex;
        targets.Visible=!automatic; scope.Visible=automatic;
        destination.Text=automatic?"操作范围":"目标窗口";
        targets.Items.Clear();
        screen=MonitorInfo.Enumerate().Find(s=>s.Tablet && !s.Main);
        primary=Screen.PrimaryScreen.Bounds;
        devices.Primary="主屏"; devices.Secondary=screen==null?"未找到副屏":screen.Name;
        devices.Switched=switched;
        scope.Text=switched?"主屏   /   Windows 原生鼠标":"主屏   /   自动跟随粉色指针";
        devices.Reverse=reverse; devices.Invalidate();
        broader.Checked=false;
        broader.Text=switched?"我已保存作品，同意移动系统指针并在切换时模拟本次鼠标按下":
            reverse?"我已保存作品，同意本次分离实体鼠标":"兼容绘王驱动生成的无笔标记事件（实验）";
        warning.Text=switched?"临时拦截部分鼠标事件，可能影响其他鼠标和宏。切换时有误点风险，请避开重要窗口。中键和侧键保留原有功能。":
            automatic?"暂时接管普通鼠标移动、左右键和滚轮。主屏上粉色指针指向的应用将接收操作，其他实体鼠标也可能受影响。":
            reverse?"会暂时拦截普通鼠标移动、左右键和垂直滚轮，只向所选主屏窗口发送罗技动作。笔继续使用系统指针。其他实体鼠标也可能受影响。":
            "兼容模式会处理整个绘王屏上的模拟移动及左右键，可能影响宏和远程控制。普通硬件鼠标和滚轮放行。";
        targets.Enabled=mode!=Mode.Practice;
        if(switched) {
            hint.Text="抬笔后可在粉色箭头处按下或拖动。窗口和菜单优先使用系统鼠标。落笔期间保护画布，只尝试向主屏转发滚轮。";
        } else if(automatic) {
            hint.Text="点击和滚轮跟随粉色指针。拖动时锁定起始窗口，松开后再切换。部分程序会忽略后台操作，标题栏和系统界面不保证响应。";
        } else if(mode==Mode.Practice) {
            targets.Items.Add("雪玉纱临时画布");
            hint.Text="只在临时画布中画线，不保存。先把鼠标停在主屏，再用笔悬停、落笔，同时拖动主屏窗口。";
        } else {
            hint.Text=mode==Mode.NativeKrita?
                "请将 Krita 放到绘王屏并激活画布。分离笔派生的鼠标事件，原生笔输入由 Krita 接收。若不出笔，请先恢复。":
                "仅向选定窗口可见的客户区投递左右键、移动和拖动。无压感。应用可能忽略消息或主动切换焦点。";
            if(reverse) hint.Text="把浏览器等窗口放在主屏并选中它。移动罗技鼠标后开启，粉色指针控制主屏，笔在副屏操作 Krita。窗口可能忽略后台消息。";
            foreach(var proc in Process.GetProcesses()) using(proc) {
                try {
                    var h=proc.MainWindowHandle;
                    if(h==IntPtr.Zero || !Win.IsWindowVisible(h) || Win.IsIconic(h) || proc.Id==CurrentPid) continue;
                    if(mode==Mode.NativeKrita && !proc.ProcessName.Equals("krita",StringComparison.OrdinalIgnoreCase)) continue;
                    if(screen==null || Screen.FromHandle(h).Bounds!=(reverse?primary:screen.Area)) continue;
                    if(reverse && proc.ProcessName.StartsWith("XueYuSha",StringComparison.OrdinalIgnoreCase)) continue;
                    targets.Items.Add(new Target {Name=proc.ProcessName,Pid=(uint)proc.Id,Handle=h});
                } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
            }
        }
        if(targets.Items.Count==1 && !reverse) targets.SelectedIndex=0;
        status.Text=screen==null?"未找到独立的绘王副屏，保持原生输入。":
            "未启用   ·   "+screen.Name+"   "+screen.Resolution+
            (automatic?"\r\n开启后收进托盘，双击图标打开。关闭窗口只隐藏面板。":
            reverse?"\r\n先选择主屏窗口。开启后收进托盘，按 Ctrl + Alt + F10 恢复。":
            targets.Items.Count==0?"\r\n请将目标窗口移到绘王屏后刷新。":"\r\n默认只分离带 Windows 笔标记的模拟事件。");
    }
    static readonly int CurrentPid=Process.GetCurrentProcess().Id;
    void Start() {
        var selected=targets.SelectedItem as Target;
        if(screen==null) { status.Text="未发现扩展模式的绘王副屏，请检查显示布局。"; return; }
        if(!automatic && mode!=Mode.Practice && selected==null) { status.Text=reverse?"请在固定窗口模式中选择主屏应用。":"请刷新设备并选择绘王副屏上的目标。"; return; }
        if(!MonitorInfo.Enumerate().Any(s=>s.Tablet && !s.Main && s.Area==screen.Area)) { Reload(); return; }
        if(selected!=null && Screen.FromHandle(selected.Handle).Bounds!=(reverse?primary:screen.Area)) { Reload(); return; }
        if(reverse && (!broader.Checked || logitech==null || Sample.Now-logitech.Data.Stamp>5000 || logitech.Absolute || logitech.Buttons!=0)) {
            status.Text="请先勾选本次分离，移动罗技鼠标并松开按键，再点开启。"; return;
        }
        if(!Native.RegisterHotKey(Handle,HotId,0x4003,0x79)) { status.Text="紧急恢复热键被占用，未开启。"; return; }
        hot=true;
        try {
            unmatchedAt=invalidAt=raiseAt=missingHookAt=0; fault="";
            if(automatic) {
                route=new ClientRoute(primary,(uint)CurrentPid);
                var origin=Cursor.Position;
                if(!primary.Contains(origin)) origin=Sample.Map(primary,0.5,0.5);
                seat=new MouseSeat(primary,origin,logitech.Handle);
            } else if(selected!=null) {
                route=new ClientRoute(selected.Handle,selected.Pid);
                if(!route.Valid) { Stop("目标不可用"); return; }
                if(reverse) {
                    Point center;
                    if(!route.TryCenter(primary,out center)) { Stop("目标不在主屏"); return; }
                    seat=new MouseSeat(primary,center,logitech.Handle);
                }
            } else {
                pad=new Pad(screen.Area); pad.Show();
            }
            marker=new Marker { MouseShape=reverse };
            gate=new Gate(screen.Area,broader.Checked,SessionEnd) { Reverse=reverse };
            if(switched) gate.Switch=new NativeSwitch(primary,screen.Area,Cursor.Position,logitech.Handle);
            if(!gate.Start()) { Stop("分离未启动"); return; }
            devices.EnabledRoute=true;
            modes.Enabled=targets.Enabled=refresh.Enabled=broader.Enabled=false;
            switcher.Text="停止分离，恢复原生输入";
            switcher.BackColor=Color.LightSalmon;
            if(Tray!=null) Tray.SetRunning(true);
            timer.Start();
            if(reverse) {
                if(Tray!=null) Hide();
                marker.Location=seat.Position;
                if(!switched || gate.Switch.Parked) marker.Show();
            }
        } catch(Exception e) { Stop("开启失败 "+e.GetType().Name); }
    }
    void Drain() {
        if(gate==null || stopping) return;
        long now=Sample.Now;
        if(seat!=null) {
            long lastEvent=switched?gate.Switch.LastPhysical:gate.LastSuppressed;
            if(lastEvent>seat.LastRaw+80) {
                if(unmatchedAt==0) unmatchedAt=now;
                if(now-unmatchedAt>450) { Stop("系统事件未匹配到罗技原始包"); return; }
            } else unmatchedAt=0;
            if(missingHookAt!=0 && lastEvent>=missingHookAt) missingHookAt=0;
            if(missingHookAt!=0 && now-missingHookAt>350) { Stop("原始输入未匹配到系统鼠标事件"); return; }
        }
        if(gate.Fault) { Stop(fault!=""?fault:"输入队列或钩子异常"); return; }
        if(pad!=null && (pad.IsDisposed || !pad.Visible)) { Stop("画布已关闭"); return; }
        if(route!=null && route.Failed) { Stop("窗口拒绝投递 "+route.Error); return; }
        if(route!=null && !route.Valid) {
            if(invalidAt==0) invalidAt=now;
            if(now-invalidAt>=450) Stop("目标窗口关闭或最小化");
            return;
        }
        invalidAt=0;
        Stroke e;
        Point? last=null;
        while(gate!=null && gate.Next(out e)) {
            last=e.At;
            if(mode==Mode.Client) route.Dispatch(e);
            if(mode==Mode.Practice) pad.Draw(e,now-forceAt<60?pressure:null);
        }
        if(gate==null) return;
        if(switched) {
            var state=gate.Switch;
            if(state.ClickFailure) {
                Stop("连续三次点击未能交给系统");
                if(Tray!=null) Tray.NotifyRecovery();
                return;
            }
            Point cursor;
            if(!Win.GetCursorPos(out cursor)) { Stop("桌面不可用"); return; }
            if(state.NeedsButtonCheck(now))
                state.Reconcile(now,WindowInteraction.HeldMouseButtons(),logitech.Buttons);
            if(Tray!=null && Tray.Badge!=null) Tray.Badge.SetProtection(state.Drawing(now));
            state.Sync(cursor,state.Tracking?WindowInteraction.ForegroundFlags():0,now,gate.ReturnMouse);
            if(state.Conflict) { Stop("检测到指针持续争用"); return; }
            if(state.Parked) {
                if(marker.Location!=state.Anchor) marker.Location=state.Anchor;
                if(!marker.Visible) marker.Show();
            } else if(marker.Visible) marker.Hide();
        } else if(seat!=null) {
            seat.Flush(route.Dispatch);
            if(marker.Location!=seat.Position) marker.Location=seat.Position;
            if(now>=raiseAt) {
                marker.RaiseMarker();
                raiseAt=now+(route.MenuActive?40:250);
            }
        } else if(last.HasValue) {
            marker.Location=new Point(last.Value.X-14,last.Value.Y-14);
            if(!marker.Visible) marker.Show();
        } else if(now-gate.LastPen>600 && marker.Visible) marker.Hide();
        if(now>=updateAt) {
            updateAt=now+200;
            if(check && now>=nextSummary) { Summary(false); nextSummary=now+3000; }
            if(!Visible) return;
            const string remain="持续运行";
            status.Text=switched?"原生切换   ·   "+remain+"   ·   放行按下 "+gate.Switch.Presses+"   ·   保护拦截 "+gate.Switch.Blocked+"\r\n按 Ctrl + Alt + F10 恢复":
                reverse?"独立鼠标   ·   "+remain+"   ·   原始包 "+seat.Reports+"   ·   投递 "+route.Posted+"\r\n按 Ctrl + Alt + F10 恢复":
                "分离已开启   ·   "+remain+"   ·   分离事件 "+gate.Matched+"   ·   硬件放行 "+gate.Hardware+
                "\r\n"+(mode==Mode.Client?"已投递 "+route.Posted+" 条窗口消息，需观察实际响应":mode==Mode.Practice?"临时画布已画 "+pad.Strokes+" 笔，"+pad.Points+" 点":"请用物理鼠标激活 Krita 画布后试笔。");
        }
    }
    long nextSummary;
    void Summary(bool stopped,string reason="") {
        if(!check || gate==null) return;
        try {
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dual-check.txt"),
                "stopped="+stopped+" mode="+mode+" extended="+broader.Checked+" matched="+gate.Matched+" hardware="+gate.Hardware+
                " strokes="+(pad==null?0:pad.Strokes)+" points="+(pad==null?0:pad.Points)+" posted="+(route==null?0:route.Posted)+
                " wheel="+(route==null?0:route.Scrolls)+" presses="+(route==null?0:route.Presses)+" outside="+(route==null?0:route.Outside)+" menu="+(route==null?0:route.MenuPosts)+
                (switched?" nativePress="+gate.Switch.Presses+" protected="+gate.Switch.Blocked+" returns="+gate.Switch.Returns+" transferred="+gate.Switch.Transfers+" repairs="+gate.Switch.Repairs+" recovered="+gate.Switch.Recovered:"")+
                " switches="+(route==null?0:route.Switches)+" rejected="+(route==null?0:route.Rejected)+" reason="+reason);
        } catch(System.IO.IOException) { check=false; } catch(UnauthorizedAccessException) { check=false; }
    }
    void Stop(string reason) {
        if(stopping) return;
        stopping=true;
        timer.Stop();
        string suffix="";
        if(gate!=null && gate.Switch!=null) suffix="  ·  原生 "+gate.Switch.Presses+"   转交 "+gate.Switch.Transfers+"   拦截 "+gate.Switch.Blocked+"   解锁 "+gate.Switch.Recovered;
        if(gate!=null) { lastCount=gate.Matched; gate.Dispose(); Summary(true,reason); gate=null; }
        if(hot) { Native.UnregisterHotKey(Handle,HotId); hot=false; }
        if(Tray!=null) Tray.SetRunning(false);
        if(!switched && seat!=null && route!=null) suffix="  ·  投递 "+route.Posted+"   按下 "+route.Presses+"   滚轮 "+route.Scrolls+
            (automatic?"   切换 "+route.Switches+"   拒收 "+route.Rejected:"   未命中 "+route.Outside);
        seat=null;
        devices.EnabledRoute=false;
        if(route!=null) { route.Dispose(); route=null; }
        if(marker!=null) { marker.Dispose(); marker=null; }
        if(pad!=null) { suffix="   ·   试画 "+pad.Strokes+" 笔 / "+pad.Points+" 点"; pad.Dispose(); pad=null; }
        if(!IsDisposed) {
            switcher.Text="开启双光标"; switcher.BackColor=mint;
            modes.Enabled=refresh.Enabled=broader.Enabled=true;
            if(reverse) broader.Checked=false;
            targets.Enabled=mode!=Mode.Practice;
            status.Text=reason+"   ·   原生输入已恢复\r\n分离事件 "+lastCount+suffix;
        }
        stopping=false;
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x312 && m.WParam.ToInt32()==ExitId && exitHot) { Quit(); return; }
        if(m.Msg==0x312 && m.WParam.ToInt32()==HotId && hot) { Stop("紧急停止"); return; }
        if(gate!=null && m.Msg==0x7e) Stop("显示布局改变");
        if(gate!=null && m.Msg==0x218 && m.WParam.ToInt32()==4) Stop("系统进入睡眠");
        if(gate!=null && m.Msg==0xfe && m.WParam.ToInt32()==2 &&
           (seat==null || logitech==null || m.LParam==logitech.Handle)) Stop("所用设备移除");
        if(m.Msg==0xfe && reader!=null && !IsDisposed) {
            if(reader.Scan() && logitech!=null && !reader.Devices.ContainsKey(logitech.Handle)) {
                logitech=null; devices.MouseName="移动罗技鼠标以识别";
            }
        }
        if(m.Msg==255 && reader!=null && primary.Width>0 && !IsDisposed) {
            var d=reader.Input(m.LParam,primary.Size);
            if(d!=null && d.Pen) {
                devices.PenName=d.Collection==""?d.Id:"绘图笔   /   "+d.Collection; devices.PenAt=d.Data.Stamp;
                if(gate!=null && gate.Switch!=null) {
                    bool tip=d.Data.State.StartsWith("接触",StringComparison.Ordinal);
                    bool hover=d.Data.State.StartsWith("悬停",StringComparison.Ordinal);
                    if(tip || d.Data.Force.HasValue || hover)
                        gate.Switch.Contact(tip || (!hover && d.Data.Force>0),d.Data.Stamp);
                }
                if(d.Data.Force.HasValue) { pressure=d.Data.Force; forceAt=d.Data.Stamp; }
            } else if(d!=null && !d.Absolute) {
                if(d.Logitech && (seat==null || d==logitech)) {
                    if(logitech!=d) devices.MouseName="罗技   /   "+d.Id;
                    logitech=d; devices.MouseAt=d.Data.Stamp;
                }
                if(seat!=null && gate!=null && !gate.Fault) {
                    if(d!=logitech) {
                        if(d.DX!=0 || d.DY!=0 || (d.LastFlags&0x40f)!=0) {
                            fault="检测到另一台相对鼠标 "+d.Id; gate.Fault=true;
                        }
                    } else if(switched) {
                        var state=gate.Switch;
                        seat.LastRaw=d.Data.Stamp; seat.Reports++;
                        if((d.DX!=0 || d.DY!=0 || (d.LastFlags&0x40f)!=0) &&
                           d.Data.Stamp-state.LastPhysical>100 && missingHookAt==0) missingHookAt=d.Data.Stamp;
                        if((d.LastFlags&5)!=0)
                            state.TryPress(d,Sample.Now,marker.Visible?(Point?)marker.Location:null,
                                (at,b)=>gate.TransferPress(at,b,(uint)CurrentPid),gate.ReleaseTransfer);
                        state.Raw(d,Sample.Now,gate.ReturnMouse,route.Dispatch);
                    } else if(gate.LastSuppressed>0 && Sample.Now-gate.LastSuppressed<100) {
                        missingHookAt=0;
                        seat.Accept(d,route.Dispatch);
                    } else if(d.DX!=0 || d.DY!=0 || (d.LastFlags&0x40f)!=0) {
                        if(missingHookAt==0) missingHookAt=Sample.Now;
                    }
                }
            }
        }
        base.WndProc(ref m);
    }
    protected override void Dispose(bool disposing) {
        if(disposing && !IsDisposed) {
            quitting=true;
            if(gate!=null || hot) Stop("退出");
            ReleaseExitKey();
            if(Tray!=null) { Tray.Dispose(); Tray=null; }
            timer.Dispose(); activity.Dispose(); reader.Dispose(); logo.Dispose();
        }
        base.Dispose(disposing);
    }
}
}

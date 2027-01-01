using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Reflection;

[assembly:AssemblyTitle("雪玉纱 · 双光标分离实验")]
[assembly:AssemblyVersion("0.8.2.0")]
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

internal sealed partial class Panel : Form {
    internal const string VersionNumber="0.8.2",VersionLabel="雪玉纱 "+VersionNumber;
    bool sessionEvents;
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
    long invalidAt,raiseAt;
    LayoutReview review;
    int layoutPauses;
    int mousePauses;
    GapLimit gapLimit=new GapLimit();
    readonly Timer wakeTimer=new Timer();
    SessionLog journal;
    long startedAt;
    bool remember { get { return mode==Mode.Remember; } }
    bool switched { get { return mode==Mode.Switched || remember; } }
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
        bool preview=args.Contains("--preview");
        using(var signal=preview?null:new InstanceSignal(@"Local\XueYuSha.Dual."+VersionNumber)) {
            if(!preview && !signal.First) return;
            if(!preview && WarnOtherCopy()) return;
            RunPanel(args,signal);
        }
    }
    static bool WarnOtherCopy() {
        var other=InstanceSignal.OtherCopy();
        if(other==null) return false;
        MessageBox.Show("请先从托盘退出其他版本，再使用本版。\r\n"+other,VersionLabel,
            MessageBoxButtons.OK,MessageBoxIcon.Information);
        return true;
    }
    static void RunPanel(string[] args,InstanceSignal signal) {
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
            p.wakeTimer.Interval=350;
            p.wakeTimer.Tick+=(s,e)=>{ if(signal.Requested()) p.OpenPanel(); };
            p.wakeTimer.Start();
            Application.Run(p);
        }
    }
    public Panel(bool preview=false) {
        Icon=logo;
        Text="雪玉纱 · 双光标助手    "+VersionNumber+"   实验版";
        Font=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel);
        AutoScaleMode=AutoScaleMode.None;
        BackColor=Color.FromArgb(20,24,35); ForeColor=Color.WhiteSmoke;
        ClientSize=new Size(776,748);
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        StartPosition=FormStartPosition.Manual;
        var main=Screen.PrimaryScreen.WorkingArea;
        AutoScroll=true;
        if(Height>main.Height) { Height=main.Height; Width+=SystemInformation.VerticalScrollBarWidth; }
        Location=new Point(main.X+(main.Width-Width)/2,main.Y+(main.Height-Height)/2);
        Setup(preview);
        Shown+=(s,e)=>{
            if(preview) return;
            journal=new SessionLog(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dual-log.txt"));
            Log("launch");
            AttachTray(true);
            sessionEvents=Win.WTSRegisterSessionNotification(Handle,0);
            reader.Start(Handle); reader.Scan();
            activity.Interval=180;
            activity.Tick+=(o,a)=>{
                devices.Invalidate();
                if(journal.Failed) indicator.Text="日志仅存内存，停止后可从托盘导出";
            };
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
        Tray=new TrayHost(exitHot,OpenPanel,()=>Stop("托盘停止"),Quit,ExportLog);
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
            var combo=(ComboBox)c;
            combo.DrawMode=DrawMode.OwnerDrawFixed;
            combo.ItemHeight=23;
            combo.DrawItem+=(sender,e)=>{
                bool selected=(e.State&DrawItemState.Selected)!=0 && (e.State&DrawItemState.ComboBoxEdit)==0;
                using(var fill=new SolidBrush(selected?Color.FromArgb(54,83,99):combo.BackColor))
                    e.Graphics.FillRectangle(fill,e.Bounds);
                if(e.Index>=0 && e.Index<combo.Items.Count)
                    TextRenderer.DrawText(e.Graphics,combo.Items[e.Index].ToString(),Font,e.Bounds,
                        combo.Enabled?ForeColor:Color.LightSteelBlue,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            };
        }
        if(c is Button) {
            ((Button)c).FlatStyle=FlatStyle.Flat; c.BackColor=Color.FromArgb(40,47,65);
            ((Button)c).FlatAppearance.BorderColor=Color.FromArgb(74,89,113);
        }
        Controls.Add(c);
    }
    void Reload() {
        mode=modes.SelectedIndex==0?Mode.Switched:modes.SelectedIndex==1?Mode.Remember:(Mode)(modes.SelectedIndex-2);
        LockControls(false);
        targets.Visible=!automatic; scope.Visible=automatic;
        destination.Text=automatic?"操作范围":"目标窗口";
        targets.Items.Clear();
        devices.Screens=MonitorInfo.Enumerate();
        screen=devices.Tablet=prefs.Tablet(devices.Screens);
        primary=Screen.PrimaryScreen.Bounds;
        scope.Text=remember?"主屏记忆位置    /    点击与滚轮跟随系统指针":switched?"罗技鼠标   →   主屏         数位笔   →   绘王副屏":"主屏   /   自动跟随粉色指针";
        devices.Invalidate();
        broader.Checked=false;
        broader.Text=remember?"我已保存作品，同意抬笔后移动鼠标时恢复主屏位置":
            switched?"我已保存作品，同意移动系统指针并在切换时模拟本次鼠标按下":
            reverse?"我已保存作品，同意本次分离实体鼠标":"兼容绘王驱动生成的无笔标记事件（实验）";
        warning.Text=remember?"直接点击可能落在画布上。请先移动鼠标，确认系统箭头回到主屏后再点击。":
            switched?"临时拦截部分鼠标事件，可能影响其他鼠标和宏。切换时有误点风险，请避开重要窗口。中键和侧键保留原有功能。":
            automatic?"暂时接管普通鼠标移动、左右键和滚轮。主屏上粉色指针指向的应用将接收操作，其他实体鼠标也可能受影响。":
            reverse?"会暂时拦截普通鼠标移动、左右键和垂直滚轮，只向所选主屏窗口发送罗技动作。笔继续使用系统指针。其他实体鼠标也可能受影响。":
            "兼容模式会处理整个绘王屏上的模拟移动及左右键，可能影响宏和远程控制。普通硬件鼠标和滚轮放行。";
        targets.Enabled=mode!=Mode.Practice;
        if(remember) {
            hint.Text="先用笔轻压再抬起。仅在确认笔已释放、没有鼠标键按住时，尝试用罗技相对移动恢复位置。此模式不拦截输入。";
        } else if(switched) {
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
        status.Text=screen==null?"未确认独立的绘王副屏。检查扩展布局，或把右侧数位笔拖到对应的绘王屏。":
            "未启用   ·   "+screen.Name+"   "+screen.Resolution+
            (automatic?"\r\n开启后收进托盘，双击图标打开。关闭窗口只隐藏面板。":
            reverse?"\r\n先选择主屏窗口。开启后收进托盘，按 Ctrl + Alt + F10 恢复。":
            targets.Items.Count==0?"\r\n请将目标窗口移到绘王屏后刷新。":"\r\n默认只分离带 Windows 笔标记的模拟事件。");
    }
    static readonly int CurrentPid=Process.GetCurrentProcess().Id;
    void Start() {
        if(WarnOtherCopy()) return;
        var selected=targets.SelectedItem as Target;
        if(screen==null) { status.Text="未发现扩展模式的绘王副屏，请检查显示布局。"; return; }
        if(!automatic && mode!=Mode.Practice && selected==null) { status.Text=reverse?"请在固定窗口模式中选择主屏应用。":"请刷新设备并选择绘王副屏上的目标。"; return; }
        var monitors=MonitorInfo.Enumerate();
        if(!monitors.Any(s=>s.Tablet && !s.Main && s.Area==screen.Area && s.InterfacePath==screen.InterfacePath) ||
           !monitors.Any(s=>s.Main && s.Area==primary)) { Reload(); return; }
        if(selected!=null && Screen.FromHandle(selected.Handle).Bounds!=(reverse?primary:screen.Area)) { Reload(); return; }
        if(strictPen && (pens.Verified==null || pens.IsDown(pens.Verified) || !reader.Devices.ContainsValue(pens.Verified))) {
            status.Text="请点“悬停并轻压验笔”，在绘王屏轻压再抬起，确认有同一来源的松开报告。"; return;
        }
        if(reverse && (!broader.Checked || logitech==null || Sample.Now-devices.MouseAt>5000 || logitech.Absolute ||
           !reader.Devices.ContainsValue(logitech) || logitech.Buttons!=0 || WindowInteraction.AnyMouseButton())) {
            status.Text="请先勾选本次分离，移动罗技鼠标并松开按键，再点开启。"; return;
        }
        Point initial;
        if(!Win.GetCursorPos(out initial)) { status.Text="当前桌面不可用，未开启。"; return; }
        if(switched) {
            prefs.Mouse=logitech.Key;
            if(pens.Verified!=null) prefs.Pen=pens.Verified.Key;
            SaveChoices();
        }
        if(!Native.RegisterHotKey(Handle,HotId,0x4003,0x79)) { status.Text="紧急恢复热键被占用，未开启。"; return; }
        hot=true;
        try {
            invalidAt=raiseAt=0;
            layoutPauses=mousePauses=0;
            gapLimit=new GapLimit();
            review=switched?new LayoutReview(DisplayState.Capture(primary,screen.Area,reader,logitech)):null;
            startedAt=Sample.Now;
            Log("enable-request mode="+mode);
            if(automatic) {
                if(!remember) route=new ClientRoute(primary,(uint)CurrentPid);
                var origin=initial;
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
            gate=new Gate(screen.Area,broader.Checked,SessionEnd,null,remember) { Reverse=reverse && !remember };
            if(switched) gate.Switch=new NativeSwitch(primary,screen.Area,initial,logitech.Handle) {
                ReturnPercent=(int)firstSpeed.Value,MarkerPercent=(int)parkedSpeed.Value };
            if(!gate.Start()) { Stop("分离未启动"); return; }
            LockControls(true);
            State("●   运行中",mint);
            modes.Enabled=targets.Enabled=refresh.Enabled=broader.Enabled=false;
            switcher.Text="停止分离，恢复原生输入";
            switcher.BackColor=Color.LightSalmon;
            if(Tray!=null) Tray.SetRunning(true,remember);
            timer.Start();
            if(reverse) {
                if(Tray!=null) Hide();
                marker.Location=seat.Position;
                if(!switched || gate.Switch.Parked) marker.Show();
            }
            if(gate!=null) Log("enabled mode="+mode+" layoutKnown="+(review!=null && review.Known)+
                " strictPen="+strictPen+" sessionEvents="+sessionEvents);
        } catch(Exception e) { Stop("开启失败 "+e.GetType().Name); }
    }
    bool LayoutBusy() {
        return logitech==null || logitech.Buttons!=0 || gate.Switch.Busy(Sample.Now) ||
            pens.Holding(Sample.Now,strictPen) || WindowInteraction.AnyMouseButton();
    }
    void DesktopUnavailable() {
        int error=System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        BeginReview("桌面暂不可读 (Win32 "+error+")",true);
    }
    void InputMismatch(string issue) {
        long now=Sample.Now;
        if(mode!=Mode.Switched || gate.Fault || review==null || !review.Known || logitech==null) {
            Stop(issue+" · 无法复核"); return;
        }
        if(!gate.Switch.CanYieldNative(now) || pens.Holding(now,strictPen)) {
            Stop(issue+" · 笔画或转交未结束"); return;
        }
        if(!gate.Health.CanYield) { Stop(issue+" · 按键状态不确定"); return; }
        if(!gapLimit.Allow(now)) { Stop(issue+" · 短时间反复失配"); return; }
        BeginReview(issue,false,true);
    }
    void BeginReview(string cause,bool desktop=false,bool mouse=false) {
        if(gate==null || stopping) return;
        long now=Sample.Now;
        if(review==null || !review.Known) { Stop(cause+"，无法核对原布局，请重新检测"); return; }
        if(!mouse && (LayoutBusy() || gate.Health.PendingButtons)) { Stop(cause+"，按键或笔画未结束，请重新检测"); return; }
        if(!gate.PauseIdle(now,mouse)) { Stop(cause+"，无法安全暂停，请重新检测"); return; }
        bool first=!review.Active;
        review.Begin(now,desktop,mouse,gapLimit.Attempts);
        if(Tray!=null) Tray.SetReview(true,review.WaitingMouse);
        if(!first) return;
        if(mouse) mousePauses++; else layoutPauses++;
        if(marker!=null) marker.Hide();
        State("●   复核中 · 原生输入",Color.LightSkyBlue);
        status.Text=mouse?"信号中断，已恢复原生输入。松开按键，移动罗技鼠标以复核。":
            desktop?"等待桌面恢复，当前使用 Windows 原生输入。":"正在复核显示布局，临时使用 Windows 原生输入。";
        Log("pause "+(mouse?"mouse-check":"layout-check")+" cause="+cause);
    }
    void WaitForRelease(long now) {
        review.Begin(now);
        if(Tray!=null) Tray.SetReview(true,true);
        status.Text="当前使用原生输入。请松开鼠标、抬笔，移动罗技鼠标以复核。";
    }
    void ProbeMouse(Device d) {
        if(d!=logitech) {
            if(d.DX!=0 || d.DY!=0 || d.LastFlags!=0) Stop("复核时检测到另一台相对鼠标");
            return;
        }
        long now=Sample.Now;
        if(d.Buttons!=0 || d.LastFlags!=0 || LayoutBusy()) {
            if(!review.WaitingMouse) WaitForRelease(now);
            else review.Begin(now);
            return;
        }
        if(!review.WaitingMouse) return;
        Point cursor;
        if(!Win.GetCursorPos(out cursor) || (!primary.Contains(cursor) && !screen.Area.Contains(cursor))) {
            review.Begin(now); return;
        }
        if(review.Movement(logitech,d,now,unchecked(Environment.TickCount-Win.GetMessageTime()),cursor,false)) {
            if(Tray!=null) Tray.SetReview(true);
            status.Text="罗技移动和系统指针均已响应，正在核对屏幕和设备。";
        }
    }
    void CheckLayout(long now) {
        if(review.Expired(now)) { Stop(review.InputReview?"鼠标复核超时，请重新检测":review.WaitingDesktop?"桌面等待超时，请重新检测":"布局复核超时，请重新检测"); return; }
        if(!review.Due(now)) return;
        var session=gate;
        var checkLayout=review;
        try {
            Point cursor;
            if(!Win.GetCursorPos(out cursor)) {
                if(!checkLayout.RetryUnavailable(now)) Stop("复核时桌面不可用，请重新检测");
                else if(Tray!=null) Tray.SetReview(true,checkLayout.WaitingMouse);
                return;
            }
            if(checkLayout.InputReview && LayoutBusy()) { WaitForRelease(now); return; }
            if(LayoutBusy() || !reader.Scan()) { Stop("复核时设备或按键状态不确定"); return; }
            string current=DisplayState.Capture(primary,screen.Area,reader,logitech);
            if(session!=gate || checkLayout!=review || stopping || !hot || quitting) return;
            bool mouse=checkLayout.InputReview;
            ReviewResult result=checkLayout.Sample(current,Sample.Now);
            if(result==ReviewResult.Wait) return;
            if(result==ReviewResult.Stop) {
                Stop(current==null?"无法确认原屏幕或鼠标，请重新检测":"显示或设备布局已变或超时，请重新检测");
                return;
            }
            if(LayoutBusy() || gate.Fault) { Stop("复核时输入状态改变，请重新检测"); return; }
            if(!Win.GetCursorPos(out cursor) || !gate.Start()) { Stop("未能安全恢复，请重新检测"); return; }
            gate.Switch.Sync(cursor,0,Sample.Now,gate.ReturnMouse);
            if(Tray!=null) Tray.SetReview(false);
            State("●   运行中",mint);
            updateAt=0;
            Log(mouse?"resume mouse-confirmed":"resume layout-unchanged");
        } catch(Exception) { Stop("显示复核失败，请重新检测"); }
    }
    void Drain() {
        if(gate==null || stopping) return;
        long now=Sample.Now;
        if(gate.Fault) { Stop(gate.FaultReason); return; }
        if(gate.Suspended) { CheckLayout(now); return; }
        if(seat!=null && !remember) {
            if(logitech==null) { Stop("所用鼠标已断开"); return; }
            if(switched) gate.Switch.ExpireMotion(now);
            string issue=gate.Health.Check(now,(logitech.Buttons&3)!=0 || (switched && gate.Switch.MouseHeld));
            if(issue!=null) { InputMismatch(issue); return; }
        }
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
            if(state.CooldownNotice) {
                state.CooldownNotice=false;
                if(Tray!=null) Tray.NotifyRecovery();
            }
            Point cursor;
            if(!Win.GetCursorPos(out cursor)) { DesktopUnavailable(); return; }
            if(state.NeedsButtonCheck(now))
                state.Reconcile(now,WindowInteraction.HeldMouseButtons(),logitech.Buttons);
            if(Tray!=null && Tray.Badge!=null) Tray.Badge.SetProtection(state.Drawing(now),state.CoolingDown(now));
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
            bool paused=switched && (gate.Switch.Drawing(now) || gate.Switch.CoolingDown(now));
            State(paused?"●   暂停转交":"●   运行中",paused?Color.Khaki:mint);
            status.Text=remember?"仅记位置   ·   不拦截点击   ·   已切回 "+gate.Switch.Returns+" 次":
                switched?"原生切换   ·   "+remain+"   ·   放行按下 "+gate.Switch.Presses+"   ·   保护拦截 "+gate.Switch.Blocked+"\r\n按 Ctrl + Alt + F10 恢复":
                reverse?"独立鼠标   ·   "+remain+"   ·   原始包 "+seat.Reports+"   ·   投递 "+route.Posted+"\r\n按 Ctrl + Alt + F10 恢复":
                "分离已开启   ·   "+remain+"   ·   分离事件 "+gate.Matched+"   ·   硬件放行 "+gate.Hardware+
                "\r\n"+(mode==Mode.Client?"已投递 "+route.Posted+" 条窗口消息，需观察实际响应":mode==Mode.Practice?"临时画布已画 "+pad.Strokes+" 笔，"+pad.Points+" 点":"请用物理鼠标激活 Krita 画布后试笔。");
        }
    }
    long nextSummary;
    void Log(string line) {
        if(journal!=null) journal.Add(line);
    }
    void ExportLog() {
        if(gate!=null || journal==null) return;
        using(var dialog=new SaveFileDialog { FileName="雪玉纱-本次诊断.txt",Filter="文本文件|*.txt" }) {
            if(dialog.ShowDialog(this)!=DialogResult.OK) return;
            try {
                System.IO.File.WriteAllText(dialog.FileName,journal.Snapshot(),System.Text.Encoding.UTF8);
            } catch(Exception) {
                MessageBox.Show("无法写入诊断文件。请选择可写目录。",VersionLabel);
            }
        }
    }
    void Summary(bool stopped,string reason="") {
        if(!check || gate==null) return;
        try {
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dual-check.txt"),
                "stopped="+stopped+" mode="+mode+" extended="+broader.Checked+" matched="+gate.Matched+" hardware="+gate.Hardware+
                " strokes="+(pad==null?0:pad.Strokes)+" points="+(pad==null?0:pad.Points)+" posted="+(route==null?0:route.Posted)+
                " wheel="+(route==null?0:route.Scrolls)+" presses="+(route==null?0:route.Presses)+" outside="+(route==null?0:route.Outside)+" menu="+(route==null?0:route.MenuPosts)+
                (switched?" nativePress="+gate.Switch.Presses+" protected="+gate.Switch.Blocked+" returns="+gate.Switch.Returns+" transferred="+gate.Switch.Transfers+" repairs="+gate.Switch.Repairs+" recovered="+gate.Switch.Recovered+" cooldowns="+gate.Switch.Cooldowns:"")+
                " switches="+(route==null?0:route.Switches)+" rejected="+(route==null?0:route.Rejected)+" reason="+reason);
        } catch(System.IO.IOException) { check=false; } catch(UnauthorizedAccessException) { check=false; }
    }
    void Stop(string reason) {
        if(stopping) return;
        stopping=true;
        timer.Stop();
        if(review!=null) { review.Cancel(); review=null; }
        bool wasActive=gate!=null || hot;
        // Stop intercepting before writing diagnostics, including on F10.
        if(gate!=null) {
            gate.Dispose();
            if(gate.ReleaseFailed) reason=gate.FaultReason;
        }
        if(hot) { Native.UnregisterHotKey(Handle,HotId); hot=false; }
        if(Tray!=null) Tray.SetRunning(false);
        string suffix="";
        string counters="";
        if(gate!=null && gate.Switch!=null) {
            var state=gate.Switch;
            suffix="  ·  原生 "+state.Presses+"   转交 "+state.Transfers+"   拦截 "+state.Blocked+"   解锁 "+state.Recovered+"   冷却 "+state.Cooldowns;
            counters=" missedMoves="+gate.MissedMoves+" refusedDowns="+gate.MissedPresses+
                " cooldowns="+state.Cooldowns+" repairs="+state.Repairs+" menuYields="+state.MenuYields;
        }
        if(gate!=null) {
            counters+=" isolatedMoves="+gate.Health.IgnoredBursts+" layoutPauses="+layoutPauses+" mousePauses="+mousePauses;
            lastCount=gate.Matched; Summary(true,reason); gate=null;
        }
        if(!switched && seat!=null && route!=null) suffix="  ·  投递 "+route.Posted+"   按下 "+route.Presses+"   滚轮 "+route.Scrolls+
            (automatic?"   切换 "+route.Switches+"   拒收 "+route.Rejected:"   未命中 "+route.Outside);
        seat=null;
        LockControls(false);
        State("●   已停止",Color.LightSalmon);
        if(route!=null) { route.Dispose(); route=null; }
        if(marker!=null) { marker.Dispose(); marker=null; }
        if(pad!=null) { suffix="   ·   试画 "+pad.Strokes+" 笔 / "+pad.Points+" 点"; pad.Dispose(); pad=null; }
        if(wasActive) Log("stop mode="+mode+" elapsedMs="+(Sample.Now-startedAt)+" reason="+reason+counters);
        if(!IsDisposed) {
            switcher.Text="开启双光标"; switcher.BackColor=mint;
            modes.Enabled=refresh.Enabled=broader.Enabled=true;
            if(reverse) broader.Checked=false;
            targets.Enabled=mode!=Mode.Practice;
            status.Text=reason+"   ·   原生输入已恢复\r\n分离事件 "+lastCount+suffix;
            if(Tray!=null && reason!="手动恢复" && reason!="退出" && reason!="托盘停止" && reason!="紧急停止")
                Tray.NotifyStop(reason);
        }
        stopping=false;
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x312 && m.WParam.ToInt32()==ExitId && exitHot) { Quit(); return; }
        if(m.Msg==0x312 && m.WParam.ToInt32()==HotId && hot) { Stop("紧急停止"); return; }
        if(gate!=null && m.Msg==0x2b1 && (m.WParam.ToInt32()==7 || m.WParam.ToInt32()==2 || m.WParam.ToInt32()==4))
            Stop("会话锁定或断开，请手动重新开启");
        if(gate!=null && (m.Msg==0x7e || m.Msg==0x2e0)) BeginReview(m.Msg==0x7e?"显示变化通知":"缩放变化通知");
        if(gate!=null && m.Msg==0x218 && m.WParam.ToInt32()==4) Stop("系统进入睡眠");
        if(m.Msg==0xfe && reader!=null && !IsDisposed) {
            Device removed;
            if(gate!=null && m.WParam.ToInt32()==2 && (seat==null || logitech==null ||
               m.LParam==logitech.Handle || (reader.Devices.TryGetValue(m.LParam,out removed) && removed.Pen)))
                Stop("所用设备移除");
            if(gate!=null && switched) BeginReview("设备变化通知");
            if(reader.Scan() && ((logitech!=null && !reader.Devices.ContainsValue(logitech)) ||
               (pens.Verified!=null && !reader.Devices.ContainsValue(pens.Verified)))) {
                if(gate!=null) Stop("所用设备已断开，请重新识别");
                ForgetDevices();
            }
        }
        if(m.Msg==255 && reader!=null && primary.Width>0 && !IsDisposed) {
            var d=reader.Input(m.LParam,primary.Size);
            if(d!=null && d.Pen) {
                PenReport(d);
            } else if(d!=null && !d.Absolute) {
                MouseReport(d);
                if(gate!=null && gate.Suspended && review!=null && review.InputReview) ProbeMouse(d);
                if(seat!=null && gate!=null && !gate.Fault && !gate.Suspended) {
                    if(d!=logitech) {
                        if(d.DX!=0 || d.DY!=0 || (d.LastFlags&0x40f)!=0) {
                            gate.Fail("检测到另一台相对鼠标");
                        }
                    } else if(remember) {
                        Point cursor;
                        if(!Win.GetCursorPos(out cursor)) DesktopUnavailable();
                        else gate.Switch.RememberMove(d,cursor,Sample.Now,WindowInteraction.AnyMouseButton()?1:0,
                            pens.Verified!=null && !pens.Holding(Sample.Now,true),gate.RestoreRemembered);
                    } else {
                        var session=gate;
                        session.Health.Raw(d,switched && session.Switch.MouseHeld);
                        string issue=session.Health.Check(Sample.Now,(d.Buttons&3)!=0 || (switched && session.Switch.MouseHeld));
                        if(issue!=null) InputMismatch(issue);
                        else if(switched) {
                            var state=session.Switch;
                            seat.Reports++;
                            // Never let an older raw down approve a newer pending click.
                            if((d.LastFlags&5)!=0 && !session.Health.PendingButtons)
                                state.TryPress(d,Sample.Now,marker.Visible?(Point?)marker.Location:null,
                                    (at,b)=>session.TransferPress(at,b,(uint)CurrentPid),session.ReleaseTransfer);
                            if(gate==session && !session.Fault && !session.Suspended)
                                state.Raw(d,Sample.Now,session.ReturnMouse,route.Dispatch);
                        } else if(gate.LastSuppressed>0 && Sample.Now-gate.LastSuppressed<100) {
                            seat.Accept(d,route.Dispatch);
                        }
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
            Log("exit");
            if(journal!=null) journal.FlushOnExit();
            wakeTimer.Dispose();
            if(sessionEvents && IsHandleCreated) Win.WTSUnRegisterSessionNotification(Handle);
            ReleaseExitKey();
            if(Tray!=null) { Tray.Dispose(); Tray=null; }
            timer.Dispose(); activity.Dispose(); reader.Dispose(); logo.Dispose();
        }
        base.Dispose(disposing);
    }
}
}

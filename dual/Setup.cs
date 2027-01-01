using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Xys.Dual {
internal sealed partial class Panel {
    readonly PenSources pens=new PenSources();
    readonly Bindings prefs=new Bindings(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dual-settings.ini"));
    readonly CheckBox strict=new CheckBox(),advanced=new CheckBox();
    readonly Button identify=new Button(),verifyPen=new Button();
    readonly NumericUpDown firstSpeed=new NumericUpDown(),parkedSpeed=new NumericUpDown();
    readonly Label indicator=new Label(),stateLabel=new Label();
    bool learningMouse,learningPen,previewOnly;
    bool strictPen { get { return remember || (switched && strict.Checked); } }
    void State(string text,Color color) {
        stateLabel.Text=text;
        stateLabel.ForeColor=color;
    }
    void Speed(NumericUpDown control,int x,int value) {
        control.Minimum=25; control.Maximum=200; control.Increment=5;
        control.BackColor=Color.FromArgb(44,52,73); control.ForeColor=ForeColor;
        Add(control,"",x,416,74,28);
        control.Value=value;
    }
    void Setup(bool preview) {
        previewOnly=preview;
        bool loaded=preview || prefs.Load();
        Add(new Label {Font=new Font(Font.FontFamily,21,FontStyle.Bold,GraphicsUnit.Pixel),ForeColor=mint},
            "雪玉纱   /   双光标助手",22,17,273,36);
        Add(indicator,loaded?"v"+VersionNumber+"    双屏实验版":"配置读取失败，使用默认设置",299,23,240,28);
        indicator.ForeColor=Color.LightSteelBlue;
        Add(stateLabel,"",540,14,210,33); stateLabel.TextAlign=ContentAlignment.MiddleRight;
        State("●   未开启",Color.LightSteelBlue);
        Add(devices,"",22,61,732,194);
        devices.Bind=BindScreen;
        Add(identify,"移动鼠标识别",22,267,209,34);
        Add(verifyPen,"悬停并轻压验笔",241,267,212,34);
        Add(refresh,"重新检测",463,267,128,34);
        Add(advanced,"高级实验",628,269,126,30);
        Add(new Label(),"交互模式",24,323,97,28);
        Add(modes,"",122,319,632,30);
        Add(destination,"操作范围",24,370,97,28);
        Add(scope,"",122,370,632,28); scope.ForeColor=mint;
        Add(targets,"",122,364,632,31);
        Add(strict,"绘画保护   ·   仅用已验笔源",22,413,258,30);
        strict.Checked=prefs.Strict;
        Add(new Label(),"切回首包  %",308,418,108,28); Speed(firstSpeed,418,prefs.ReturnPercent);
        Add(new Label(),"粉色标记  %",556,418,110,28); Speed(parkedSpeed,678,prefs.MarkerPercent);
        Add(hint,"",22,460,730,44); hint.ForeColor=Color.LightSteelBlue;
        Add(broader,"",22,505,732,28);
        Add(warning,"",22,543,732,43); warning.ForeColor=Color.LightSalmon;
        Add(switcher,"开启双光标",22,591,732,44);
        switcher.Font=new Font(Font,FontStyle.Bold); switcher.BackColor=mint; switcher.ForeColor=BackColor;
        Add(status,"",22,648,732,51);
        Add(new Label {ForeColor=mint},"Ctrl + Alt + F10    恢复原生输入",22,708,325,27);
        Add(quitHint,"Ctrl + Alt + F9    退出助手",463,708,295,27);
        modes.SelectedIndexChanged+=(s,e)=>{ if(modes.SelectedIndex>=0) Reload(); };
        advanced.CheckedChanged+=(s,e)=>FillModes();
        refresh.Click+=(s,e)=>{
            if(gate!=null) return;
            if(!previewOnly && !reader.Scan()) { status.Text="设备扫描失败，请重试。"; return; }
            ForgetDevices();
            Reload();
        };
        identify.Click+=(s,e)=>{
            if(gate!=null) return;
            learningMouse=true; logitech=null; devices.MouseAt=0;
            devices.MouseName="等待相对移动"; broader.Checked=false;
            status.Text="现在移动要使用的罗技鼠标。只识别相对移动，点击和滚轮不会改变绑定。";
        };
        verifyPen.Click+=(s,e)=>{
            if(gate!=null) return;
            learningPen=true; pens.Clear(); broader.Checked=false;
            devices.PenName="等待接触"; devices.PenAt=0; devices.Pressure=0;
            status.Text="在绘王屏空白区域悬停、轻压再抬起。将锁定下一条有效接触报告的来源。";
        };
        switcher.Click+=(s,e)=>{ if(gate!=null) Stop("手动恢复"); else Start(); };
        FillModes();
    }
    void FillModes() {
        modes.Items.Clear();
        modes.Items.AddRange(new object[]{"原生切换    /    抬笔后切回主屏，可直接转交按下","仅记位置    /    不拦截，不代点，先移动再点击"});
        if(advanced.Checked) modes.Items.AddRange(new object[]{"试画区    /    临时画布","原生 Krita    /    过滤笔模拟事件",
            "独立笔    /    普通点击和拖动（无压感）","固定窗口    /    只操作一个主屏应用","后台选窗    /    仅操作内容区"});
        modes.SelectedIndex=0;
    }
    void LockControls(bool running) {
        devices.EnabledRoute=running;
        advanced.Enabled=identify.Enabled=verifyPen.Enabled=!running;
        strict.Enabled=!running && mode==Mode.Switched;
        firstSpeed.Enabled=!running && switched;
        parkedSpeed.Enabled=!running && mode==Mode.Switched;
        devices.Invalidate();
    }
    void SaveChoices() {
        if(previewOnly) return;
        prefs.Strict=strict.Checked;
        prefs.MarkerPercent=(int)parkedSpeed.Value;
        prefs.ReturnPercent=(int)firstSpeed.Value;
        if(!prefs.Save()) indicator.Text="配置未保存，仅本次有效";
    }
    void BindScreen(bool pen,MonitorInfo m) {
        if(gate!=null) return;
        if(!Bindings.CanBind(pen,m,false)) {
            status.Text="鼠标只能绑定 Windows 主屏，笔只能绑定绘王副屏。此操作不会改写驱动映射。";
            return;
        }
        if(pen) prefs.Display=Bindings.ScreenKey(m);
        SaveChoices(); Reload();
        status.Text=pen?"已绑定绘王副屏。请在绘王驱动中确认实际笔映射。":"鼠标跟随 Windows 主屏。";
    }
    void ForgetDevices() {
        logitech=null; pens.Clear(); learningMouse=learningPen=false;
        devices.MouseAt=devices.PenAt=0;
        devices.MouseName="请移动罗技鼠标"; devices.PenName="悬停并轻压验笔";
        devices.Pressure=0; devices.Detail="物理接口和虚拟笔分别识别";
        pressure=null; forceAt=0;
        broader.Checked=false;
    }
    void MouseReport(Device d) {
        if(!d.Logitech || d.Absolute || (d.DX==0 && d.DY==0)) return;
        if(gate!=null && d!=logitech) return;
        if(d!=logitech) {
            if(!learningMouse && (logitech!=null || (prefs.Mouse!="" && prefs.Mouse!=d.Key))) return;
            logitech=d;
            devices.MouseName="已识别    /    "+d.Id;
            if(learningMouse) {
                learningMouse=false; prefs.Mouse=d.Key; SaveChoices();
                status.Text="已确认活动鼠标。请松开所有鼠标按键。";
            }
        }
        devices.MouseAt=d.Data.Stamp;
    }
    void PenReport(Device d) {
        bool learn=gate==null && (learningPen || (pens.Verified==null && (prefs.Pen=="" || prefs.Pen==d.Key)));
        if(!pens.Update(d,learn)) return;
        if(learningPen && pens.Verified==d && gate==null) {
            learningPen=false; prefs.Pen=d.Key; SaveChoices();
            status.Text="已识别笔接触。请抬笔，确认压感条回落。";
        }
        if(pens.Verified==null || d==pens.Verified) {
            devices.PenName=(pens.Verified==null?"待确认":"已验笔")+"    /    "+
                (d.Collection!=""?"虚拟 "+d.Collection:d.Huion?"绘王 "+d.Id:d.Id);
            devices.PenAt=d.Data.Stamp;
            devices.Pressure=d.Data.Force??0;
            devices.Detail=d.Data.State+"    "+(d.Data.Force.HasValue?"笔压 "+d.Data.Force.Value.ToString("P0"):"无压力值");
            if(d.Data.Force.HasValue) { pressure=d.Data.Force; forceAt=d.Data.Stamp; }
        }
        if(gate!=null && gate.Switch!=null && (!strictPen || pens.Verified==d))
            gate.Switch.Contact(pens.Holding(d.Data.Stamp,strictPen),d.Data.Stamp,strictPen);
    }
}
}

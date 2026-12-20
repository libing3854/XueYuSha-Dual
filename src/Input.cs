using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Xys {
internal sealed class Sample {
    public double X,Y;
    public double? Force, Peak;
    public double? LowestPositive;
    public long Overlap, Wheels, Clicks;
    // Aggregate by local arrival time, never save trajectories.
    public void Compare(long now,int flags) {
        if(Force>0 && now>=Stamp && now-Stamp<=50) {
            Overlap++;
            if((flags&0xc00)!=0) Wheels++;
            if((flags&0x155)!=0) Clicks++;
        }
    }
    public void ResetStats() {
        Peak=LowestPositive=null;
        Overlap=Wheels=Clicks=0;
    }
    public int? TiltX,TiltY;
    public string State = "等待数据";
    public long Count, Stamp;
    public static long Now { get { return Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1000); } }
    public bool Live { get { return Count > 0 && Now - Stamp < 750; } }
    public void Update(double x,double y,double? pressure,int? tx,int? ty,string state) {
        X=x; Y=y; Force=pressure; TiltX=tx; TiltY=ty; State=state;
        if (pressure.HasValue && (!Peak.HasValue || Peak < pressure)) Peak=pressure;
        if (pressure>0 && (!LowestPositive.HasValue || pressure<LowestPositive)) LowestPositive=pressure;
        Count++; Stamp=Now;
    }
    public void Pointer(Native.Pen p) {
        Update(p.Pixel.X,p.Pixel.Y,(p.Mask&1)!=0 ? (double?)Math.Min(1,p.Pressure/1024.0) : null,
            (p.Mask&4)!=0 ? (int?)p.TiltX : null,(p.Mask&8)!=0 ? (int?)p.TiltY : null,
            ((p.Flags&4)!=0 ? "接触" : "悬停") + ((p.PenFlags&1)!=0 ? " · 侧键" : "") +
            ((p.PenFlags&4)!=0 ? " · 橡皮" : ""));
    }
    public static double Unit(double n) { return Math.Max(0,Math.Min(1,n)); }
    public static Point Map(Rectangle r,double x,double y) {
        return new Point(r.Left+(int)Math.Round(Unit(x)*(r.Width-1)),r.Top+(int)Math.Round(Unit(y)*(r.Height-1)));
    }
}

internal sealed class Device : IDisposable {
    public IntPtr Handle;
    public bool Pen, Absolute;
    public string Id,Key;
    public Sample Data=new Sample();
    public long Packets;
    public int DX,DY,Wheel,LastFlags;
    public short LastWheel { get; private set; }
    public string Collection="";
    public double U=.5,V=.5;
    public ushort Buttons;
    public Native.Value[] Values=new Native.Value[0];
    public Native.Caps Caps;
    internal IntPtr Descriptor { get { return descriptor; } }
    IntPtr descriptor;
    readonly ushort[] usages=new ushort[32];
    public bool Logitech { get { return Id.Contains("046D:"); } }
    public bool Huion { get { return Id.Contains("256C:"); } }

    public static Device Read(Native.Entry item) {
        if(item.Type!=0 && item.Type!=2) return null;
        uint size=32;
        IntPtr buf=Marshal.AllocHGlobal(32);
        try {
            Marshal.WriteInt32(buf,32);
            if(Native.GetRawInputDeviceInfo(item.Device,0x2000000b,buf,ref size)==uint.MaxValue) return null;
            int usage=Marshal.ReadInt16(buf,22);
            if(item.Type==2 && (Marshal.ReadInt16(buf,20)!=13 || (usage!=2 && usage!=1))) return null;
        } finally { Marshal.FreeHGlobal(buf); }
        size=0;
        Native.GetRawInputDeviceInfo(item.Device,0x20000007,IntPtr.Zero,ref size);
        if(size==0 || size>32768) return null;
        buf=Marshal.AllocHGlobal((int)size*2);
        string path;
        try {
            uint n=Native.GetRawInputDeviceInfo(item.Device,0x20000007,buf,ref size);
            if(n==uint.MaxValue || n==0) return null;
            path=Marshal.PtrToStringUni(buf,(int)n).TrimEnd('\0').ToUpperInvariant();
        } finally { Marshal.FreeHGlobal(buf); }
        var d=new Device { Handle=item.Device, Pen=item.Type==2 };
        var m=Regex.Match(path,@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})");
        d.Id=m.Success ? m.Groups[1].Value+":"+m.Groups[2].Value : "系统 / 虚拟";
        var collection=Regex.Match(path,@"#(TABLETHID|HID_DEVICE_SYSTEM_VHF)&COL([0-9A-F]{2})#");
        if(collection.Success) d.Collection=(collection.Groups[1].Value=="TABLETHID"?"Tablet":"VHF")+" "+collection.Groups[2].Value;
        // A local hash separates identical receivers without exposing serial numbers in reports.
        using(var sha=System.Security.Cryptography.SHA256.Create())
            d.Key=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(path)),0,8).Replace("-","");
        if(d.Pen) d.LoadCaps();
        return d;
    }
    void LoadCaps() {
        uint n=0;
        Native.GetRawInputDeviceInfo(Handle,0x20000005,IntPtr.Zero,ref n);
        if(n==0 || n>1048576) return;
        descriptor=Marshal.AllocHGlobal((int)n);
        if(Native.GetRawInputDeviceInfo(Handle,0x20000005,descriptor,ref n)==uint.MaxValue ||
           Native.HidP_GetCaps(descriptor,out Caps)!=Native.Success) return;
        ushort count=Caps.ValueCount;
        if(count==0 || count>1024) return;
        var fields=new Native.Value[count];
        if(Native.HidP_GetValueCaps(0,fields,ref count,descriptor)==Native.Success) {
            Array.Resize(ref fields,count);
            Values=fields;
        }
    }
    public static int Signed(uint v,int bits,bool signed) {
        if(!signed || bits<=0 || bits>=32) return unchecked((int)v);
        return unchecked((int)(v<<(32-bits)))>>(32-bits);
    }
    double? Value(IntPtr p,uint length,int page,int usage,bool scaled) {
        byte id=Marshal.ReadByte(p);
        foreach(var c in Values) {
            if(!c.Match(page,usage,id)) continue;
            uint v;
            if(Native.HidP_GetUsageValue(0,c.Page,c.Link,(ushort)usage,out v,descriptor,p,length)!=Native.Success) continue;
            int raw=Signed(v,c.Bits,c.Min<0);
            if(!scaled) return raw;
            if(c.Max>c.Min) return Sample.Unit(((double)raw-c.Min)/((double)c.Max-c.Min));
        }
        return null;
    }
    public void Hid(IntPtr p,uint length) {
        Packets++;
        if(Caps.ReportSize!=length || Values.Length==0) return;
        double? x=Value(p,length,1,48,true),y=Value(p,length,1,49,true);
        if(!x.HasValue || !y.HasValue) return;
        string state="定位";
        uint count=(uint)usages.Length;
        if(Native.HidP_GetUsages(0,13,0,usages,ref count,descriptor,p,length)==Native.Success) {
            bool tip=false,range=false,side=false;
            for(int i=0;i<count;i++) {
                tip |= usages[i]==0x42; range |= usages[i]==0x32; side |= usages[i]==0x44 || usages[i]==0x5a;
            }
            state=(tip?"接触":range?"悬停":"定位")+(side?" · 侧键":"");
        }
        U=x.Value; V=y.Value;
        Data.Update(U,V,Value(p,length,13,48,true),(int?)Value(p,length,13,61,false),(int?)Value(p,length,13,62,false),state);
    }
    public void Mouse(int x,int y,int flags,int buttons,short wheel,Size size) {
        Packets++; Absolute=(flags&1)!=0;
        DX=x; DY=y; LastFlags=buttons; LastWheel=wheel;
        if(Absolute) { U=Sample.Unit(x/65535.0); V=Sample.Unit(y/65535.0); }
        else {
            U=Sample.Unit(U+x/(double)Math.Max(1,size.Width-1));
            V=Sample.Unit(V+y/(double)Math.Max(1,size.Height-1));
        }
        for(int i=0;i<5;i++) {
            if((buttons&(1<<(i*2)))!=0) Buttons|=(ushort)(1<<i);
            if((buttons&(2<<(i*2)))!=0) Buttons&=(ushort)~(1<<i);
        }
        if((buttons&0x400)!=0) Wheel+=wheel;
        Data.Update(U,V,null,null,null,Absolute?"绝对":"相对");
    }
    public void Dispose() {
        if(descriptor!=IntPtr.Zero) Marshal.FreeHGlobal(descriptor);
        descriptor=IntPtr.Zero;
    }
}

internal sealed class Reader : IDisposable {
    public Dictionary<IntPtr,Device> Devices=new Dictionary<IntPtr,Device>();
    public int Errors;
    public string Status="";
    const int Capacity=65536;
    IntPtr buffer=Marshal.AllocHGlobal(Capacity);
    public void Start(IntPtr window) {
        Status="";
        foreach(int pair in new[]{0x0102,0x0d02,0x0d01}) {
            ushort page=(ushort)(pair>>8),usage=(ushort)(pair&255);
            var reg=new Native.Registration { Page=page,Usage=usage,Flags=0x2100,Window=window };
            bool ok=Native.RegisterRawInputDevices(new[]{reg},1,16);
            Status+=page+"/"+usage+" "+(ok?"OK":"错误 "+Marshal.GetLastWin32Error())+"  ";
        }
    }
    public bool Scan() {
        uint count=0;
        if(Native.GetRawInputDeviceList(null,ref count,16)==uint.MaxValue || count>4096) return false;
        var items=new Native.Entry[count+8];
        count=(uint)items.Length;
        uint n=Native.GetRawInputDeviceList(items,ref count,16);
        if(n==uint.MaxValue) return false;
        var next=new Dictionary<IntPtr,Device>();
        for(int i=0;i<n;i++) {
            Device d=Device.Read(items[i]);
            if(d==null) continue;
            Device old;
            if(Devices.TryGetValue(d.Handle,out old) && old.Key==d.Key) {
                d.Dispose(); d=old; Devices.Remove(d.Handle);
            }
            next.Add(d.Handle,d);
        }
        foreach(var d in Devices.Values) d.Dispose();
        Devices=next;
        return true;
    }
    public Device Input(IntPtr handle,Size monitor) {
        uint n=Capacity;
        uint length=Native.GetRawInputData(handle,0x10000003,buffer,ref n,24);
        if(length<32 || length>Capacity) { Errors++; return null; }
        Device d;
        if(!Devices.TryGetValue(Marshal.ReadIntPtr(buffer,8),out d)) return null;
        int kind=Marshal.ReadInt32(buffer);
        if(kind==0 && !d.Pen && length>=48) {
            d.Mouse(Marshal.ReadInt32(buffer,36),Marshal.ReadInt32(buffer,40),Marshal.ReadInt16(buffer,24),
                Marshal.ReadInt16(buffer,28),Marshal.ReadInt16(buffer,30),monitor);
        } else if(kind==2 && d.Pen) {
            int size=Marshal.ReadInt32(buffer,24),count=Marshal.ReadInt32(buffer,28);
            if(size<1 || count<1 || count>(length-32)/size) { Errors++; return null; }
            for(int i=0;i<count;i++) d.Hid(IntPtr.Add(buffer,32+i*size),(uint)size);
        } else return null;
        return d;
    }
    public void Dispose() {
        foreach(var d in Devices.Values) d.Dispose();
        Devices.Clear();
        if(buffer!=IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        buffer=IntPtr.Zero;
    }
}
}

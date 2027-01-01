using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

namespace Xys.Dual {
// A new contact must be released by the same collection. Invalid reports do
// not update the activity clock and a second collection cannot clear a tip.
internal sealed class PenSources {
    sealed class Source {
        public long Count,Last;
        public bool Down;
    }
    readonly Dictionary<Device,Source> sources=new Dictionary<Device,Source>();
    public Device Verified {get;private set;}
    public bool IsDown(Device d) {
        Source s;
        return d!=null && sources.TryGetValue(d,out s) && s.Down;
    }
    public bool Holding(long now,bool strict) {
        if(strict) return IsDown(Verified);
        foreach(var s in sources.Values) if(s.Down && now-s.Last<250) return true;
        return false;
    }
    public void Clear() { sources.Clear(); Verified=null; }
    public bool Update(Device d,bool learn) {
        var sample=d.Data;
        if(!d.Pen || sample.Count==0) return false;
        Source s;
        if(!sources.TryGetValue(d,out s)) { s=new Source(); sources.Add(d,s); }
        if(sample.Count==s.Count) return false;
        s.Count=sample.Count;
        bool hover=sample.State.StartsWith("悬停",StringComparison.Ordinal);
        bool down=sample.State.StartsWith("接触",StringComparison.Ordinal) || (!hover && sample.Force>0);
        if(!down && !sample.Force.HasValue && !hover) return false;
        s.Down=down; s.Last=sample.Stamp;
        if(learn && down) Verified=d;
        return true;
    }
}

internal sealed class Bindings {
    public string Mouse="",Pen="",Display="";
    public int ReturnPercent=100,MarkerPercent=100;
    public bool Strict;
    readonly string path;
    public Bindings(string file) { path=file; }
    public static string ScreenKey(MonitorInfo screen) {
        if(screen==null || String.IsNullOrEmpty(screen.InterfacePath)) return "";
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(screen.InterfacePath)),0,8).Replace("-","");
    }
    public MonitorInfo Tablet(List<MonitorInfo> displays) {
        var candidates=displays.Where(m=>!m.Main && m.Tablet && (Display=="" || ScreenKey(m)==Display)).ToList();
        return candidates.Count==1?candidates[0]:null;
    }
    public static bool CanBind(bool pen,MonitorInfo screen,bool running) {
        return !running && screen!=null && (pen?!screen.Main && screen.Tablet:screen.Main) && ScreenKey(screen)!="";
    }
    static bool Key(string v) {
        return v.Length==16 && v.All(c=>"0123456789ABCDEF".IndexOf(c)>=0);
    }
    public bool Load() {
        try {
            if(!File.Exists(path)) return true;
            if(new FileInfo(path).Length>2048) return false;
            foreach(var line in File.ReadAllLines(path)) {
                string[] pair=line.Split('=');
                if(pair.Length!=2) continue;
                string value=pair[1];
                int i;
                switch(pair[0]) {
                    case "mouse": if(Key(value)) Mouse=value; break;
                    case "pen": if(Key(value)) Pen=value; break;
                    case "display": if(Key(value)) Display=value; break;
                    case "protect": Strict=value=="1"; break;
                    case "return": if(int.TryParse(value,out i) && i>=25 && i<=200) ReturnPercent=i; break;
                    case "marker": if(int.TryParse(value,out i) && i>=25 && i<=200) MarkerPercent=i; break;
                }
            }
            return true;
        } catch(Exception) { return false; }
    }
    public bool Save() {
        try {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllLines(temp,new[]{"mouse="+Mouse,"pen="+Pen,"display="+Display,
                "return="+ReturnPercent,"marker="+MarkerPercent,"protect="+(Strict?"1":"0")});
            if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
            return true;
        } catch(Exception) { return false; }
    }
}
}

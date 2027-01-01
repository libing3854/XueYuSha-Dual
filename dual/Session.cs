using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Xys.Dual {
// Only this version shares a wake event. Other versions are detected separately.
internal sealed class InstanceSignal : IDisposable {
    readonly EventWaitHandle wake;
    public readonly bool First;
    public InstanceSignal(string name) {
        wake=new EventWaitHandle(false,EventResetMode.AutoReset,name,out First);
        if(!First) wake.Set();
    }
    public bool Requested() { return wake.WaitOne(0); }
    public void Dispose() { wake.Dispose(); }
    public static string OtherCopy() {
        using(var current=Process.GetCurrentProcess()) {
            foreach(var p in Process.GetProcessesByName(current.ProcessName)) using(p) {
                try {
                    if(p.Id==current.Id || p.SessionId!=current.SessionId) continue;
                    var info=p.MainModule;
                    return info.FileVersionInfo.FileVersion+Environment.NewLine+info.FileName;
                } catch(InvalidOperationException) {
                    // A second instance can exit immediately after waking us.
                } catch(System.ComponentModel.Win32Exception) {
                    return "另一个同名进程正在运行，无法读取版本";
                }
            }
        }
        return null;
    }
}

// The UI owns the small export ring. File appends are serialized off the hook thread.
internal sealed class SessionLog {
    readonly string prefix="  "+Panel.VersionLabel+" run="+Guid.NewGuid().ToString("N").Substring(0,8)+" ";
    readonly Queue<string> recent=new Queue<string>();
    readonly Queue<string> pending=new Queue<string>();
    readonly string file;
    bool writing;
    public volatile bool Failed;
    public SessionLog(string path) { file=path; }
    public void Add(string line) {
        string entry=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+prefix+line;
        if(recent.Count==128) recent.Dequeue();
        recent.Enqueue(entry);
        lock(pending) {
            if(pending.Count>=128) { Failed=true; return; }
            pending.Enqueue(entry);
            if(writing) return;
            writing=true;
            ThreadPool.QueueUserWorkItem(Write);
        }
    }
    void Write(object ignored) {
        while(true) {
            string entry;
            lock(pending) {
                if(pending.Count==0) { writing=false; Monitor.PulseAll(pending); return; }
                entry=pending.Dequeue();
            }
            try { File.AppendAllText(file,entry+Environment.NewLine,new UTF8Encoding(false)); }
            catch(Exception) { Failed=true; }
        }
    }
    public string Snapshot() { return String.Join(Environment.NewLine,recent.ToArray()); }
    public void FlushOnExit() {
        lock(pending) { if(writing) Monitor.Wait(pending,500); }
    }
}
}

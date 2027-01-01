using System;
using System.Drawing;

namespace Xys.Dual {
// Single-threaded liveness checks, never an authorization to synthesize input.
// Only event kind, stream and monotonic time are retained. No coordinates.
internal sealed class InputHealth {
    const int Capacity=32;
    readonly int[] messages=new int[Capacity];
    readonly long[] stamps=new long[Capacity];
    readonly bool[] nativeOnly=new bool[Capacity];
    int head,count;
    bool buttonsRaw;
    string fault;
    bool timedOut;
    public int IgnoredBursts { get; private set; }
    public bool PendingButtons { get { return count!=0; } }
    static int Limit(bool raw) { return raw?350:450; }
    string Timeout(bool raw,string kind,long age,bool held) {
        timedOut=true;
        fault=(raw?"原始输入未匹配到系统鼠标事件":"系统事件未匹配到罗技原始包")+
            " ("+kind+" "+age+"ms"+(held?"，按住中":"")+")";
        return fault;
    }
    // An unmatched edge is safe to abandon ONLY on a native Windows path.
    // The caller must unhook, wait for release and revalidate before rearming.
    bool OnlyNativeEdges() {
        if(count==0) return true;
        if(buttonsRaw) return false;
        int open=0;
        for(int i=0;i<count;i++) {
            int a=(head+i)%Capacity;
            if(!nativeOnly[a]) return false;
            int m=messages[a];
            if(m==513 || m==516) {
                if(open!=0) return false;
                open=m;
            } else {
                if(open==0 ? i!=0 : m!=open+1) return false;
                open=0;
            }
        }
        return true;
    }
    public bool CanYield { get { return timedOut && OnlyNativeEdges(); } }
    public bool RetireGap() {
        if(!CanYield) return false;
        head=count=0;
        fault=null;
        timedOut=false;
        ClearIdle();
        return true;
    }
    // Coalesced movement is many-to-many. A short one-sided burst followed
    // by silence is not evidence of a disconnected receiver.
    sealed class Stream {
        public bool Active,Raw,Held;
        public long First,Last;
        public void Record(bool raw,long now,bool held) {
            if(Active && raw!=Raw) { Active=false; return; }
            if(!Active) { Active=true; Raw=raw; First=now; Held=false; }
            Held|=held;
            Last=now;
        }
    }
    readonly Stream movement=new Stream(),wheel=new Stream();
    public void Record(bool raw,int message,long now,bool held=false,bool passed=false) {
        if(fault!=null) return;
        if(message==512 || message==522) {
            var stream=message==512?movement:wheel;
            if(stream.Active && now-stream.First>=Limit(stream.Raw)) {
                if(stream.Held || message==522 || stream.Last-stream.First>=100) {
                    Timeout(stream.Raw,message==522?"滚轮":"移动",now-stream.First,held); return;
                }
                stream.Active=false;
                IgnoredBursts++;
            }
            stream.Record(raw,now,held);
            return;
        }
        if(message!=513 && message!=514 && message!=516 && message!=517) return;
        if(count>0 && buttonsRaw!=raw) {
            if(messages[head]!=message || now-stamps[head]>=Limit(buttonsRaw)) {
                fault="鼠标按键顺序或时序未匹配"; return;
            }
            head=(head+1)%Capacity; count--;
            return;
        }
        if(count==Capacity) { fault="未配对鼠标按键过多"; return; }
        buttonsRaw=raw;
        int tail=(head+count)%Capacity;
        messages[tail]=message; stamps[tail]=now; nativeOnly[tail]=passed; count++;
    }
    public void Raw(Device d,bool held=false) {
        long t=d.Data.Stamp;
        if(d.DX!=0 || d.DY!=0) Record(true,512,t,held || (d.Buttons&3)!=0);
        int f=d.LastFlags;
        if((f&1)!=0) Record(true,513,t);
        if((f&2)!=0) Record(true,514,t);
        if((f&4)!=0) Record(true,516,t);
        if((f&8)!=0) Record(true,517,t);
        if((f&1024)!=0) Record(true,522,t);
    }
    public string Check(long now,bool held) {
        if(fault!=null) return fault;
        if(count!=0 && now-stamps[head]>=Limit(buttonsRaw)) return Timeout(buttonsRaw,"按键",now-stamps[head],held);
        if(wheel.Active && now-wheel.First>=Limit(wheel.Raw)) return Timeout(wheel.Raw,"滚轮",now-wheel.First,held);
        if(movement.Active && now-movement.First>=Limit(movement.Raw)) {
            if(movement.Held || movement.Last-movement.First>=100) return Timeout(movement.Raw,"移动",now-movement.First,held);
            IgnoredBursts++;
            movement.Active=false;
        }
        return null;
    }
    public void ClearIdle() {
        movement.Active=wheel.Active=false;
    }
}

internal enum ReviewResult { Wait,Resume,Stop }
internal sealed class GapLimit {
    long windowEnd;
    int attempts;
    public int Attempts { get { return attempts; } }
    public bool Allow(long now) {
        if(now>=windowEnd) { windowEnd=now+30000; attempts=0; }
        if(attempts>=3) return false;
        attempts++;
        return true;
    }
}
internal sealed class LayoutReview {
    readonly string baseline;
    long due,deadline;
    long acceptAfter,firstMove=-1;
    int interval;
    Point firstCursor;
    public bool InputReview { get; private set; }
    public bool WaitingMouse { get; private set; }
    int matches;
    public bool Active { get; private set; }
    public bool WaitingDesktop { get; private set; }
    public bool Known { get { return !String.IsNullOrEmpty(baseline); } }
    public LayoutReview(string initial) { baseline=initial; }
    public void Begin(long now,bool desktop=false,bool mouse=false,int attempt=1) {
        if(!Active) {
            InputReview=mouse;
            interval=attempt<=1?12:attempt==2?100:250;
            WaitingDesktop=desktop || mouse;
            deadline=now+(WaitingDesktop?30000:2000);
        }
        WaitingMouse=InputReview;
        acceptAfter=now+100;
        firstMove=-1; firstCursor=Point.Empty;
        Active=true;
        matches=0;
        due=now+180;
    }
    // Compare one temporary point while unhooked. Never log, replay, or use
    // this evidence as a destination. Ignore pre-pause queued packets.
    public bool Movement(Device selected,Device d,long now,int age,Point cursor,bool held) {
        if(Active && InputReview && d!=null && d==selected && (held || d.Buttons!=0 || d.LastFlags!=0)) {
            Begin(now); return false;
        }
        if(!Active || !WaitingMouse || Expired(now) || d==null || d!=selected || d.Absolute || d.Pen ||
           age<0 || age>100 || now-age<acceptAfter) return false;
        if(d.DX==0 && d.DY==0) return false;
        long sent=now-age;
        if(firstMove<0 || sent-firstMove>750) { firstMove=sent; firstCursor=cursor; return false; }
        if(sent-firstMove<interval || cursor==firstCursor) return false;
        firstCursor=Point.Empty;
        WaitingMouse=false;
        due=now+50;
        return true;
    }
    public bool Due(long now) { return Active && !WaitingMouse && now>=due; }
    public bool Expired(long now) { return Active && now>=deadline; }
    public void Cancel() { Active=WaitingDesktop=InputReview=WaitingMouse=false; firstCursor=Point.Empty; firstMove=-1; }
    public bool RetryUnavailable(long now) {
        if(!Active || !WaitingDesktop || Expired(now)) return false;
        if(InputReview) Begin(now);
        matches=0;
        due=now+250;
        return true;
    }
    public ReviewResult Sample(string current,long now) {
        if(!Active || Expired(now) || !Known || current!=baseline) { Cancel(); return ReviewResult.Stop; }
        if(!Due(now)) return ReviewResult.Wait;
        if(++matches<2) { due=now+150; return ReviewResult.Wait; }
        Cancel();
        return ReviewResult.Resume;
    }
}
}

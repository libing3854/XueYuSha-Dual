using System;
using System.Drawing;

namespace Xys.Dual {
// Keep logical device position separate from ownership of the system pointer.
internal sealed class NativeSwitch {
    readonly Rectangle main,tablet;
    int nativeButtons,blockedButtons,penButtons,blockedPen;
    long pressureUntil,mouseUntil,moveAt,wheelAt;
    readonly IntPtr source;
    bool waitingMove,waitingWheel;
    int pendingButton,corrections;
    long pendingAt,menuUntil,correctionStart;
    bool nativeMenu;
    long penDownAt,physicalDownAt,lastFailureAt,cooldownUntil;
    int unconfirmed,unanswered;
    public int Recovered { get; private set; }
    public int Cooldowns;
    public bool CooldownNotice;
    public bool CoolingDown(long now) { return now<cooldownUntil; }
    public bool NeedsButtonCheck(long now) {
        return (penButtons!=0 && now>=pressureUntil && now-penDownAt>=600) ||
               ((blockedButtons|nativeButtons)!=0 && now-physicalDownAt>=250);
    }
    // Called outside the hook. A missing release must not turn one stroke into
    // a permanent lock. A held physical button or ongoing pressure is authoritative.
    public void Reconcile(long now,int systemHeld,int mouseHeld) {
        if(now>=pressureUntil && now-penDownAt>=600) {
            if((penButtons&~systemHeld)!=0) Recovered++;
            penButtons&=systemHeld;
        }
        if(now-physicalDownAt<250) return;
        int held=(systemHeld|mouseHeld)&3;
        if(((blockedButtons|nativeButtons)&~held)!=0) Recovered++;
        nativeButtons&=held;
        blockedButtons&=held;
        unconfirmed&=blockedButtons;
        pendingButton&=blockedButtons;
        TransferredButton&=nativeButtons;
    }
    public int Transfers,Repairs,MenuYields;
    public int TransferredButton { get; private set; }
    public bool Conflict { get; private set; }
    public bool Tracking { get { return nativeButtons!=0 || menuUntil!=0 || nativeMenu; } }
    public bool Protected(long now) { return nativeButtons!=0 || nativeMenu || now<menuUntil; }
    public Point Anchor { get; private set; }
    public bool Parked { get; private set; }
    public bool MouseHeld { get { return (nativeButtons|blockedButtons|TransferredButton)!=0; } }
    public bool Busy(long now) {
        return MouseHeld || pendingButton!=0 || blockedPen!=0 || Drawing(now);
    }
    // A native drag belongs to Windows. We may stop observing it, but must
    // never synthesize its release or rearm until both sources report up.
    public bool CanYieldNative(long now) {
        return !Conflict && !Drawing(now) && blockedPen==0 && blockedButtons==0 &&
            pendingButton==0 && TransferredButton==0 && unconfirmed==0;
    }
    public void ExpireMotion(long now) {
        if(now-moveAt>100) waitingMove=false;
        if(now-wheelAt>100) waitingWheel=false;
    }
    public void PauseIdle(bool yieldNative=false) {
        if(yieldNative) nativeButtons=0;
        waitingMove=waitingWheel=nativeMenu=false;
        menuUntil=mouseUntil=0;
        corrections=0;
        Parked=true;
    }
    public int Presses,Blocked,Returns;
    public int ReturnPercent=100,MarkerPercent=100;
    long carryX,carryY;
    void Advance(int dx,int dy,bool preview) {
        int percent=preview?MarkerPercent:ReturnPercent;
        long x=(long)dx*percent+(preview?carryX:0),y=(long)dy*percent+(preview?carryY:0);
        carryX=preview?x%100:0; carryY=preview?y%100:0;
        Anchor=new Point((int)Math.Max(main.Left,Math.Min(main.Right-1,Anchor.X+x/100)),
                         (int)Math.Max(main.Top,Math.Min(main.Bottom-1,Anchor.Y+y/100)));
    }
    // Passive mode never withholds a system event. The cursor has already
    // moved when this raw packet arrives, so never add deltas on the main screen.
    public bool RememberMove(Device d,Point cursor,long now,int held,bool penUp,Func<Point,bool> position) {
        if(d.Handle!=source || d.Pen || d.Absolute || d.Buttons!=0 || held!=0 || d.LastFlags!=0 ||
           (d.DX==0 && d.DY==0) || !penUp || Drawing(now)) return false;
        if(main.Contains(cursor)) { Anchor=cursor; Parked=false; return false; }
        if(!tablet.Contains(cursor)) return false;
        Parked=true;
        Point old=Anchor;
        Advance(d.DX,d.DY,false);
        if(!position(Anchor)) { Anchor=old; return false; }
        Returns++; Parked=false;
        return true;
    }
    public NativeSwitch(Rectangle primary,Rectangle display,Point cursor,IntPtr device) {
        main=primary; tablet=display; source=device;
        Parked=!main.Contains(cursor);
        Anchor=Parked ? Sample.Map(main,0.5,0.5) : cursor;
    }
    public void Contact(bool down,long now,bool requireRelease=false) {
        pressureUntil=down?(requireRelease?long.MaxValue:now+250):0;
        if(down) pendingButton=0;
    }
    public bool Drawing(long now) { return penButtons!=0 || now<pressureUntil; }
    public void Observe(Point cursor) {
        // Some drivers reposition the cursor without a low-level move event.
        if(!main.Contains(cursor)) Parked=true;
    }
    public void Sync(Point cursor,uint guiFlags,long now,Func<Point,bool> position) {
        // GUI_INMENUMODE | GUI_SYSTEMMENUMODE | GUI_POPUPMENUMODE.
        bool menu=(guiFlags&0x1c)!=0;
        if(!menu && (nativeMenu || now>=menuUntil)) menuUntil=0;
        nativeMenu=menu && (nativeMenu || menuUntil!=0 || nativeButtons!=0 || now<mouseUntil);
        if(main.Contains(cursor)) {
            if(Parked && !Drawing(now) && blockedButtons==0 && !waitingMove) {
                Anchor=cursor;
                Parked=false;
            }
            return;
        }
        if(!Parked && Protected(now) && tablet.Contains(cursor) && !Drawing(now)) {
            if(now-correctionStart>=250) { corrections=0; correctionStart=now; }
            if(++corrections>4) {
                // A held drag still needs the fail-open safety path. Once the
                // mouse is up, leave the cursor to the pen and keep the anchor.
                if(nativeButtons!=0) { Conflict=true; return; }
                MenuYields++;
                nativeMenu=false;
                menuUntil=mouseUntil=0;
                Parked=true;
                return;
            }
            if(position(Anchor)) { Repairs++; return; }
        }
        Observe(cursor);
    }
    bool Pen(Stroke e,long now) {
        int b=e.Button;
        if(b!=0 && !e.Down) {
            if((blockedPen&b)!=0) { blockedPen&=~b; return true; }
            penButtons&=~b;
            return false;
        }
        if(!tablet.Contains(e.At)) return false;
        if(nativeButtons!=0 || blockedPen!=0) {
            if(e.Down) blockedPen|=b;
            return e.Down || e.Message==512;
        }
        if(e.Message==512 && (now<mouseUntil || Protected(now)) && !Drawing(now)) return true;
        if(e.Down) { penButtons|=b; penDownAt=now; }
        if(e.Down || e.Message==512) {
            Parked=true;
            // Do not replay an earlier move over a newer pen press.
            if(e.Down) { waitingMove=false; pendingButton=0; menuUntil=0; nativeMenu=false; }
        }
        return false;
    }
    // true = withhold, false = leave the original event in the Windows input stream.
    public bool Filter(Stroke e,int flags,uint tag,long now,InputHealth health=null) {
        if((flags&1)!=0 && tag==WindowInteraction.OwnTag) return false;
        if((tag&0xffffff80u)==0xff515780u) return false;
        if((tag&0xffffff80u)==0xff515700u || (flags&1)!=0) return Pen(e,now);
        int b=e.Button;
        if(b==0 && e.Message!=512 && e.Message!=522) return false;
        if(health!=null) {
            bool native=b!=0 && main.Contains(e.At) && !Drawing(now) && blockedButtons==0 &&
                TransferredButton==0 && (e.Down?nativeButtons==0:nativeButtons==b);
            health.Record(false,e.Message,now,MouseHeld,native);
        }
        if(b!=0 && !e.Down) {
            if((blockedButtons&b)!=0) {
                if((unconfirmed&b)!=0 && !CoolingDown(now)) {
                    unanswered=now-lastFailureAt<=4000?unanswered+1:1;
                    lastFailureAt=now;
                    if(unanswered>=3) {
                        unanswered=unconfirmed=pendingButton=0;
                        cooldownUntil=now+2000;
                        Cooldowns++; CooldownNotice=true;
                    }
                }
                unconfirmed&=~b;
                blockedButtons&=~b; pendingButton=0; return true;
            }
            if((nativeButtons&b)!=0) {
                menuUntil=b==2?now+2500:now+300;
                if(main.Contains(e.At)) Anchor=e.At;
            }
            nativeButtons&=~b;
            if(TransferredButton==b) TransferredButton=0;
            mouseUntil=now+180;
            return false;
        }
        if(e.Down) physicalDownAt=now;
        if(!main.Contains(e.At)) Parked=true;
        else if(e.Down && !Drawing(now) && blockedButtons==0) {
            // Windows is already on the mouse screen. Never redirect this click
            // to an old pink marker just because the stored position differs.
            Parked=false;
            waitingMove=false;
        }
        if(Parked || (Drawing(now) && nativeButtons==0) || blockedButtons!=0) {
            if(e.Down) {
                // Decide eligibility at down, even if the raw packet or up
                // arrives after the pause. Keep pairing all withheld ups.
                bool eligible=!CoolingDown(now);
                if(eligible && now>=pressureUntil && (penButtons==0 || now-penDownAt>=600))
                    unconfirmed|=b;
                else unconfirmed&=~b;
                pendingButton=eligible && Parked && !Drawing(now) && nativeButtons==0 && blockedButtons==0 && blockedPen==0?b:0;
                pendingAt=now;
                blockedButtons|=b; Blocked++;
            }
            if(e.Message==512) { waitingMove=true; moveAt=now; }
            if(e.Message==522) { waitingWheel=true; wheelAt=now; }
            return true;
        }
        if(e.Message==512) waitingMove=false;
        if(e.Message==522) waitingWheel=false;
        if(e.Down) { nativeButtons|=b; menuUntil=0; Presses++; unanswered=0; }
        Anchor=e.At;
        mouseUntil=now+180;
        return false;
    }
    // A parked down is valid only for this mouse, this visible position, and
    // only until the corresponding physical up. Never queue across a stroke.
    public bool Pending(int b,long now) {
        return b!=0 && pendingButton==b && blockedButtons==b && nativeButtons==0 &&
            !Drawing(now) && !CoolingDown(now) && now>=pendingAt && now-pendingAt<=60;
    }
    public bool CanTransferFrom(Point cursor) {
        return Parked && (tablet.Contains(cursor) || cursor==Anchor);
    }
    public bool MovementMatches(Point requested,Point actual) {
        return main.Contains(requested) && main.Contains(actual) &&
            Math.Abs((long)actual.X-requested.X)<=2 && Math.Abs((long)actual.Y-requested.Y)<=2;
    }
    public void TryPress(Device mouse,long now,Point? visible,Func<Point,int,bool> transfer,Action<int> release) {
        int b=pendingButton;
        if(b==0 || mouse.Handle!=source || mouse.Absolute || mouse.Pen) return;
        int down=b==1?1:4;
        if((mouse.LastFlags&down)==0) return;
        if(Pending(b,now) && visible==Anchor && (mouse.Buttons&3)==b && (mouse.LastFlags&15)==down &&
           transfer(Anchor,b)) {
            // SendInput may pump another hook callback before returning.
            // An up already withheld in that interval must not leave a held down.
            if((blockedButtons&b)==0) release(b);
            else {
                blockedButtons&=~b; nativeButtons|=b; Parked=false;
                unconfirmed&=~b; unanswered=0;
                TransferredButton=b;
                mouseUntil=now+180; menuUntil=0; Transfers++; Blocked--;
            }
        }
        pendingButton=0;
    }
    public void Finish(Action<int> release) {
        int b=TransferredButton;
        TransferredButton=0;
        if(b!=0) { nativeButtons&=~b; release(b); }
    }
    // Raw Input supplies device identity. Never use pen packets to move Anchor.
    public void Raw(Device mouse,long now,Func<Point,bool> position,Action<Stroke> wheel) {
        if(mouse.Handle!=source || mouse.Absolute || mouse.Pen) return;
        if((waitingMove || (Parked && Drawing(now))) && (mouse.DX!=0 || mouse.DY!=0)) {
            bool authorized=waitingMove && now-moveAt<=100;
            waitingMove=false;
            if(authorized || (Parked && Drawing(now))) {
                Advance(mouse.DX,mouse.DY,Drawing(now));
                if(authorized && !Drawing(now) && blockedButtons==0 && position(Anchor)) {
                    Parked=false; mouseUntil=now+180; Returns++;
                }
            }
        }
        if(waitingWheel && (mouse.LastFlags&1024)!=0) {
            waitingWheel=false;
            if(now-wheelAt<=100) wheel(new Stroke { At=Anchor,Message=522,Wheel=mouse.LastWheel });
        }
    }
}
}

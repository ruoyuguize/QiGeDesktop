namespace QiGe;

// Some applications regain the foreground after Show Desktop but lose their
// focused child. Remember HWND identities only. Never read text or send keys.
internal sealed class DesktopInputFocus {
    [StructLayout(LayoutKind.Sequential)] struct Gui {
        public int Size,Flags;
        public nint Active,Focus,Capture,Menu,Move,Caret;
        public Native.RectI CaretBounds;
    }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref Gui info);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(nint h);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(nint h);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a,uint b,bool attach);
    [DllImport("user32.dll")] static extern nint GetFocus();
    [DllImport("user32.dll")] static extern nint SetFocus(nint h);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool PeekMessage(out MSG message,nint h,uint min,uint max,uint remove);
    readonly record struct Target(nint Window,nint Edit,uint Thread,uint Process,nint Layout);
    Target last;
    bool showing;
    long sampled;
    int generation;
    Thread? recovery;
    readonly DispatcherTimer settle;
    internal DesktopInputFocus(){settle=Timer(170,Restore);}

    static bool Idle(uint thread,nint window,out Gui g){
        g=new Gui{Size=Marshal.SizeOf<Gui>()};
        return GetGUIThreadInfo(thread,ref g)&&g.Active==window&&g.Capture==0&&g.Menu==0&&
            g.Move==0&&(g.Flags&0x1e)==0;
    }
    static bool Pressed()=>GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0||GetAsyncKeyState(4)<0||
        GetAsyncKeyState(16)<0||GetAsyncKeyState(17)<0||GetAsyncKeyState(18)<0||
        GetAsyncKeyState(0x5b)<0||GetAsyncKeyState(0x5c)<0||GetAsyncKeyState(0x44)<0;
    internal static bool Chinese(nint layout)=>((long)layout&0x3ff)==4;
    internal static bool Lost(nint previous,nint foreground,nint focus,bool enabled,bool busy)=>
        enabled&&!busy&&previous!=0&&previous==foreground&&focus==0;
    internal void Reset(){
        Interlocked.Increment(ref generation);
        settle.Stop();last=default;showing=false;
    }
    // Reuse the existing poll and the desktop thread's notifications. No
    // system-wide foreground, keyboard or mouse subscription.
    internal void Observe(nint host,bool enabled,bool shellEvent){
        if(!enabled||host==0){Reset();return;}
        nint h=GetForegroundWindow();
        if(h==0)return;
        long now=Platform.GetTickCount64();
        if(h==host){
            if(shellEvent&&!showing&&last.Window!=0&&now-sampled<1700&&
               (host!=Native.GetShellWindow()||Native.GetWindow(host,2)!=0)){
                showing=true;
                settle.Stop();
            }
            return;
        }
        if(showing){
            if(h==last.Window&&now-sampled<120000){
                if(!settle.IsEnabled)settle.Start();
                return;
            }
            Reset();
        }
        uint tid=Native.GetWindowThreadProcessId(h,out var pid);
        if(tid==0||pid==0||pid==Platform.GetCurrentProcessId()||
           !Idle(tid,h,out var g)||g.Focus==0||Native.GetAncestor(g.Focus,2)!=h||
           Native.GetWindowThreadProcessId(g.Focus,out _)!=tid){last=default;return;}
        var layout=GetKeyboardLayout(tid);
        last=Chinese(layout)?new(h,g.Focus,tid,pid,layout):default;
        sampled=now;
    }
    static bool SameTarget(Target t)=>
        Native.GetWindowThreadProcessId(t.Window,out var owner)==t.Thread&&owner==t.Process&&
        Native.GetWindowThreadProcessId(t.Edit,out var editOwner)==t.Thread&&editOwner==t.Process&&
        Native.GetAncestor(t.Edit,2)==t.Window&&GetKeyboardLayout(t.Thread)==t.Layout&&
        Native.IsWindowVisible(t.Edit)&&IsWindowEnabled(t.Edit)&&!Native.IsIconic(t.Window)&&
        !IsHungAppWindow(t.Window);
    void Restore(){
        var target=last;
        Reset();
        if(target.Edit==0||recovery?.IsAlive==true||!Idle(target.Thread,target.Window,out var info)||
           !Lost(target.Window,GetForegroundWindow(),info.Focus,SameTarget(target),Pressed()))return;
        int version=generation;
        // The worker has no windows. Keep the association local to a single
        // synchronous focus operation and never activate a background window.
        recovery=new Thread(()=>{
            PeekMessage(out _,0,0,0,0);
            var self=GetCurrentThreadId();
            if(Volatile.Read(ref generation)!=version||!SameTarget(target)||
               !Idle(target.Thread,target.Window,out var active)||
               !Lost(target.Window,GetForegroundWindow(),active.Focus,true,Pressed())||
               !AttachThreadInput(self,target.Thread,true))return;
            try{
                if(Volatile.Read(ref generation)==version&&GetForegroundWindow()==target.Window&&
                   GetFocus()==0&&SameTarget(target)&&!Pressed())SetFocus(target.Edit);
            }finally{AttachThreadInput(self,target.Thread,false);}
        }){Name="栖格输入焦点恢复",IsBackground=true};
        recovery.Start();
    }
}

namespace QiGe;

internal sealed partial class TaskbarLift {
    // One STA for all screens. Synchronous repositioning avoids waiting for
    // Explorer's posted-message queue. It must never block the tile UI.
    internal sealed class Observer:IDisposable {
        readonly TaskCompletionSource<Dispatcher> ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool started;
        internal void Post(Action work){
            if(!started){
                var worker=new Thread(()=>{
                    ready.TrySetResult(Dispatcher.CurrentDispatcher);
                    Dispatcher.Run();
                }){IsBackground=true,Name="QiGe.TaskbarPosition"};
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
                started=true;
            }
            var dispatcher=ready.Task.GetAwaiter().GetResult();
            dispatcher.BeginInvoke(DispatcherPriority.Normal,work);
        }
        public void Dispose(){
            if(!started)return;
            var dispatcher=ready.Task.GetAwaiter().GetResult();
            dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        }
    }

    const uint LocationChanged=0x800B,SkipOwnProcess=2;
    delegate void WinEvent(nint hook,uint kind,nint window,int objectId,int childId,uint thread,uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first,uint last,nint module,
        WinEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(nint hwnd);

    // Window ownership and geometry are the invariant. Explorer also resets
    // after the desktop has already taken focus when a tray menu closes.
    internal static bool AtOriginalDock(Native.RectI live,Native.RectI dock,int lift,bool cancelled)=>
        !cancelled&&lift>0&&dock.W>dock.H&&dock.H>0&&live.Equals(dock);

    // All managed state used on the worker is an immutable snapshot, except
    // for the cancellation flag. Do not call back into the UI or persistence.
    sealed class Watcher {
        readonly nint tray,bridge;
        readonly uint owner;
        readonly WinEvent callback;
        readonly Native.RectI dock;
        readonly int lift;
        nint subscription;
        bool correcting;
        internal volatile bool Cancelled;
        internal Watcher(TaskbarLift source){
            tray=source.tray;bridge=source.mine;owner=source.shell;
            dock=source.origin;lift=source.requested;callback=PositionChanged;
        }
        internal bool Matches(TaskbarLift source)=>!Cancelled&&source.mine==bridge&&source.shell==owner&&
            source.requested==lift&&source.origin.Equals(dock);
        internal void Start(){
            if(Cancelled)return;
            uint thread=Native.GetWindowThreadProcessId(tray,out var pid);
            if(thread==0||pid==0||pid!=owner)return;
            // Out of context, filtered to the tray's Explorer thread. No mouse
            // interception and no code running in the shell process.
            subscription=SetWinEventHook(LocationChanged,LocationChanged,0,callback,pid,thread,SkipOwnProcess);
        }
        internal void Stop(){
            if(subscription!=0)UnhookWinEvent(subscription);
            subscription=0;
        }
        void PositionChanged(nint hook,uint kind,nint window,int objectId,int childId,uint thread,uint time){
            if(window!=tray||objectId!=0||childId!=0||kind!=LocationChanged||hook!=subscription||
                correcting||Cancelled)return;
            correcting=true;
            try{
                // The UI checks the screen, guard, auto-hide and app coverage
                // before arming this observer. Check both sides of a focus
                // change without intercepting mouse input or activating a window.
                if(!Native.GetWindowRect(tray,out var live)||!AtOriginalDock(live,dock,lift,Cancelled)||
                    IsHungAppWindow(tray)||!Native.IsWindowVisible(tray)||
                    Native.GetWindowThreadProcessId(tray,out var pid)!=thread||pid!=owner||
                    Native.FindWindowEx(tray,0,Bridge,null)!=bridge||
                    !Native.GetWindowRect(bridge,out var inner)||!inner.Equals(dock)||Cancelled)return;
                // NOSIZE | NOZORDER | NOACTIVATE | NOOWNERZORDER | NOSENDCHANGING.
                // The resulting location notice fails the original-dock check.
                Native.SetWindowPos(tray,0,dock.L,dock.T-lift,0,0,0x615);
            }catch(Exception e){Store.Log(e);}
            finally{correcting=false;}
        }
    }

    readonly Observer observer;
    Watcher? watcher;
    void Watch(bool enabled){
        if(!enabled){StopWatching();return;}
        if(watcher?.Matches(this)==true)return;
        StopWatching();
        watcher=new Watcher(this);
        observer.Post(watcher.Start);
    }
    void StopWatching(){
        if(watcher==null)return;
        watcher.Cancelled=true;
        observer.Post(watcher.Stop);
        watcher=null;
    }
}

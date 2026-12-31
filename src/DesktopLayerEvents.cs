namespace QiGe;

internal sealed partial class Manager {
    const uint Foreground=3,Reorder=0x8004,SkipOwnProcess=2;
    delegate void DesktopEvent(nint hook,uint kind,nint window,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first,uint last,nint module,
        DesktopEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern nint GetDesktopWindow();

    DesktopEvent? desktopEvent;
    readonly DesktopInputFocus inputFocus=new();
    internal void ResetInputFocus()=>inputFocus.Reset();
    void ObserveInputFocus(bool shellEvent=false)=>inputFocus.Observe(host,
        Config.RestoreChineseFocus&&!Paused&&!Hidden&&!quitting&&!Preview&&!DesktopBusy,shellEvent);
    nint foregroundHook,reorderHook;
    DispatcherOperation? layerRequest;

    // Win+D raises the desktop host without necessarily minimizing the tiles.
    // Only observe the owning Explorer thread, out of process. No input hook.
    void WatchDesktop(nint next){
        if(host==next)return;
        inputFocus.Reset();
        if(foregroundHook!=0)UnhookWinEvent(foregroundHook);
        if(reorderHook!=0)UnhookWinEvent(reorderHook);
        foregroundHook=reorderHook=0;
        layerRequest?.Abort();layerRequest=null;
        host=next;
        if(host==0||quitting||Preview)return;
        uint thread=Native.GetWindowThreadProcessId(host,out var pid);
        if(thread==0||pid==0)return; // Never broaden the subscription on a shell restart.
        desktopEvent??=OnDesktopEvent;
        foregroundHook=SetWinEventHook(Foreground,Foreground,0,desktopEvent,pid,thread,SkipOwnProcess);
        reorderHook=SetWinEventHook(Reorder,Reorder,0,desktopEvent,pid,thread,SkipOwnProcess);
        // Poll still handles missed events, unavailable hooks and host replacement.
    }

    internal static bool DesktopChanged(uint kind,nint window,int obj,int child,nint shell,nint root)=>
        shell!=0&&child==0&&(
            kind==Foreground&&window==shell&&obj==0||
            kind==Reorder&&window==root&&obj==-4); // OBJID_CLIENT of the top-level window list

    void OnDesktopEvent(nint hook,uint kind,nint window,int obj,int child,uint thread,uint time){
        if(quitting||Hidden||Paused||hook==0||
           (hook!=foregroundHook&&hook!=reorderHook)||
           !DesktopChanged(kind,window,obj,child,host,GetDesktopWindow()))return;
#if QIGE_VIRTUAL
        if(kind==Foreground&&!DesktopBusy)virtualIcons.ShowDesktop();
#endif
        if(layerRequest!=null)return;
        // The callback runs on the subscribing UI thread. Coalesce notifications
        // and leave the WinEvent callback before changing any window positions.
        var dispatcher=Dispatcher.CurrentDispatcher;
        if(dispatcher.HasShutdownStarted)return;
        layerRequest=dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(()=>{
            layerRequest=null;
            ObserveInputFocus(true);
            if(!quitting&&!Paused&&!Hidden&&!DesktopBusy&&host==Native.DesktopHost())Layer();
        }));
    }
}

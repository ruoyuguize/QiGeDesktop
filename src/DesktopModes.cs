namespace QiGe;

internal sealed partial class Manager {
    readonly List<RegisteredWaitHandle> commands=new();
    bool hiddenBeforeClean,quitRequested;
    internal bool Clean{get;private set;}
    // Use the existing single-instance lifetime. The desktop verbs work
    // after a full exit without keeping a launcher or tray process around.
    internal void Listen(EventWaitHandle signal,Action action){
        var dispatcher=Application.Current.Dispatcher;
        commands.Add(ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>{
            if(dispatcher.HasShutdownStarted)return;
            dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{
                if(!quitting&&!dispatcher.HasShutdownStarted)action();
            }));
        },null,Timeout.Infinite,false));
    }
    internal void ToggleOrganizing(){
        if(quitting||Deleting)return;
        if(Paused)Pause();else Quit();
    }
    internal void ToggleClean(){
#if QIGE_VIRTUAL
        if(quitting)return;
        if(Clean){LeaveClean();return;}
        if(DesktopBusy){Warn("请先完成拖放或编辑，再切换纯净壁纸模式。");return;}
        if(Conflict||Native.Tencent){Warn("请先退出其他桌面整理工具。");return;}
        SaveLayout();
        if(dirty){Warn("布局还没有保存，请检查配置目录。");return;}
        hiddenBeforeClean=Hidden;
        Hidden=Clean=true;
        foreach(var w in Windows)w.Hide();
        if(!Preview)UpdateVirtualView();
        Settings?.Reload();
#endif
    }
    void LeaveClean(){
        if(!Clean)return;
        Clean=false;Hidden=hiddenBeforeClean;
        if(!Preview)UpdateVirtualView();
        if(!Paused&&!Hidden)Layer();
        Settings?.Reload();
    }
    internal void UpdateVirtualView(){
#if QIGE_VIRTUAL
        if(Hidden||Paused||quitting)ResetInputFocus();
        virtualIcons.Update(Config,!quitting&&(Clean||!Paused&&!Hidden),Clean&&!quitting);
#endif
    }
    void RefreshDesktopContents(){
        if(Preview||quitting||Paused)return;
        folderChanges.UnionWith(Config.Tiles);
        QueueSync();
    }
    internal void ResyncDesktop(){
        if(quitting||Preview||DesktopBusy)return;
#if QIGE_VIRTUAL
        virtualIcons.Retry();
        UpdateVirtualView();
#endif
        if(!Paused){
            Watch();
            foreach(var watcher in watchers.Values)watcher.RetryNow();
            RefreshDesktopContents();
            SyncWorkAreas();Layer();
        }
        Settings?.Reload();
    }
}

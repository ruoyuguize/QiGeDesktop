namespace QiGe;

// One timer per manager, not one dispatcher operation per file. Bound the
// delay under sustained writes without interrupting a menu or inline editor.
internal struct FolderDelay {
    internal const int Quiet=550,Max=1500;
    long due,limit;
    internal void Notice(long now,bool structural){
        if(limit==0)limit=now+Max;
        if(structural||due==0)due=Math.Min(limit,now+Quiet);
    }
    internal int Wait(long now,bool busy)=>busy?200:due>now?(int)(due-now):0;
    internal void Reset()=>this=default;
}

// A file copy can generate hundreds of LastWrite/Size notifications. Coalesce
// those only. Structural changes (especially rename chains) keep their order.
internal sealed class FolderEvents {
    internal const int Limit=2048,Chunk=96;
    readonly Queue<FileSystemEventArgs> queue=new();
    readonly HashSet<string> writes=new(StringComparer.OrdinalIgnoreCase);
    bool posted,rescan,disconnected,stopped;
    internal bool Enqueue(FileSystemEventArgs? e){
        lock(queue){
            if(stopped||disconnected)return false;
            if(e==null)disconnected=rescan=true;
            else if(queue.Count>=Limit&&(!(e is RenamedEventArgs)||queue.Count>=Limit+Chunk))rescan=true;
            else{
                if(e.ChangeType==WatcherChangeTypes.Changed&&!writes.Add(e.FullPath))return false;
                queue.Enqueue(e);
            }
            if(posted)return false;
            return posted=true;
        }
    }
    internal readonly record struct Batch(FileSystemEventArgs[] Events,bool More,bool Rescan,bool Disconnected);
    internal Batch Take(){
        lock(queue){
            var events=new FileSystemEventArgs[Math.Min(queue.Count,Chunk)];
            for(int i=0;i<events.Length;i++){
                var e=events[i]=queue.Dequeue();
                if(e.ChangeType==WatcherChangeTypes.Changed)writes.Remove(e.FullPath);
            }
            if(queue.Count!=0)return new(events,true,false,false);
            var last=new Batch(events,false,rescan,disconnected);
            posted=rescan=false;
            return last;
        }
    }
    internal void Stop(){
        lock(queue){stopped=true;queue.Clear();writes.Clear();posted=rescan=disconnected=false;}
    }
}

internal sealed class FolderWatch:IDisposable {
    readonly Dispatcher dispatcher;
    readonly Action<FileSystemEventArgs> notify;
    readonly Action rescan;
    readonly string path;
    FileSystemWatcher? active;
    FolderEvents? queue;
    bool disposed;
    RetryDelay retry;
    internal bool Unavailable=>retry.Pending;
    internal bool Connected=>active!=null;
    internal FolderWatch(string folder,Dispatcher ui,Action<FileSystemEventArgs> notify,Action rescan){
        path=folder;dispatcher=ui;this.notify=notify;this.rescan=rescan;
    }

    // A disconnected share must not delay showing the tiles, processing a
    // tray event, or renewing the Explorer desktop session. One attempt/path.
    internal async void Connect(long now){
        if(disposed||queue!=null||!retry.Ready(now))return;
        var session=queue=new FolderEvents();
        FileSystemWatcher? watcher=null;
        try{
            watcher=await Task.Run(()=>Open(session));
            if(disposed||session!=queue){watcher.Dispose();return;}
            active=watcher;
        }catch(Exception e)when(e is IOException or ArgumentException or UnauthorizedAccessException or
                                     System.ComponentModel.Win32Exception or NotSupportedException or System.Security.SecurityException){
            if(session==queue)Disconnect();
            return;
        }
        bool recovered=retry.Pending;
        retry.Reset();
        if(recovered)rescan();
    }
    FileSystemWatcher Open(FolderEvents session){
        var watcher=new FileSystemWatcher();
        try{
            watcher.Path=path;
            watcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size;
            void Send(FileSystemEventArgs? e){
                if(session.Enqueue(e))Post(session);
            }
            void Changed(object sender,FileSystemEventArgs e)=>Send(e);
            watcher.Created+=Changed;watcher.Changed+=Changed;
            watcher.Deleted+=Changed;watcher.Renamed+=Changed;
            watcher.Error+=(_,_)=>Send(null);
            watcher.EnableRaisingEvents=true;
            return watcher;
        }catch{watcher.Dispose();throw;}
    }
    void Post(FolderEvents session){
        if(!dispatcher.HasShutdownStarted)
            dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>Drain(session)));
    }
    void Drain(FolderEvents session){
        if(disposed||session!=queue)return;
        var batch=session.Take();
        foreach(var item in batch.Events)notify(item);
        if(batch.More)Post(session);
        if(batch.Disconnected)Disconnect();
        if(batch.Rescan)rescan();
    }
    void Disconnect(){
        queue?.Stop();queue=null;
        active?.Dispose();active=null;
        retry.Fail(Platform.GetTickCount64());
    }
    internal void RetryNow(){
        if(queue!=null||disposed)return;
        retry.Reset();Connect(Platform.GetTickCount64());
    }
    public void Dispose(){
        disposed=true;Disconnect();
    }
}

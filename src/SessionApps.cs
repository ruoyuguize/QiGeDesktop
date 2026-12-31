namespace QiGe;

// Both controllers need the same two conflict flags. Keep a single outstanding
// scan and retain only those flags, never Process objects or window titles.
internal static class SessionApps {
    internal readonly record struct Flags(bool Organizer,bool Taskbar);
    static readonly int session=CurrentSession();
    static int CurrentSession(){
        using var self=Process.GetCurrentProcess();
        return self.SessionId;
    }
    internal static Flags Include(Flags flags,string name,bool sameSession)=>!sameSession?flags:
        Profile.Eq(name,"DesktopMgr")||Profile.Eq(name,"DesktopMgr64")?flags with{Organizer=true}:
        Profile.Eq(name,"TranslucentTB")?flags with{Taskbar=true}:flags;
    static Flags? Scan(){
        try{
            var apps=Process.GetProcesses();
            Flags result=default;
            try{
                foreach(var process in apps){
                    try{
                        var next=Include(result,process.ProcessName,true);
                        if(next!=result&&process.SessionId==session)result=next;
                    }catch(Exception ex)when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException){
                        // A process can exit while the snapshot is being read.
                    }
                    if(result.Organizer&&result.Taskbar)break;
                }
            }finally{foreach(var app in apps)app.Dispose();}
            return result;
        }catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){
            return null;
        }
    }

    // Called on the manager dispatcher. Startup and an explicit resume should
    // never rely on a previous poll. An older worker cannot overwrite a forced read.
    static Flags last;
    static long sampled=-1;
    static Task<Flags?>? pending;
    static void Commit(Flags? result,long now){
        if(result.HasValue)last=result.Value;
        sampled=now;
    }
    internal static Flags Now(){
        pending=null;
        Commit(Scan(),Platform.GetTickCount64());
        return last;
    }
    internal static Flags Cached(){
        var now=Platform.GetTickCount64();
        if(sampled<0)return Now();
        if(pending!=null&&pending.IsCompleted){
            if(pending.IsFaulted)Store.Log(pending.Exception!);
            else if(!pending.IsCanceled&&pending.Result is {} next)last=next;
            pending=null;
        }
        if(pending==null&&now-sampled>=2200){
            sampled=now;
            pending=Task.Run(Scan);
        }
        return last;
    }
}

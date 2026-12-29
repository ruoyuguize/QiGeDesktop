namespace QiGe;

// Normal exit removes the session marker. A marker left behind tells the
// next launch to restore first and wait for the user before collecting.
internal sealed class DesktopSession {
    internal static DesktopSession Current=>new(DesktopStorage.Current,Store.DesktopReturn,Store.Config,
        Path.Combine(Store.Dir,"desktop-owner.txt"),@"Local\QiGe.Desktop.ReturnFiles");
    readonly DesktopStorage storage;
    readonly string journal,config,ownerFile,mutexName;
    internal DesktopSession(DesktopStorage storage,string journal,string config,string ownerFile,string mutexName){
        this.storage=storage;this.journal=journal;this.config=config;
        this.ownerFile=ownerFile;this.mutexName=mutexName;
    }
    int Locked(Func<int> work){
        using var gate=new Mutex(false,mutexName);
        try{
            try{if(!gate.WaitOne(12000))throw new IOException("桌面原件正在恢复，请稍后重试。");}
            catch(AbandonedMutexException){/* acquired after an interrupted transfer */}
            try{return work();}
            finally{gate.ReleaseMutex();}
        }catch(Exception e){Store.Log(e);return 1;}
    }
    bool Owns(string key)=>File.Exists(ownerFile)&&File.ReadAllText(ownerFile)==key;
    internal bool Interrupted()=>File.Exists(ownerFile);
    internal void Claim(string key){
        if(!Guid.TryParseExact(key,"N",out _))throw new ArgumentException(nameof(key));
        if(Locked(()=>{Store.WriteText(ownerFile,key);return 0;})!=0)
            throw new IOException("无法登记桌面恢复信息，已停止收回原件。");
    }
    internal int Collect(string key,Profile profile)=>
        Locked(()=>Owns(key)?storage.CollectOnStart(profile,journal):0);
    internal int Suspend(string key,Profile profile)=>
        Locked(()=>Owns(key)?storage.ReturnOnExit(profile,journal):1);
    int Return(Profile profile){
        int failures=storage.ReturnOnExit(profile,journal);
        if(failures==0)File.Delete(ownerFile);
        return failures;
    }
    internal int Finish(string key,Profile profile)=>Locked(()=>Owns(key)?Return(profile):0);
    // Do not guess from a backup layout or scan the storage directory.
    // Only an explicit manual restore may act without the previous key.
    internal int Recover(string key)=>Locked(()=>Owns(key)&&File.Exists(config)?
        storage.ReturnOnExit(Store.Read(config),journal):0);
    internal int Restore()=>Locked(()=>File.Exists(config)?Return(Store.Read(config)):0);
}

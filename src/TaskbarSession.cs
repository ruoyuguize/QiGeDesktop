namespace QiGe;

// Existing 0.5.0/1 recovery markers are honored on upgrade.
internal static class TaskbarSession {
    internal static string Marker=>Path.Combine(Store.Dir,"taskbar-native.txt");
    [StructLayout(LayoutKind.Sequential)] struct Accent {public int State,Flags;public uint Color;public int Animation;}
    [StructLayout(LayoutKind.Sequential)] struct Data {public int Attribute;public nint Bytes,Size;}
    [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(nint h,ref Data data);
    [DllImport("user32.dll",EntryPoint="PostMessageW")] static extern bool PostMessage(nint h,uint msg,nint w,nint l);
    internal static bool Valid(nint h,out uint pid){
        Native.GetWindowThreadProcessId(Native.GetShellWindow(),out pid);
        Native.GetWindowThreadProcessId(h,out uint owner);
        return h!=0&&pid!=0&&owner==pid&&Native.ClassName(h) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }
    // The panel itself can cross the tray center while animating into place.
    // Once open, its transparent dismissal surface spans all monitors.
    internal static bool InputSwitchSurface(string cls,uint owner,uint shell=0){
        if(owner==0||cls is not ("Shell_InputSwitchDismissOverlay" or "Shell_InputSwitchTopLevelWindow"))return false;
        if(shell==0)Native.GetWindowThreadProcessId(Native.GetShellWindow(),out shell);
        return owner==shell;
    }
    internal static IEnumerable<nint> Bars(){
        foreach(string cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
            nint h=0;
            for(int i=0;i<64&&(h=Native.FindWindowEx(0,h,cls,null))!=0;i++)
                if(Valid(h,out _))yield return h;
        }
    }
    internal static bool OtherInstance()=>SessionApps.Now().Taskbar;
    internal static int State(string effect)=>effect switch{
        "opaque"=>1,"clear"=>2,"blur"=>3,"acrylic"=>4,_=>0
    };
    static bool AccentRequest(nint tray,int state,uint tint){
        if(!Valid(tray,out _))return false;
        var a=new Accent{State=state,Flags=state==0?0:2,Color=tint};
        int size=Marshal.SizeOf<Accent>();
        var bytes=Marshal.AllocHGlobal(size);
        try{
            Marshal.StructureToPtr(a,bytes,false);
            var data=new Data{Attribute=19,Bytes=bytes,Size=size};
            return SetWindowCompositionAttribute(tray,ref data);
        }catch(EntryPointNotFoundException){return false;}
        finally{Marshal.FreeHGlobal(bytes);}
    }
    internal static bool Reset(nint tray){
        if(!Valid(tray,out _))return true;
        AccentRequest(tray,0,0);
        // WM_DWMCOMPOSITIONCHANGED only to that tray, never a broadcast.
        return PostMessage(tray,0x031E,0,0);
    }
    internal static bool Restore(string? owner){
        try{
            if(!File.Exists(Marker))return true;
            string marker=File.ReadAllText(Marker);
            var lines=marker.Split('\n');
            if(lines.Length==0||!Guid.TryParseExact(lines[0],"N",out _))return false;
            if(owner!=null&&lines[0]!=owner)return true;
            if(!OtherInstance()){
                foreach(var line in lines.Skip(1)){
                    var parts=line.Split('|');
                    if(parts.Length!=2||!uint.TryParse(parts[0],out uint pid)||!long.TryParse(parts[1],out long raw))continue;
                    var h=(nint)raw;
                    if(Valid(h,out var now)&&pid==now&&!Reset(h))return false;
                }
            }
            if(File.Exists(Marker)&&File.ReadAllText(Marker)==marker)File.Delete(Marker);
            return true;
        }catch(Exception e){Store.Log(e);return false;}
    }
}

internal sealed partial class TaskbarController:IDisposable {
    TaskbarEngine? engine;
    TaskbarEngine.Frame[] last=Array.Empty<TaskbarEngine.Frame>();
    long retryAt;
    int settles,errors;
    bool applying,reapply;
    string? failure;
    readonly TaskbarScene scenes=new();
    TaskbarLift.Observer? positionObserver;
    readonly Dictionary<nint,TaskbarBand> bars=new();
    readonly IconLease lease;
    readonly bool preview;
    readonly Action changed;
    readonly DispatcherTimer debounce,refresh;
    bool dirty,disposed,other,previewQueued;
    RetryDelay saveRetry;
    uint protectedShell;
    bool shellChanged;
    bool UseLayoutGuard=>Options.ProtectBlankClicks&&Options.PreventRedock&&!shellChanged;
    long nextSample;
    public TaskbarOptions Options {get;private set;}=new();
    public bool Failed {get;private set;}
    public string Status {get;private set;}="未启用，沿用 Windows 默认外观。";
    internal TaskbarController(bool preview,IconLease lease,Action changed){
        this.lease=lease;
        this.preview=preview;this.changed=changed;
        debounce=Timer(150,Flush);
        refresh=Timer(90,Tick);
        if(preview||!File.Exists(TaskbarOptions.FileName))return;
        try{Options=TaskbarOptions.Read(TaskbarOptions.FileName);}
        catch(Exception e){Store.Log(e);Status="设置文件无法读取，已保留系统外观。";Failed=true;}
    }
    void Report(string status,bool error=false){
        if(saveRetry.Pending){
            status="任务栏设置尚未保存，将自动重试。";
            error=true;
        }
        if(disposed||(Status==status&&Failed==error))return;
        Status=status;Failed=error;changed();
        if(!preview)try{
            TaskbarOptions.Write(Path.Combine(Store.Dir,"taskbar-engine.txt"),
                DateTime.Now.ToString("s")+" "+status+"\n"+string.Join("\n",last.Select(f=>
                    $"tray={f.Tray} mode={f.Mode} ABGR={f.Color:X8} border={f.Border}")));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal void Start(){
        if(preview)return;
        TaskbarLift.Recover(null);
        if(!TaskbarSession.Restore(null)){Report("上次的任务栏外观未还原，请重试。",true);return;}
        if(Options.Enabled)Flush();
    }
    internal void Reset(){Options=new TaskbarOptions{Enabled=Options.Enabled};Apply();}
    internal void RefreshLater()=>reapply=true;
    internal void RefreshNow()=>Update(true);
    void Tick(){
        if(disposed||!Options.Enabled||debounce.IsEnabled)return;
        long now=Platform.GetTickCount64();
        bool changedFocus=scenes.ForegroundChanged(out bool activated);
        if(!changedFocus&&now<nextSample&&(!reapply||applying)&&!bars.Values.Any(b=>b.Moved))return;
        Update(false,activated);
    }
    internal void Apply(){
        if(preview||disposed)return;
        dirty=true;
        debounce.Stop();debounce.Start();
    }
    internal void PreviewLines(){
        // Only persistence and the native background engine are debounced.
        // Paint the last value seen in this render cycle even before mouse-up.
        Apply();
        if(preview||disposed||!Options.Enabled||previewQueued||bars.Count==0)return;
        previewQueued=true;
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(()=>{
            previewQueued=false;
            if(disposed||!Options.Enabled||SystemParameters.HighContrast)return;
            try{foreach(var band in bars.Values)band.PreviewLines(!other,Options.ProtectBlankClicks,UseLayoutGuard);}
            catch(Exception ex){Store.Log(ex);reapply=true;}
        }));
    }
    void Save(){
        if(!dirty)return;
        try{
            Options.Normalize();
            TaskbarOptions.Write(TaskbarOptions.FileName,System.Text.Json.JsonSerializer.Serialize(Options,Store.Json));
            dirty=false;saveRetry.Reset();
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
            if(!saveRetry.Pending)Store.Log(ex);
            saveRetry.Fail(Platform.GetTickCount64());
            Report("",true);
        }
    }
    void Stop(){
        refresh.Stop();
        foreach(var bar in bars.Values)bar.Dispose();
        bars.Clear();
        positionObserver?.Dispose();positionObserver=null;
        engine?.Dispose();engine=null;
        last=Array.Empty<TaskbarEngine.Frame>();failure=null;
        errors=settles=0;retryAt=0;applying=false;
    }
    void Flush(){
        debounce.Stop();
        if(disposed||preview)return;
        try{
            if(!Options.Enabled){
                Stop();Save();
                Report("未启用，沿用 Windows 默认外观。");return;
            }
            Save();refresh.Start();Update(true);
        }catch(Exception ex){Report(ex.Message,true);Store.Log(ex);}
    }
    async void Update(bool force,bool activated=false){
        if(disposed||preview||!Options.Enabled||debounce.IsEnabled)return;
        try{
            long now=Platform.GetTickCount64();
            nextSample=now+620;
            force|=reapply;reapply=false;
            other=SessionApps.Cached().Taskbar;
            var windows=TaskbarSession.Bars().ToArray();
            if(!Options.PreventRedock||!Options.ProtectBlankClicks){protectedShell=0;shellChanged=false;}
            else if(windows.Length>0&&TaskbarSession.Valid(windows[0],out var pid)){
                // Do not automatically re-arm a shell extension after an
                // Explorer restart. Re-enabling the option permits a retry.
                if(protectedShell!=0&&pid!=protectedShell)shellChanged=true;
                protectedShell=pid;
            }
            foreach(var h in bars.Keys.Except(windows).ToArray()){
                bars[h].Dispose();bars.Remove(h);
            }
            bool contrast=SystemParameters.HighContrast,stripError=false;
            var plans=new List<TaskbarEngine.Frame>();
            bool? trayLight=contrast||other?null:TrayContrast.Resolve(Options.TrayBackground);
            if(!contrast)scenes.CaptureCoverage();
            foreach(var h in windows){
                if(contrast||!Native.GetWindowRect(h,out var rect)){
                    if(bars.TryGetValue(h,out var old)){old.Dispose();bars.Remove(h);}
                    continue;
                }
                if(!bars.TryGetValue(h,out var strip))
                    strip=bars[h]=new TaskbarBand(h,lease,positionObserver??=new TaskbarLift.Observer());
                strip.TrayLight=trayLight;
                var style=Options.Scenes[scenes.Read(Options,h)];
                try{stripError|=!strip.Update(rect,style,!other,scenes.Coverage(h,rect),Options.ProtectBlankClicks,UseLayoutGuard,
                    activated:activated||force);}
                catch(Exception ex){strip.LayoutGuard.Stop();stripError=true;Store.Log(ex);}
                if(!other)plans.Add(new(h,TaskbarSession.State(style.Effect),style.Tint,style.Blur,
                    style.Effect=="normal"&&!style.Line));
            }
            // Slow XAML/COM calls must not suspend fullscreen avoidance,
            // visibility checks or movement of the native taskbar.
            if(applying){reapply|=force;return;}
            var frames=plans.All(f=>f.Mode==0&&f.Border)?Array.Empty<TaskbarEngine.Frame>():plans.ToArray();
            bool transition=!last.SequenceEqual(frames);
            if(force||transition){settles=frames.Length==0?0:3;errors=0;retryAt=0;}
            // Initial service success can precede creation of the XAML backgrounds.
            // Replay during the first few ticks only, then wait for real changes.
            if((frames.Length!=0||engine!=null)&&(force||transition||settles>0||failure!=null)&&now>=retryAt){
                if(!force&&!transition&&settles>0)settles--;
                last=frames;
                var active=engine??=new TaskbarEngine();
                applying=true;
                if(errors==0&&transition)Report("正在应用任务栏外观…");
                try{
                    await active.ApplyAsync(frames);
                    if(disposed||engine!=active)return;
                    failure=null;errors=0;
                }catch(Exception ex){
                    if(disposed||engine!=active)return;
                    if(errors==0)Store.Log(ex);
                    errors++;
                    retryAt=Platform.GetTickCount64()+(errors<3?2500:30000);
                    failure=ex.Message;
                }finally{if(engine==active)applying=false;}
            }
            if(failure!=null)Report(failure,true);
            else if(windows.Length==0)Report("等待 Windows 任务栏就绪。");
            else if(contrast)Report("高对比度模式下暂停任务栏美化。");
            else if(stripError)Report("分隔线绘制失败，请重试。",true);
            else if(other)Report("检测到独立的 TranslucentTB，栖格仅管理分隔线。");
            else if(bars.Values.Any(b=>b.Unsupported))Report("系统未开放图标位置调整，保留分隔线和背景。",true);
            else if(bars.Values.Any(b=>b.Waiting))Report("等待系统提供任务栏图标边界，暂时隐藏白线。",true);
            else{
                string status=frames.Length==0?"沿用系统任务栏背景。":$"内置透明组件已连接，共 {frames.Length} 个任务栏。";
                if(Options.ProtectBlankClicks&&Options.PreventRedock){
                    status+=shellChanged?"资源管理器已重启，已退回普通校正。":
                        bars.Values.Any(b=>b.LayoutGuard.Failed)?"部分任务栏仅使用普通校正。":
                        bars.Values.Any(b=>b.LayoutGuard.Waiting)?"等待下一次上移，普通校正已启用。":
                        bars.Values.Any(b=>b.LayoutGuard.Active)?"已启用位置保护。":"任务栏贴底时暂停位置保护。";
                }
                Report(status);
            }
        }catch(Exception ex){
            refresh.Stop();
            try{Stop();}catch(Exception e){Store.Log(e);}
            Report(ex.Message,true);Store.Log(ex);
        }
    }
    internal void Check(){
        if(preview||disposed||debounce.IsEnabled)return;
        if(dirty&&saveRetry.Ready(Platform.GetTickCount64())){
            Save();
            if(!dirty){
                if(!Options.Enabled)Report("未启用，沿用 Windows 默认外观。");
                else nextSample=0;
            }
        }
        if(!Options.Enabled||!refresh.IsEnabled)return;
        // Reapply once after a display/configuration transition. Stable taskbars
        // should not receive a continuous stream of native appearance requests.
        if(bars.Any(pair=>!Native.IsWindow(pair.Key)))Update(true);
    }
    public void Dispose(){
        disposed=true;debounce.Stop();refresh.Stop();
        if(preview)return;
        try{Stop();}catch(Exception ex){Store.Log(ex);}
#if QIGE_INSTALLED
        // A queued final reposition may not have been observed before disposal.
        TaskbarLift.Recover(lease.OwnerKey);
#endif
        try{Save();}catch(Exception ex){Store.Log(ex);}
    }
}

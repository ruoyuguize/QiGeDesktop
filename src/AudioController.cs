namespace QiGe;

// The existing message-only window owns all registrations. Never install
// keyboard hooks or wait on Core Audio on the desktop input thread.
internal sealed class AudioController:IDisposable {
    readonly bool preview;
    readonly Action changed;
    readonly Func<string> hiddenKey;
    readonly AudioBindings bindings;
    nint handle;
    bool disposed;
    AudioPreset? pending;
    Task<AudioState>? worker;
    Window? notice;
    DispatcherTimer? timer;
    internal AudioOptions Options {get;private set;}=new();
    internal AudioState State {get;private set;}=AudioState.Empty;
    string configError="",status="";
    internal string Message=>status!=""?status:configError;
    internal bool Busy=>worker!=null;
    internal string Conflict(int index)=>bindings.Conflict(index);
    internal Action<AudioShortcut>? Recording {get;set;}
    AudioShortcut HideKey=>AudioShortcut.Hide(hiddenKey());
    internal AudioController(bool preview,Action changed,Func<string> hiddenKey){
        this.preview=preview;this.changed=changed;this.hiddenKey=hiddenKey;
        bindings=new AudioBindings(key=>{
            if(preview||handle==0)return 0;
            if(Native.RegisterHotKey(handle,key.Id,0x4000|key.Mods,key.Vk))return 0;
            int error=Marshal.GetLastWin32Error();
            return error==0?-1:error;
        },key=>{if(!preview&&handle!=0)Native.UnregisterHotKey(handle,key.Id);});
    }
    internal void Start(nint hwnd){
        if(preview)return;
        handle=hwnd;
        try{Options=AudioOptions.Load();Bind();}
        catch(Exception ex){Store.Log(ex);configError="音频方案读取失败。重新配置后将替换旧文件。";}
    }
    internal void Bind(){
        if(handle!=0&&!disposed)bindings.Apply(Options,HideKey);
    }
    internal string Check(int index,AudioShortcut key)=>bindings.Check(Options,index,key,HideKey);
    internal void Configure(AudioOptions next){
        if(disposed)return;
        bindings.Apply(next,HideKey,Options,preview?null:next.Save);
        Options=next;configError=status="";pending=null;
    }
    internal bool Hotkey(nint id,nint data){
        var key=AudioShortcut.FromMessage(data);
        if(id!=key.Id||!bindings.Lookup(key,out int index))return false;
        var options=Options;
        Application.Current.Dispatcher.BeginInvoke(new Action(()=>{
            if(!disposed&&Recording==null&&ReferenceEquals(options,Options)&&bindings.Lookup(key,out var current)&&current==index)
                Switch(index);
        }));
        return true;
    }
    internal void Switch(int index){
        if(preview||disposed||index<0||index>=Options.Presets.Length)return;
        var item=Options.Presets[index];
        if(!item.Assigned)return;
        if(Busy){pending=item;return;}
        Run(item);
    }
    internal void Refresh(bool retryKeys=false){
        if(disposed||preview)return;
        if(retryKeys)Bind();
        if(!Busy)Run(null);
    }
    // Serialize paired changes. Several fast key presses coalesce into the
    // most recent request without interleaving input and output writes.
    async void Run(AudioPreset? item){
        try{
            worker=Task.Run(()=>{
                using var api=new WindowsAudio();
                return item==null?AudioState.Read(api):AudioState.Apply(api,item);
            });
            State=await worker;
            if(disposed)return;
            status="";
            if(item!=null&&pending==null)Notify(item.Name,Summary(item),false);
        }catch(Exception ex){
            if(disposed)return;
            Store.Log(ex);
            status=ex is InvalidOperationException?ex.Message:"无法访问 Windows 音频设备，请检查声音设置后刷新。";
            if(item!=null){
                // A device may have been unplugged or a restoration may be partial.
                try{
                    worker=Task.Run(()=>{using var api=new WindowsAudio();return AudioState.Read(api);});
                    State=await worker;
                }catch{State=AudioState.Empty;}
                if(disposed)return;
            }else State=AudioState.Empty;
            if(item!=null&&pending==null)Notify("音频切换失败",Message,true);
        }finally{
            worker=null;
            if(!disposed){
                if(pending is {} next){pending=null;Run(next);}
                else changed();
            }
        }
    }
    string Summary(AudioPreset item){
        string Label(AudioDevice? d,AudioDevice[] devices)=>d==null?"保持不变":AudioState.Find(devices,d.Id)?.Name??d.Name;
        return "输出   "+Label(item.Output,State.Outputs)+"\n输入   "+Label(item.Input,State.Inputs);
    }
    void Notify(string title,string detail,bool failed){
        try{
            if(notice==null){
                var area=SystemParameters.WorkArea;
                var w=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                    Background=Brushes.Transparent,AllowsTransparency=true,ShowActivated=false,ShowInTaskbar=false,
                    Focusable=false,IsHitTestVisible=false,Topmost=true,Width=Math.Min(390,area.Width),
                    SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.Manual};
                w.Left=area.Left+(area.Width-w.Width)/2;w.Top=area.Top+36;
                w.SourceInitialized+=(_,_)=>Native.DesktopWindow(Native.Handle(w),true);
                w.Closed+=(_,_)=>{timer?.Stop();notice=null;};
                notice=w;
            }
            notice.Content=Box(Stack(Txt(title,15,"White",true),Txt(detail,12,"#EBF6FA").Gap(5)),
                failed?"#F28C382D":"#F2194251",14,16,"#38FFFFFF");
            if(!notice.IsVisible)notice.Show();
            timer??=Timer(2200,()=>notice?.Close());
            timer.Stop();timer.Interval=TimeSpan.FromMilliseconds(failed?3800:2200);timer.Start();
        }catch(Exception ex){Store.Log(ex);}
    }
    public void Dispose(){
        disposed=true;pending=null;Recording=null;bindings.Dispose();handle=0;
        timer?.Stop();notice?.Close();
        try{worker?.Wait(1500);}catch(AggregateException ex){Store.Log(ex);}
    }
}

namespace QiGe;
internal sealed class Program {
    // Summarize real Shell data without logging paths or invoking any menu action.
    static string InspectIcons(DesktopGlyph[] icons){
        var grouped=File.Exists(Store.Config)?Store.Read(Store.Config).Tiles.Where(t=>!t.Mapped)
            .SelectMany(t=>TileFiles.Visible(t)).ToHashSet(StringComparer.OrdinalIgnoreCase):new HashSet<string>();
        var desktop=icons.Select(i=>i.Path).ToArray();
        int count=desktop.Count(grouped.Contains);
        int overlays=0;
        nint hwnd=0;
        while((hwnd=Native.FindWindowEx(0,hwnd,null,"栖格桌面图标"))!=0)
            if(Native.IsWindowVisible(hwnd))overlays++;
        var text=new StringBuilder();
        text.AppendLine($"NativeDesktop = True DesktopReferences = {count} LooseVisible = {overlays}");
        var metrics=DesktopView.ReadMetrics();
        text.AppendLine($"ShellSize = {metrics.Size} Dpi = {metrics.Dpi} Grid = {metrics.StepX}x{metrics.StepY} Snap = {metrics.Snap} AutoArrange = {metrics.Auto}");
        foreach(var group in desktop.Concat(grouped).Distinct(StringComparer.OrdinalIgnoreCase)
                .GroupBy(p=>p.StartsWith("::")?"Shell":Files.Shortcut(p)?Path.GetExtension(p).ToLowerInvariant():"Other")){
            var paths=group.ToArray();
            int loaded=0;
            foreach(var path in paths)if(Files.IconAsync(path,metrics.Pixels).GetAwaiter().GetResult()!=null)loaded++;
            int verbs;
            try{verbs=ShellMenu.Build(paths[0],0,default);}catch(COMException ex){verbs=ex.ErrorCode;}
            text.AppendLine($"{group.Key} Icons = {loaded}/{paths.Length} SampleMenu = {verbs}");
        }
        return text.ToString();
    }
    [STAThread]
    public static int Main(string[] args){
#if QIGE_INSTALLED
        if(args.Length==1&&args[0]=="--uninstall-restore")return UninstallCommand.Run(false);
        if(args.Length==1&&args[0]=="--uninstall-check")return UninstallCommand.Run(true);
        // A desktop verb usually just signals the owner. Do this before the
        // CLR resolves the WPF types and JITs the first-instance code.
        if(args.Length<=1){
            var signal=CommandSignal(args.Length==0?"--settings":args[0]);
            if(signal!=null){
                if(UninstallCommand.InProgress())return 3;
                if(EventWaitHandle.TryOpenExisting(signal,out var target)){
                    using(target)if(target.Set())return 0;
                }
            }
        }
#endif
        return Run(args);
    }
    const string Session=@"Local\QiGe.Desktop.";
    internal static string? CommandSignal(string verb)=>verb switch{
        "--clean"=>Session+"Clean","--toggle-organize"=>Session+"ToggleOrganize",
        "--settings"=>Session+"OpenSettings","--quit"=>Session+"Quit",_=>null
    };
    static EventWaitHandle ListenFor(string verb)=>new(false,EventResetMode.AutoReset,CommandSignal(verb)!);
    static Application NewApp(){
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        return new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run(string[] args){
        try{
#if QIGE_VIRTUAL && !QIGE_INSTALLED
            Store.Dir=VirtualProfile.PreviewDir;
#endif
            if(args.Contains("--probe-readonly")) {
                var icons=DesktopSnapshot.Stable(DesktopSnapshot.Read);
                var missing=Files.Desktop(false).Except(icons.Select(i=>i.Path),StringComparer.OrdinalIgnoreCase).Count();
                File.WriteAllText(args.Last(),"DesktopHost = "+(Native.DesktopHost()!=0)+"\nFWF_NOICONS = "+DesktopView.LegacyHidden()+"\nNativeListVisible = "+Native.IsWindowVisible(DesktopView.IconList())+"\nTencent = "+Native.Tencent+"\nScreens = "+Forms.Screen.AllScreens.Length+"\nIconPixels = "+DesktopView.ReadMetrics().Pixels+"\nMenu = "+Native.HasMenu+"\nWallpaper = "+Native.Wallpaper+"\nShell = "+icons.Length+" Missing = "+missing+"\nCoordinates = "+string.Join(", ",icons.Take(6).Select(i=>$"({i.X},{i.Y})")));
                File.AppendAllText(args.Last(),Environment.NewLine+"NativeListClipped = "+DesktopView.IsClipped(DesktopView.IconList())+Environment.NewLine+Native.TileStatus()+Environment.NewLine);
#if QIGE_VIRTUAL
                File.AppendAllText(args.Last(),VirtualIcons.Inspect(icons)+Environment.NewLine);
#endif
                if(args.Contains("--icons"))File.AppendAllText(args.Last(),InspectIcons(icons));
                return 0;
            }
#if QIGE_CHECKS
            if(args.Contains("--check-backdrop"))return BackdropChecks.Start(NewApp(),args.Last());
            if(args.Contains("--verify"))return Checks.Start(NewApp(),args.Last());
#endif
            using var mutex=new Mutex(true,@"Local\QiGe.Desktop.V1",out var first);
#if QIGE_INSTALLED
            if(UninstallCommand.InProgress())return 3;
#endif
#if QIGE_VIRTUAL && !QIGE_INSTALLED
            using var preview=new Mutex(false,@"Local\QiGe.Desktop.Virtual060",out var previewFirst);
            if(!first&&previewFirst){
                if(!args.Contains("--quit"))Warn("请先正常退出正式版栖格桌面，待桌面原件归还后再启动虚拟收纳测试版。");
                return 3;
            }
#endif
            using var wake=ListenFor("--settings");
            using var exit=ListenFor("--quit");
#if QIGE_VIRTUAL
            using var organize=ListenFor("--toggle-organize");
            using var clean=ListenFor("--clean");
            if(!first&&args.Contains("--toggle-organize")){organize.Set();return 0;}
            if(!first&&args.Contains("--clean")){clean.Set();return 0;}
#endif
            if(!first&&Mutex.TryOpenExisting(@"Local\QiGe.Desktop.Preview050",out var previewInstance)){
                previewInstance.Dispose();
                if(!args.Contains("--startup")){
                    var command=args.Contains("--quit")?"Quit":"OpenSettings";
                    if(EventWaitHandle.TryOpenExisting(@"Local\QiGe.Desktop.Preview050."+command,out var signal))
                        using(signal)signal.Set();
                }
                return 0;
            }
            if(args.Contains("--quit")||(args.Contains("--restore")&&!first)){
                if(!first)exit.Set();
                return 0;
            }
            if(!first){if(!args.Contains("--startup"))wake.Set();return 0;}
            Task<Profile>? loading=null;
#if QIGE_VIRTUAL
            if(args.Contains("--restore"))return 0;
#if QIGE_INSTALLED
            // Only the winning instance may read, migrate or repair the
            // profile. Overlap that work with creating WPF on the STA.
            loading=Task.Run(()=>{Store.Migrate();return Store.Load();});
#else
            VirtualProfile.Initialize();
#endif
#else
            if(args.Contains("--restore")){
                int failed=DesktopSession.Current.Restore();
                TaskbarLift.Recover(null);
                TaskbarSession.Restore(null);
                if(!IconLease.Recover())Warn("自动恢复未成功，请右键桌面，选择“查看”中的“显示桌面图标”。");
                if(failed!=0){
                    Warn("部分原件未能放回个人桌面，请检查收纳目录和布局文件。\n"+DesktopStorage.Root);
                    return 2;
                }
                return 0;
            }
            Store.Migrate();
#endif
            var app=NewApp();
            app.DispatcherUnhandledException+=(_,e)=>{Store.Log(e.Exception);e.Handled=true;Warn("遇到异常，已保存诊断信息，将退出并恢复桌面。\n"+e.Exception.Message);app.Shutdown(2);};
            using var manager=new Manager(wake,exit:exit,loading:loading);
            app.Startup+=(_,_)=>{
#if QIGE_VIRTUAL
                manager.Start(args.Contains("--settings"),args.Contains("--clean"));
                manager.Listen(organize,manager.ToggleOrganizing);
                manager.Listen(clean,manager.ToggleClean);
#else
                manager.Start(args.Contains("--settings"));
#endif
            };
            app.SessionEnding+=(_,_)=>manager.SaveLayout();
            app.Exit+=(_,e)=>manager.OnApplicationExit(e.ApplicationExitCode);
            return app.Run();
        } catch(Exception ex) {
            Store.Log(ex);
            if(args.Contains("--verify")||args.Contains("--probe-readonly")){
                File.WriteAllText(args.Last()+".error.txt",ex.ToString());return 2;
            }
            Warn("无法继续运行。\n"+ex.Message);
            return 1;
        }
    }
}

// Older releases used restore-icons.pending. Keep the reader for upgrades.
internal sealed class IconLease {
    internal string OwnerKey {get;}=Guid.NewGuid().ToString("N");
    internal static bool Recover(string? value=null)=>RestoreMarker(value,DesktopView.LegacyHidden,DesktopView.RestoreList,DesktopView.RestoreClippedList);
    internal static bool RestoreMarker(string? value,Func<bool?,bool> access,Func<nint,uint,bool>? restoreList=null,Func<nint,uint,bool>? restoreClip=null){
        if(!File.Exists(Store.Recovery))return true;
        try{
            string marker=File.ReadAllText(Store.Recovery);
            var parts=marker.Split('|');
            if(!Guid.TryParseExact(parts[0],"N",out _))return false;
            if(value!=null&&parts[0]!=value)return true;
            if(parts.Length==1){
                if(access(null)&&access(false))return false;
            }else{
                var restore=parts.Length==3?restoreList:parts.Length==4&&parts[3]=="clip"?restoreClip:null;
                if(restore==null||!long.TryParse(parts[1],out var h)||h<=0||
                   !uint.TryParse(parts[2],out var pid)||pid==0||!restore((nint)h,pid))return false;
            }
            if(File.Exists(Store.Recovery)&&File.ReadAllText(Store.Recovery)==marker)File.Delete(Store.Recovery);
            return true;
        }catch(Exception ex){Store.Log(ex);return false;}
    }
}

internal sealed partial class Manager: IDisposable {
#if QIGE_VIRTUAL
    readonly VirtualIcons virtualIcons=new();
    internal string VirtualStatus{
        get{
            int unavailable=watchers.Values.Count(w=>w.Unavailable);
            return unavailable==0?virtualIcons.Status:
                virtualIcons.Status+$" {unavailable} 个目录暂时不可用，恢复后自动同步。";
        }
    }
#endif
    internal Profile Config;
    internal Settings? Settings;
    internal readonly List<TileWindow> Windows=new();
    internal bool Hidden{get;private set;}
    internal bool Paused{get;private set;}
    internal bool RecoveredOnLaunch{get;private set;}
    internal bool ReturnIncomplete{get;private set;}
    internal bool HotkeyOK{get;private set;}
    internal bool Conflict{get;private set;}
    internal readonly bool Preview;
    internal string Status=>Clean?"纯净壁纸模式":"桌面整理"+(Conflict?"已暂停，检测到腾讯桌面整理":Paused?"已暂停":Hidden?"已临时隐藏格子":"运行中，保留原生图标");
    readonly IconLease lease=new();
    internal readonly TaskbarController Taskbar;
    internal readonly AudioController Audio;
    readonly EventWaitHandle? wake,exit;
    readonly Dictionary<string,FolderWatch> watchers=new(StringComparer.OrdinalIgnoreCase);
    readonly DispatcherTimer poll,refresh,save,displayRefresh;
    readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
    int displayPosted;
    bool readingMetrics;
    internal DesktopMetrics DesktopLayout {get;private set;}=DesktopMetrics.Default;
    internal int DesktopIconPixels=>DesktopLayout.Pixels;
    HwndSource? channel;
    bool dirty,quitting;
    RetryDelay saveRetry;
    internal bool SavePending=>saveRetry.Pending||bookRetry.Pending;
    nint host;
    int pollCount;
    internal Manager(EventWaitHandle? start,bool preview=false,EventWaitHandle? exit=null,Task<Profile>? loading=null){
        Preview=preview;wake=start;this.exit=exit;
        Taskbar=new TaskbarController(preview,lease,()=>Settings?.RefreshTaskbarStatus());
        Config=preview?Profile.New():loading?.GetAwaiter().GetResult()??Store.Load();
#if QIGE_INSTALLED
        if(!preview&&File.Exists(VirtualProfile.SourceJournal))
            DesktopStorage.Current.MapReturnedReferences(Config,VirtualProfile.SourceJournal);
#endif
        Audio=new AudioController(preview,()=>Settings?.RefreshAudio(),()=>Config.HotKey);
        poll=Timer(750,Poll);
        save=Timer(260,()=>Flush(false));
        refresh=Timer(550,SyncFolder);
        displayRefresh=Timer(150,RefreshDisplays);
    }
    internal void Start(bool openSettings,bool pureWallpaper=false){
        if(!Preview&&!IconLease.Recover()){Paused=true;Warn("上次桌面未恢复，请先在系统桌面上检查“显示桌面图标”。");}
        Conflict=Native.Tencent;Paused|=Conflict;
#if !QIGE_VIRTUAL
        if(!Preview){
            var session=DesktopSession.Current;
            RecoveredOnLaunch=session.Interrupted();
            session.Claim(lease.OwnerKey);
            Paused|=RecoveredOnLaunch;
            if(Paused)ReturnForPause(true);
            else CollectReturnedItems();
            if(Config.RepairShortcutReferences())Changed();
            try{if(TileFiles.AdoptLegacy(Config))Changed();}catch(Exception ex){Store.Log(ex);Warn("旧版存储未能完整读取，原件仍保留在 "+TileFiles.LegacyRoot);}
            DesktopLayout=DesktopView.ReadMetrics();
        }
#endif
        var param=new HwndSourceParameters("QiGe 控制"){ParentWindow=new IntPtr(-3),Width=0,Height=0,WindowStyle=0};
        channel=new HwndSource(param);
#if QIGE_VIRTUAL
        if(pureWallpaper&&!Paused)Hidden=Clean=true;
        if(!Preview){
            virtualIcons.Start(channel.Handle);
            // Let Explorer update the existing view while the client builds
            // its tiles. The conflict and recovery checks have already run.
            UpdateVirtualView();
            DesktopLayout=DesktopView.ReadMetrics();
        }
#endif
        channel.AddHook((nint h,int msg,nint w,nint l,ref bool handled)=>{
            if(msg==0x312&&Audio.Recording is {} record){
                // Own registered keys arrive here instead of WPF PreviewKeyDown.
                // Let the editor report the conflict without triggering the action.
                var key=AudioShortcut.FromMessage(l);
                Application.Current.Dispatcher.BeginInvoke(new Action(()=>{
                    if(Audio.Recording==record)record(key);
                }));
                handled=true;
            }
            else if(msg==0x312&&w==87){Toggle();handled=true;}
            else if(msg==0x312&&Audio.Hotkey(w,l))handled=true;
            return IntPtr.Zero;
        });
        RegisterKey();
        Audio.Start(channel.Handle);
        if(!Preview){
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChange;
            Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerChange;
        }
        InitializeScreenLayouts();
        Rebuild(initial:true);poll.Start();
        if(!Preview){
            if(wake!=null)Listen(wake,()=>ShowSettings());
            if(exit!=null)Listen(exit,()=>Quit(false));
        }
        if(openSettings||Paused||Config.Tiles.Count==0&&!Clean)ShowSettings();
        if(!Preview)Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
            new Action(()=>{if(!quitting)Taskbar.Start();}));
    }
    internal void RegisterKey(){
        if(channel==null||Preview)return;
        Native.UnregisterHotKey(channel.Handle,87);
        Audio.Bind();
        HotkeyOK=Native.RegisterHotKey(channel.Handle,87,0x4003,Config.HotKey[0]);
    }
    void PowerChange(object? sender,Microsoft.Win32.PowerModeChangedEventArgs e){
        if(e.Mode!=Microsoft.Win32.PowerModes.Resume||ui.HasShutdownStarted)return;
        ui.BeginInvoke(DispatcherPriority.Send,new Action(()=>{
            if(quitting)return;
            ResetInputFocus();
            if(!Paused){
                foreach(var watch in watchers.Values)watch.RetryNow();
                RefreshDesktopContents();
            }
            DisplayChange(null,EventArgs.Empty);
        }));
    }
    void DisplayChange(object? sender,EventArgs e){
        if(ui.HasShutdownStarted||Interlocked.Exchange(ref displayPosted,1)!=0)return;
        ui.BeginInvoke(DispatcherPriority.Send,new Action(()=>{
            Interlocked.Exchange(ref displayPosted,0);
            if(quitting)return;
            ScreenLayoutChanged();
            displayRefresh.Stop();displayRefresh.Start();
        }));
    }
    void RefreshDisplays(){
        if(DesktopBusy&&!quitting)return;
        displayRefresh.Stop();
        if(quitting)return;
        Taskbar.RefreshLater();
        if(Paused)return;
        SyncWorkAreas();
        foreach(var w in Windows)if(!Hidden)w.Place();
        RefreshMetrics();
        QueueSync();
    }
    // Never reset a user's icon size to the fallback during a transient
    // Explorer restart. Drop any response for a replaced shell or busy pane.
    async void RefreshMetrics(){
        if(readingMetrics||Preview||Paused||Hidden||quitting||host==0||!Config.FollowDesktopSize||DesktopBusy)return;
        readingMetrics=true;
        var expected=host;
        try{
            var result=await Task.Run(DesktopView.TryReadMetrics);
            if(result is not {} metrics||expected!=host||Paused||Hidden||quitting||DesktopBusy||!Config.FollowDesktopSize)return;
            bool resized=DesktopIconPixels!=metrics.Pixels;
            DesktopLayout=metrics;
            if(resized)foreach(var w in Windows)w.IconOptionsChanged();
        }finally{readingMetrics=false;}
    }
    internal void ShowSettings(int page=0,Tile? tile=null){
        if(Settings==null||!Settings.IsLoaded){
            Settings=new Settings(this,page,tile);
            Settings.Closed+=(_,_)=>Settings=null;
            Settings.Show();
        }else Settings.Go(page,tile);
        Settings.WindowState=WindowState.Normal;Settings.Activate();
        Native.SetForegroundWindow(Native.Handle(Settings));
    }
    internal void Changed(){
        if(Preview)return;
        dirty=true;
        // Repeated UI changes should not defeat backoff on an unavailable disk.
        if(!saveRetry.Pending){save.Stop();save.Start();}
    }
    internal void LayoutMoved(){
        if(Preview||quitting)return;
        dirty=true;Flush();
    }
    internal void SaveLayout(){
        if(Preview||quitting)return;
        if(CanCaptureScreenLayout)foreach(var win in Windows)if(win.CaptureLayout())dirty=true;
        Flush();
    }
    internal void Restyle(){
        Changed();
        foreach(var w in Windows)w.StyleChanged();
    }
    void Flush(bool force=true){
        save.Stop();
        if(!dirty)return;
        if(!force&&!saveRetry.Ready(Platform.GetTickCount64())){save.Start();return;}
        try{
            Store.Save(Config);dirty=false;saveRetry.Reset();
            save.Interval=TimeSpan.FromMilliseconds(260);
            RecordScreenLayout();
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            if(!saveRetry.Pending)Store.Log(e);
            int delay=saveRetry.Fail(Platform.GetTickCount64());
            if(!quitting){save.Interval=TimeSpan.FromMilliseconds(delay);save.Start();}
        }
        Settings?.RefreshStatus();
    }
    internal void Rebuild(bool initial=false){
        foreach(var w in Windows)w.Close();
        Windows.Clear();folderChanges.Clear();
#if QIGE_VIRTUAL
        if(!initial&&!Preview)UpdateVirtualView();
#endif
        if(Paused||Preview){StopWatch();WatchDesktop(0);return;}
        WatchDesktop(Native.DesktopHost());
        foreach(var t in Config.Tiles){
            var win=new TileWindow(t,Config,this);Windows.Add(win);
            if(!Hidden&&host!=0){win.Show();win.Place();}
        }
        Layer();Watch();
    }
    void Watch(){
        if(Paused||Preview)return;
        var roots=Files.Roots();
        var dirs=Config.Tiles.Where(t=>t.Mapped).Select(t=>t.Folder).Concat(roots)
            .Concat(Config.Tiles.Where(t=>!t.Mapped).SelectMany(t=>t.Paths)
                .Where(Platform.Absolute).Select(p=>Path.GetDirectoryName(p)??"").Distinct(StringComparer.OrdinalIgnoreCase).Take(128))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var path in watchers.Keys.Where(k=>!dirs.Contains(k)).ToArray()){
            watchers[path].Dispose();watchers.Remove(path);
        }
        foreach(var path in dirs){
            if(watchers.ContainsKey(path)||!Platform.Absolute(path))continue;
            bool desktop=roots.Contains(path,StringComparer.OrdinalIgnoreCase);
            var watcher=new FolderWatch(path,ui,e=>{
                if(!quitting&&!Paused)NotifyFolder(path,e,desktop);
            },()=>RefreshDirectory(path,desktop));
            watchers.Add(path,watcher);
            watcher.Connect(Platform.GetTickCount64());
        }
    }
    void RefreshDirectory(string path,bool desktop){
        if(quitting||Paused)return;
        // A watcher overflow or a reconnect can miss in-place shortcut edits.
        Files.InvalidateDirectory(path);
        foreach(var t in Config.Tiles){
            if(t.Mapped?Profile.Eq(t.Folder,path):t.Paths.Any(p=>Platform.Absolute(p)&&Profile.Eq(Path.GetDirectoryName(p)??"",path)))
                folderChanges.Add(t);
        }
        QueueSync(desktop);
    }
    void StopWatch(){
        foreach(var w in watchers.Values)w.Dispose();
        watchers.Clear();refresh.Stop();syncDesktop=syncCounts=false;syncDelay.Reset();folderChanges.Clear();incoming.Clear();
    }
    readonly HashSet<Tile> folderChanges=new();
    internal void QueueTileRefresh(Tile tile){
        if(quitting||Paused||!Config.Tiles.Contains(tile))return;
        folderChanges.Add(tile);QueueSync(false,false);
    }
    internal void NotifyFolder(string directory,FileSystemEventArgs e,bool desktop){
        var previous=(e as RenamedEventArgs)?.OldFullPath;
        bool metadata=e.ChangeType==WatcherChangeTypes.Changed&&!Files.Shortcut(e.FullPath);
        bool relevant=false;
        foreach(var t in Config.Tiles){
            if(metadata&&t.Sort!=3)continue;
            if(t.Mapped?Profile.Eq(t.Folder,directory):
               t.Paths.Any(p=>Profile.Eq(p,e.FullPath)||previous!=null&&Profile.Eq(p,previous))){
                if(previous!=null&&t.Mapped&&t.MappedOrder is {} names&&Profile.ReplacementSource(e.FullPath)==null){
                    int at=Array.FindIndex(names,n=>Profile.Eq(n,Path.GetFileName(previous)));
                    if(at>=0){names[at]=Path.GetFileName(e.FullPath);Changed();}
                }
                folderChanges.Add(t);relevant=true;
            }
        }
        if(metadata){
            if(relevant)QueueSync(false,false);
            return;
        }
        if(!desktop&&!relevant)return;
        Files.InvalidateIcon(e.FullPath);
        if(previous!=null)Files.InvalidateIcon(previous);
        if(previous!=null&&Config.RenameReference(previous,e.FullPath))Changed();
        if(desktop&&Config.SortNewDesktop){
            // Follow only pending creations through a rename chain. A shell
            // shortcut backup (~RFxxxxxx.TMP) leaves the stable name pending.
            if(e.ChangeType==WatcherChangeTypes.Deleted)incoming.Remove(e.FullPath);
            else if(Profile.ReplacementSource(e.FullPath)==null&&
                    (e.ChangeType==WatcherChangeTypes.Created||previous!=null&&incoming.Remove(previous)))
                incoming.Add(e.FullPath);
        }
        if(e.ChangeType!=WatcherChangeTypes.Changed||relevant||incoming.Contains(e.FullPath))
            QueueSync(desktop&&(e.ChangeType!=WatcherChangeTypes.Changed||Clean||incoming.Contains(e.FullPath)),
                relevant&&e.ChangeType!=WatcherChangeTypes.Changed);
    }
    readonly HashSet<string> incoming=new(StringComparer.OrdinalIgnoreCase);
    bool syncDesktop,syncCounts;
    FolderDelay syncDelay;
    void QueueSync(bool desktop=true,bool counts=true){
        if(quitting||Paused||Preview)return;
        syncDesktop|=desktop;
        syncCounts|=counts;
        syncDelay.Notice(Platform.GetTickCount64(),desktop);
        if(refresh.IsEnabled)return;
        refresh.Interval=TimeSpan.FromMilliseconds(FolderDelay.Quiet);
        refresh.Start();
    }
    void SyncFolder(){
        int wait=syncDelay.Wait(Platform.GetTickCount64(),DesktopBusy);
        if(wait>0){
            refresh.Interval=TimeSpan.FromMilliseconds(wait);
            return;
        }
        refresh.Stop();
        syncDelay.Reset();
        bool full=syncDesktop,counts=syncCounts;
        syncDesktop=syncCounts=false;
        if(Config.SortNewDesktop&&incoming.Count!=0){
            try{
                var old=Config.Tiles.Count;
                var storage=DesktopStorage.Current;
                var files=Files.Desktop(false).Where(p=>incoming.Contains(p)&&storage.Personal(p)&&
                    !p.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase)&&Profile.ReplacementSource(p)==null).ToArray();
                incoming.Clear();
#if QIGE_VIRTUAL
                var known=Config.Tiles.SelectMany(t=>t.Paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var moved=Config.Classify(files)>0?files.Where(p=>!known.Contains(p)&&Config.Tiles.Any(t=>t.Paths.Contains(p))).ToArray():Array.Empty<string>();
                if(moved.Length!=0)Changed();
#else
                var moved=storage.Apply(Config,batch=>{
                    var known=Config.Tiles.SelectMany(t=>t.Paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    if(Config.Classify(files)>0)batch.Collect(Config,files.Where(p=>!known.Contains(p)&&Config.Tiles.Any(t=>t.Paths.Contains(p))));
                },p=>Store.Save(p));
#endif
                if(moved.Length!=0){
                    foreach(var t in Config.Tiles.Where(t=>t.Paths.Intersect(moved,StringComparer.OrdinalIgnoreCase).Any()))folderChanges.Add(t);
                    Watch();counts=true;
                }
                if(old!=Config.Tiles.Count){Rebuild();Settings?.RefreshCounts();return;}
            }catch(Exception ex){Store.Log(ex);}
        }
        incoming.Clear();
        foreach(var w in Windows)if(folderChanges.Contains(w.Tile))w.Refresh();
        folderChanges.Clear();
#if QIGE_VIRTUAL
        if(full&&!Preview)UpdateVirtualView();
#endif
        if(counts)Settings?.RefreshCounts();
    }
    readonly List<nint> band=new();
    bool layering;
    internal bool Layer(){
        // A captured card, inline editor or open menu can hold one tile in place.
        // Reordering the remaining subset breaks the tile/backdrop pairs.
        if(host==0||Hidden||Paused||quitting||layering||DesktopBusy)return false;
        layering=true;
        try{
            band.Clear();
            foreach(var w in Windows){
                if(!w.IsVisible){w.Show();w.Place();}
                if(Native.IsIconic(w.Hwnd))Native.ShowWindow(w.Hwnd,4);
                band.Add(w.Hwnd);
                if(w.BackdropHwnd!=0)band.Add(w.BackdropHwnd);
            }
            // Only tile windows are arranged. The shell owns the entire desktop.
            return Native.ArrangeDesktop(host,band,out _);
        }finally{layering=false;}
    }
    void Poll(){
        if(quitting)return;
#if QIGE_VIRTUAL
        if(!Preview)virtualIcons.Poll();
        Settings?.RefreshDesktopStatus();
#endif
        if(Deleting)return;
        if(quitRequested){Quit(false);return;}
        if(!dirty&&bookRetry.Pending&&bookRetry.Ready(Platform.GetTickCount64())){
            if(!WaitingForLayoutBook)RecordScreenLayout();
            else if(!Paused&&!DesktopBusy)InitializeScreenLayouts();
        }
        var peers=SessionApps.Cached();
        if(++pollCount%4==0){
            Taskbar.Check();
            if(!Paused){
                long now=Platform.GetTickCount64();
                foreach(var watcher in watchers.Values)watcher.Connect(now);
            }
            RefreshMetrics();
            if(pollCount==4&&!Preview&&!Paused&&!Hidden&&!ShellMenu.Showing)_=ShellMenu.WarmAsync();
        }
        bool conflict=peers.Organizer;
        if(conflict&&(!Paused||Clean)){
            if(DesktopBusy)return;
            conflict=Native.Tencent;
            if(conflict){
                if(Paused)LeaveClean();
                else SwitchPause(true);
            }
        }
        if(conflict!=Conflict){Conflict=conflict;Settings?.Reload();}
        if(Paused)return;
        var next=Native.DesktopHost();
        if(next!=host){
            WatchDesktop(next);
            if(host!=0)RefreshDesktopContents();
            if(host==0)foreach(var w in Windows)w.Hide();
        }
        ObserveInputFocus();
        SyncWorkAreas();
        Layer();
    }
    internal void Toggle(){
        if(quitting||DesktopBusy)return;
        if(Clean){LeaveClean();return;}
        if(Paused){ShowSettings();return;}
        Hidden=!Hidden;
#if QIGE_VIRTUAL
        if(!Preview)UpdateVirtualView();
#endif
        if(Hidden)foreach(var w in Windows)w.Hide();else Layer();
        Settings?.Reload();
    }
    bool DesktopBusy=>Deleting||draggingItem||ShellMenu.Showing||Windows.Any(w=>w.IsBusy);
    internal void Pause()=>SwitchPause(Native.Tencent);
    void SwitchPause(bool conflict){
        if(quitting)return;
        if(DesktopBusy){Warn("请先结束拖动、编辑或菜单操作，再切换整理状态。");return;}
        Conflict=conflict;
        if(Paused&&Conflict){Warn("请先从腾讯桌面整理的托盘菜单退出，再点击恢复。");return;}
        if(!Paused){
            SaveLayout();
            if(dirty){Warn("布局保存失败，已取消暂停。请检查配置目录是否可写。");return;}
            // Close the tiles and detach watchers before returning any files.
            // Otherwise auto-sort can mistake them for new arrivals.
            Clean=Hidden=false;Paused=true;
            Rebuild();
#if !QIGE_VIRTUAL
            if(!Preview)ReturnForPause(false);
#endif
        }else{
#if !QIGE_VIRTUAL
            if(!Preview)CollectReturnedItems();
#endif
            RecoveredOnLaunch=false;ReturnIncomplete=false;
            Paused=Clean=Hidden=false;
            SyncWorkAreas();
            Rebuild();
        }
        Settings?.Reload();
    }
    void ReturnForPause(bool fromDisk){
        var session=DesktopSession.Current;
        int failed=fromDisk?session.Recover(lease.OwnerKey):session.Suspend(lease.OwnerKey,Config);
        ReturnIncomplete=failed!=0;
        if(ReturnIncomplete)Warn("部分原件未能放回个人桌面，请检查文件占用和收纳目录。\n"+DesktopStorage.Root);
    }
    void CollectReturnedItems(){
        // Complete the round trip before desktop watchers and auto-sort start.
        if(DesktopSession.Current.Collect(lease.OwnerKey,Config)!=0)
            Warn("部分原件未能收回，请检查个人桌面和收纳目录。同名文件均已保留。\n"+DesktopStorage.Root);
    }
    internal void Arrange(){
        if(Paused)return;
        var all=Files.Desktop(false);var next=System.Text.Json.JsonSerializer.Deserialize<Profile>(System.Text.Json.JsonSerializer.Serialize(Config))!;
        var known=Config.Tiles.SelectMany(t=>t.Paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files=all.Where(p=>!known.Contains(p)).ToArray();
        if(files.Length==0){Warn("没有待整理的桌面项目。");return;}
        next.Classify(files,true);
#if QIGE_VIRTUAL
        if(!Ask("将 "+files.Length+" 个桌面项目按规则加入虚拟格子？原件位置不变。"))return;
#else
        int shared=files.Count(DesktopStorage.Current.Common);
        if(!Ask("将 "+files.Length+" 个桌面原件移入收纳目录，文件路径会变化。含 "+shared+" 个公共项目，移走后其他账户也将看不到这些桌面图标。\n\n"+string.Join("\n",next.Tiles.Where(t=>!t.Mapped).Select(t=>t.Title+"    "+t.Paths.Count+" 项"))+"\n\n确定应用吗？"))return;
#endif
        if(Paused)return;
        try{
            Store.Save(Config,Store.Last);
#if !QIGE_VIRTUAL
            DesktopStorage.Current.Apply(next,batch=>batch.Collect(next,files),p=>Store.Save(p));
#endif
            Config=next;Commit();
        }catch(Exception e){Warn(e.Message);}
    }
    internal void Undo(){
        if(Paused)return;
        if(!Ask("恢复上次整理前的格子和设置？整理后的布局更改将被替换，源文件不会改变。"))return;
        try{LoadLayout(Store.Read(Store.Last));}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException){
            Store.Log(ex);Warn("无法载入上次整理的布局，请检查备份文件。\n"+ex.Message);
        }
    }
    internal void LoadLayout(Profile next){
        if(Paused)return;
        next.RepairShortcutReferences();
#if QIGE_VIRTUAL
        next=VirtualProfile.Import(next,VirtualProfile.SourceJournal);
#if QIGE_INSTALLED
        DesktopStorage.Current.Reconcile(next,Config);
#endif
#else
        TileFiles.AdoptLegacy(next);
        DesktopStorage.Current.Reconcile(next,Config);
#endif
        Config=next;RegisterKey();Commit();
    }
    void Commit(){Changed();Rebuild();Settings?.Reload();}
    internal void Create(bool mapped){
        if(mapped){
#if NETFRAMEWORK
            using var dialog=new Forms.FolderBrowserDialog{Description="选择映射文件夹（删除会影响原文件）",ShowNewFolderButton=false};
            if(dialog.ShowDialog()!=Forms.DialogResult.OK)return;
            var d=dialog.SelectedPath;
#else
            var dialog=new Microsoft.Win32.OpenFolderDialog{Title="选择映射文件夹（删除会影响原文件）"};
            if(dialog.ShowDialog()!=true)return;
            var d=dialog.FolderName;
#endif
            Config.NewGroup(new DirectoryInfo(d).Name,d);
        } else{
            var title=InputName(Settings,"新建格子","","输入格子名称，之后可将文件拖入格子。");
            if(string.IsNullOrWhiteSpace(title))return;
            Config.NewGroup(title!);
        }
        Commit();
    }
    internal void Rename(Tile t){
        if(t.Locked)return;
        var title=InputName(Settings,"重命名格子",t.Title,"只修改格子名称，不会更改文件夹路径。");
        if(title!=null)Rename(t,title);
    }
    internal void Rename(Tile t,string title){
        if(t.Locked)return;
        title=title.Trim();
        if(string.IsNullOrEmpty(title)||t.Title==title)return;
        t.Title=title;Changed();Windows.FirstOrDefault(w=>w.Tile==t)?.StyleChanged();Settings?.Reload();
    }
    internal void Remove(Tile t){
        if(Paused&&!t.Mapped)return;
#if QIGE_VIRTUAL
        string effect="仅解除分组，原件位置不变。";
#if QIGE_INSTALLED
        if(!t.Mapped&&t.Paths.Any(p=>DesktopStorage.Current.Original(p)!=null))
            effect="旧版收纳的原件将移回桌面，其余项目只解除分组。公共桌面写入受限时会移回个人桌面。";
#endif
        if(!Ask("移除“"+t.Title+"”？"+effect))return;
#else
        if(!Ask("移除“"+t.Title+"”？"+(t.Mapped?"映射目录保持不变。":"收纳的原件将移回桌面，其他引用将解除。公共桌面写入受限时会移回个人桌面。")))return;
#endif
        if(Paused&&!t.Mapped)return;
        if(!t.Mapped&&!RemovePaths(t,t.Paths.ToArray()))return;
        Config.Tiles.Remove(t);Commit();
    }
    internal DragDropEffects DropItems(Tile tile,IDataObject data,DragDropEffects allowed,out string error,TileSlot? slot=null){
        error="";
        var effect=TileFiles.Effect(data,allowed,tile);
        if(effect==DragDropEffects.None||data.GetData(DataFormats.FileDrop) is not string[] files)
            return DragDropEffects.None;
#if QIGE_VIRTUAL
        return LinkItems(tile,files,out error,slot)>0?effect:DragDropEffects.None;
#else
        if(Preview||!files.Any(p=>DesktopStorage.Current.Stored(p)!=null))
            return LinkItems(tile,files,out error,slot)>0?effect:DragDropEffects.None;
        if(files.Any(DesktopStorage.Current.Common)&&!Ask("将公共桌面原件移入你的个人收纳目录？其他账户将看不到这些桌面图标。"))return DragDropEffects.None;
        try{
            string warning="";
            int added=0;
            DesktopStorage.Current.Apply(Config,batch=>{
                added=LinkItems(tile,files,out warning,slot,batch);
            },p=>Store.Save(p));
            error=warning;
            return added>0?effect:DragDropEffects.None;
        }catch(Exception e){error=e.Message;return DragDropEffects.None;}
#endif
    }
    internal int LinkItems(Tile tile,IEnumerable<string> paths,out string error,TileSlot? slot=null,DesktopStorage.Batch? batch=null){
        var counts=Config.Tiles.Select(t=>(tile:t,count:t.Paths.Count)).ToArray();
        int added=TileFiles.Link(Config,tile,paths,out error);
        if(added>0){
            int tail=tile.Paths.Count-added;
            if(batch!=null){
                batch.Collect(Config,tile.Paths.GetRange(tail,added),explicitDrop:true);
                tail=tile.Paths.Count-added;
            }
            // Link appends only accepted references. Keep insertion order stable across multi-item drops.
            if(tile.Sort==0&&slot is {} target){
                int at=target.Index(tile.Paths);
                if(at>=0&&at<tail){
                    tile.InsertTail(tail,added,at);
                }
            }
            ReferencesChanged(counts.Where(pair=>pair.tile==tile||pair.tile.Paths.Count!=pair.count).Select(pair=>pair.tile));
        }
        return added;
    }
    readonly HashSet<Tile> referenceChanges=new();
    bool updatePending;
    void ReferencesChanged(IEnumerable<Tile> affected){
        Changed();
        if(Preview)return;
#if QIGE_VIRTUAL
        UpdateVirtualView();
#endif
        referenceChanges.UnionWith(affected);
        if(updatePending)return;
        updatePending=true;
        // Let Explorer finish the OLE session before rebuilding any affected cards.
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{
            updatePending=false;
            if(quitting||Paused){referenceChanges.Clear();return;}
            foreach(var w in Windows)if(referenceChanges.Contains(w.Tile))w.Refresh();
            referenceChanges.Clear();
            Watch();Settings?.RefreshCounts();
        }));
    }
    internal void RemovePath(Tile tile,string path)=>RemovePaths(tile,new[]{path});
    bool RemovePaths(Tile tile,string[] paths,Native.Pt? cursor=null){
        if(tile.Mapped)return false;
        int before=tile.Paths.Count;
        try{
#if QIGE_VIRTUAL
#if QIGE_INSTALLED
            if(!Preview&&paths.Any(p=>DesktopStorage.Current.Original(p)!=null))
                paths=DesktopStorage.Current.ReleaseMixed(Config,tile,paths,p=>Store.Save(p));
            else
#endif
            {
                foreach(var path in paths)
                    if(tile.Paths.Contains(path,StringComparer.OrdinalIgnoreCase))Config.RemoveRef(tile,path);
            }
#else
            if(Preview){
                foreach(var path in paths)
                    if(tile.Paths.Contains(path,StringComparer.OrdinalIgnoreCase))Config.RemoveRef(tile,path);
            }else{
                var restored=DesktopStorage.Current.Apply(Config,batch=>batch.Release(Config,tile,paths),p=>Store.Save(p));
                if(cursor is {} point&&restored.Length>0)NativeDropPosition.Schedule(restored,point);
            }
#endif
            if(before!=tile.Paths.Count)ReferencesChanged(new[]{tile});
#if QIGE_VIRTUAL
            if(!Preview&&before!=tile.Paths.Count&&cursor is {} point)NativeDropPosition.Schedule(paths,point);
#endif
            return true;
        }catch(Exception e){Warn(e.Message);return false;}
    }
    internal string[] Paths(Tile t,out string? error){
        error=null;
        try{return t.Mapped?Files.Visible(t.Folder):TileFiles.Visible(t);}
        catch(Exception e){error="目录不可用，请检查路径或磁盘。\n"+e.Message;return Array.Empty<string>();}
    }
    internal void Quit()=>Quit(true);
    // Session shutdown can bypass the menu and the --quit request.
    internal void OnApplicationExit(int code){
        if(quitting||Preview)return;
        SaveLayout();
        if(code!=0||dirty)return;
        quitting=true;poll.Stop();WatchDesktop(0);StopWatch();
#if QIGE_VIRTUAL
        virtualIcons.Dispose();
#else
        DesktopSession.Current.Finish(lease.OwnerKey,Config);
#endif
    }
    void Quit(bool interactive){
        if(quitting)return;
        if(DesktopBusy){quitRequested=true;return;}
        quitRequested=false;
        // Commit the current profile even when the last change was an
        // in-memory upgrade and no timer is pending.
        if(!Preview)dirty=true;
        SaveLayout();
        if(dirty){Warn("布局保存失败，请检查配置目录是否可写。格子将继续运行。");return;}
        quitting=true;poll.Stop();WatchDesktop(0);StopWatch();
#if QIGE_VIRTUAL
        virtualIcons.Dispose();
#else
        if(!Preview){
            int failed=DesktopSession.Current.Finish(lease.OwnerKey,Config);
            if(failed!=0&&interactive)
                Warn("部分原件未能放回个人桌面。请在收纳目录中查看，重新启动栖格后可再次尝试。\n"+DesktopStorage.Root);
        }
#endif
        Application.Current.Shutdown();
    }
    public void Dispose(){
        foreach(var subscription in commands)subscription.Unregister(null);
#if QIGE_VIRTUAL
        virtualIcons.Dispose();
#endif
        SaveLayout();quitting=true;poll.Stop();displayRefresh.Stop();WatchDesktop(0);save.Stop();StopWatch();Taskbar.Dispose();
        if(!Preview){
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChange;
            Microsoft.Win32.SystemEvents.PowerModeChanged-=PowerChange;
        }
        Audio.Dispose();
        if(channel!=null){Native.UnregisterHotKey(channel.Handle,87);channel.Dispose();}
        Flush();
        if(layoutBookDirty&&!dirty)RecordScreenLayout();
    }
}

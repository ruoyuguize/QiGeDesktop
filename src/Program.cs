namespace QiGe;
internal sealed class Program {
    // Summarize real Shell data without logging paths or invoking any menu action.
    static string InspectIcons(DesktopGlyph[] icons){
        var grouped=File.Exists(Store.Config)?Store.Read(Store.Config).Tiles.Where(t=>!t.Mapped)
            .SelectMany(t=>TileFiles.Visible(t)).ToHashSet(StringComparer.OrdinalIgnoreCase):new HashSet<string>();
        var desktop=icons.Select(i=>i.Path).ToArray();
        int count=desktop.Count(grouped.Contains);
        int visible=0,tools=0;
        nint hwnd=0;
        while((hwnd=Native.FindWindowEx(0,hwnd,null,"栖格桌面图标"))!=0)
            if(Native.IsWindowVisible(hwnd)){visible++;if(Native.IsDesktopTool(hwnd))tools++;}
        var text=new StringBuilder();
        text.AppendLine($"DesktopGrouped = {count} LooseVisible = {visible} Ungrouped = {icons.Length-count}");
        text.AppendLine($"ToolIcons = {tools}/{visible}");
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
        try{
            if(args.Length>0&&args[0]=="--guard")return IconLease.Guard(args);
            if(args.Contains("--probe-readonly")) {
                var icons=DesktopSnapshot.Read();
                var missing=Files.Desktop(false).Except(icons.Select(i=>i.Path),StringComparer.OrdinalIgnoreCase).Count();
                File.WriteAllText(args.Last(),"DesktopHost = "+(Native.DesktopHost()!=0)+"\nFWF_NOICONS = "+DesktopView.Hidden()+"\nTencent = "+Native.Tencent+"\nScreens = "+Forms.Screen.AllScreens.Length+"\nIconPixels = "+DesktopView.ReadMetrics().Pixels+"\nMenu = "+Native.HasMenu+"\nWallpaper = "+Native.Wallpaper+"\nShell = "+icons.Length+" Missing = "+missing+"\nCoordinates = "+string.Join(", ",icons.Take(6).Select(i=>$"({i.X},{i.Y})")));
                File.AppendAllText(args.Last(),Environment.NewLine+Native.TileStatus()+Environment.NewLine);
                if(args.Contains("--icons"))File.AppendAllText(args.Last(),InspectIcons(icons));
                return 0;
            }
            // Small, mostly static transparent windows don't require a per-process GPU scene.
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
#if QIGE_CHECKS
            if(args.Contains("--check-backdrop"))return BackdropChecks.Start(app,args.Last());
            if(args.Contains("--verify"))return Checks.Start(app,args.Last());
#endif
            app.DispatcherUnhandledException+=(_,e)=>{Store.Log(e.Exception);e.Handled=true;Warn("遇到异常，已保存诊断信息，将退出并恢复桌面。\n"+e.Exception.Message);app.Shutdown(2);};
            using var mutex=new Mutex(true,@"Local\QiGe.Desktop.V1",out var first);
            if(args.Contains("--check-virtual")){
                if(!first||Native.Tencent||File.Exists(Store.Recovery)||DesktopView.Hidden())return 4;
                using var check=new Manager(null,true);
                app.Startup+=async (_,_)=>{
                    try{await check.CheckDesktop(args.Last());app.Shutdown(0);}
                    catch(Exception e){File.AppendAllText(args.Last(),"\nFAIL "+e);app.Shutdown(3);}
                };
                return app.Run();
            }
            using var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QiGe.Desktop.OpenSettings");
            using var exit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QiGe.Desktop.Quit");
            if(args.Contains("--quit")){
                if(!first)exit.Set();else Native.RemoveLegacyMenu();
                return 0;
            }
            if(!first){if(!args.Contains("--startup"))wake.Set();return 0;}
            if(args.Contains("--restore")){
                if(!IconLease.Recover())Warn("自动恢复未成功，请右键桌面，选择“查看”中的“显示桌面图标”。");
                return 0;
            }
            Store.Migrate();
            using var manager=new Manager(wake,exit:exit);
            app.Startup+=(_,_)=>manager.Start(args.Contains("--settings"));
            app.SessionEnding+=(_,_)=>manager.SaveLayout();
            app.Exit+=(_,_)=>manager.SaveLayout();
            return app.Run();
        } catch(Exception ex) {
            Store.Log(ex);
            if(args.Contains("--verify")||args.Contains("--probe-readonly")){
                File.WriteAllText(args.Last()+".error.txt",ex.ToString());return 2;
            }
            if(!args.Contains("--guard"))Warn("无法继续运行。\n"+ex.Message);
            return 1;
        }
    }
}

// An on-disk lease is only issued when icons were originally visible.
// A new instance must restore a stale lease before it can acquire another one.
internal sealed class IconLease:IDisposable {
    string? token;
    Process? guard;
    string? key;
    EventWaitHandle? ready;
    internal bool Owned=>token!=null;
    internal bool GuardReady=>guard is {HasExited:false}&&ready?.WaitOne(0)==true;
    // A prepared guard waits on the parent without changing any shell state.
    // Reuse it across repeated last-item removals and first-item drops.
    internal void Prepare(){
        if(guard is {HasExited:false})return;
        guard?.Dispose();ready?.Dispose();
        key=Guid.NewGuid().ToString("N");
        ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\QiGeReady"+key);
        guard=Process.Start(new ProcessStartInfo(Native.Exe,"--guard "+Platform.GetCurrentProcessId()+" "+key){UseShellExecute=false});
    }
    internal void Acquire(){
        if(Owned)return;
        if(!Recover())throw new IOException("上次桌面尚未恢复，已取消。");
        Directory.CreateDirectory(Store.Dir);
        Prepare();
        if(guard==null||ready==null||!ready.WaitOne(2000)||guard.HasExited||key==null)throw new IOException("保护进程未就绪，未隐藏图标。");
        try{DesktopView.HideAfterRecording(()=>{File.WriteAllText(Store.Recovery,key);token=key;});}
        catch{Release();throw;}
    }
    internal bool Release(){
        if(!Owned)return true;
        if(!Recover(token))return false;
        token=null;return true;
    }
    internal static bool Recover(string? value=null)=>RestoreMarker(value,DesktopView.Hidden);
    internal static bool RestoreMarker(string? value,Func<bool?,bool> access){
        if(!File.Exists(Store.Recovery))return true;
        try{
            string marker=File.ReadAllText(Store.Recovery);
            if(!Guid.TryParseExact(marker,"N",out _))return false;
            if(value!=null&&marker!=value)return true;
            if(access(null)&&access(false))return false;
            if(File.Exists(Store.Recovery)&&File.ReadAllText(Store.Recovery)==marker)File.Delete(Store.Recovery);
            return true;
        }catch(Exception ex){Store.Log(ex);return false;}
    }
    internal static int Guard(string[] a){
        if(a.Length!=3||!Guid.TryParseExact(a[2],"N",out _))return 1;
        using var parent=Process.GetProcessById(int.Parse(a[1]));
        if(!Profile.Eq(parent.MainModule?.FileName??"",Native.Exe))return 1;
        using(var ready=EventWaitHandle.OpenExisting(@"Local\QiGeReady"+a[2]))ready.Set();
        parent.WaitForExit();
        for(int n=0;n<20;n++){if(Recover(a[2]))return 0;Thread.Sleep(750);}
        return 2;
    }
    public void Dispose(){Release();ready?.Dispose();guard?.Dispose();}
}

internal sealed partial class Manager: IDisposable {
    internal Profile Config;
    internal Settings? Settings;
    internal readonly List<TileWindow> Windows=new();
    internal bool Hidden{get;private set;}
    internal bool Paused{get;private set;}
    internal bool Complete=>lease.Owned;
    internal bool HotkeyOK{get;private set;}
    internal bool Conflict{get;private set;}
    internal readonly bool Preview;
    internal string Status=>"桌面整理"+(Conflict?"已暂停，检测到腾讯桌面整理":Paused?"已暂停":Complete?"已开启，原生图标暂时隐藏":Hidden?"已临时隐藏格子":"运行中，保留原生图标");
    readonly IconLease lease=new();
    readonly EventWaitHandle? wake,exit;
    readonly List<FileSystemWatcher> watchers=new();
    readonly DispatcherTimer poll,refresh,save,startupLimit,layerRetry;
    internal DesktopMetrics DesktopLayout {get;private set;}=DesktopMetrics.Default;
    internal int DesktopIconPixels=>DesktopLayout.Pixels;
    HwndSource? channel;
    bool dirty,quitting;
    nint host;
    int pollCount;
    internal Manager(EventWaitHandle? start,bool preview=false,EventWaitHandle? exit=null){
        Preview=preview;wake=start;this.exit=exit;
        Config=preview?Profile.New():Store.Load();
        startupLimit=Timer(2500,FinishStartup);
        layerRetry=Timer(40,RetryLayer);
        poll=Timer(750,Poll);
        save=Timer(260,()=>Flush());
        refresh=Timer(550,SyncFolder);
    }
    internal void Start(bool openSettings){
        if(!Preview&&!IconLease.Recover()){Paused=true;Warn("上次桌面未恢复，请先在系统桌面上检查“显示桌面图标”。");}
        Conflict=Native.Tencent;Paused|=Conflict;
        if(!Preview){
            if(Config.RepairShortcutReferences())Changed();
            try{if(TileFiles.AdoptLegacy(Config))Changed();}catch(Exception ex){Store.Log(ex);Warn("旧版存储未能完整读取，原件仍保留在 "+TileFiles.LegacyRoot);}
            DesktopLayout=DesktopView.ReadMetrics();
            try{Native.RemoveLegacyMenu();}
            catch(Exception e){Store.Log(e);Warn("旧版桌面菜单清理失败。");}
        }
        var param=new HwndSourceParameters("QiGe 控制"){ParentWindow=new IntPtr(-3),Width=0,Height=0,WindowStyle=0};
        channel=new HwndSource(param);
        channel.AddHook((nint h,int msg,nint w,nint l,ref bool handled)=>{
            if(msg==0x312&&w==87){Toggle();handled=true;}return IntPtr.Zero;
        });
        RegisterKey();
        if(!Preview)Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChange;
        if(!Preview&&!Paused&&Config.HideGroupedIcons){
            var roots=Files.Roots();
            if(Config.SortsDesktop||Config.Tiles.Any(t=>!t.Mapped&&t.Paths.Any(p=>TileFiles.AtDesktop(p,roots))))
                startupLimit.Start();
        }
        Rebuild();poll.Start();
        if(openSettings||Paused||Config.Tiles.Count==0)ShowSettings();
    }
    internal bool Starting=>startupLimit.IsEnabled;
    void FinishStartup(){
        if(!Starting)return;
        startupLimit.Stop();
        foreach(var w in Windows)w.Reveal();
        Settings?.RefreshStatus();
    }
    internal void RegisterKey(){
        if(channel==null||Preview)return;
        Native.UnregisterHotKey(channel.Handle,87);
        HotkeyOK=Native.RegisterHotKey(channel.Handle,87,0x4003,Config.HotKey[0]);
    }
    void DisplayChange(object? sender,EventArgs e)=>Application.Current.Dispatcher.InvokeAsync(()=>{
        RestoreIcons();
        DesktopLayout=DesktopView.ReadMetrics();
        foreach(var w in Windows){w.Place();w.Refresh();}
        QueueSync();
    });
    internal void ShowSettings(int page=0,Tile? tile=null){
        if(Settings==null||!Settings.IsLoaded){Settings=new Settings(this);Settings.Closed+=(_,_)=>Settings=null;Settings.Show();}
        Settings.Go(page,tile);Settings.WindowState=WindowState.Normal;Settings.Activate();
        Native.SetForegroundWindow(Native.Handle(Settings));
    }
    internal void Changed(){
        if(Preview)return;
        dirty=true;save.Stop();save.Start();
    }
    internal void LayoutMoved(){
        if(Preview||quitting)return;
        dirty=true;Flush();
        RepackDesktop();
    }
    internal void SaveLayout(){
        if(Preview||quitting)return;
        foreach(var win in Windows)if(win.CaptureLayout())dirty=true;
        Flush();
    }
    internal void Restyle(){
        Changed();
        foreach(var w in Windows)w.StyleChanged();
    }
    void Flush(){
        save.Stop();if(!dirty)return;
        try{Store.Save(Config);dirty=false;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            Store.Log(e);if(!quitting){save.Interval=TimeSpan.FromSeconds(1);save.Start();}
        }
    }
    internal void Rebuild(){
        foreach(var w in Windows)w.Close();Windows.Clear();StopWatch();
        if(Paused||Preview)return;
        host=Native.DesktopHost();
        foreach(var t in Config.Tiles){
            var win=new TileWindow(t,Config,this,Starting);Windows.Add(win);
            if(!Hidden&&host!=0){win.Show();win.Place();}
        }
        Layer();Watch();SyncVirtual();
    }
    void Watch(){
        if(Paused||Preview)return;
        var roots=Files.Roots();
        var dirs=Config.Tiles.Where(t=>t.Mapped).Select(t=>t.Folder).Concat(roots)
            .Concat(Config.Tiles.Where(t=>!t.Mapped).SelectMany(t=>t.Paths)
                .Where(Platform.Absolute).Select(p=>Path.GetDirectoryName(p)??"").Distinct(StringComparer.OrdinalIgnoreCase).Take(128))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var w in watchers.Where(w=>!dirs.Contains(w.Path)).ToArray()){w.Dispose();watchers.Remove(w);}
        foreach(var path in dirs){
            if(watchers.Any(w=>Profile.Eq(w.Path,path)))continue;
            if(!Directory.Exists(path))continue;
            try{
                var w=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size};
                bool desktop=roots.Contains(path,StringComparer.OrdinalIgnoreCase);
                void Notify(object? sender,FileSystemEventArgs e){
                    Application.Current?.Dispatcher.InvokeAsync(()=>{
                        if(quitting||Paused||!watchers.Contains(w))return;
                        NotifyFolder(path,e,desktop);
                    });
                }
                w.Changed+=Notify;w.Created+=Notify;w.Deleted+=Notify;w.Renamed+=Notify;
                w.Error+=(_,_)=>Application.Current?.Dispatcher.InvokeAsync(()=>{CancelWarmup();QueueSync();});
                w.EnableRaisingEvents=true;watchers.Add(w);
            }catch(IOException){}catch(ArgumentException){}catch(UnauthorizedAccessException){}
        }
    }
    void StopWatch(){foreach(var w in watchers)w.Dispose();watchers.Clear();refresh.Stop();syncDesktop=false;folderChanges.Clear();incoming.Clear();}
    readonly HashSet<Tile> folderChanges=new();
    internal void NotifyFolder(string directory,FileSystemEventArgs e,bool desktop){
        var previous=(e as RenamedEventArgs)?.OldFullPath;
        bool metadata=e.ChangeType==WatcherChangeTypes.Changed&&!Files.Shortcut(e.FullPath);
        bool relevant=false;
        foreach(var t in Config.Tiles){
            if(metadata&&t.Sort!=3)continue;
            if(t.Mapped?Profile.Eq(t.Folder,directory):
               t.Paths.Any(p=>Profile.Eq(p,e.FullPath)||previous!=null&&Profile.Eq(p,previous))){
                folderChanges.Add(t);relevant=true;
            }
        }
        if(metadata){
            // A save changes the order inside a modified-time tile independently
            // of desktop sorting. Leave the desktop snapshot and icon cache alone.
            bool reorder=desktop&&Available&&Config.DesktopSort is "modified" or "size";
            if(reorder)CancelWarmup();
            if(reorder||relevant)QueueSync(reorder);
            return;
        }
        if(!desktop&&!relevant)return;
        Files.InvalidateIcon(e.FullPath);
        if(desktop)CancelWarmup();
        if(desktop&&loose.TryGetValue(e.FullPath,out var current))current.ReloadIcon();
        if(desktop&&parked.TryGetValue(e.FullPath,out var hidden))hidden.ReloadIcon();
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
        QueueSync();
    }
    readonly HashSet<string> incoming=new(StringComparer.OrdinalIgnoreCase);
    bool syncDesktop;
    void QueueSync(bool desktop=true){
        if(quitting||Paused||Preview)return;
        syncDesktop|=desktop;
        if(!desktop&&refresh.IsEnabled)return;
        refresh.Stop();refresh.Start();
    }
    void SyncFolder(){
        if(Deleting||Windows.Any(w=>w.IsBusy)||draggingItem)return;
        refresh.Stop();
        bool full=syncDesktop;
        syncDesktop=false;
        if(Config.SortNewDesktop&&incoming.Count!=0){
            try{
                var old=Config.Tiles.Count;
                var files=Files.Desktop(false).Where(p=>incoming.Contains(p)).ToArray();
                incoming.Clear();
                if(Config.Classify(files)>0){
                    foreach(var t in Config.Tiles.Where(t=>t.Paths.Intersect(files,StringComparer.OrdinalIgnoreCase).Any()))folderChanges.Add(t);
                    Changed();
                }
                if(old!=Config.Tiles.Count){Rebuild();Settings?.RefreshCounts();return;}
            }catch(Exception ex){Store.Log(ex);}
        }
        incoming.Clear();
        foreach(var w in Windows)if(folderChanges.Contains(w.Tile))w.Refresh();
        folderChanges.Clear();
        if(full){SyncVirtual();Settings?.RefreshCounts();}
    }
    readonly List<nint> band=new();
    bool layering;
    bool Layer(){
        if(host==0||Hidden||Paused||quitting||layerRetry.IsEnabled||layering)return false;
        layering=true;
        try{
            band.Clear();
            foreach(var w in Windows){
                if(w.IsBusy)continue;
                if(!w.IsVisible){w.Show();w.Place();}
                if(Native.IsIconic(w.Hwnd))Native.ShowWindow(w.Hwnd,4);
                band.Add(w.Hwnd);
                if(w.BackdropHwnd!=0)band.Add(w.BackdropHwnd);
            }
            if(frame is {IsVisible:true})band.Add(frame.Hwnd);
            if(!fallback)foreach(var icon in loose.Values){
                if(!icon.IsVisible)icon.Show();
                if(Native.IsIconic(icon.Hwnd))Native.ShowWindow(icon.Hwnd,4);
                band.Add(icon.Hwnd);
            }
            if(!Native.ArrangeDesktop(host,band,out var error)){
                if(!fallback&&(loose.Count!=0||Complete||snapshot!=null&&Config.HideGroupedIcons&&(Config.SortsDesktop||GroupedPaths().Count>0)))
                    HandleLayerFailure(error);
                return false;
            }
            layerAttempts=0;
            return !fallback;
        }finally{layering=false;}
    }
    void Poll(){
        if(Deleting)return;
        if(exit?.WaitOne(0)==true){Quit();return;}
        if(wake?.WaitOne(0)==true)ShowSettings();
        if(++pollCount%4==0){
            ReleaseParked();
            bool conflict=Native.Tencent;
            if(conflict&&!Conflict&&!Paused)Pause();
            if(conflict!=Conflict){Conflict=conflict;Settings?.Reload();}
        }
        if(Paused)return;
        var next=Native.DesktopHost();
        if(next!=host){
            host=next;
            RestoreIcons();
            if(host!=0)QueueSync();
            if(host==0)foreach(var w in Windows)w.Hide();
        }else CheckIcons();
        Layer();
    }
    internal void Toggle(){
        if(Deleting)return;
        if(Paused){ShowSettings();return;}
        if(!Hidden&&!RestoreIcons())return;
        FinishStartup();Hidden=!Hidden;
        if(Hidden)foreach(var w in Windows)w.Hide();else {Layer();SyncVirtual();}
        Settings?.Reload();
    }
    internal void Pause(){
        Conflict=Native.Tencent;
        if(Paused&&Conflict){Warn("请先从腾讯桌面整理的托盘菜单退出，再点击恢复。");return;}
        if(!Paused&&!RestoreIcons()){Warn("图标尚未恢复，保留现有格子。请检查桌面右键的“查看”菜单。");return;}
        FinishStartup();Hidden=false;Paused=!Paused;Rebuild();Settings?.Reload();
    }
    internal void Arrange(){
        var all=Files.Desktop(false);var next=System.Text.Json.JsonSerializer.Deserialize<Profile>(System.Text.Json.JsonSerializer.Serialize(Config))!;
        int n=next.Classify(all,true);
        if(!Ask("将新增 "+n+" 个文件引用，手动分组优先。不会搬动文件。\n\n"+string.Join("\n",next.Tiles.Where(t=>!t.Mapped).Select(t=>t.Title+"    "+t.Paths.Count+" 项"))+"\n\n移出格子可以解除分组。确定应用吗？"))return;
        Store.Save(Config,Store.Last);Config=next;Commit();
    }
    internal void Undo(){
        if(!Ask("恢复上次整理前的格子和设置？整理后的布局更改将被替换，源文件不会改变。"))return;
        LoadLayout(Store.Read(Store.Last));
    }
    internal void LoadLayout(Profile next){
        next.RepairShortcutReferences();
        TileFiles.AdoptLegacy(next);
        next.HideGroupedIcons=Config.HideGroupedIcons;
        if(next.DesktopSort!=Config.DesktopSort||next.DesktopSortDescending!=Config.DesktopSortDescending){
            ClearDrops();CancelWarmup();
        }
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
        if(!Ask("移除“"+t.Title+"”并解除分组？原文件和目录不会改变。"))return;
        foreach(var p in t.Paths.ToArray())Config.RemoveRef(t,p);
        Config.Tiles.Remove(t);Commit();
    }
    internal DragDropEffects DropItems(Tile tile,IDataObject data,DragDropEffects allowed,out string error){
        error="";
        var effect=TileFiles.Effect(data,allowed,tile);
        if(effect==DragDropEffects.None||data.GetData(DataFormats.FileDrop) is not string[] files)
            return DragDropEffects.None;
        return LinkItems(tile,files,out error)>0?effect:DragDropEffects.None;
    }
    internal int LinkItems(Tile tile,IEnumerable<string> paths,out string error){
        var counts=Config.Tiles.Select(t=>(tile:t,count:t.Paths.Count)).ToArray();
        int added=TileFiles.Link(Config,tile,paths,out error);
        if(added>0){
            if(Complete)foreach(var path in tile.Paths.Skip(tile.Paths.Count-added))Park(path);
            ReferencesChanged(counts.Where(pair=>pair.tile.Paths.Count!=pair.count).Select(pair=>pair.tile),!Complete||Config.SortsDesktop||DesktopLayout.Auto||tile.Paths.Count>500);
        }
        return added;
    }
    readonly HashSet<Tile> referenceChanges=new();
    bool updatePending,needsReconcile;
    void ReferencesChanged(IEnumerable<Tile> affected,bool reconcile=true){
        Changed();
        if(Preview&&!testingDesktop)return;
        referenceChanges.UnionWith(affected);
        needsReconcile|=reconcile;
        if(updatePending)return;
        updatePending=true;
        // Let Explorer finish the OLE session before changing desktop visibility.
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{
            updatePending=false;
            bool sync=needsReconcile;
            needsReconcile=false;
            if(quitting||Paused){referenceChanges.Clear();return;}
            if(sync)SyncVirtual();
            foreach(var w in Windows)if(referenceChanges.Contains(w.Tile))w.Refresh();
            referenceChanges.Clear();
            Watch();Settings?.RefreshCounts();
        }));
    }
    internal void RemovePath(Tile tile,string path)=>RemovePaths(tile,new[]{path});
    void RemovePaths(Tile tile,string[] paths){
        if(tile.Mapped)return;
        int before=tile.Paths.Count;
        foreach(var path in paths)
            if(tile.Paths.Contains(path,StringComparer.OrdinalIgnoreCase))Config.RemoveRef(tile,path);
        if(before!=tile.Paths.Count)ReferencesChanged(new[]{tile});
    }
    internal string[] Paths(Tile t,out string? error){
        error=null;
        try{return t.Mapped?Files.Visible(t.Folder):TileFiles.Visible(t);}
        catch(Exception e){error="目录不可用，请检查路径或磁盘。\n"+e.Message;return Array.Empty<string>();}
    }
    internal void Quit(){
        // Commit the current profile even when the last change was an
        // in-memory upgrade and no timer is pending.
        if(!Preview)dirty=true;
        SaveLayout();
        if(dirty){Warn("布局保存失败，请检查配置目录是否可写。格子将继续运行。");return;}
        if(!RestoreIcons()){Warn("未能恢复图标，请先右键系统桌面，勾选“查看”中的“显示桌面图标”。");return;}
        Application.Current.Shutdown();
    }
    public void Dispose(){
        SaveLayout();quitting=true;startupLimit.Stop();layerRetry.Stop();poll.Stop();save.Stop();StopWatch();RestoreIcons();lease.Dispose();
        if(!Preview)Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChange;
        if(channel!=null){Native.UnregisterHotKey(channel.Handle,87);channel.Dispose();}
        if(!Preview)try{Native.RemoveLegacyMenu();}catch(Exception e){Store.Log(e);}
        Flush();
    }
}

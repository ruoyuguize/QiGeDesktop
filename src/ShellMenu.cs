namespace QiGe;

// Resolve the original shell item (including .lnk and virtual desktop objects).
// Explorer supplies the verbs and owner-drawn submenus. Never resolve a link to its target.
internal static class ShellMenu {
    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IContextMenu {
        [PreserveSig] int QueryContextMenu(nint menu,uint index,uint first,uint last,uint flags);
        [PreserveSig] int InvokeCommand(ref Command info);
        [PreserveSig] int GetCommandString(nuint offset,uint flags,nint reserved,nint name,uint count);
    }
    [ComImport,Guid("000214F4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2 {
        void Query();void Invoke();void GetString();
        [PreserveSig] int HandleMenuMsg(uint msg,nint w,nint l);
    }
    [ComImport,Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu3 {
        void Query();void Invoke();void GetString();void Handle();
        [PreserveSig] int HandleMenuMsg2(uint msg,nint w,nint l,out nint result);
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Command {
        public int size,mask;
        public nint owner,verb,parameters,directory;
        public int show,hotKey;
        public nint icon,title,verbW,parametersW,directoryW,titleW;
        public Native.Pt point;
    }
    [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,PreserveSig=false)]
    internal static extern void SHCreateItemFromParsingName(string path,nint context,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)]out DesktopView.IShellItem item);
    [ComImport,Guid("000214E6-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder {
        void ParseDisplayName(nint owner,nint context,[MarshalAs(UnmanagedType.LPWStr)]string name,nint eaten,out nint id,nint attributes);
        void EnumObjects();void BindToObject();void BindToStorage();
        void CompareIDs();void CreateViewObject();void GetAttributesOf();
        void GetUIObjectOf(nint owner,uint count,[In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=1)]nint[] ids,
            ref Guid iid,nint reserved,[MarshalAs(UnmanagedType.Interface)]out IContextMenu context);
    }
    [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false)]
    static extern void SHGetDesktopFolder([MarshalAs(UnmanagedType.Interface)]out IShellFolder folder);
    [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false)]
    static extern void SHBindToParent(nint absolute,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellFolder folder,out nint child);

    [ComImport,Guid("96E5AE6D-6AE1-4B1C-900C-C6480EAA8828"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IResultsFolder {
        void AddItem();
        [PreserveSig] int AddIDList(nint absolute,out nint child);
    }
    [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,PreserveSig=false)]
    static extern void SHParseDisplayName(string name,nint context,out nint id,uint attrs,nint result);
    [ComImport,Guid("71F96385-DDD6-48D3-A0C1-AE06E8B055FB")]
    class ExplorerBrowser {}
    [ComImport,Guid("DFD3B6B5-C10C-4BE9-85F6-A66969F402F6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IExplorerBrowser {
        void Initialize(nint parent,ref Native.RectI bounds,nint settings);
        [PreserveSig] int Destroy();
        void SetRect();void SetPropertyBag();void SetEmptyText();void SetFolderSettings();
        void Advise();void Unadvise();void SetOptions(uint options);void GetOptions();
        void BrowseToIDList();void BrowseToObject();void FillFromObject(nint data,uint flags);void RemoveAll();
        void GetCurrentView(ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IFolderView view);
    }
    [ComImport,Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView {
        void GetCurrentViewMode();void SetCurrentViewMode();
        void GetFolder(ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellFolder folder);
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern nint CreateWindowEx(int ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint module,nint param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);

    // IResultsFolder needs a live view. Keep this invisible Shell view alive
    // until the menu closes, including during callbacks from Shell extensions.
    sealed class TileView:IDisposable {
        nint host;
        IExplorerBrowser? browser;
        IFolderView? view;
        IShellFolder? folder;
        bool opened;
        internal IShellFolder Open(){
            host=CreateWindowEx(0x08000080,"STATIC","",0x80000000,0,0,10,10,0,0,0,0);
            if(host==0)throw new InvalidOperationException("无法创建菜单宿主。");
            browser=(IExplorerBrowser)new ExplorerBrowser();
            var bounds=new Native.RectI{R=10,B=10};
            browser.Initialize(host,ref bounds,0);opened=true;
            browser.SetOptions(0x89);
            browser.FillFromObject(0,512); // EBF_NODROPTARGET
            var iid=typeof(IFolderView).GUID;
            browser.GetCurrentView(ref iid,out view);
            iid=typeof(IShellFolder).GUID;
            view.GetFolder(ref iid,out folder);
            return folder;
        }
        public void Dispose(){
            if(folder!=null)Marshal.ReleaseComObject(folder);
            if(view!=null)Marshal.ReleaseComObject(view);
            if(browser!=null){
                if(opened)browser.Destroy();
                Marshal.ReleaseComObject(browser);
            }
            if(host!=0)DestroyWindow(host);
        }
    }

    // Direct siblings (including a mapped directory) need neither an enumeration
    // of the desktop nor a temporary Explorer view. Resolve each original name
    // in its own folder, including the .lnk itself.
    static IContextMenu FolderMenu(string[] paths,nint hwnd){
        nint absolute=0;
        IShellFolder? folder=null;
        var ids=new nint[paths.Length];
        try{
            SHParseDisplayName(paths[0],0,out absolute,0,0);
            var iid=typeof(IShellFolder).GUID;
            SHBindToParent(absolute,ref iid,out folder,out ids[0]);
            for(int i=1;i<paths.Length;i++)
                folder.ParseDisplayName(0,0,Path.GetFileName(paths[i]),0,out ids[i],0);
            if(ids.Any(id=>id==0))throw new InvalidOperationException("无法完整读取选中的项目。");
            iid=typeof(IContextMenu).GUID;
            folder.GetUIObjectOf(hwnd,(uint)ids.Length,ids,ref iid,0,out var menu);
            return menu;
        }finally{
            if(folder!=null)Marshal.ReleaseComObject(folder);
            // Only ids[0] is borrowed from the absolute PIDL.
            for(int i=1;i<ids.Length;i++)Marshal.FreeCoTaskMem(ids[i]);
            Marshal.FreeCoTaskMem(absolute);
        }
    }

    // A tile may contain equal names from unrelated directories. Give every
    // original item a unique child PIDL in one temporary Shell results folder.
    static IContextMenu TileMenu(string[] paths,nint hwnd,IShellFolder folder){
        var ids=new nint[paths.Length];
        try{
            var results=(IResultsFolder)folder;
            for(int i=0;i<paths.Length;i++){
                nint absolute=0;
                try{
                    SHParseDisplayName(paths[i],0,out absolute,0,0);
                    if(absolute==0||results.AddIDList(absolute,out ids[i])!=0||ids[i]==0)
                        throw new InvalidOperationException("无法完整读取选中的格内项目。");
                }finally{Marshal.FreeCoTaskMem(absolute);}
            }
            var iid=typeof(IContextMenu).GUID;
            folder.GetUIObjectOf(hwnd,(uint)ids.Length,ids,ref iid,0,out var menu);
            return menu;
        }finally{foreach(var id in ids)Marshal.FreeCoTaskMem(id);}
    }

    // Public, personal and virtual items are siblings in the desktop view.
    // Ask for a single menu covering every original child, or fail as a unit.
    static IContextMenu DesktopMenu(string[] paths,nint hwnd){
        var pending=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<paths.Length;i++)pending.Add(paths[i],i);
        var roots=Files.Roots().Select(Platform.TrimEnd).ToArray();
        var ids=new nint[paths.Length];
        try{
            DesktopView.WithView(view=>{
                view.ItemCount(2,out int count);
                for(int i=0;i<count&&pending.Count!=0;i++){
                    nint id=0;
                    try{
                        if(view.Item(i,out id)!=0||id==0)throw new InvalidOperationException("桌面项目正在变化。");
                        var path=DesktopSnapshot.ItemPath(null,id,roots);
                        if(!pending.TryGetValue(path,out int index))continue;
                        pending.Remove(path);
                        ids[index]=id;id=0;
                    }finally{Marshal.FreeCoTaskMem(id);}
                }
                if(pending.Count!=0)throw new InvalidOperationException("选中的桌面项目已变化。");
                return true;
            });
            SHGetDesktopFolder(out var desktop);
            try{
                var iid=typeof(IContextMenu).GUID;
                desktop.GetUIObjectOf(hwnd,(uint)ids.Length,ids,ref iid,0,out var menu);
                return menu;
            }finally{Marshal.ReleaseComObject(desktop);}
        }finally{foreach(var id in ids)Marshal.FreeCoTaskMem(id);}
    }
    [DllImport("user32.dll")] static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] static extern uint TrackPopupMenuEx(nint menu,uint flags,int x,int y,nint owner,nint args);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    static bool showing;
    internal static bool Showing=>showing||pending?.Released==true;
    static bool Extended=>(Keyboard.Modifiers&ModifierKeys.Shift)!=0;

    // Keep Shell extensions on one STA with its own message pump. The UI never
    // synchronously waits for QueryContextMenu, including on a cold first click.
    static readonly Lazy<Task<Dispatcher>> Worker=new(()=>{
        var ready=new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sta=new Thread(()=>{
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }){IsBackground=true,Name="栖格 Windows 菜单"};
        sta.SetApartmentState(ApartmentState.STA);sta.Start();
        return ready.Task;
    });
    static bool Local(string path)=>path.Length>=3&&path[1]==':'&&
        new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Fixed;
    internal static async Task<bool> WarmAsync(){
        if(Worker.IsValueCreated)return true;
        try{
            var dispatcher=await Worker.Value;
            return await dispatcher.InvokeAsync(()=>{
                string link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"栖格桌面.lnk");
                string entry=Local(link)&&File.Exists(link)?link:Native.Exe;
                return Local(entry)&&Build(entry,0,default)>0;
            },DispatcherPriority.Background);
        }catch(Exception){return false;}
    }

    // One short-lived menu at most. A changing selection, Shift state or
    // clipboard can change both the list of commands and their enabled state.
    sealed class Request {
        internal readonly IconCard Card;
        readonly string[] paths;
        readonly nint hwnd;
        readonly bool extended;
        readonly uint clipboard;
        internal readonly Task<Popup?> Ready;
        internal bool Released;
        internal readonly bool Hover;
        volatile bool cancelled;
        internal Request(IconCard card,string[] paths,nint hwnd,bool hover){
            Card=card;this.paths=paths;this.hwnd=hwnd;
            extended=Extended;clipboard=GetClipboardSequenceNumber();
            Hover=hover;Ready=Load();
        }
        internal bool Matches(IconCard card,string[] items,nint owner)=>
            card==Card&&hwnd==owner&&extended==Extended&&clipboard==GetClipboardSequenceNumber()&&
            paths.SequenceEqual(items)&&!Ready.IsFaulted&&!(Ready.Status==TaskStatus.RanToCompletion&&Ready.Result==null);
        async Task<Popup?> Load(){
            var dispatcher=await Worker.Value;
            return await dispatcher.InvokeAsync(()=>{
                if(cancelled||Hover&&!Local(paths[0]))return null;
                return new Popup(paths,hwnd,extended,rename:true);
            });
        }
        internal async void Cancel(){
            cancelled=true;
            try{(await Ready)?.Release();}catch(Exception){/* Discard abandoned Shell queries. */}
        }
    }
    static Request? pending;
    static DispatcherTimer? expire;
    static void Clear(){
        expire?.Stop();
        pending?.Cancel();
        pending=null;
    }
    static Request Prepare(IconCard card,string[] paths,nint hwnd,bool hover){
        if(pending==null||!pending.Matches(card,paths,hwnd)){
            Clear();
            pending=new Request(card,paths,hwnd,hover);
        }
        expire??=Timer(4000,Clear);
        expire.Stop();expire.Start();
        return pending;
    }
#if QIGE_CHECKS
    internal static Action<bool>? CheckPrepared;
    internal static async Task<bool> CheckHover(IconCard card,Window owner){
        var request=Prepare(card,new[]{card.Path},Native.Handle(owner),true);
        return (await request.Ready)?.Valid==true&&pending==request;
    }
    // Only the isolated --verify child enters this path. Track returns a
    // command ID, which is always discarded, even if someone clicks the menu.
    internal static async Task<(bool ok,string detail)> CheckNativePopup(TileWindow tile){
        var card=tile.Cards.Single();
        var hwnd=Native.Handle(tile);
        Native.GetWindowThreadProcessId(hwnd,out var pid);
        if(hwnd==0||pid!=Platform.GetCurrentProcessId()||!tile.IsVisible)
            return (false,"测试窗口不可用");
        var elapsed=Stopwatch.StartNew();
        if(!await CheckHover(card,tile))return (false,"原生菜单预取失败");
        long preload=elapsed.ElapsedMilliseconds;
        var request=Prepare(card,new[]{card.Path},hwnd,false);
        var popup=await request.Ready;
        if(request!=pending||popup==null)return (false,"预取项已失效");
        pending=null;expire?.Stop();showing=true;
        try{
            var origin=card.PointToScreen(new Point(card.ActualWidth,card.ActualHeight/2));
            (bool ok,string detail) result=(false,"未展示");
            tile.WithMenu(()=>result=popup.Observe(new Native.Pt((int)origin.X,(int)origin.Y)));
            return (result.ok,$"预取 {preload} ms，{result.detail}");
        }finally{popup.Release();showing=false;}
    }
#endif

    internal static void Bind(IconCard card,Window owner,Func<string[]> selection){
        DispatcherTimer? dwell=null;
        void StopHover(){dwell?.Stop();dwell=null;}
        void Cancel(object sender,RoutedEventArgs e){
            StopHover();
            if(pending?.Card==card)Clear();
        }
        card.MouseLeave+=Cancel;card.Unloaded+=Cancel;
        card.PreviewMouseLeftButtonDown+=(s,e)=>{
            StopHover();
            if(pending?.Released==true)Clear();
        };
        card.IsVisibleChanged+=(_,_)=>{if(!card.IsVisible&&pending?.Card==card)Clear();};
        card.MouseEnter+=(_,_)=>{
            if(Showing||Mouse.Captured!=null||Mouse.LeftButton==MouseButtonState.Pressed||
               !Platform.Absolute(card.Path)||card.Path[1]!=':')return;
            StopHover();
            dwell=Timer(85,()=>{
                StopHover();
                if(!card.IsMouseOver||!card.IsVisible||Showing||Mouse.Captured!=null||
                   Mouse.LeftButton==MouseButtonState.Pressed||Mouse.RightButton==MouseButtonState.Pressed)return;
                var hwnd=Native.Handle(owner);
                // Do not call selection() here. Even pointer hover over a
                // previously unselected item must preserve the user's group.
                if(hwnd==0)return;
                var paths=card.Marked&&owner is TileWindow tile?tile.SelectedPaths():new[]{card.Path};
                // A hover must not enumerate the desktop or unrelated folders.
                if(paths.Length==0||paths.Length>16||paths.Any(p=>!Platform.Absolute(p)||
                    Path.GetDirectoryName(p)!=Path.GetDirectoryName(card.Path)))return;
                Prepare(card,paths,hwnd,true);
            });
            dwell.Start();
        };
        card.MouseRightButtonDown+=(_,e)=>{
            StopHover();
            if(showing||e.LeftButton==MouseButtonState.Pressed)return;
            e.Handled=true;
            if(pending?.Released==true)Clear();
            var hwnd=Native.Handle(owner);
            if(hwnd==0)return;
            var paths=selection();
            if(paths.Length!=0)Prepare(card,paths,hwnd,false);
        };
        card.MouseRightButtonUp+=async (_,e)=>{
            e.Handled=true;
            if(Showing||e.LeftButton==MouseButtonState.Pressed||!Native.GetCursorPos(out var point))return;
            var hwnd=Native.Handle(owner);
            if(hwnd==0)return;
            var paths=selection();
            if(paths.Length==0)return;
            var foreground=GetForegroundWindow();
#if QIGE_CHECKS
            var previous=pending;
#endif
            var request=Prepare(card,paths,hwnd,false);
            request.Released=true;
            Popup? popup;
            try{
                popup=await request.Ready;
                // A mapped drive may have been skipped by the local-only
                // hover request just as a real click arrived.
                if(request==pending&&request.Hover&&popup==null){
                    request=Prepare(card,paths,hwnd,false);
                    request.Released=true;
                    popup=await request.Ready;
                }
            }
            catch(Exception ex){
                if(request!=pending)return;
                Clear();ReportError(ex,paths.Length);return;
            }
            if(request!=pending)return; // Leave, unload or expiry owns disposal.
            pending=null;expire?.Stop();
            if(popup==null)return;
            showing=true;
            try{
                if(!card.IsVisible||!card.Marked||Native.Handle(owner)!=hwnd||!paths.SequenceEqual(selection()))return;
#if QIGE_CHECKS
                if(CheckPrepared!=null){CheckPrepared(previous==request&&popup.Valid);return;}
#endif
                if(GetForegroundWindow()!=foreground||Keyboard.IsKeyDown(Key.Escape))return;
                uint command=0;
                void Show()=>command=popup.Track(point);
                if(owner is TileWindow tile)tile.WithMenu(Show);else Show();
                if(command!=0&&await popup.Execute(command,point)&&owner is TileWindow pane){
                    // A native folder view normally opens the edit box. Our menu
                    // lives on another STA, so start editing on the real tile
                    // after TrackPopupMenu and the foreground/menu guards clear.
                    QueueRename(pane,card,hwnd,paths);
                }
            }catch(Exception ex){ReportError(ex,paths.Length);}
            finally{popup.Release();showing=false;}
        };
    }
    static void QueueRename(TileWindow pane,IconCard card,nint hwnd,string[] paths){
        pane.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
            if(!Showing&&card.IsVisible&&card.Marked&&Native.Handle(pane)==hwnd&&
               pane.SelectedPaths().SequenceEqual(paths))pane.BeginItemRename(card);
        }));
    }
    static void ReportError(Exception ex,int count){
        Store.Log(ex);
        if(ex is IOException){Warn(ex.Message);return;}
        Warn(count>1?"无法为全部选中项目打开或执行系统菜单，请检查选择后重试。":"无法打开或执行系统菜单，请检查项目是否仍然存在。");
    }

    internal static int Build(string path,nint hwnd,Native.Pt point)=>Build(new[]{path},hwnd,point);
    internal static int Build(string[] paths,nint hwnd,Native.Pt point){
        if(paths.Length==0)return 0;
        using var popup=new Popup(paths,hwnd,hwnd!=0&&Extended);
        if(hwnd!=0&&popup.Invoke(popup.Track(point),point,out _) is {} transfer)
            FileClipboard.Publish(hwnd,paths,transfer);
        return popup.Count;
    }
#if QIGE_CHECKS
    internal static bool CheckClipboardCommands(string[] paths){
        using var popup=new Popup(paths,0,false);
        return popup.HasTransfers();
    }
    internal static bool CheckRenameCommand(string[] paths){
        using var popup=new Popup(paths,0,false,rename:true);
        return popup.RenameCommand()!=0;
    }
    internal static async Task CheckRenameSelection(TileWindow tile,IconCard card){
        var paths=new[]{card.Path};
        var hwnd=Native.Handle(tile);
        var worker=await Worker.Value;
        var popup=await worker.InvokeAsync(()=>new Popup(paths,hwnd,false,rename:true));
        try{
            uint id=await worker.InvokeAsync(popup.RenameCommand);
            if(id!=0&&await popup.Execute(id,default))QueueRename(tile,card,hwnd,paths);
        }finally{popup.Release();}
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }
#endif
    sealed class Popup:IDisposable {
        readonly Dispatcher apartment=Dispatcher.CurrentDispatcher;
        readonly string[] paths;
        readonly nint hwnd,menu;
        readonly IContextMenu context;
        readonly IContextMenu2? v2;
        readonly IContextMenu3? v3;
        readonly TileView tileView=new();
        readonly bool canRename;
        DesktopView.IShellItem? item;
        internal readonly int Count;
#if QIGE_CHECKS
        [DllImport("user32.dll")] static extern int GetMenuItemCount(nint hMenu);
        [DllImport("user32.dll")] static extern uint GetMenuItemID(nint hMenu,int position);
        internal bool HasTransfers(){
            var verbs=new HashSet<FileClipboard.Transfer>();
            int n=GetMenuItemCount(menu);
            for(int i=0;i<n;i++){
                uint id=GetMenuItemID(menu,i);
                if(id>0&&id<=Count&&FileClipboard.ForVerb(Verb(id-1)) is {} transfer)verbs.Add(transfer);
            }
            return verbs.Count==2;
        }
        internal uint RenameCommand(){
            uint command=0;
            for(int i=0,n=GetMenuItemCount(menu);i<n;i++){
                uint id=GetMenuItemID(menu,i);
                if(id>0&&id<=Count&&IsRename(Verb(id-1))){
                    if(command!=0)return 0;
                    command=id;
                }
            }
            return command;
        }
        [DllImport("user32.dll",EntryPoint="PostMessageW")] static extern bool PostMessage(nint owner,uint msg,nint w,nint l);
        [DllImport("user32.dll")] static extern bool EndMenu();
        internal bool Valid=>Count>0&&GetMenuItemCount(menu)>0;
        Action<int,nint,nint>? observe;
        internal (bool ok,string detail) Observe(Native.Pt point){
            const int InitPopup=0x117,EnterIdle=0x121,CancelMode=0x1f;
            long init=-1,idle=-1;
            var watch=Stopwatch.StartNew();
            observe=(msg,w,l)=>{
                if(msg==InitPopup&&w==menu&&init<0)init=watch.ElapsedMilliseconds;
                if(msg==EnterIdle&&w==2&&init>=0&&idle<0){
                    idle=watch.ElapsedMilliseconds;
                    EndMenu(); // The owner thread closes only its own active menu.
                }
                if(msg==CancelMode)EndMenu();
            };
            // Fallback for extensions which never let the menu become idle.
            // Recheck process ownership before posting to avoid a recycled HWND.
            using var timeout=new System.Threading.Timer(_=>{
                Native.GetWindowThreadProcessId(hwnd,out var pid);
                if(pid==Platform.GetCurrentProcessId())PostMessage(hwnd,CancelMode,0,0);
            },null,400,150);
            try{
                uint returned=Track(point);
                string idleTime=idle<0?"定时关闭":$"WM_ENTERIDLE {idle} ms";
                return (init>=0&&returned==0,$"WM_INITMENUPOPUP {init} ms，{idleTime}，返回值 {returned}，未执行命令");
            }finally{observe=null;}
        }
#endif
        internal Popup(string[] paths,nint hwnd,bool extended,bool rename=false){
            this.paths=paths;this.hwnd=hwnd;
            canRename=rename&&paths.Length==1&&Platform.Absolute(paths[0]);
            try{
                context=Resolve();
                menu=CreatePopupMenu();
                if(menu==0)throw new InvalidOperationException("系统菜单创建失败。");
                const uint CanRename=0x10,ItemMenu=0x80,ExtendedVerbs=0x100,AsyncVerbState=0x400;
                int hr=context.QueryContextMenu(menu,0,1,0x7fff,ItemMenu|AsyncVerbState|
                    (extended?ExtendedVerbs:0)|(canRename?CanRename:0));
                Marshal.ThrowExceptionForHR(hr);
                Count=hr&0xffff;
                v3=context as IContextMenu3;
                if(v3==null)v2=context as IContextMenu2;
            }catch{Dispose();throw;}
        }
        IContextMenu Resolve(){
            if(Platform.Absolute(paths[0])&&Path.GetDirectoryName(paths[0]) is string parent&&
                paths.All(p=>Platform.Absolute(p)&&Path.GetDirectoryName(p)==parent))
                return FolderMenu(paths,hwnd);
            if(paths.Length==1){
                var iid=typeof(DesktopView.IShellItem).GUID;
                SHCreateItemFromParsingName(paths[0],0,ref iid,out item);
                var handler=new Guid("3981E225-F559-11D3-8E3A-00C04F6837D5");
                iid=typeof(IContextMenu).GUID;
                item.BindToHandler(0,ref handler,ref iid,out var single);
                return single;
            }
#if !QIGE_VIRTUAL
            var roots=Files.Roots();
            if(paths.All(p=>TileFiles.AtDesktop(p,roots)))return DesktopMenu(paths,hwnd);
#endif
            // Grouped desktop items can be absent from the live desktop view.
            // Resolve the whole mixed selection from the originals instead.
            return TileMenu(paths,hwnd,tileView.Open());
        }
        // Track the native HMENU on the actual owner's input thread. Forward
        // callbacks synchronously: DRAWITEMSTRUCT pointers expire on return.
        // Every extension call, command and release stays on the creating STA.
        internal uint Track(Native.Pt point){
            nint Forward(nint h,int msg,nint w,nint l,ref bool handled){
#if QIGE_CHECKS
                observe?.Invoke(msg,w,l);
#endif
                if(msg is not (0x117 or 0x2b or 0x2c or 0x120))return 0;
                if((msg==0x2b||msg==0x2c)&&w!=0)return 0;
                if(v3==null&&(v2==null||msg==0x120))return 0;
                nint result=0;
                handled=apartment.Invoke(()=>v3!=null?v3.HandleMenuMsg2((uint)msg,w,l,out result)==0:
                    v2!.HandleMenuMsg((uint)msg,w,l)==0);
                if(v3==null&&handled&&msg!=0x117)result=1;
                return result;
            }
            var source=HwndSource.FromHwnd(hwnd);
            if(source==null||source.IsDisposed)return 0;
            if(GetForegroundWindow()!=hwnd)Native.SetForegroundWindow(hwnd);
            source.AddHook(Forward);
            // Skip the fade for this popup only, without changing a system setting.
            const uint ReturnCommand=0x100,RightButton=2,NoAnimation=0x4000;
            try{return TrackPopupMenuEx(menu,ReturnCommand|RightButton|NoAnimation,point.X,point.Y,hwnd,0);}
            finally{if(!source.IsDisposed)source.RemoveHook(Forward);}
        }
        // Ask the actual menu for the canonical verb. IDs vary by item, and
        // matching translated captions could mistake "Copy as path" for Copy.
        string? Verb(uint offset){
            if(!paths.All(Platform.Absolute))return null;
            const int capacity=260;
            const uint unicode=4,ansi=0;
            nint text=Marshal.AllocHGlobal(2*(capacity+1));
            try{
                foreach(uint kind in new[]{unicode,ansi}){
                    Marshal.WriteInt16(text,0);
                    if(context.GetCommandString(offset,kind,0,text,capacity)!=0)continue;
                    Marshal.WriteInt16(text,kind==unicode?2*capacity:capacity,0);
                    var verb=kind==unicode?Marshal.PtrToStringUni(text):Marshal.PtrToStringAnsi(text);
                    if(!string.IsNullOrEmpty(verb))return verb;
                }
                return null;
            }finally{Marshal.FreeHGlobal(text);}
        }
        bool IsRename(string? verb)=>canRename&&string.Equals(verb,"rename",StringComparison.OrdinalIgnoreCase);
        internal async Task<bool> Execute(uint selected,Native.Pt point){
            bool rename=false;
            var transfer=await apartment.InvokeAsync(()=>Invoke(selected,point,out rename));
            // Back on the real owner's dispatcher. Do not depend on a temporary
            // Shell view or delayed OLE callback to render the clipboard.
            if(transfer.HasValue)FileClipboard.Publish(hwnd,paths,transfer.Value);
            return rename;
        }
        internal FileClipboard.Transfer? Invoke(uint selected,Native.Pt point,out bool rename){
            rename=false;
            if(selected!=0&&selected<=Count){
                string? verb=Verb(selected-1);
                if(IsRename(verb)){rename=true;return null;}
                if(FileClipboard.ForVerb(verb) is {} transfer)return transfer;
                var offset=(nint)(selected-1);
                var cmd=new Command{size=Marshal.SizeOf<Command>(),mask=0x20004000,owner=hwnd,
                    show=1,verb=offset,verbW=offset,point=point};
                Marshal.ThrowExceptionForHR(context.InvokeCommand(ref cmd));
            }
            return null;
        }
        internal void Release()=>apartment.InvokeAsync(Dispose,DispatcherPriority.Send);
        public void Dispose(){
            if(menu!=0)DestroyMenu(menu);
            if(context!=null)Marshal.ReleaseComObject(context);
            if(item!=null)Marshal.ReleaseComObject(item);
            tileView.Dispose();
        }
    }
}

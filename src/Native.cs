using Microsoft.Win32;
namespace QiGe;

internal static class Native {
    [StructLayout(LayoutKind.Sequential)] internal struct Pt {public int X,Y; public Pt(int x,int y){X=x;Y=y;}}
    [StructLayout(LayoutKind.Sequential)] internal struct RectI {
        public int L,T,R,B;
        public readonly int W=>R-L;
        public readonly int H=>B-T;
        public readonly bool Contains(Pt p)=>p.X>=L&&p.X<R&&p.Y>=T&&p.Y<B;
    }
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out RectI rect);
    [DllImport("user32.dll")] internal static extern nint WindowFromPoint(Pt pt);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Pt pt);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(nint hwnd,int command);
    [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd,uint type);
    [DllImport("user32.dll")] internal static extern nint GetWindow(nint hwnd,uint rel);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern nint FindWindowEx(nint parent,nint child,string? name,string? title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(nint hwnd,StringBuilder s,int n);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(nint hwnd,int id,uint mod,uint vk);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd,int id);
    [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern nint GetShellWindow();
    [DllImport("user32.dll")] internal static extern nint SetCapture(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
    [DllImport("user32.dll")] internal static extern nint SendMessage(nint hwnd,uint msg,nint wp,nint lp);
    [DllImport("user32.dll")] internal static extern bool ScreenToClient(nint hwnd,ref Pt pt);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
    internal static nint Handle(Window w)=>new WindowInteropHelper(w).Handle;
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    static extern nint GetStyle(nint hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]
    static extern nint SetStyle(nint hwnd,int index,nint value);
    const int ExStyle=-20,ToolWindow=0x80,AppWindow=0x40000;
    // Apply before the first Show. Interactive tiles still need activation
    // for renaming, mouse capture and the native Shell menu.
    internal static void DesktopWindow(nint hwnd,bool passThrough=false){
        var style=(GetStyle(hwnd,ExStyle)|ToolWindow)&~AppWindow;
        if(passThrough)style|=0x08000020; // NOACTIVATE | TRANSPARENT
        SetStyle(hwnd,ExStyle,style);
    }
    internal static bool IsDesktopTool(nint hwnd)=>(GetStyle(hwnd,ExStyle)&(ToolWindow|AppWindow))==ToolWindow;
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")]
    static extern nint SendMessageTimeout(nint handle,uint msg,nint wp,nint lp,uint flags,uint timeout,out nint result);
    internal static string TileStatus(){
        if(!File.Exists(Store.Config))return "No saved layout";
        var profile=Store.Read(Store.Config);
        var expected=profile.Tiles;
        var glass=new HashSet<nint>();
        nint bg=0;
        while((bg=FindWindowEx(0,bg,null,"栖格背景"))!=0&&glass.Add(bg)){}
        int native=0,contained=0,items=0;
        int aligned=0,frosted=expected.Count(t=>profile.FrostedOf(t)&&profile.OpacityOf(t)>0);
        var found=new HashSet<nint>();int visible=0,placed=0,tools=0;
        var positions=new List<string>();
        foreach(var tile in expected){
            nint w=0;
            while((w=FindWindowEx(0,w,null,"栖格 • "+tile.Title))!=0){
                if(found.Contains(w))continue;
                GetWindowThreadProcessId(w,out var pid);
                try{
                    using var owner=Process.GetProcessById((int)pid);
                    if(!Profile.Eq(owner.MainModule?.FileName??"",Exe))continue;
                }catch(Exception){continue;}
                found.Add(w);
                if(IsWindowVisible(w)&&!IsIconic(w)){
                    visible++;
                    if(IsDesktopTool(w))tools++;
                    if(GetWindowRect(w,out var r)&&r.W>0&&r.H>0&&Forms.Screen.AllScreens.Any(s=>
                            s.WorkingArea.IntersectsWith(new System.Drawing.Rectangle(r.L,r.T,r.W,r.H)))){
                            placed++;
                            var area=Forms.Screen.FromHandle(w).WorkingArea;
                            var scale=GetDpiForWindow(w)/96d;
                            positions.Add($"({Math.Round((r.L-area.Left)/scale)},{Math.Round((r.T-area.Top)/scale)})");
                            nint overlay=0;
                            while((overlay=FindWindowEx(0,overlay,null,"栖格原生视图 • "+tile.Title))!=0){
                                if(!IsWindowVisible(overlay)||GetWindow(overlay,4)!=w)continue;
                                GetWindowThreadProcessId(overlay,out var panePid);
                                if(panePid!=pid)continue;
                                var control=FindWindowEx(overlay,0,"ExplorerBrowserControl",null);
                                var defview=control!=0?FindWindowEx(control,0,"SHELLDLL_DefView",null):0;
                                var list=defview!=0?FindWindowEx(defview,0,"SysListView32",null):0;
                                if(list==0||!IsWindowVisible(list))continue;
                                native++;
                                if(GetWindowRect(overlay,out var inner)&&inner.L>=r.L&&inner.T>=r.T+TileWindow.Bar*scale-1&&
                                   inner.R<=r.R&&inner.B<=r.B&&IsDesktopTool(overlay))contained++;
                                if(SendMessageTimeout(list,0x1004,0,0,2,300,out var count)!=0)items+=(int)count;
                            }
                            var below=DesktopNeighbour(w,2,pid);
                            if(profile.FrostedOf(tile)&&profile.OpacityOf(tile)>0&&glass.Contains(below)&&
                                IsWindowVisible(below)&&GetWindowRect(below,out var backdrop)&&
                                r.L==backdrop.L&&r.T==backdrop.T&&r.R==backdrop.R&&r.B==backdrop.B){
                                GetWindowThreadProcessId(below,out var glassPid);
                                if(glassPid==pid)aligned++;
                            }
                        }
                }
                break;
            }
        }
        return $"Tiles = {expected.Count} Visible = {visible} OnScreen = {placed}\nPositions = {string.Join(" ",positions)}\n"+
            $"NativeViews = {native} Contained = {contained} Items = {items}\n"+
            $"Frosted = {frosted} AlignedBackdrops = {aligned}\nToolTiles = {tools}/{visible}";
    }
    internal static string ClassName(nint hwnd) {var s=new StringBuilder(128);GetClassName(hwnd,s,128);return s.ToString();}
    internal static nint DesktopHost(){
        nint prog=GetShellWindow();
        if(prog!=0 && FindWindowEx(prog,0,"SHELLDLL_DefView",null)!=0 && IsWindowVisible(prog)) return prog;
        nint worker=0;
        while((worker=FindWindowEx(0,worker,"WorkerW",null))!=0)
            if(IsWindowVisible(worker)&&FindWindowEx(worker,0,"SHELLDLL_DefView",null)!=0) return worker;
        return 0;
    }
    // Explorer can put a hidden per-thread IME window immediately above
    // Progman during Show Desktop. Never use it as a Z-order anchor, or try
    // to displace it on every poll. Visible candidate windows stay in place.
    internal static bool SkipInputWindow(bool visible,string name)=>
        !visible&&name is "IME" or "MSCTFIME UI";
    internal static nint DesktopNeighbour(nint hwnd,uint direction,uint tileProcess=0){
        for(int i=0;i<128;i++){
            hwnd=GetWindow(hwnd,direction);
            if(hwnd==0||IsWindowVisible(hwnd))return hwnd;
            // Activating a WPF tool window can insert its invisible owner
            // or an input-method helper directly between the tile and glass.
            GetWindowThreadProcessId(hwnd,out var owner);
            if(owner!=0&&owner==(tileProcess!=0?tileProcess:(uint)Platform.GetCurrentProcessId()))continue;
            if(!SkipInputWindow(false,ClassName(hwnd)))return hwnd;
        }
        return 0;
    }
    // Only the tiles and their optional backdrops are in this band.
    // Progman stays below normal windows on this desktop. Use our own HWNDs
    // as insertion anchors instead of trusting the permissions/lifetime of
    // whichever application currently happens to sit above the desktop.
    internal static bool ArrangeDesktop(nint host,List<nint> band,out int error){
        const uint placeOnly=0x0213; // NOSIZE | NOMOVE | NOACTIVATE | NOOWNERZORDER
        const int previous=3,next=2; // GW_HWNDPREV, GW_HWNDNEXT
        error=0;
        if(host==0||!IsWindow(host)){error=1400;return false;}
        if(band.Count==0)return true;
        bool InPlace(){
            nint below=host;
            for(int i=band.Count-1;i>=0;i--){
                if(band[i]==0||DesktopNeighbour(below,previous)!=band[i])return false;
                below=band[i];
            }
            return true;
        }
        if(InPlace())return true;
        var anchor=band[0];
        if(anchor==0||!IsWindow(anchor)){error=1400;return false;}
        const int bottom=1; // HWND_BOTTOM
        // A new or returning icon can be inserted under an existing tile
        // without moving that tile. Stop at the first unrelated window.
        nint prior=DesktopNeighbour(host,previous);
        for(int i=0;i<band.Count&&prior!=0&&prior!=anchor&&band.Contains(prior);i++)
            prior=DesktopNeighbour(prior,previous);
        bool anchored=prior==anchor;
        // Prefer the existing neighbour. Moving an active tile to HWND_BOTTOM
        // as a probe can momentarily place it behind the desktop.
        if(!anchored&&prior!=0&&IsWindow(prior)&&SetWindowPos(anchor,prior,0,0,0,0,placeOnly))
            anchored=true;
        if(!anchored&&GetWindow(host,next)==0&&host==GetShellWindow()){
            var original=DesktopNeighbour(anchor,previous);
            if(SetWindowPos(anchor,bottom,0,0,0,0,placeOnly)){
                anchored=DesktopNeighbour(host,previous)==anchor;
                if(!anchored&&original!=0&&IsWindow(original))
                    SetWindowPos(anchor,original,0,0,0,0,placeOnly);
            }
        }
        if(!anchored){
            // On a WorkerW desktop the bottom may be behind the wallpaper.
            // Re-read the neighbour after any race, never use NULL (HWND_TOP).
            prior=DesktopNeighbour(host,previous);
            for(int i=0;i<band.Count&&prior!=0&&band.Contains(prior);i++)prior=DesktopNeighbour(prior,previous);
            if(prior==0||!IsWindow(prior)){error=1400;return false;}
            if(!SetWindowPos(anchor,prior,0,0,0,0,placeOnly)){error=Marshal.GetLastWin32Error();return false;}
        }
        for(int i=1;i<band.Count;i++){
            var hwnd=band[i];
            if(DesktopNeighbour(anchor,next)!=hwnd&&!SetWindowPos(hwnd,anchor,0,0,0,0,placeOnly)){
                error=Marshal.GetLastWin32Error();return false;
            }
            anchor=hwnd;
        }
        return InPlace();
    }
    internal static bool Running(string name){
        var procs=Process.GetProcessesByName(name);
        try {return procs.Any(p=>p.SessionId==Session);}
        finally {foreach(var p in procs)p.Dispose();}
    }
    static readonly int Session=Process.GetCurrentProcess().SessionId;
    internal static bool Tencent=>SessionApps.Now().Organizer;
    internal static bool Wallpaper=>Running("wallpaper32")||Running("wallpaper64");
    internal static string Exe=>Forms.Application.ExecutablePath;
    internal static void Launch(string args)=>Process.Start(new ProcessStartInfo(Exe,args){ UseShellExecute=false });
    internal static void Open(string path){
        try {
            if(path.StartsWith("::{")&&path.EndsWith("}",StringComparison.Ordinal)&&Guid.TryParse(path.Substring(2),out _)){
                Process.Start(new ProcessStartInfo("explorer.exe","shell:"+path){UseShellExecute=false});return;
            }
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }
        catch(Exception ex){ Warn("无法打开项目，请检查路径或关联程序。\n"+ex.Message); }
    }
    internal static void Reveal(string path){
        try {Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+path+"\""){UseShellExecute=false});}
        catch(Exception ex){Warn(ex.Message);}
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string MenuRoot=@"Software\Classes\DesktopBackground\shell\QiGe.Desktop.Settings";
    const string QuitRoot=@"Software\Classes\DesktopBackground\shell\QiGe.Desktop.Quit";
    const string StartupName="QiGe.Desktop";
    internal static string StartupCmd=>"\""+Exe+"\" --startup";
    internal static string MenuCmd=>"\""+Exe+"\" --settings";
    internal static string QuitCmd=>"\""+Exe+"\" --quit";
    internal static bool IsStartup=>Has(RunKey,StartupName,StartupCmd);
    const string DesktopMenu=@"Software\Classes\DesktopBackground\shell\QiGe.Desktop";
    internal static bool HasMenu=>Has(DesktopMenu+@"\command","","\""+Exe+"\" --toggle-organize")&&
        Has(DesktopMenu+@".Wallpaper\command","","\""+Exe+"\" --clean");
    static bool Has(string key,string name,string val){
        using var k=Registry.CurrentUser.OpenSubKey(key);
        return string.Equals(k?.GetValue(name) as string,val,StringComparison.OrdinalIgnoreCase);
    }
    internal static void Startup(bool on){
        using var k=Registry.CurrentUser.CreateSubKey(RunKey);
        if(on) k.SetValue(StartupName,StartupCmd);
        else if(IsStartup)k.DeleteValue(StartupName,false);
    }
    internal static void RemoveLegacyMenu(){
        RemoveEntry(MenuRoot,MenuCmd);
        RemoveEntry(QuitRoot,QuitCmd);
    }
    static void RemoveEntry(string root,string cmd){
        if(Has(root+@"\command","",cmd)) {
            using(var command=Registry.CurrentUser.OpenSubKey(root+@"\command",true))command?.DeleteValue("",false);
            using(var k=Registry.CurrentUser.OpenSubKey(root,true)){
                k?.DeleteSubKey("command",false);
                k?.DeleteValue("",false); k?.DeleteValue("Icon",false);
            }
            Registry.CurrentUser.DeleteSubKey(root,false);
        }
    }
}

// Only the desktop folder view is queried. No Explorer process writes or synthetic input.
internal static class DesktopView {
    const uint NoIcons=0x1000;
    [ComImport,Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellWindows {
        void Types();void Info();void Names();void Invoke(); // IDispatch
        void Count();void Item();void Enum();void Register();void RegisterPending();void Revoke();void OnNavigate();void OnActivated();
        [PreserveSig] int FindWindowSW([In,MarshalAs(UnmanagedType.Struct)]ref object loc,
            [In,MarshalAs(UnmanagedType.Struct)]ref object root,int cls,out int hwnd,int opt,
            [MarshalAs(UnmanagedType.IDispatch)]out object disp);
    }
    [ComImport,Guid("6D5140C1-7436-11CE-8034-00AA006009FA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider {
        void QueryService(ref Guid sid,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IShellBrowser browser);
    }
    [ComImport,Guid("000214E2-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser {
        void GetWindow();void Help();void InsertMenus();void SetMenu();void RemoveMenus();void Status();
        void Modeless();void Translate();void Browse();void GetStream();void GetControl();void SendControl();
        void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }
    [ComImport,Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IFolderView2 {
        void GetMode();void SetMode();void GetFolder();
        [PreserveSig] int Item(int index,out nint pidl);
        void ItemCount(uint flags,out int count);void Items();
        void Marked();void Focused();
        [PreserveSig] int GetItemPosition(nint pidl,out Native.Pt position);
        [PreserveSig] int GetSpacing(out Native.Pt spacing);
        void DefaultSpacing();void AutoArrange();void Select();[PreserveSig] int SelectPos(uint count,
            [In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=0)] nint[] pidls,
            [In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=0)] Native.Pt[] points,uint flags);
        void SetGroup();void GetGroup();void SetProp();void GetProp();void Tile();void Extended();void SetText();
        void SetCurrentFolderFlags(uint mask,uint flags);
        void GetCurrentFolderFlags(out uint flags);
        [PreserveSig] int GetSortColumnCount(out int count);
        void SetSort();
        [PreserveSig] int GetSortColumns([Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=1)] SortColumn[] columns,int count);
        [PreserveSig] int GetItem(int index,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellItem? item);
        void VisibleItem();void SelectedItem();
        void Selection();void SelectionState();void InvokeVerb();void SetModeAndSize();
        void GetViewModeAndIconSize(out int mode,out int pixels);
    }
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItem {
        void BindToHandler(nint context,ref Guid handler,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out ShellMenu.IContextMenu menu);
        void GetParent();
        [PreserveSig] int GetDisplayName(uint form,out nint name);
    }
    internal static T WithView<T>(Func<IFolderView2,T> use){
        var server=Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"),true)!;
        var windows=(IShellWindows)Activator.CreateInstance(server)!;
        object? disp=null,view=null;
        IShellBrowser? browser=null;
        try{
            object zero=0,empty=null!;
            var hr=windows.FindWindowSW(ref zero,ref empty,8,out var hwnd,1,out disp);
            if(hr!=0||disp==null||hwnd==0)throw new InvalidOperationException("找不到系统桌面，请先确认资源管理器运行正常。");
            var serviceId=new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
            var iid=typeof(IShellBrowser).GUID;
            ((IServiceProvider)disp).QueryService(ref serviceId,ref iid,out browser);
            browser.QueryActiveShellView(out view);
            return use((IFolderView2)view);
        }finally{
            // Release only these acquisitions. Interface casts share their RCW.
            if(view!=null)Marshal.ReleaseComObject(view);
            if(browser!=null)Marshal.ReleaseComObject(browser);
            if(disp!=null)Marshal.ReleaseComObject(disp);
            Marshal.ReleaseComObject(windows);
        }
    }
    internal static DesktopMetrics Metrics(IFolderView2 view,uint flags){
        view.GetViewModeAndIconSize(out _,out var size);
        int dpi=(int)Native.GetDpiForWindow(Native.DesktopHost());
        if(dpi<96||dpi>768)dpi=96;
        if(size<16||size>256)size=48;
        if(view.GetSpacing(out var spacing)!=0)spacing=default;
        return DesktopMetrics.FromShell(size,dpi,spacing.X,spacing.Y,flags);
    }
    internal static DesktopMetrics? TryReadMetrics(){
        try {
            return WithView(v=>{v.GetCurrentFolderFlags(out var flags);return Metrics(v,flags);});
        }catch(Exception e)when(e is COMException or InvalidOperationException or InvalidCastException or InvalidComObjectException){
            return null;
        }
    }
    internal static DesktopMetrics ReadMetrics()=>TryReadMetrics()??DesktopMetrics.Default;
    [StructLayout(LayoutKind.Sequential)]
    internal struct SortColumn { public Guid Format;public uint Id;public int Direction; }
    internal static nint IconList(){
        var host=Native.DesktopHost();
        if(host==0)return 0;
        var view=Native.FindWindowEx(host,0,"SHELLDLL_DefView",null);
        var list=view==0?0:Native.FindWindowEx(view,0,"SysListView32",null);
        if(list==0)return 0;
        Native.GetWindowThreadProcessId(list,out var owner);
        Native.GetWindowThreadProcessId(Native.GetShellWindow(),out var explorer);
        return explorer!=0&&explorer==owner?list:0;
    }
    [DllImport("gdi32.dll")] static extern nint CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("user32.dll")] static extern int GetWindowRgn(nint hwnd,nint region);
    [DllImport("user32.dll")] static extern int SetWindowRgn(nint hwnd,nint region,bool redraw);
    static int RegionKind(nint list){
        var r=CreateRectRgn(0,0,0,0);
        if(r==0)throw new InvalidOperationException("无法检查桌面图标显示区域。");
        try{return GetWindowRgn(list,r);}
        finally{DeleteObject(r);}
    }
    internal static bool IsClipped(nint list)=>list!=0&&RegionKind(list)==1; // NULLREGION
    // Recovery only. Current releases do not acquire or change the desktop list.
    internal static bool RestoreClippedList(nint list,uint pid){
        if(!Native.IsWindow(list))return true;
        Native.GetWindowThreadProcessId(list,out var current);
        if(pid!=current||Native.ClassName(list)!="SysListView32")return true;
        if(IconList()!=list)return false;
        // Always undo our clip, including when the user has left icons off.
        if(IsClipped(list)&&SetWindowRgn(list,0,true)==0)return false;
        return RestoreList(list,pid);
    }
    internal static bool RestoreList(nint list,uint pid){
        if(!Native.IsWindow(list))return true;
        Native.GetWindowThreadProcessId(list,out var current);
        if(pid!=current||Native.ClassName(list)!="SysListView32")return true;
        if(Native.IsWindowVisible(list))return true;
        if(IconList()!=list)return false;
        if(LegacyHidden())return true; // User turned off desktop icons during the session.
        Native.ShowWindow(list,4); // SW_SHOWNOACTIVATE
        return Native.IsWindowVisible(list);
    }
    // Only a recovery record from a pre-0.4.17 build can change this flag.
    internal static bool LegacyHidden(bool? set=null)=>WithView(fv=>{
        if(set.HasValue)fv.SetCurrentFolderFlags(NoIcons,set.Value?NoIcons:0);
        fv.GetCurrentFolderFlags(out var flags);
        return (flags&NoIcons)!=0;
    });
}

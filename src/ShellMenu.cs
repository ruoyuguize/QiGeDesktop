namespace QiGe;

// Resolve the original shell item (including .lnk and virtual desktop objects).
// Explorer supplies the verbs and owner-drawn submenus. Never resolve a link to its target.
internal static class ShellMenu {
    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IContextMenu {
        [PreserveSig] int QueryContextMenu(nint menu,uint index,uint first,uint last,uint flags);
        [PreserveSig] int InvokeCommand(ref Command info);
        void GetCommandString();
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
        void ParseDisplayName();void EnumObjects();void BindToObject();void BindToStorage();
        void CompareIDs();void CreateViewObject();void GetAttributesOf();
        void GetUIObjectOf(nint owner,uint count,[In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=1)]nint[] ids,
            ref Guid iid,nint reserved,[MarshalAs(UnmanagedType.Interface)]out IContextMenu context);
    }
    [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false)]
    static extern void SHGetDesktopFolder([MarshalAs(UnmanagedType.Interface)]out IShellFolder folder);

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
    static bool showing;
    internal static bool Showing=>showing;
    internal static void Show(Window owner,string path)=>Show(owner,new[]{path});
    internal static void Show(Window owner,string[] paths){
        if(showing||paths.Length==0||!Native.GetCursorPos(out var point))return;
        showing=true;
        try{Build(paths,Native.Handle(owner),point);}
        catch(Exception e){
            Store.Log(e);
            Warn(paths.Length>1?"无法为全部选中项目打开或执行系统菜单，请检查选择后重试。":"无法打开或执行系统菜单，请检查项目是否仍然存在。");
        }
        finally{showing=false;}
    }
    internal static int Build(string path,nint hwnd,Native.Pt point)=>Build(new[]{path},hwnd,point);
    internal static int Build(string[] paths,nint hwnd,Native.Pt point){
        if(paths.Length==0)return 0;
        using var tileView=new TileView();
        DesktopView.IShellItem? item=null;
        IContextMenu? context=null;
        nint menu=0;
        try{
            if(paths.Length==1){
                var iid=typeof(DesktopView.IShellItem).GUID;
                SHCreateItemFromParsingName(paths[0],0,ref iid,out item);
                var handler=new Guid("3981E225-F559-11D3-8E3A-00C04F6837D5");
                iid=typeof(IContextMenu).GUID;
                item.BindToHandler(0,ref handler,ref iid,out context);
            }else{
                var roots=Files.Roots();
                context=paths.All(p=>TileFiles.AtDesktop(p,roots))?DesktopMenu(paths,hwnd):TileMenu(paths,hwnd,tileView.Open());
            }
            menu=CreatePopupMenu();
            if(menu==0)throw new InvalidOperationException("系统菜单创建失败。");
            var extended=hwnd!=0&&(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
            int hr=context.QueryContextMenu(menu,0,1,0x7fff,extended?0x100u:0);
            Marshal.ThrowExceptionForHR(hr);
            if(hwnd==0)return hr&0xffff; // Read-only diagnostic: no popup, no command.
            var v3=context as IContextMenu3;
            var v2=context as IContextMenu2;
            nint Forward(nint h,int msg,nint w,nint l,ref bool handled){
                if(msg is not (0x117 or 0x2b or 0x2c or 0x120))return 0;
                if((msg==0x2b||msg==0x2c)&&w!=0)return 0;
                nint result=0;
                if(v3!=null)handled=v3.HandleMenuMsg2((uint)msg,w,l,out result)==0;
                else if(v2!=null&&msg!=0x120){
                    handled=v2.HandleMenuMsg((uint)msg,w,l)==0;
                    if(handled&&msg!=0x117)result=1;
                }
                return result;
            }
            var source=HwndSource.FromHwnd(hwnd);
            if(source==null)return 0;
            uint selected;
            Native.SetForegroundWindow(hwnd);
            source.AddHook(Forward);
            try{selected=TrackPopupMenuEx(menu,0x102,point.X,point.Y,hwnd,0);}
            finally{if(!source.IsDisposed)source.RemoveHook(Forward);}
            if(selected!=0&&selected<=(hr&0xffff)){
                var offset=(nint)(selected-1);
                var cmd=new Command{size=Marshal.SizeOf<Command>(),mask=0x20004000,owner=hwnd,
                    show=1,verb=offset,verbW=offset,point=point};
                Marshal.ThrowExceptionForHR(context.InvokeCommand(ref cmd));
            }
            return hr&0xffff;
        }finally{
            if(menu!=0)DestroyMenu(menu);
            if(context!=null)Marshal.ReleaseComObject(context);
            if(item!=null)Marshal.ReleaseComObject(item);
        }
    }
}

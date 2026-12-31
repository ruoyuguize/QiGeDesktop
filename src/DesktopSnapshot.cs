namespace QiGe;

internal sealed record DesktopGlyph(string Path,string Name,int X,int Y);

// Only the active Explorer desktop view is sampled. A partial enumeration is
// never usable as a replacement for the native desktop.
internal static class DesktopSnapshot {
    const uint AllView=0x2, NormalDisplay=0, AbsoluteParsing=0x80028000, FileSystemPath=0x80058000;

    [DllImport("user32.dll")]
    static extern bool ClientToScreen(nint window,ref Native.Pt point);
    [DllImport("shell32.dll",ExactSpelling=true)]
    static extern int SHGetNameFromIDList(nint pidl,uint form,out nint name);

    // GetItemPosition uses view coordinates. Explorer's desktop list spans the
    // virtual screen, whose origin can be to the left of or above the primary.
    // ClientToScreen works on hidden windows too. The app is per-monitor V2.
    static (nint Window,int X,int Y) Origin(){
        var host=Native.DesktopHost();
        if(host==0)throw new InvalidOperationException("系统桌面尚未就绪。");
        var view=Native.FindWindowEx(host,0,"SHELLDLL_DefView",null);
        if(view==0)throw new InvalidOperationException("找不到桌面视图。");
        var window=Native.FindWindowEx(view,0,"SysListView32",null);
        if(window==0)window=view;
        Native.Pt point=default;
        if(!ClientToScreen(window,ref point))throw new InvalidOperationException("无法读取桌面坐标。");
        return (window,point.X,point.Y);
    }

    internal static string? ParsingName(nint pidl)=>Name(null,pidl,AbsoluteParsing);
    static string? Name(DesktopView.IShellItem? item,nint pidl,uint form){
        nint ptr=0;
        try{
            // The desktop is the namespace root, so its child PIDLs are also
            // desktop-absolute. Use that path when GetItem is unsupported.
            int hr=item==null?SHGetNameFromIDList(pidl,form,out ptr):item.GetDisplayName(form,out ptr);
            return hr==0&&ptr!=0?Marshal.PtrToStringUni(ptr):null;
        }finally{Marshal.FreeCoTaskMem(ptr);}
    }
    internal static string ItemPath(DesktopView.IShellItem? item,nint pidl,string[] roots){
        string? parsing=Name(item,pidl,AbsoluteParsing);
        if(parsing!=null&&parsing.StartsWith("shell:",StringComparison.OrdinalIgnoreCase))parsing=parsing.Substring(6);
        if(parsing!=null&&parsing.StartsWith("::",StringComparison.Ordinal)&&Guid.TryParse(parsing.Substring(2),out var id))
            return "::"+id.ToString("B").ToUpperInvariant();
        // Preserve the actual .lnk path, independent of extension visibility.
        // Do not resolve the link target or use localized labels as identities.
        string? path=Name(item,pidl,FileSystemPath)??parsing;
        if(path!=null&&!string.IsNullOrWhiteSpace(path)&&Platform.Absolute(path)){
            path=Platform.TrimEnd(Path.GetFullPath(path));
            string? parent=Path.GetDirectoryName(path);
            if(parent!=null&&roots.Any(root=>Profile.Eq(root,parent)))return path;
        }
        throw new InvalidOperationException("桌面上存在无法安全识别的项目。");
    }
    static DesktopGlyph ReadItem(DesktopView.IFolderView2 view,int index,string[] roots,int x,int y){
        nint pidl=0;
        DesktopView.IShellItem? item=null;
        try{
            if(view.Item(index,out pidl)!=0||pidl==0||view.GetItemPosition(pidl,out var pt)!=0)
                throw new InvalidOperationException("无法读取桌面图标的位置。");
            var iid=typeof(DesktopView.IShellItem).GUID;
            view.GetItem(index,ref iid,out item);
            var path=ItemPath(item,pidl,roots);
            string? label=Name(item,pidl,NormalDisplay);
            if(string.IsNullOrWhiteSpace(label))label=Files.Title(path);
            return new DesktopGlyph(path,label!,checked(x+pt.X),checked(y+pt.Y));
        }finally{
            Marshal.FreeCoTaskMem(pidl);
            if(item!=null)Marshal.ReleaseComObject(item);
        }
    }
    // Windows can leave the sort-column list empty on a manually arranged
    // desktop. Also compare a few real item positions and identities. Rotate
    // the middle sample so that changes confined to one column are not missed.
    internal static bool ArrangementChanged(DesktopView.IFolderView2 view,DesktopGlyph[] old,int cursor){
        if(old.Length==0)return false;
        var origin=Origin();
        var roots=Files.Roots();
        foreach(var i in new[]{0,old.Length-1,old.Length/2,cursor%old.Length}.Distinct()){
            nint id=0;
            try{
                if(view.Item(i,out id)!=0||id==0||view.GetItemPosition(id,out var pt)!=0)return true;
                var g=old[i];
                if(pt.X+origin.X!=g.X||pt.Y+origin.Y!=g.Y||!Profile.Eq(ItemPath(null,id,roots),g.Path))return true;
            }finally{Marshal.FreeCoTaskMem(id);}
        }
        return false;
    }
    internal static DesktopView.SortColumn? SortKey(DesktopView.IFolderView2 view){
        if(view.GetSortColumnCount(out int n)!=0||n<=0||n>16)return null;
        var keys=new DesktopView.SortColumn[n];
        return view.GetSortColumns(keys,n)==0?keys[0]:null;
    }
    internal static bool Reordered(DesktopGlyph[] before,DesktopGlyph[] after){
        if(before.Length!=after.Length||before.Length==0)return false;
        var previous=before.ToDictionary(g=>g.Path,StringComparer.OrdinalIgnoreCase);
        bool moved=false;
        for(int i=0;i<after.Length;i++){
            var g=after[i];
            if(!previous.TryGetValue(g.Path,out var p))return false;
            if(g.X!=p.X||g.Y!=p.Y||!Profile.Eq(before[i].Path,g.Path))moved=true;
        }
        return moved;
    }
    // Pure wallpaper needs the identity of each desktop item, not its
    // position, display label or shortcut target. A desktop child PIDL is
    // already absolute. Acquire an IShellItem only for names that need it.
    static string ReadPath(DesktopView.IFolderView2 view,int index,string[] roots){
        nint pidl=0;
        DesktopView.IShellItem? item=null;
        try{
            if(view.Item(index,out pidl)!=0||pidl==0)
                throw new InvalidOperationException("无法读取桌面图标的路径。");
            try{return ItemPath(null,pidl,roots);}
            catch(InvalidOperationException){
                var iid=typeof(DesktopView.IShellItem).GUID;
                if(view.GetItem(index,ref iid,out item)!=0||item==null)throw;
                return ItemPath(item,pidl,roots);
            }
        }finally{
            Marshal.FreeCoTaskMem(pidl);
            if(item!=null)Marshal.ReleaseComObject(item);
        }
    }
    internal static string[] ReadPaths()=>ReadAll<string>(
        (view,index,roots,_,_)=>ReadPath(view,index,roots),path=>path);
    internal static DesktopGlyph[] Read()=>ReadAll<DesktopGlyph>(ReadItem,glyph=>glyph.Path);
    // A read-only inspection can coincide with an Explorer sort or a view
    // update. Discard the incomplete enumeration, never merge two snapshots.
    // Only use this on a worker or in the separate diagnostic process.
    internal static T Stable<T>(Func<T> read){
        for(int attempt=0;;attempt++){
            try{return read();}
            catch(InvalidOperationException)when(attempt<2){Thread.Sleep(45*(attempt+1));}
        }
    }
    static T[] ReadAll<T>(Func<DesktopView.IFolderView2,int,string[],int,int,T> read,Func<T,string> identity){
        try{
            return DesktopView.WithView(view=>{
                var origin=Origin();
                view.ItemCount(AllView,out int count);
                if(count<0)throw new InvalidOperationException("桌面项目数量异常。");
                var roots=Files.Roots().Select(Platform.TrimEnd).ToArray();
                var items=new T[count];
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for(int i=0;i<count;i++){
                    var item=read(view,i,roots,origin.X,origin.Y);
                    if(!seen.Add(identity(item)))throw new InvalidOperationException("桌面图标列表正在变化。");
                    items[i]=item;
                }
                view.ItemCount(AllView,out int after);
                if(after!=count||Origin()!=origin)throw new InvalidOperationException("桌面布局已变化，请稍后重试。");
                return items;
            });
        }catch(Exception ex) when(ex is COMException or InvalidCastException or InvalidComObjectException or
                                    ArgumentException or OverflowException or IOException or UnauthorizedAccessException){
            throw new InvalidOperationException("无法完整读取 Windows 桌面图标。",ex);
        }
    }
}

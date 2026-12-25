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

    static string? Name(DesktopView.IShellItem? item,nint pidl,uint form){
        nint ptr=0;
        try{
            // The desktop is the namespace root, so its child PIDLs are also
            // desktop-absolute. Use that path when GetItem is unsupported.
            int hr=item==null?SHGetNameFromIDList(pidl,form,out ptr):item.GetDisplayName(form,out ptr);
            return hr==0&&ptr!=0?Marshal.PtrToStringUni(ptr):null;
        }finally{Marshal.FreeCoTaskMem(ptr);}
    }
    static string ItemPath(DesktopView.IShellItem? item,nint pidl,string[] roots){
        string? parsing=Name(item,pidl,AbsoluteParsing);
        if(parsing!=null&&parsing.StartsWith("shell:",StringComparison.OrdinalIgnoreCase))parsing=parsing[6..];
        if(parsing!=null&&parsing.StartsWith("::",StringComparison.Ordinal)&&Guid.TryParse(parsing.AsSpan(2),out var id))
            return "::"+id.ToString("B").ToUpperInvariant();
        // Preserve the actual .lnk path, independent of extension visibility.
        // Do not resolve the link target or use localized labels as identities.
        string? path=Name(item,pidl,FileSystemPath)??parsing;
        if(!string.IsNullOrWhiteSpace(path)&&Path.IsPathFullyQualified(path)){
            path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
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
            return new DesktopGlyph(path,label,checked(x+pt.X),checked(y+pt.Y));
        }finally{
            Marshal.FreeCoTaskMem(pidl);
            if(item!=null)Marshal.ReleaseComObject(item);
        }
    }
    internal static DesktopGlyph[] Read(){
        try{
            return DesktopView.WithView(view=>{
                var origin=Origin();
                view.ItemCount(AllView,out int count);
                if(count<0)throw new InvalidOperationException("桌面项目数量异常。");
                var roots=Files.Roots().Select(Path.TrimEndingDirectorySeparator).ToArray();
                var glyphs=new DesktopGlyph[count];
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for(int i=0;i<count;i++){
                    var glyph=ReadItem(view,i,roots,origin.X,origin.Y);
                    if(!seen.Add(glyph.Path))throw new InvalidOperationException("桌面图标列表正在变化。");
                    glyphs[i]=glyph;
                }
                view.ItemCount(AllView,out int after);
                if(after!=count||Origin()!=origin)throw new InvalidOperationException("桌面布局已变化，请稍后重试。");
                return glyphs;
            });
        }catch(Exception ex) when(ex is COMException or InvalidCastException or InvalidComObjectException or
                                    ArgumentException or OverflowException or IOException or UnauthorizedAccessException){
            throw new InvalidOperationException("无法完整读取 Windows 桌面图标。",ex);
        }
    }
}

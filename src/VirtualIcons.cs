#if QIGE_VIRTUAL
using System.Reflection;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
namespace QiGe;

// Publish membership to the desktop view. Never cover or clip icon cells.
// No substitute desktop, wallpaper window, global input handler or file move.
internal sealed class VirtualIcons:IDisposable {
    const string Library="QiGeIconView65.dll";
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern nint LoadLibraryEx(string file,nint reserved,uint flags);
    [DllImport(Library,ExactSpelling=true)] static extern nint QiGeListen(nint list,nint ticket);
    [DllImport(Library,ExactSpelling=true)] static extern int QiGeDisplayReady(nint list,nint ticket);
    [DllImport(Library,ExactSpelling=true)] static extern void QiGeStopDisplay(nint list,nint ticket,nint link);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern nint GetProp(nint window,string key);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(nint window,string key,nint value);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern nint RemoveProp(nint window,string key);
    [DllImport("user32.dll")] static extern int GetWindowRgn(nint window,nint region);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern nint SendMessageTimeout(
        nint window,uint message,nint w,nint l,uint flags,uint timeout,out nuint result);
    [DllImport("gdi32.dll")] static extern nint CreateRectRgn(int l,int t,int r,int b);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern void SHChangeNotify(uint kind,uint flags,string path,nint reserved);

    static readonly Lazy<nint> module=new(()=>{
        var expected=typeof(VirtualIcons).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a=>a.Key=="QiGeDisplayHash")?.Value;
        var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Library);
        using var stream=File.OpenRead(file);
        using var sha=SHA256.Create();
        if(expected?.Length!=64||!Profile.Eq(expected,BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")))
            throw new InvalidDataException("桌面显示组件校验失败。");
        var h=LoadLibraryEx(file,0,0x900);
        if(h==0)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return h;
    });
    const string Key="QiGe.Virtual0517.";
    nint ticket,list,link;
    bool enabled,disposed,attached,dirty,clean,hideArrows;
    int failures;
    uint sequence;
    MemoryMappedFile? payload;
    HashSet<string> grouped=new(StringComparer.OrdinalIgnoreCase);
    internal string Status{get;private set;}="正在检查系统桌面。";
    static HashSet<string> Members(Profile profile){
        var roots=Files.Roots();
        return profile.Tiles.Where(t=>!t.Mapped).SelectMany(t=>t.Paths)
            .Where(p=>TileFiles.AtDesktop(p,roots)&&TileFiles.Exists(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
    internal void Start(nint handle)=>ticket=handle;
    internal void Retry(){failures=0;dirty=true;}
    internal void Update(Profile profile,bool active,bool pure=false){
        if(disposed||ticket==0)return;
        var next=Members(profile);
        // Keep the complete list for this session only. Previously detached
        // paths are no longer visible to IFolderView. A new item on the
        // desktop while clean is handled by Poll, including namespace icons.
        if(pure&&clean)next.UnionWith(grouped);
        clean=pure;
        dirty|=!next.SetEquals(grouped);
        grouped=next;
        hideArrows=active&&!clean&&profile.ArrowsOff;
        enabled=active&&(clean||hideArrows||grouped.Count!=0);
        if(!enabled)failures=0;
        Poll();
    }
    internal void ShowDesktop(){
        if(!attached||clean||!enabled||disposed||ticket==0)return;
        // A short-lived hint only. The view thread checks native focus,
        // selection, editing and mouse state before clearing a stale focus.
        SetProp(ticket,Key+"ShowDesktop",unchecked((nint)(uint)(Platform.GetTickCount64()|1)));
    }
    // Each revision gets its own immutable section. It disappears after
    // the last handle closes, even if the process is terminated.
    void Publish(){
        if(grouped.Count>8192||grouped.Any(p=>p.Length==0||p.Length>32768||p.Contains('\0')))
            throw new InvalidDataException("分组列表超出支持范围。");
        string text=grouped.Count==0?"":string.Join("\0",grouped)+"\0";
        if(text.Length>1048576)throw new InvalidDataException("分组列表过长。");
        var rev=++sequence;
        var label=FormattableString.Invariant($@"Local\QiGe.Virtual0517.{unchecked((uint)ticket)}.{rev}");
        var map=MemoryMappedFile.CreateNew(label,4L+text.Length*2L,MemoryMappedFileAccess.ReadWrite);
        try{
            using(var output=map.CreateViewStream())
            using(var writer=new BinaryWriter(output,Encoding.Unicode)){
                writer.Write(text.Length);
                writer.Write(Encoding.Unicode.GetBytes(text));
            }
            if(!SetProp(ticket,Key+"Revision",(nint)rev))throw new IOException("无法更新桌面分组。");
        }catch{map.Dispose();throw;}
        var previous=payload;
        payload=map;dirty=false;
        previous?.Dispose();
    }
    static int Kind(nint hwnd){
        var r=CreateRectRgn(0,0,0,0);
        if(r==0)return -1;
        try{return GetWindowRgn(hwnd,r);}finally{DeleteObject(r);}
    }
    void Release(){
        if(attached)QiGeStopDisplay(list,ticket,link);
        if(ticket!=0){
            RemoveProp(ticket,Key+"Revision");
            RemoveProp(ticket,Key+"HideArrows");
            RemoveProp(ticket,Key+"ShowDesktop");
        }
        payload?.Dispose();payload=null;
        list=link=0;attached=false;dirty=true;
    }
    internal void Poll(){
        if(disposed||ticket==0)return;
        try{
            var current=DesktopView.IconList();
            if(!enabled||current!=list||!Native.IsWindowVisible(current)){
                if(attached)Release();
                if(!enabled||current==0||!Native.IsWindowVisible(current)){
                    Status=enabled?"等待 Windows 显示桌面图标。":"已还原原生图标。";return;
                }
            }
            if(clean){
                // LVM_GETITEMCOUNT has no pointers and does not access files.
                if(SendMessageTimeout(current,0x1004,0,0,2,80,out var visibleCount)!=0&&visibleCount>0){
                    foreach(var path in DesktopSnapshot.ReadPaths())dirty|=grouped.Add(path);
                }
                if(grouped.Count==0){Status="纯净壁纸模式 · 当前桌面已清空显示。";return;}
            }
            if(!attached){
                if(failures>=3){Status="桌面视图不支持虚拟收纳，已恢复图标。暂停后恢复整理可重试。";return;}
                if(Kind(current)!=0){Status="桌面已有裁剪设置，保留原生图标。";return;}
                _=module.Value;
                list=current;
                link=QiGeListen(list,ticket);
                if(link==0){Status="等待桌面准备就绪。";return;}
                attached=true;dirty=true;
                // Trigger a single layout notification to establish the
                // view thread's recovery timer, including folder-only groups.
                var first=grouped.FirstOrDefault(p=>!p.StartsWith("::")&&TileFiles.Exists(p));
                SHChangeNotify(0x2000,0x2005,first??Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),0);
            }
            if(hideArrows){
                if(GetProp(ticket,Key+"HideArrows")==0)SetProp(ticket,Key+"HideArrows",1);
            }else if(GetProp(ticket,Key+"HideArrows")!=0)RemoveProp(ticket,Key+"HideArrows");
            if(dirty)Publish();
            int alive=QiGeDisplayReady(list,ticket);
            if(alive<0){
                if(alive==-2)failures++;
                Release();Status="桌面视图已变更，已请求还原图标。";return;
            }
            if(alive==0){Status="等待资源管理器确认可自动还原。";return;}
            if(link!=0){UnhookWinEvent(link);link=0;}
            if((long)GetProp(ticket,Key+"Applied")!=sequence){Status="正在更新桌面分组。";return;}
            failures=0;
            var count=(long)GetProp(ticket,Key+"Count");
            Status=clean?$"纯净壁纸模式 · 已暂时隐藏 {count} 个桌面项目。":
                $"已虚拟收纳 {count} 项。入格项目不参与桌面排序和拖放。";
        }catch(Exception ex){
            if(attached)Release();
            if(Status!=ex.Message)Store.Log(ex);
            Status=ex.Message;
        }
    }
#if QIGE_INSTALLED
    internal static bool WaitForRelease(){
        // Explorer releases its view asynchronously after the last QiGe window closes.
        for(int attempt=0;attempt<60;attempt++){
            var list=DesktopView.IconList();
            if(list==0||GetProp(list,Key+"Ready")==0)return true;
            Thread.Sleep(100);
        }
        return false;
    }
#endif
    internal static string Inspect(DesktopGlyph[] icons){
        var hwnd=DesktopView.IconList();
        var paths=File.Exists(Store.Config)?Members(Store.Read(Store.Config)):new HashSet<string>();
        paths.IntersectWith(Files.Desktop(false).Concat(paths.Where(p=>p.StartsWith("::")).ToArray()));
        int residual=icons.Count(g=>paths.Contains(g.Path));
        var owner=GetProp(hwnd,Key+"Ready");
        var held=owner==0?0:(long)GetProp(owner,Key+"Count");
        var missing=Files.Desktop(false).Except(paths,StringComparer.OrdinalIgnoreCase)
            .Except(icons.Select(i=>i.Path),StringComparer.OrdinalIgnoreCase).Count();
        return $"Virtual region={Kind(hwnd)} grouped={paths.Count} detached={held} residual={residual} loose={icons.Length-residual} missingLoose={missing}";
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;Release();
    }
}
#endif

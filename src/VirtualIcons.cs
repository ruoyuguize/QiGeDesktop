#if QIGE_VIRTUAL
using System.Reflection;
using System.Security.Cryptography;
namespace QiGe;

// Limit the presentation to cells that Explorer assigned to grouped paths.
// No substitute desktop, wallpaper window, global input handler or file move.
internal sealed class VirtualIcons:IDisposable {
    const string Library="QiGeIconDisplay.dll";
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern nint LoadLibraryEx(string file,nint reserved,uint flags);
    [DllImport(Library,ExactSpelling=true)] static extern nint QiGeListen(nint list,nint ticket);
    [DllImport(Library,ExactSpelling=true)] static extern int QiGeDisplayReady(nint list,nint ticket);
    [DllImport(Library,ExactSpelling=true)] static extern int QiGeDisplayRegion(nint list,nint ticket,nint region);
    [DllImport(Library,ExactSpelling=true)] static extern void QiGeStopDisplay(nint list,nint ticket,nint link);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern int GetWindowRgn(nint window,nint region);
    [DllImport("gdi32.dll")] static extern nint CreateRectRgn(int l,int t,int r,int b);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool PtInRegion(nint region,int x,int y);
    [DllImport("gdi32.dll")] static extern int CombineRgn(nint result,nint a,nint b,int mode);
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
    nint ticket,list,link;
    bool enabled,disposed,dirty,applied,attached;
    int sample;
    DesktopGlyph[] last=Array.Empty<DesktopGlyph>();
    HashSet<string> grouped=new(StringComparer.OrdinalIgnoreCase);
    internal string Status{get;private set;}="正在检查系统桌面。";
    static HashSet<string> Members(Profile profile)=>profile.Tiles.Where(t=>!t.Mapped)
        .SelectMany(t=>t.Paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
    internal void Start(nint handle)=>ticket=handle;
    internal void Update(Profile profile,bool active){
        if(disposed||ticket==0)return;
        grouped=Members(profile);
        enabled=active&&grouped.Count!=0;
        dirty=true;
        Poll();
    }
    static int Kind(nint hwnd){
        var r=CreateRectRgn(0,0,0,0);
        if(r==0)return -1;
        try{return GetWindowRgn(hwnd,r);}finally{DeleteObject(r);}
    }
    void Release(){
        if(attached)QiGeStopDisplay(list,ticket,link);
        list=link=0;applied=attached=false;
        last=Array.Empty<DesktopGlyph>();dirty=true;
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
            if(!attached){
                if(Kind(current)!=0){Status="检测到已有桌面显示区域，保留原设置。";return;}
                _=module.Value;
                list=current;
                link=QiGeListen(list,ticket);
                if(link==0){Status="暂时保留原生图标，等待桌面可用。";return;}
                attached=true;dirty=true;sample=0;
                // Ask the shell to refresh just one icon's display metadata.
                var first=grouped.FirstOrDefault(p=>DesktopStorage.Current.Personal(p)&&File.Exists(p));
                if(first!=null)SHChangeNotify(0x2000,0x2005,first,0);
            }
            int alive=QiGeDisplayReady(list,ticket);
            if(alive<0){Release();Status="显示组件已停止，保留原生图标。";return;}
            if(alive==0){Status="等待资源管理器确认可自动还原，原生图标保持可见。";return;}
            if(link!=0){UnhookWinEvent(link);link=0;}
            if(!dirty&&++sample%12!=0&&
                !DesktopView.WithView(v=>DesktopSnapshot.ArrangementChanged(v,last,sample)))return;
            var icons=DesktopSnapshot.Read();
            if(!dirty&&icons.SequenceEqual(last))return;
            if(!Native.GetWindowRect(list,out var bounds))throw new InvalidOperationException();
            var metrics=DesktopView.ReadMetrics();
            var count=Apply(icons,bounds,metrics);
            last=icons;dirty=false;
            Status=$"已虚拟收纳 {count} 项。原件留在桌面，暂停或退出即显示。";
        }catch(Exception ex){
            if(applied){QiGeDisplayRegion(list,ticket,0);applied=false;}
            dirty=true;
            if(Status!=ex.Message)Store.Log(ex);
            Status=ex.Message;
        }
    }
    int Apply(DesktopGlyph[] icons,Native.RectI bounds,DesktopMetrics m){
        var hidden=icons.Where(g=>grouped.Contains(g.Path)).ToArray();
        if(hidden.Length==0){
            if(applied)QiGeDisplayRegion(list,ticket,0);
            applied=false;return 0;
        }
        int px=m.Pixels,dx=Math.Max(0,(m.StepX-px)/2),dy=Math.Max(1,m.Dpi/48);
        var r=CreateRectRgn(0,0,bounds.W,bounds.H);
        if(r==0)throw new InvalidOperationException("无法创建桌面显示区域。");
        try{
            foreach(var icon in hidden){
                int x=icon.X-bounds.L-dx,y=icon.Y-bounds.T-dy;
                var cell=CreateRectRgn(x,y,x+m.StepX,y+m.StepY);
                if(cell==0)throw new InvalidOperationException("无法读取图标区域。");
                try{if(CombineRgn(r,r,cell,4)<=1)throw new InvalidOperationException("桌面显示范围异常，已保留图标。");}
                finally{DeleteObject(cell);}
            }
            foreach(var icon in icons.Where(g=>!grouped.Contains(g.Path))){
                int x=icon.X-bounds.L+px/2,y=icon.Y-bounds.T+px/2;
                if(x>=0&&x<bounds.W&&y>=0&&y<bounds.H&&!PtInRegion(r,x,y))
                    throw new InvalidOperationException("图标重叠，已保留原生显示。");
            }
            if(list!=DesktopView.IconList()||QiGeDisplayRegion(list,ticket,r)==0)
                throw new InvalidOperationException("桌面图标列表正在变化，稍后重试。");
            r=0;applied=true;
            return hidden.Length;
        }finally{if(r!=0)DeleteObject(r);}
    }
    internal static string Inspect(DesktopGlyph[] icons){
        var hwnd=DesktopView.IconList();
        if(!Native.GetWindowRect(hwnd,out var bounds))return "No desktop list";
        var region=CreateRectRgn(0,0,0,0);
        try{
            int kind=GetWindowRgn(hwnd,region),radius=DesktopView.ReadMetrics().Pixels/2;
            var paths=File.Exists(Store.Config)?Members(Store.Read(Store.Config)):new HashSet<string>();
            bool Inside(DesktopGlyph g)=>kind==0||PtInRegion(region,g.X-bounds.L+radius,g.Y-bounds.T+radius);
            var cells=icons.Where(g=>paths.Contains(g.Path)).ToArray();
            var loose=icons.Except(cells).ToArray();
            return $"Virtual region={kind} grouped={cells.Length} hidden={cells.Count(g=>!Inside(g))} loose={loose.Length} visible={loose.Count(Inside)}";
        }finally{DeleteObject(region);}
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;Release();
    }
}
#endif

using Area=System.Drawing.Rectangle;
using Point=System.Drawing.Point;
namespace QiGe;

// Explorer owns the desktop. This is a single placement request for the
// files just returned to it, not a hook, a desktop refresh or a layout loop.
internal static class NativeDropPosition {
    const uint AutoArrange=1,NoIcons=0x1000,AllView=2;
    const uint PositionItem=0x80,NoTakeFocus=0x40000000;
    static readonly object gate=new();
#if QIGE_VIRTUAL
    // Explorer can re-enumerate multiple returning virtual items over several
    // passes. Keep the common fast path and allow two seconds for slower views.
    const int PlacementTimeout=3000;
    static readonly int[] RetryDelays={80,160,320,400,600,700};
#else
    const int PlacementTimeout=1500;
    static readonly int[] RetryDelays={80,160,320};
#endif
    [DllImport("user32.dll")]
    static extern bool ClientToScreen(nint window,ref Native.Pt point);

    internal static void Schedule(string[] restored,Native.Pt cursor){
        if(restored.Length==0||Application.Current is not {} app||app.Dispatcher.HasShutdownStarted)return;
        try{
            var roots=Files.Roots().Select(Platform.TrimEnd).ToArray();
            var paths=restored.Where(p=>Platform.Absolute(p)&&roots.Contains(Path.GetDirectoryName(p),StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(paths.Length==0)return;
            var stamps=paths.Select(RecycleBin.Identify).ToArray();
            var tiles=new List<Area>();
            foreach(var pane in app.Windows.OfType<TileWindow>()){
                if(pane.IsVisible&&Native.GetWindowRect(pane.Hwnd,out var box))
                    tiles.Add(new Area(box.L,box.T,box.W,box.H));
            }
            var pointer=new Point(cursor.X,cursor.Y);
            var area=Forms.Screen.FromPoint(pointer).WorkingArea;
            if(!area.Contains(pointer))return;
            var deadline=Platform.GetTickCount64()+PlacementTimeout;
            // The file can already exist while DefView is still processing
            // change notifications. Do not wait on the UI or force F5.
            var thread=new Thread(()=>{
                try{
                    foreach(var wait in RetryDelays){
                        Thread.Sleep(wait);
                        lock(gate){
                            if(app.Dispatcher.HasShutdownStarted||Platform.GetTickCount64()>deadline)return;
                            if(DesktopView.WithView(view=>TryPlace(view,roots,paths,stamps,pointer,area,tiles,deadline)))return;
                        }
                    }
                }catch(Exception e){Store.Log(e);}
            }){IsBackground=true,Name="栖格拖出位置"};
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }catch(Exception e){Store.Log(e);}
    }

    // False means Explorer has not yet enumerated this drop. Never retry a
    // placement after calling SelectAndPositionItems, even if it fails.
    static bool TryPlace(DesktopView.IFolderView2 view,string[] roots,string[] paths,RecycleBin.Stamp[] stamps,
                         Point cursor,Area area,List<Area> tiles,long deadline){
        var list=DesktopView.IconList();
        view.GetCurrentFolderFlags(out uint flags);
        Native.Pt origin=default;
        if((flags&(AutoArrange|NoIcons))!=0||list==0||!Native.IsWindowVisible(list)||!ClientToScreen(list,ref origin))return true;
        view.ItemCount(AllView,out int count);
        if(count<paths.Length)return false;
        var metrics=DesktopView.Metrics(view,flags);
        var glyphs=new DesktopGlyph[count];
        var index=paths.Select((p,i)=>(p,i)).ToDictionary(x=>x.p,x=>x.i,StringComparer.OrdinalIgnoreCase);
        var ids=new nint[paths.Length];
        try{
            for(int i=0;i<count;i++){
                if(Platform.GetTickCount64()>deadline)return true;
                nint id=0;
                try{
                    if(view.Item(i,out id)!=0||id==0||view.GetItemPosition(id,out var pt)!=0)return false;
                    string path;
                    try{path=DesktopSnapshot.ItemPath(null,id,roots);}
                    catch(InvalidOperationException){path="";} // Still reserve unknown Shell objects.
                    glyphs[i]=new DesktopGlyph(path,"",origin.X+pt.X,origin.Y+pt.Y);
                    if(!index.TryGetValue(path,out var j))continue;
                    if(ids[j]!=0)return false;
                    ids[j]=id;id=0; // retain just the matching child PIDLs
                }finally{Marshal.FreeCoTaskMem(id);}
            }
            if(ids.Any(id=>id==0))return false;
            var points=Plan(metrics,area,cursor,glyphs,paths,tiles,origin);
            if(points==null)return true;
            view.ItemCount(AllView,out int after);
            view.GetCurrentFolderFlags(out uint current);
            Native.Pt check=default;
            if(current!=flags||list!=DesktopView.IconList()||!ClientToScreen(list,ref check)||
               check.X!=origin.X||check.Y!=origin.Y||!RecycleBin.Matches(paths,stamps)||Platform.GetTickCount64()>deadline)return true;
#if QIGE_VIRTUAL
            if(count!=after)return false; // View still changing, no placement issued.
#else
            if(count!=after)return true;
#endif
            view.SelectPos((uint)ids.Length,ids,points,PositionItem|NoTakeFocus);
            return true;
        }finally{foreach(var id in ids)Marshal.FreeCoTaskMem(id);}
    }

    static Native.Pt[]? Plan(DesktopMetrics metrics,Area area,Point cursor,DesktopGlyph[] glyphs,
                             string[] paths,IEnumerable<Area> tiles,Native.Pt origin){
        if(metrics.Auto||!area.Contains(cursor)||area.Width<metrics.CardWidth||area.Height<metrics.Pixels+metrics.LabelHeight)return null;
        var grid=new DesktopGrid(metrics,area,glyphs,tiles);
        var dropped=new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);
        foreach(var icon in glyphs)
            if(!dropped.Contains(icon.Path))grid.Reserve(new Point(icon.X,icon.Y));
        var result=new Native.Pt[paths.Length];
        for(int i=0;i<paths.Length;i++){
            if(grid.Slot(cursor) is not Point pos)return null;
            grid.Reserve(pos);
            result[i]=new Native.Pt(pos.X-origin.X,pos.Y-origin.Y);
        }
        return result;
    }

#if QIGE_CHECKS
    internal static void Checks(Action<bool,string> expect){
#if QIGE_VIRTUAL
        expect(RetryDelays[0]<=80&&RetryDelays.Sum()>=2000&&RetryDelays.Sum()<PlacementTimeout,
            "虚拟拖出保留首次快速落位，并为原生视图异步恢复预留二次枚举时间");
#endif
        var metrics=DesktopMetrics.FromShell(48,96,76,100,4);
        var area=new Area(-1520,-120,760,600);
        var origin=new Native.Pt(-1520,-120);
        var icons=new[]{new DesktopGlyph(@"D:\A.lnk","A",-1506,-118),new DesktopGlyph(@"C:\A.lnk","A",-1430,-118)};
        var paths=new[]{icons[1].Path};
        var point=new Point(-1482,-94);
        var empty=Array.Empty<Area>();
        var near=Plan(metrics,area,point,icons,paths,empty,origin);
        expect(near?.Length==1&&near[0] is {X:90,Y:2},"原生拖出按完整路径避开同名图标，副屏负坐标转换为视图坐标");
        var batch=Plan(metrics,area,point,icons,paths.Concat(new[]{"B.lnk"}).ToArray(),empty,origin);
        expect(batch?.Length==2&&batch[0] is {X:90,Y:2}&&batch[1] is {X:14,Y:102},"原生多选拖出按顺序占用互不重叠的附近空位");
        var pane=Plan(metrics,area,point,icons,paths,new[]{new Area(-1444,-120,76,100)},origin);
        expect(pane?.Length==1&&pane[0] is {X:14,Y:102},"原生拖出位置避开格子区域");
        var free=Plan(metrics with{Snap=false},area,new Point(-1250,102),icons,paths,empty,origin);
        expect(free?.Length==1&&free[0] is {X:246,Y:198},"关闭网格对齐时图标中心跟随落点");
        expect(Plan(metrics with{Auto=true},area,point,icons,paths,empty,origin)==null&&
               Plan(metrics,area,point,icons,paths,new[]{area},origin)==null,
               "Windows 自动排列或当前屏没有空位时不提交位置");
    }
#endif
}

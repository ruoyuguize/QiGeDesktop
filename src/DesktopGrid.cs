using Point=System.Drawing.Point;
using Area=System.Drawing.Rectangle;
namespace QiGe;

// Explorer has one desktop image list across the virtual screen. The shell
// size is in 96-DPI units, but GetSpacing and GetItemPosition are device pixels.
internal sealed record DesktopMetrics(int Size,int Dpi,int StepX,int StepY,bool Snap,bool Auto){
    internal static readonly DesktopMetrics Default=FromShell(48,96,75,98,4);
    internal int Pixels=>(Size*Dpi+48)/96;
    internal static DesktopMetrics FromShell(int size,int dpi,int dx,int dy,uint flags){
        int px=(size*dpi+48)/96;
        if(dx<px||dx>4096)dx=px+(27*dpi+48)/96;
        if(dy<px||dy>4096)dy=px+(50*dpi+48)/96;
        return new(size,dpi,dx,dy,(flags&4)!=0,(flags&1)!=0);
    }
    internal int LabelHeight=>Math.Min(StepY-Pixels,(37*Dpi+48)/96);
    internal int CardWidth{
        get{
            int width=Math.Min(StepX,Math.Max(Pixels+8,(72*Dpi+48)/96));
            return width-(width-Pixels)%2;
        }
    }
}

internal sealed partial class Manager {
    // Remember drag results across shell refreshes during this takeover. Do
    // not serialize monitor-specific coordinates into the user's profile.
    readonly Dictionary<string,Point> dropped=new(StringComparer.OrdinalIgnoreCase);
    // Keep stationary icons in their slots, then place the grabbed icon
    // first and give the rest of the group nearby free slots in visual order.
    readonly Dictionary<string,int> dropOrder=new(StringComparer.OrdinalIgnoreCase);
    void ClearDrops(){dropped.Clear();dropOrder.Clear();}
    void PrioritizeDrop(string anchor,string[] paths){
        dropOrder.Clear();
        dropOrder[anchor]=2;
        foreach(string path in paths)
            if(!dropOrder.ContainsKey(path))dropOrder[path]=dropOrder.Count+2;
    }
    void QueueDrop(string anchor,string[] paths,Native.Pt cursor){
        PrioritizeDrop(anchor,paths);
        foreach(string path in paths)dropped[path]=new Point(cursor.X,cursor.Y);
    }
    void DropOnDesktop(Tile? from,string path,Native.Pt cursor,string[]? selection=null){
        var paths=selection??new[]{path};
        if(Complete&&!DesktopLayout.Auto&&!Config.SortsDesktop)QueueDrop(path,paths,cursor);
        if(from!=null)RemovePaths(from,paths);
        else if(Complete&&!DesktopLayout.Auto&&!Config.SortsDesktop)SyncVirtual();
    }
    DesktopGlyph[] ArrangeIcons(DesktopGlyph[] native,DesktopGlyph[] visible){
        if(!Config.SortsDesktop&&!DesktopLayout.Auto&&dropped.Count==0)return visible;
        int half=DesktopIconPixels/2;
        var paths=visible.Select(g=>g.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var path in dropped.Keys.Where(p=>!paths.Contains(p)).ToArray())dropped.Remove(path);
        var tiles=new List<Area>();
        foreach(var tile in Windows)
            if(tile.IsVisible&&Native.GetWindowRect(tile.Hwnd,out var r))tiles.Add(new(r.L,r.T,r.W,r.H));
        var screens=Forms.Screen.AllScreens;
        if(Config.SortsDesktop){
            var areas=screens.OrderByDescending(s=>s.Primary).ThenBy(s=>s.Bounds.Left)
                .ThenBy(s=>s.Bounds.Top).Select(s=>s.WorkingArea).Distinct();
            return DesktopGrid.Pack(DesktopLayout,areas,native,visible,tiles);
        }
        var grids=new Dictionary<Area,DesktopGrid>();
        DesktopGrid? At(Point p){
            var screen=screens.FirstOrDefault(s=>s.Bounds.Contains(p));
            if(screen==null)return null;
            var area=screen.WorkingArea;
            if(!grids.TryGetValue(area,out var grid))
                grids[area]=grid=new DesktopGrid(DesktopLayout,area,native,tiles);
            return grid;
        }
        var result=(DesktopGlyph[])visible.Clone();
        var order=Enumerable.Range(0,visible.Length);
        if(DesktopLayout.Auto)order=order.OrderBy(i=>visible[i].X).ThenBy(i=>visible[i].Y);
        else order=order.OrderBy(i=>dropOrder.TryGetValue(visible[i].Path,out int rank)?rank:
            dropped.ContainsKey(visible[i].Path)?1:0);
        foreach(int i in order){
            var g=visible[i];
            var origin=new Point(g.X+half,g.Y+half);
            if(!DesktopLayout.Auto&&!dropped.ContainsKey(g.Path)){
                At(origin)?.Reserve(new(g.X,g.Y));
                continue;
            }
            if(!dropped.TryGetValue(g.Path,out var cursor))cursor=origin;
            var grid=At(cursor);
            if(grid?.Slot(cursor) is not Point pos){
                // A full or disconnected monitor must not strand the item.
                grid=At(origin);
                pos=grid?.Slot(origin)??new Point(g.X,g.Y);
            }
            grid?.Reserve(pos);
            if(!DesktopLayout.Auto)dropped[g.Path]=new Point(pos.X+half,pos.Y+half);
            result[i]=g with{X=pos.X,Y=pos.Y};
        }
        dropOrder.Clear();
        return result;
    }
}

// All coordinates refer to the top left of the icon bitmap. A moved item
// occupies a virtual slot only. No native Explorer positions are modified.
internal sealed class DesktopGrid {
    readonly DesktopMetrics metrics;
    readonly Area area;
    readonly int left,top,right,bottom;
    readonly List<Area> blocked=new();
    readonly HashSet<Point> occupied=new();
    internal DesktopGrid(DesktopMetrics metrics,Area area,DesktopGlyph[] source,IEnumerable<Area> tiles){
        this.metrics=metrics;this.area=area;
        int px=metrics.Pixels;
        var native=source.Where(g=>area.Contains(g.X+px/2,g.Y+px/2)).ToArray();
        // Hidden grouped items are still valuable samples of the grid origin.
        // Use the most common offset, not the leftmost visible shortcut.
        int Phase(IEnumerable<int> offsets,int step,int fallback){
            var groups=offsets.Where(x=>x>=0).GroupBy(x=>x%step)
                .OrderByDescending(g=>g.Count()).ThenBy(g=>Math.Abs(g.Key-fallback)).FirstOrDefault();
            return groups?.Key??fallback;
        }
        left=area.Left+Phase(native.Select(g=>g.X-area.Left),metrics.StepX,(metrics.StepX-px)/2);
        top=area.Top+Phase(native.Select(g=>g.Y-area.Top),metrics.StepY,2);
        right=area.Right-px-(metrics.CardWidth-px)/2;
        bottom=area.Bottom-px-metrics.LabelHeight;
        blocked.AddRange(tiles.Where(area.IntersectsWith));
    }
    Area Bounds(Point p)=>new(p.X-(metrics.CardWidth-metrics.Pixels)/2,p.Y,
        metrics.CardWidth,metrics.Pixels+metrics.LabelHeight);
    internal void Reserve(Point p){
        if((metrics.Snap||metrics.Auto)&&(p.X-left)%metrics.StepX==0&&(p.Y-top)%metrics.StepY==0)occupied.Add(p);
        else blocked.Add(Bounds(p));
    }
    bool Free(Point p){
        if(occupied.Contains(p))return false;
        var r=Bounds(p);
        foreach(var b in blocked)if(b.IntersectsWith(r))return false;
        return true;
    }
    // Only the filtered, already ordered items get slots. Start on the
    // primary display and fill each column from top to bottom exactly once.
    internal static DesktopGlyph[] Pack(DesktopMetrics metrics,IEnumerable<Area> areas,
            DesktopGlyph[] native,DesktopGlyph[] visible,IEnumerable<Area> tiles){
        if(visible.Length==0)return visible;
        int i=0;
        var result=new DesktopGlyph[visible.Length];
        foreach(var area in areas){
            var grid=new DesktopGrid(metrics,area,native,tiles);
            for(int x=grid.left;x<=grid.right;x+=metrics.StepX)
            for(int y=grid.top;y<=grid.bottom;y+=metrics.StepY){
                if(!grid.Free(new(x,y)))continue;
                result[i]=visible[i] with{X=x,Y=y};
                if(++i==result.Length)return result;
            }
        }
        // Insufficient space: keep the full native layout instead of
        // overlaying leftover items on the start of a partially sorted list.
        return visible;
    }
    internal Point? Slot(Point cursor){
        int half=metrics.Pixels/2;
        if(!metrics.Auto&&!metrics.Snap){
            var p=new Point(Platform.Clamp(cursor.X-half,area.Left+(metrics.CardWidth-metrics.Pixels)/2,right),
                Platform.Clamp(cursor.Y-half,area.Top,bottom));
            if(Free(p))return p;
        }
        Point? best=null;
        long distance=long.MaxValue;
        for(int x=left;x<=right;x+=metrics.StepX)
        for(int y=top;y<=bottom;y+=metrics.StepY){
            long dx=x+half-cursor.X,dy=y+half-cursor.Y;
            long score=dx*dx+dy*dy;
            if(score>=distance||!Free(new(x,y)))continue;
            if(metrics.Auto)return new Point(x,y);
            best=new(x,y);distance=score;
        }
        return best;
    }
}

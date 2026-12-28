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

// Find free positions solely for items returned to Explorer by the current drop.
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

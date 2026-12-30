using Pixels=System.Drawing.Rectangle;
using Offset=System.Drawing.Point;
using SizeDip=System.Drawing.Size;
using System.Runtime.CompilerServices;

namespace QiGe;

// Read the physical work rectangle directly. WinForms can cache the old one
// while Explorer is changing the edge/height of a taskbar.
internal static class WorkArea {
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo {
        internal int size;
        internal Native.RectI screen,work;
        internal uint flags;
    }
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(Native.Pt point,uint flags);
    [DllImport("user32.dll",EntryPoint="GetMonitorInfoW")]
    static extern bool GetMonitorInfo(nint monitor,ref MonitorInfo info);
    static Pixels Bounds(Native.RectI r)=>new(r.L,r.T,r.W,r.H);

    // Intersect with the occupied edge, never subtract a second time. Explorer
    // can finish resizing its own window before publishing the new rcWork.
    internal static Pixels Exclude(Pixels screen,Pixels work,Pixels tray){
        var visible=Pixels.Intersect(screen,tray);
        if(visible.Width<6||visible.Height<6)return work;
        var safe=screen;
        const int epsilon=2;
        if(visible.Width>=screen.Width/2&&tray.Height<=screen.Height/3){
            if(Math.Abs(tray.Top-screen.Top)<=epsilon)safe=Pixels.FromLTRB(screen.Left,tray.Bottom,screen.Right,screen.Bottom);
            else if(Math.Abs(tray.Bottom-screen.Bottom)<=epsilon||
                (tray.Bottom<screen.Bottom&&screen.Bottom-tray.Bottom<=tray.Height/2&&tray.Width==screen.Width))
                safe=Pixels.FromLTRB(screen.Left,screen.Top,screen.Right,tray.Top);
        }else if(visible.Height>=screen.Height/2&&tray.Width<=screen.Width/3){
            if(Math.Abs(tray.Left-screen.Left)<=epsilon)safe=Pixels.FromLTRB(tray.Right,screen.Top,screen.Right,screen.Bottom);
            else if(Math.Abs(tray.Right-screen.Right)<=epsilon)safe=Pixels.FromLTRB(screen.Left,screen.Top,tray.Left,screen.Bottom);
        }
        var clipped=Pixels.Intersect(safe,work);
        return clipped.Width>0&&clipped.Height>0?clipped:work;
    }
    internal static IEnumerable<Pixels> Trays(){
        foreach(var tray in TaskbarSession.Bars()){
            if(Native.IsWindowVisible(tray)&&!Native.IsIconic(tray)&&Native.GetWindowRect(tray,out var r))
                yield return Bounds(r);
        }
    }
    internal static Pixels Read(Forms.Screen display,IEnumerable<Pixels> trays){
        var bounds=display.Bounds;
        var center=new Native.Pt(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
        var monitor=MonitorFromPoint(center,0);
        var info=new MonitorInfo{size=Marshal.SizeOf<MonitorInfo>()};
        var work=display.WorkingArea;
        if(monitor!=0&&GetMonitorInfo(monitor,ref info)&&info.work.W>0&&info.work.H>0){
            bounds=Bounds(info.screen);
            work=Bounds(info.work);
        }
        foreach(var tray in trays)work=Exclude(bounds,work,tray);
        return work;
    }
}

// Saved DIP coordinates are immutable during a taskbar transition. A tile
// keeps its reference work size across folding, temporary monitor removal,
// reopens and intermediate shell animation frames until the user edits it.
internal sealed class WorkAreaProjection {
    sealed record Anchor(string Screen,int X,int Y,int Width,int Height,SizeDip Basis){
        internal bool Matches(Tile tile,string screen)=>Profile.Eq(screen,Screen)&&
            tile.X==X&&tile.Y==Y&&tile.Width==Width&&tile.Height==Height;
    }
    readonly ConditionalWeakTable<Tile,Anchor> anchors=new();

    internal bool Capture(Tile tile,string screen,Pixels area,double scale,Pixels rect,bool moving,Offset shift){
        if(!moving&&(tile.ReferenceWorkWidth!=0||tile.ReferenceWorkHeight!=0||!shift.IsEmpty))return false;
        if(shift.IsEmpty)return TileAlignment.Capture(tile,screen,area,scale,rect,moving);
        // A drag may land exactly on the old, unprojected coordinate. Rebase
        // each moved axis even if the stored numeric offset did not change.
        var expected=TileAlignment.Resolve(tile,area,scale,shift);
        bool switched=!string.IsNullOrEmpty(tile.Screen)&&!Profile.Eq(tile.Screen,screen);
        var before=(tile.ReferenceWorkWidth,tile.ReferenceWorkHeight);
        if(switched||expected.X!=rect.X)tile.ReferenceWorkWidth=0;
        if(switched||expected.Y!=rect.Y)tile.ReferenceWorkHeight=0;
        bool reset=before!=(tile.ReferenceWorkWidth,tile.ReferenceWorkHeight);
        if(reset)anchors.Remove(tile);
        return TileAlignment.Capture(tile,screen,area,scale,rect,moving,shift)||reset;
    }

    // Tiles with adjacent intervals share an edge anchor. In particular a
    // row straddling the screen centre must not lose its inter-tile gaps.
    int Shift(Tile tile,IEnumerable<Tile> group,string screen,int previous,int current,bool horizontal){
        if(previous==current)return 0;
        bool SameBasis(Tile t){
            if(anchors.TryGetValue(t,out var a))
                return a.Matches(t,screen)&&(horizontal?a.Basis.Width:a.Basis.Height)==previous;
            // Other windows may still be opening after a restart.
            return Profile.Eq(t.Screen,tile.Screen)&&(horizontal?t.ReferenceWorkWidth:t.ReferenceWorkHeight)==previous;
        }
        long Start(Tile t)=>horizontal?t.X:t.Y;
        long End(Tile t)=>Start(t)+(horizontal?t.Width:t.Height);
        long lo=Start(tile),hi=End(tile);
        var intervals=group.Where(SameBasis).OrderBy(Start);
        long start=long.MaxValue,end=long.MinValue;
        foreach(var peer in intervals){
            if(start==long.MaxValue||Start(peer)>end+2*TileAlignment.Gap){
                start=Start(peer);end=End(peer);
            }else end=Math.Max(end,End(peer));
            if(start<=lo&&end>=hi){lo=start;hi=end;}
        }
        long amount=lo>previous-hi?current-previous:0;
        // A folded header may have been intentionally placed at the bottom.
        // Only the final Resolve should clamp its expanded body in that case.
        if(lo>=0&&hi<=previous&&hi-lo<=current){
            amount=Math.Max(-lo,Math.Min(current-hi,amount));
        }
        return (int)Math.Max(int.MinValue,Math.Min(int.MaxValue,amount));
    }
    internal Offset OffsetFor(Tile tile,IEnumerable<Tile> others,string screen,Pixels area,double scale){
        var now=new SizeDip((int)Math.Round(area.Width/scale),(int)Math.Round(area.Height/scale));
        if(!anchors.TryGetValue(tile,out var baseline)||!baseline.Matches(tile,screen)){
            var basis=now;
            if(baseline==null){
                if(tile.ReferenceWorkWidth>0)basis.Width=tile.ReferenceWorkWidth;
                if(tile.ReferenceWorkHeight>0)basis.Height=tile.ReferenceWorkHeight;
            }else if(Profile.Eq(baseline.Screen,screen)){
                // A resize edits only the affected axis. Preserve the other
                // axis even if it is currently shifted by the taskbar.
                if(baseline.X==tile.X&&baseline.Width==tile.Width)basis.Width=baseline.Basis.Width;
                if(baseline.Y==tile.Y&&baseline.Height==tile.Height)basis.Height=baseline.Basis.Height;
            }
            anchors.Remove(tile);
            baseline=new Anchor(screen,tile.X,tile.Y,tile.Width,tile.Height,basis);
            anchors.Add(tile,baseline);
        }
        // Only persist extra metadata if the work area actually changed.
        tile.ReferenceWorkWidth=baseline.Basis.Width==now.Width?0:baseline.Basis.Width;
        tile.ReferenceWorkHeight=baseline.Basis.Height==now.Height?0:baseline.Basis.Height;
        return new Offset(Shift(tile,others,screen,baseline.Basis.Width,now.Width,true),
                          Shift(tile,others,screen,baseline.Basis.Height,now.Height,false));
    }
}

internal sealed partial class Manager {
    internal WorkAreaProjection Projection {get;private set;}=new();
    readonly Dictionary<string,Pixels> monitorAreas=new(StringComparer.OrdinalIgnoreCase);
    bool workQueued;
    internal void QueueWorkAreaCheck(){
        if(workQueued||Preview||quitting)return;
        workQueued=true;
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
            workQueued=false;SyncWorkAreas();
        }));
    }
    internal Pixels AreaFor(Forms.Screen display){
        if(Preview)return display.WorkingArea;
        if(!monitorAreas.TryGetValue(display.DeviceName,out var area))
            monitorAreas.Add(display.DeviceName,area=WorkArea.Read(display,WorkArea.Trays()));
        return area;
    }
    // Coalesced WM_SETTINGCHANGE updates plus the existing manager poll cover
    // app bars that resize without triggering DisplaySettingsChanged.
    internal void SyncWorkAreas(){
        if(Preview||Paused||quitting)return;
        var displays=Forms.Screen.AllScreens;
        SyncScreenLayouts(displays);
        var trays=WorkArea.Trays().ToArray();
        bool changed=false;
        foreach(var display in displays){
            var area=WorkArea.Read(display,trays);
            if(area.Width<=0||area.Height<=0)continue;
            if(monitorAreas.TryGetValue(display.DeviceName,out var last)&&last==area)continue;
            monitorAreas[display.DeviceName]=area;
            changed=true;
        }
        foreach(var key in monitorAreas.Keys.Where(k=>!displays.Any(d=>Profile.Eq(k,d.DeviceName))).ToArray()){
            monitorAreas.Remove(key);changed=true;
        }
        if(changed)Taskbar.RefreshLater();
        if(Hidden)return;
        foreach(var win in Windows)
            if(win.IsVisible&&win.Hwnd!=0&&(changed||win.WorkAreaPending))win.FollowWorkArea();
    }
}

internal sealed partial class TileWindow {
    internal bool WorkAreaPending{get;private set;}
    Pixels lastArea;
    Offset lastProjection;
    internal void FollowWorkArea(){
        WorkAreaPending=true;
        if(!moving&&!resize.IsDragging&&!Native.IsIconic(Hwnd))Place();
    }
    Offset WorkOffset(Forms.Screen screen,Pixels area,double scale){
        // Do not rebase a temporarily displaced tile onto another monitor.
        if(Manager.Preview||Manager.ScreenLayoutPending||
           (!string.IsNullOrEmpty(Tile.Screen)&&!Profile.Eq(Tile.Screen,screen.DeviceName)))return Offset.Empty;
        var before=(Tile.ReferenceWorkWidth,Tile.ReferenceWorkHeight);
        var offset=Manager.Projection.OffsetFor(Tile,Profile.Tiles,screen.DeviceName,area,scale);
        if(before!=(Tile.ReferenceWorkWidth,Tile.ReferenceWorkHeight))Manager.Changed();
        return offset;
    }
}

using ScreenRect=System.Drawing.Rectangle;

namespace QiGe;

internal enum TaskbarCoverage { Clear, WorkArea, Fullscreen }

internal sealed partial class TaskbarScene {
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
    static extern int GetFrame(nint h,int attribute,out Native.RectI rect,int size);
    readonly List<(Native.RectI Frame,bool Zoomed)> frames=new();
    nint foreground;
    Native.RectI foregroundRect;
    bool zoomed;
    // Cheap change detection between normal refreshes. Do not watch input,
    // read window titles or run UI Automation on the fast path.
    internal bool ForegroundChanged(out bool activated){
        var h=GetForegroundWindow();
        activated=h!=foreground;
        Native.RectI rect=default;
        if(h!=0)Native.GetWindowRect(h,out rect);
        bool max=h!=0&&IsZoomed(h);
        if(h==foreground&&max==zoomed&&foregroundRect.Equals(rect))return false;
        foreground=h;foregroundRect=rect;zoomed=max;
        return true;
    }

    // One z-order walk for all screens. A menu, focus change or transient
    // tool window must not cancel protection for a maximized app behind it.
    internal void CaptureCoverage(){
        frames.Clear();
        long now=Platform.GetTickCount64();
        if(now>expires){names.Clear();expires=now+5000;}
        int remaining=512;
        for(nint h=GetTopWindow(0);h!=0&&--remaining>0;h=Native.GetWindow(h,2)){
            if(!Native.IsWindowVisible(h)||Native.IsIconic(h)||!Native.GetWindowRect(h,out var b)||
               b.H<100||b.W<32||(GetStyle(h,-20)&0x08000080)!=0)continue;
            string cls=Native.ClassName(h);
            if(cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or
                "#32768" or "Windows.UI.Input.InputSite.WindowClass" or "Shell_TrayWnd::Overflow" or
                "XamlExplorerHostIslandWindow" or "TopLevelWindowForOverflowXamlIsland")continue;
            Native.GetWindowThreadProcessId(h,out uint pid);
            if(pid==0||TaskbarSession.InputSwitchSurface(cls,pid)||
               DwmGetWindowAttribute(h,14,out var cloaked,4)==0&&cloaked!=0)continue;
            var name=Name(pid);
            if(Special(name,cls,"")!=0||Profile.Eq(name,"wallpaper64.exe")||Profile.Eq(name,"wallpaper32.exe")||
               Profile.Eq(name,"ShellExperienceHost.exe")||Profile.Eq(name,"Widgets.exe"))continue;
            // Extended frame bounds omit the invisible resize margin, which
            // would otherwise leak onto the next monitor at the shared edge.
            if(GetFrame(h,9,out var frame,16)==0&&frame.W>0&&frame.H>0)b=frame;
            frames.Add((b,IsZoomed(h)));
        }
    }

    internal static TaskbarCoverage Classify(ScreenRect screen,Native.RectI bar,Native.RectI window,bool maximized){
        const int tolerance=2;
        int overlap=Math.Min(screen.Right,window.R)-Math.Max(screen.Left,window.L);
        if(overlap<32||window.T>=screen.Bottom||window.B<=screen.Top)return TaskbarCoverage.Clear;
        bool top=window.T<=screen.Top+tolerance;
        if(top&&window.B>=screen.Bottom-tolerance&&window.L<=screen.Left+tolerance&&window.R>=screen.Right-tolerance)
            return TaskbarCoverage.Fullscreen;
        // Compare against the original dock, never the currently raised tray.
        // Otherwise moving the tray would change the decision on the next tick.
        if(bar.W>bar.H&&bar.T>screen.Top&&Math.Abs(screen.Bottom-bar.B)<=bar.H&&
           (maximized||top)&&window.B>=screen.Bottom-bar.H-tolerance)
            return TaskbarCoverage.WorkArea;
        return TaskbarCoverage.Clear;
    }

    internal TaskbarCoverage Coverage(nint tray,Native.RectI bar){
        var screen=Forms.Screen.FromHandle(tray).Bounds;
        var result=TaskbarCoverage.Clear;
        foreach(var item in frames){
            var state=Classify(screen,bar,item.Frame,item.Zoomed);
            if(state==TaskbarCoverage.Fullscreen)return state;
            if(state==TaskbarCoverage.WorkArea)result=state;
        }
        return result;
    }
}

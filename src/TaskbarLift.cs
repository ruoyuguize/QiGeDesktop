
namespace QiGe;

// Move the real Explorer tray, never a replica or a desktop-wide input
// surface. Moving only the XAML child crops the highlighted tile and badges.
internal sealed partial class TaskbarLift {
    internal const int Maximum=16;
    const string Bridge="Windows.UI.Composition.DesktopWindowContentBridge";
    const string InputSite="Windows.UI.Input.InputSite.WindowClass";
    readonly nint tray;
    readonly IconLease lease;
    internal readonly TaskbarLayoutGuard LayoutGuard=new();
    nint mine;
    int requested,previous;
    uint shell;
    Native.RectI origin;
    string? markerOwner;
    bool restoring;
    long requestedAt;
    internal bool Unsupported {get;private set;}
    internal TaskbarLift(nint tray,IconLease lease,Observer observer){
        this.tray=tray;this.lease=lease;this.observer=observer;
    }
    static string FileFor(nint h)=>Path.Combine(Store.Dir,"taskbar-lift-"+h+".txt");

    [StructLayout(LayoutKind.Sequential)]
    struct AppBarData {
        public int Size;
        public nint Window;
        public uint Message,Edge;
        public Native.RectI Bounds;
        public nint Parameter;
    }
    [DllImport("shell32.dll")] static extern nuint SHAppBarMessage(uint message,ref AppBarData data);
    static bool AutoHide(){
        var data=new AppBarData{Size=Marshal.SizeOf<AppBarData>()};
        return (SHAppBarMessage(4,ref data)&1)!=0; // ABM_GETSTATE / ABS_AUTOHIDE
    }
    internal static int Limit(Native.RectI bar,int offset,double scale){
        if(bar.W<=bar.H||scale<=0||bar.H<28*scale)return 0;
        return (int)Math.Round(Platform.Clamp(offset,0,Maximum)*scale,MidpointRounding.AwayFromZero);
    }
    // Coordinates are physical pixels. Never assume monitor origins are zero.
    internal static int Distance(Native.RectI b,System.Drawing.Rectangle screen,double scale){
        int d=screen.Bottom-b.B;
        if(b.W<=b.H||b.H<28*scale||b.L!=screen.Left||b.R!=screen.Right||
           b.T<=screen.Top||d<0||d>Limit(b,Maximum,scale))return -1;
        return d;
    }
    internal static int Distance(nint tray,Native.RectI b)=>
        Distance(b,Forms.Screen.FromHandle(tray).Bounds,Math.Max(1d,Native.GetDpiForWindow(tray)/96d));
    internal static Native.RectI Shift(Native.RectI b,int dy){
        b.T+=dy;b.B+=dy;return b;
    }
    static nint GetBridge(nint tray,out uint pid,out Native.RectI parent,out int offset){
        parent=default;offset=0;
        if(!TaskbarSession.Valid(tray,out pid)||!Native.GetWindowRect(tray,out parent))return 0;
        var child=Native.FindWindowEx(tray,0,Bridge,null);
        if(child==0||Native.FindWindowEx(tray,child,Bridge,null)!=0||
            Native.FindWindowEx(child,0,InputSite,null)==0||!Native.GetWindowRect(child,out var rect))return 0;
        Native.GetWindowThreadProcessId(child,out uint owner);
        if(owner!=pid||rect.L!=parent.L||rect.W!=parent.W||rect.H!=parent.H)return 0;
        offset=parent.T-rect.T;
        return child;
    }

    // Only change x/y. Keep size, activation, owner and z-order intact.
    // NOSENDCHANGING prevents the primary tray from snapping to the old edge.
    // ASYNCWINDOWPOS avoids waiting on Explorer's message pump.
    static bool Move(nint tray,Native.RectI target)=>
        Native.SetWindowPos(tray,0,target.L,target.T,0,0,0x4615);

    internal static bool KnownOffset(int measured,int requested,int previous,long age)=>
        measured==0||measured==requested||measured==previous&&age>=0&&age<1000;
    bool Owned(uint pid,Native.RectI bar,int measured)=>mine!=0&&pid==shell&&
        origin.Equals(Shift(bar,measured))&&KnownOffset(measured,requested,previous,Platform.GetTickCount64()-requestedAt);

    internal int Set(int desired,ref Native.RectI live,bool protect,bool preventRedock){
        Unsupported=false;
        if(!preventRedock||!protect||desired<=0)LayoutGuard.Stop();
        if(desired<=0||!protect)StopWatching();
        if(desired==0&&mine==0)return 0;
        var h=GetBridge(tray,out var pid,out var bar,out int inner);
        if(h==0||inner!=0||!live.Equals(bar)){
            if(h==0||inner!=0)LayoutGuard.Stop();
            Unsupported=desired>0;return 0;
        }
        int measured=Distance(tray,bar);
        if(measured<0){
            LayoutGuard.Stop();
            StopWatching();
            // A new edge or a display transition supersedes the old position.
            if(mine!=0&&bar.W<=bar.H)Forget();
            Unsupported=desired>0;return 0;
        }
        if(mine!=0&&measured==0&&!Owned(pid,bar,measured))Forget();
        if(measured!=0&&!Owned(pid,bar,measured)){
            LayoutGuard.Stop();
            StopWatching();
            Unsupported=desired>0;return measured; // do not take over a third-party offset
        }
        if(desired<=0||AutoHide()){
            LayoutGuard.Stop();
            Unsupported=desired>0;
            if(mine!=0&&Restore())live=Shift(bar,measured);
            return Math.Max(0,Distance(tray,live));
        }
        // The marker below is consumed on normal exit or by the next launch.
        if(!Native.IsWindowVisible(h)){LayoutGuard.Stop();Unsupported=true;return measured;}
        if(mine!=0&&mine!=h)LayoutGuard.Stop();
        // Subscribe before the first actual lift, so the first user click
        // is protected too. The normal observer remains the fallback.
        if(preventRedock&&protect)LayoutGuard.Prepare(tray,desired);
        if(measured==desired&&!restoring&&mine==h&&markerOwner==lease.OwnerKey){
            previous=0;Watch(protect);return measured;
        }
        var target=Shift(bar,measured-desired);
        var screen=Forms.Screen.FromHandle(tray).Bounds;
        if(target.T<screen.Top){LayoutGuard.Stop();Unsupported=true;return measured;}
        // Refresh the recovery record if Explorer recreated the bridge or
        // our guard was replaced. Do not re-position an already aligned tray.
        int prior=measured==0&&mine!=0?requested:measured;
        if(mine!=h||markerOwner!=lease.OwnerKey||desired!=requested||!Owned(pid,bar,measured))
            TaskbarOptions.Write(FileFor(tray),
                $"{lease.OwnerKey}|{pid}|{h}|{desired}|{prior}|tray|{bar.L}|{bar.W}|{bar.H}|{screen.Bottom}");
        if((restoring||measured!=desired)&&!Move(tray,target)){LayoutGuard.Stop();Unsupported=true;return measured;}
        origin=Shift(bar,measured);shell=pid;markerOwner=lease.OwnerKey;
        mine=h;previous=prior;requested=desired;requestedAt=Platform.GetTickCount64();restoring=false;
        Watch(protect);
        live=target;
        return desired;
    }
    void Forget(){
        LayoutGuard.Stop();
        StopWatching();
        mine=0;requested=previous=0;restoring=false;shell=0;
        var path=FileFor(tray);
        if(File.Exists(path)&&File.ReadAllText(path).StartsWith(markerOwner+"|",StringComparison.Ordinal))
            File.Delete(path);
    }
    internal bool Restore(){
        LayoutGuard.Stop();
        StopWatching();
        if(mine==0)return true;
        try{
            var h=GetBridge(tray,out var pid,out var bar,out int inner);
            if(h==0||inner!=0)return false;
            int current=Distance(tray,bar);
            if(current<0){Forget();return false;}
            if(!Owned(pid,bar,current))return false;
            if(current==0&&restoring){Forget();return true;}
            // Queue restoration even when the last move may still be pending.
            if(!Move(tray,Shift(bar,current)))return false;
            // Keep ownership until a later observation confirms the move. A
            // rapid restore/lift pair can arrive before Explorer processes it.
            restoring=true;
            return true;
        }catch(Exception e){Store.Log(e);return false;}
    }

    internal static bool ValidRecord(string[] parts){
        static bool Number(string value,long min)=>long.TryParse(value,out var n)&&n>=min&&
            n<=uint.MaxValue&&value==n.ToString();
        if(parts.Length is not (5 or 10)||!Guid.TryParseExact(parts[0],"N",out _)||
            !Number(parts[1],1)||!Number(parts[2],1)||!Number(parts[3],1)||!Number(parts[4],0))return false;
        return parts.Length==5||parts[5]=="tray"&&Number(parts[6],int.MinValue)&&
            Number(parts[7],1)&&Number(parts[8],1)&&Number(parts[9],int.MinValue);
    }
    internal static bool Recover(string? owner){
        bool ok=true;
        foreach(var tray in TaskbarSession.Bars()){
            try{
                var path=FileFor(tray);
                if(!File.Exists(path))continue;
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0||new FileInfo(path).Length>256)continue;
                var saved=File.ReadAllText(path);
                var parts=saved.Split('|');
                if(!ValidRecord(parts)||(owner!=null&&parts[0]!=owner))continue;
                var h=GetBridge(tray,out var pid,out var bar,out int inner);
                bool same=h!=0&&parts[1]==pid.ToString()&&parts[2]==h.ToString();
                bool Matches(int n)=>n>0&&(parts[3]==n.ToString()||parts[4]==n.ToString());
                if(same&&parts.Length==5&&inner<=64&&Matches(inner)){
                    // Recovery from pre-0.5.5: those versions moved the child.
                    if(!Native.SetWindowPos(h,0,0,0,0,0,0x4015)){ok=false;continue;}
                }else if(same&&parts.Length==10&&parts[5]=="tray"&&inner==0){
                    int gap=Distance(tray,bar);
                    if(Matches(gap)&&parts[6]==bar.L.ToString()&&parts[7]==bar.W.ToString()&&
                       parts[8]==bar.H.ToString()&&parts[9]==(bar.B+gap).ToString()){
                        var target=Shift(bar,gap);
                        if(!Move(tray,target)){ok=false;continue;}
                        for(int i=0;i<15&&Native.GetWindowRect(tray,out bar)&&bar.T!=target.T;i++)Thread.Sleep(10);
                        if(!Native.GetWindowRect(tray,out bar)||!bar.Equals(target)){ok=false;continue;}
                    }
                }
                if(File.Exists(path)&&File.ReadAllText(path)==saved)File.Delete(path);
            }catch(Exception e){ok=false;Store.Log(e);}
        }
        return ok;
    }
}

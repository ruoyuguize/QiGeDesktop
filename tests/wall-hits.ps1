# Read-only sampling of currently exposed desktop points. No input, screenshots,
# foreground changes, temporary windows or simulated wallpaper events.
# .\wall-hits.ps1 before
# .\wall-hits.ps1 after
# .\wall-hits.ps1 restored
param(
    [Parameter(Mandatory=$true,Position=0)][ValidateSet('before','after','restored')][string]$Phase,
    [ValidateRange(12,128)][int]$Step=24,
    [string]$Reference,
    [string]$OutputFile
)
$ErrorActionPreference='Stop'
# Windows PowerShell 5.1 can evaluate a script's parameter defaults before
# PSScriptRoot has been set. Resolve optional paths after parameter binding.
if(!$Reference){$Reference=Join-Path $PSScriptRoot '..\.build\qa\wall-before.json'}
if(!$OutputFile){$OutputFile=Join-Path $PSScriptRoot "..\.build\qa\wall-$Phase.json"}
if ($Phase -ne 'before') {
    $before=Get-Content -LiteralPath $Reference -Raw -Encoding utf8 | ConvertFrom-Json
    if ($before.Format -ne 1 -or $before.Phase -ne 'before') { throw 'Invalid baseline' }
    $Step=[int]$before.Step
    if ($Step -lt 12 -or $Step -gt 128) {throw 'Invalid baseline spacing'}
}
if (-not ('QiGeWallProbe20' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class QiGeWallProbe20 {
    [StructLayout(LayoutKind.Sequential)] struct Pt { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Info {
        public int Size;
        public Rect Bounds,Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Device;
    }
    delegate bool MonitorProc(IntPtr monitor,IntPtr dc,IntPtr bounds,IntPtr param);
    delegate bool WinProc(IntPtr window,IntPtr param);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpi);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr bounds,MonitorProc proc,IntPtr param);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref Info info);
    [DllImport("user32.dll")] static extern bool EnumWindows(WinProc proc,IntPtr param);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pt p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int max);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [ComImport,Guid("618736E0-3C3D-11CF-810C-00AA00389B71"),InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface AccessibleList {
        [DispId(-5017)]
        [return: MarshalAs(UnmanagedType.Struct)] object accHitTest(int x,int y);
    }
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr hwnd,uint id,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out AccessibleList accessible);
    // Icons and the background share one HWND. Ask the desktop list for the
    // child at this physical point without sending clicks or reading names.
    sealed class ListProbe : IDisposable {
        AccessibleList list;
        readonly int background,icon;
        public ListProbe(IntPtr hwnd,IntPtr root,List<Target> targets){
            Guid iid=typeof(AccessibleList).GUID;
            const uint OBJID_CLIENT=0xfffffffc;
            try {
                if(AccessibleObjectFromWindow(hwnd,OBJID_CLIENT,ref iid,out list)!=0 || list==null)return;
            } catch(COMException){return;}
            background=targets.Count;
            targets.Add(new Target{Kind="NativeBackground",Class="SysListView32",RootClass=ClassName(root),
                Handle=hwnd.ToInt64(),Root=root.ToInt64()});
            icon=targets.Count;
            targets.Add(new Target{Kind="NativeIcon",Class="SysListView32",RootClass=ClassName(root),
                Handle=hwnd.ToInt64(),Root=root.ToInt64()});
        }
        public int Hit(int x,int y,int unknown){
            if(list==null)return unknown;
            try {
                object child=list.accHitTest(x,y);
                if(child is int){
                    int id=(int)child;
                    // CHILDID_SELF means the list itself, positive IDs are items.
                    return id==0 ? background : id>0 ? icon : unknown;
                }
                if(child!=null && Marshal.IsComObject(child)){
                    Marshal.ReleaseComObject(child);
                    return icon;
                }
            } catch(COMException){Dispose();}
            return unknown;
        }
        public void Dispose(){
            if(list!=null){Marshal.ReleaseComObject(list);list=null;}
        }
    }
    public sealed class Screen {
        public string Device;
        public int L,T,R,B;
    }
    public sealed class Target {
        public string Kind,Class,RootClass;
        public long Handle,Root;
    }
    public sealed class Sample {
        public string Device;
        public int X,Y,Target;
    }
    public sealed class Snapshot {
        public int QiGeTools,QiGeOther;
        public List<Screen> Screens=new List<Screen>();
        public List<Target> Targets=new List<Target>();
        public List<Sample> Points=new List<Sample>();
    }
    static string ClassName(IntPtr window) {
        var s=new StringBuilder(256);
        GetClassName(window,s,s.Capacity);
        return s.ToString();
    }
    static uint Pid(IntPtr window) {
        uint id=0;
        if(window!=IntPtr.Zero)GetWindowThreadProcessId(window,out id);
        return id;
    }
    public static Snapshot Capture(int step,uint[] qi,uint[] ttb,uint[] wallpaper) {
        var lists=new Dictionary<IntPtr,ListProbe>();
        // Physical coordinates for negative origins and mixed scaling. This
        // affects only this caller's DPI interpretation, restored in finally.
        var saved=SetThreadDpiAwarenessContext(new IntPtr(-4));
        if(saved==IntPtr.Zero)throw new Exception("Cannot read physical coordinates");
        try {
            uint shell=Pid(GetShellWindow());
            if(shell==0)throw new Exception("Explorer shell unavailable in this session");
            var result=new Snapshot();
            if(!EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(m,dc,b,p)=>{
                Info info=new Info { Size=Marshal.SizeOf(typeof(Info)) };
                if(!GetMonitorInfo(m,ref info))return false;
                Rect r=info.Work;
                result.Screens.Add(new Screen { Device=info.Device,L=r.L,T=r.T,R=r.R,B=r.B });
                return true;
            },IntPtr.Zero)||result.Screens.Count==0)throw new Exception("Cannot enumerate monitor work areas");
            EnumWindows((h,p)=>{
                if(Array.IndexOf(qi,Pid(h))>=0 && IsWindowVisible(h) && !IsIconic(h)){
                    if((GetWindowLong(h,-20)&0x80)!=0)result.QiGeTools++;
                    else result.QiGeOther++;
                }
                return true;
            },IntPtr.Zero);
            var targetIds=new Dictionary<IntPtr,int>();
            foreach(var s in result.Screens)
            for(int y=s.T+step/2;y<s.B;y+=step)
            for(int x=s.L+step/2;x<s.R;x+=step){
                IntPtr h=WindowFromPoint(new Pt {X=x,Y=y});
                int index;
                if(!targetIds.TryGetValue(h,out index)){
                    var root=GetAncestor(h,2);
                    uint pid=Pid(h),parent=Pid(root);
                    var cls=ClassName(h);
                    var top=ClassName(root);
                    string kind;
                    if(h==IntPtr.Zero||root==IntPtr.Zero||pid==0||parent==0)kind="Unknown";
                    else if(Array.IndexOf(qi,pid)>=0||Array.IndexOf(qi,parent)>=0)kind="QiGe";
                    else if(Array.IndexOf(ttb,pid)>=0||Array.IndexOf(ttb,parent)>=0)kind="TaskbarApp";
                    else if(Array.IndexOf(wallpaper,pid)>=0&&(parent==shell||Array.IndexOf(wallpaper,parent)>=0))kind="Wallpaper";
                    else if(parent==shell&&(top=="Progman"||top=="WorkerW")&&pid==shell){
                        // NativeList is the conservative fallback for unresolved hits.
                        kind=cls=="SysListView32" ? "NativeList" :
                            cls=="Progman"||cls=="WorkerW"||cls=="SHELLDLL_DefView" ? "Desktop" : "Other";
                    } else kind="Other";
                    index=result.Targets.Count;
                    targetIds.Add(h,index);
                    // Do not log unrelated applications' names, paths or titles.
                    bool disclose=kind!="Other";
                    result.Targets.Add(new Target{Kind=kind,Class=disclose?cls:null,RootClass=disclose?top:null,
                        Handle=disclose?h.ToInt64():0,Root=disclose?root.ToInt64():0});
                    if(kind=="NativeList" && ClassName(GetAncestor(h,1))=="SHELLDLL_DefView")
                        lists.Add(h,new ListProbe(h,root,result.Targets));
                }
                ListProbe probe;
                if(lists.TryGetValue(h,out probe))index=probe.Hit(x,y,index);
                result.Points.Add(new Sample {Device=s.Device,X=x,Y=y,Target=index});
            }
            return result;
        } finally {
            SetThreadDpiAwarenessContext(saved);
            foreach(var probe in lists.Values)probe.Dispose();
        }
    }
}
'@
}
$session=[Diagnostics.Process]::GetCurrentProcess().SessionId
function Get-WallProcessIds([string[]]$Names){
    Get-Process -Name $Names -ErrorAction SilentlyContinue | Where-Object SessionId -eq $session | Select-Object -ExpandProperty Id
}
[uint32[]]$qigeIds=@(Get-WallProcessIds @('栖格桌面','QiGeDesktop'))
[uint32[]]$helperIds=@(Get-WallProcessIds @('TranslucentTB'))
[uint32[]]$wallIds=@(Get-WallProcessIds @('wallpaper32','wallpaper64'))
$snap=[QiGeWallProbe20]::Capture($Step,$qigeIds,$helperIds,$wallIds)
$records=@{}
$counts=@{}
$classes=@('Desktop','Wallpaper','NativeBackground')
foreach($point in $snap.Points){
    $hit=$snap.Targets[$point.Target]
    $counts[$hit.Kind]++
    $records["$($point.Device)|$($point.X)|$($point.Y)"]=$hit
}
$report=[ordered]@{
    Format=1; Phase=$Phase; Timestamp=[DateTimeOffset]::Now.ToString('o'); Step=$Step
    QiGeProcesses=$qigeIds.Length; TaskbarProcesses=$helperIds.Length; WallpaperProcesses=$wallIds.Length
    Counts=$counts; Data=$snap
}
"$Phase   screens=$($snap.Screens.Count)  points=$($snap.Points.Count)  QiGeTools=$($snap.QiGeTools)  QiGeOther=$($snap.QiGeOther)  TranslucentTB=$($helperIds.Length)  WallpaperEngine=$($wallIds.Length)"
"Hits " + ($counts | ConvertTo-Json -Compress)
if($Phase -ne 'before'){
    $compare=[ordered]@{ BaselineOpen=0; StillOpen=0; SameHandle=0; SameClass=0; SameRoot=0; QiGe=0; TaskbarApp=0; NativeIcon=0; NativeList=0; Other=0; Unknown=0; Missing=0 }
    foreach($point in $before.Data.Points){
        $was=$before.Data.Targets[$point.Target]
        if($was.Kind -notin $classes){continue}
        $compare.BaselineOpen++
        $now=$records["$($point.Device)|$($point.X)|$($point.Y)"]
        if($null -eq $now){$compare.Missing++; continue}
        if($now.Kind -notin $classes){$compare[$now.Kind]++; continue}
        $compare.StillOpen++
        if($now.Handle -eq $was.Handle){$compare.SameHandle++}
        if($now.Class -ceq $was.Class){$compare.SameClass++}
        if($now.Root -eq $was.Root){$compare.SameRoot++}
    }
    $report['Compared']=$compare
    "Comparison " + ($compare | ConvertTo-Json -Compress)
    if($compare.QiGe+$compare.TaskbarApp -gt 0){Write-Warning 'New QiGe or TranslucentTB hits at former desktop points. Check any open settings and tile changes.'}
    if($compare.NativeIcon){Write-Warning 'Some previous desktop points now hit native icons and are excluded from the common background.'}
    if($compare.StillOpen -eq 0){Write-Warning 'No common exposed desktop points. Test inconclusive.'}
    if($compare.Other+$compare.Unknown+$compare.NativeList+$compare.Missing -gt 0){Write-Warning 'Some earlier points are obscured or changed. Only common exposed desktop points are comparable.'}
}
if($counts.NativeList){Write-Warning 'Unresolved native list hits were excluded from the background.'}
if(!$counts.Desktop -and !$counts.Wallpaper -and !$counts.NativeBackground){Write-Warning 'No exposed desktop points. No wallpaper claim can be made.'}
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($OutputFile)))
$report | ConvertTo-Json -Depth 7 -Compress | Set-Content -LiteralPath $OutputFile -Encoding utf8
"Saved $OutputFile"

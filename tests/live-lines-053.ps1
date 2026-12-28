#requires -Version 7.0
# Read-only probe for a running QiGe Desktop. Do not move the pointer, send
# input, launch applications, change settings or sample other window titles.
# ExpectedLines is the expected number of visible line HWNDs PER taskbar.
# Example: .\tests\live-lines-053.ps1 -AppDir .\.build\compact\栖格桌面 -ExpectedLines 2
[CmdletBinding()]
param(
    [string]$AppDir = (Join-Path $PSScriptRoot '..\.build\compact\栖格桌面'),
    [string]$Output = (Join-Path $PSScriptRoot "..\.build\work-0509\linecheck\lines-$(Get-Date -Format 'yyyyMMdd-HHmmss-fff').json"),
    [ValidateRange(0,2)][int]$ExpectedLines = 2,
    [ValidateRange(0,64)][int]$ExpectedTrays = 0,
    [ValidateRange(-1,16)][int]$ExpectedLift = -1
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or ![Environment]::Is64BitProcess) { throw 'Use x64 PowerShell 7 on Windows.' }
$exe = Get-Item -LiteralPath (Join-Path $AppDir '栖格桌面.exe')
$path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $path) { throw "Choose an unused JSON output file. Already exists: $path" }
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
$session = (Get-Process -Id $PID).SessionId
$owners = [int[]]@(Get-Process -Name '栖格桌面' -ErrorAction SilentlyContinue |
    Where-Object { $_.SessionId -eq $session -and $_.Path -eq $exe.FullName } |
    Select-Object -ExpandProperty Id)

if (!('QiGeLines053' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class QiGeLines053 {
    [StructLayout(LayoutKind.Sequential)] public struct Rect {
        public int Left, Top, Right, Bottom;
        public int Width => Right-Left;
        public int Height => Bottom-Top;
        public bool Contains(Rect r) => r.Left>=Left && r.Right<=Right && r.Top>=Top && r.Bottom<=Bottom;
    }
    [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {
        public int Size;
        public Rect Screen, Work;
        public uint Flags;
    }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    delegate bool EnumProc(IntPtr h,IntPtr arg);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint rel);
    // EnumWindows can omit the secondary tray after a shell transition.
    static bool VisitTargets(EnumProc proc,IntPtr arg) {
        foreach(string cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd","STATIC"}){
            var seen=new HashSet<IntPtr>();
            var h=IntPtr.Zero;
            while((h=FindWindowEx(IntPtr.Zero,h,cls,null))!=IntPtr.Zero){
                if(!seen.Add(h)||seen.Count>16384||!proc(h,arg))return false;
            }
        }
        return true;
    }
    static bool IsAbove(long line,long tray){
        var seen=new HashSet<IntPtr>();
        for(var h=new IntPtr(tray);h!=IntPtr.Zero&&seen.Add(h)&&seen.Count<16384;h=GetWindow(h,3))
            if(h.ToInt64()==line)return true;
        return false;
    }
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int max);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int max);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h,int index);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pt point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);

    public class Window {
        public long Hwnd;
        public int Pid;
        public uint Dpi;
        public Rect Bounds;
    }
    public class Tray : Window {
        public string Class;
        public Rect Screen;
        public Rect ContentBounds;
        public bool ContentAligned => Bounds.Equals(ContentBounds);
        public bool Horizontal, Aligned, SameLength, SameThickness, Separate;
        public int BottomOffset => Screen.Bottom-Bounds.Bottom;
        public bool BottomDock => Horizontal&&Dpi>0&&Screen.Contains(Bounds)
            &&BottomOffset>=0&&BottomOffset<=Px(16,Dpi);
        public bool Floating => BottomDock&&BottomOffset>0;
        public string Layout => !Horizontal?"Vertical":BottomDock?(Floating?"FloatingBottom":"Bottom"):
            Bounds.Top==Screen.Top?"Top":"Unknown";
        public List<Line> Lines=new List<Line>();
    }
    public class Line : Window {
        public string ExStyle;
        public bool Layered, Transparent, NoActivate, ToolWindow, InsideTray, AboveTray;
        public int Length, Thickness, NearInset, FarInset, TrayHits, SelfHits, OtherHits;
        public bool ExternalUpper, ExternalLower, CrossesEdge;
        public int SampleY;
        public int ExteriorGap, PassThroughHits, InvalidHits, SeparatorHits;
        public Dictionary<string,int> Backgrounds=new Dictionary<string,int>();
        public List<Sample> Samples=new List<Sample>();
    }
    public struct Sample {
        public int Percent, X, Y;
        public string Hit, Background;
    }
    public class Report {
        public List<Tray> Trays=new List<Tray>();
        public List<Line> Unassigned=new List<Line>();
        public List<string> Issues=new List<string>();
    }
    static int Px(int dip,uint dpi) => (int)Math.Ceiling(dip*(double)dpi/96);
    // Check the entire stroke against the same monitor and the tray span.
    // Only bottom trays (flush or raised by at most 16 DIP) allow outside lines.
    static bool Allows(Tray tray,Rect r) {
        var bar=tray.Bounds;
        if(tray.Dpi==0||!tray.Screen.Contains(bar)||!tray.Screen.Contains(r)||r.Height<=0||r.Width<=0)return false;
        if((tray.Horizontal?r.Height:r.Width)>Px(4,tray.Dpi))return false;
        if(bar.Contains(r))return true;
        return tray.BottomDock&&r.Left>=bar.Left&&r.Right<=bar.Right&&r.Width>r.Height
            &&bar.Top-r.Bottom<=Px(8,tray.Dpi)&&r.Top-bar.Bottom<=Px(12,tray.Dpi);
    }
    static void Classify(Line line,Tray tray) {
        var r=line.Bounds;
        var bar=tray.Bounds;
        // Win32 rectangles have exclusive right/bottom edges. A stroke can
        // straddle an edge, so apply the hit rule for the exact row probed.
        line.SampleY=r.Top+r.Height/2;
        line.ExternalUpper=tray.Horizontal&&line.SampleY<bar.Top;
        line.ExternalLower=tray.Horizontal&&line.SampleY>=bar.Bottom;
        line.InsideTray=!line.ExternalUpper&&!line.ExternalLower;
        line.CrossesEdge=tray.Horizontal&&r.Top<bar.Bottom&&r.Bottom>bar.Top&&!bar.Contains(r);
        line.ExteriorGap=Math.Max(0,Math.Max(bar.Top-r.Bottom,r.Top-bar.Bottom));
    }
    static string Background(IntPtr root,int pid,int shell,int[] owners) {
        if(Array.IndexOf(owners,pid)>=0)return "QiGe";
        if(pid!=shell)return "Application";
        var name=new StringBuilder(96);
        GetClassName(root,name,name.Capacity);
        switch(name.ToString()){
            case "Progman":case "WorkerW":case "SHELLDLL_DefView":return "Desktop";
            default:return "Shell";
        }
    }
    static void Probe(Line line,Tray tray,int[] owners,int shell,HashSet<IntPtr> separators) {
        var r=line.Bounds;
        var bar=tray.Bounds;
        bool wide=tray.Horizontal;
        line.Length=wide?r.Width:r.Height;
        line.Thickness=wide?r.Height:r.Width;
        line.NearInset=wide?r.Top-bar.Top:r.Left-bar.Left;
        line.FarInset=wide?bar.Bottom-r.Bottom:bar.Right-r.Right;
        var target=new IntPtr(tray.Hwnd);
        // WindowFromPoint resolves the real recipient, including child HWNDs.
        // A tooltip/menu at a sample will show as Other, never as a tray hit.
        for(int i=1;i<=99;i++){
            var p=new Pt{
                X=r.Left+(wide?r.Width*i/100:r.Width/2),
                Y=wide?line.SampleY:r.Top+r.Height*i/100
            };
            var h=WindowFromPoint(p);
            var root=GetAncestor(h,2); // GA_ROOT
            string hit,background;
            int pid;
            if(!IsWindow(h)||!IsWindow(root)||GetWindowThreadProcessId(root,out pid)==0||pid==0){
                hit="Other";background="Invalid";line.InvalidHits++;line.OtherHits++;
            }else if(h.ToInt64()==line.Hwnd||root.ToInt64()==line.Hwnd){
                hit="Line";background="Self";line.SelfHits++;
            }else if(separators.Contains(h)||separators.Contains(root)){
                hit="Other";background="Separator";line.SeparatorHits++;line.OtherHits++;
            }else if(h==target||root==target){
                hit="Tray";background="Tray";line.TrayHits++;line.PassThroughHits++;
            }else{
                hit="Other";background=Background(root,pid,shell,owners);line.OtherHits++;
                if(!line.InsideTray)line.PassThroughHits++;
            }
            line.Backgrounds.TryGetValue(background,out int count);
            line.Backgrounds[background]=count+1;
            line.Samples.Add(new Sample{Percent=i,X=p.X,Y=p.Y,Hit=hit,Background=background});
        }
    }
    public static Report Capture(int[] owners,int expected) {
        var report=new Report();
        var lines=new List<Line>();
        var saved=SetThreadDpiAwarenessContext(new IntPtr(-4));
        if(saved==IntPtr.Zero)throw new InvalidOperationException("Physical pixel coordinates unavailable.");
        try {
            int shell;
            GetWindowThreadProcessId(GetShellWindow(),out shell);
            if(shell==0)throw new InvalidOperationException("Cannot identify Windows shell.");
            if(owners.Length==0)report.Issues.Add("Target QiGe process is not running in this session.");
            bool ok=VisitTargets(delegate(IntPtr h,IntPtr arg) {
                int pid,cloak;
                GetWindowThreadProcessId(h,out pid);
                bool ours=Array.IndexOf(owners,pid)>=0;
                if((!ours&&pid!=shell)||!IsWindowVisible(h)||IsIconic(h))return true;
                var name=new StringBuilder(128);
                GetClassName(h,name,name.Capacity);
                var cls=name.ToString();
                if(ours) {
                    if(!String.Equals(cls,"STATIC",StringComparison.OrdinalIgnoreCase))return true;
                    GetWindowText(h,name,name.Capacity);
                    if(name.ToString()!="栖格任务栏分隔线")return true;
                } else if(cls!="Shell_TrayWnd"&&cls!="Shell_SecondaryTrayWnd")return true;
                if(DwmGetWindowAttribute(h,14,out cloak,4)==0&&cloak!=0)return true;
                Rect r;
                if(!GetWindowRect(h,out r)||r.Width<=0||r.Height<=0){
                    report.Issues.Add("Invalid rectangle for "+h);return true;
                }
                Window w;
                if(ours){
                    long style=GetWindowLongPtr(h,-20).ToInt64();
                    var line=new Line{ExStyle="0x"+style.ToString("X8"),Layered=(style&0x80000)!=0,
                        Transparent=(style&0x20)!=0,NoActivate=(style&0x08000000)!=0,ToolWindow=(style&0x80)!=0};
                    w=line; lines.Add(line);
                }else{
                    var info=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};
                    if(!GetMonitorInfo(MonitorFromWindow(h,0),ref info))report.Issues.Add("Cannot read screen for tray "+h);
                    var tray=new Tray{Class=cls,Horizontal=r.Width>=r.Height,Screen=info.Screen};
                    var content=FindWindowEx(h,IntPtr.Zero,"Windows.UI.Composition.DesktopWindowContentBridge",null);
                    if(content!=IntPtr.Zero)GetWindowRect(content,out tray.ContentBounds);
                    w=tray; report.Trays.Add(tray);
                }
                w.Bounds=r; w.Pid=pid; w.Hwnd=h.ToInt64(); w.Dpi=GetDpiForWindow(h);
                if(w is Tray t&&t.Layout=="Unknown")report.Issues.Add("Unrecognized horizontal tray placement: "+h);
                return true;
            },IntPtr.Zero);
            if(!ok)throw new InvalidOperationException("Failed to enumerate windows.");
            if(!report.Trays.Exists(t=>t.Class=="Shell_TrayWnd"))report.Issues.Add("No visible primary taskbar.");
            // Reject hits on any version's QiGe line without reading unrelated captions.
            var separators=new HashSet<IntPtr>();
            var next=IntPtr.Zero;
            while((next=FindWindowEx(IntPtr.Zero,next,"STATIC","栖格任务栏分隔线"))!=IntPtr.Zero)
                if(!separators.Add(next)||separators.Count>16384)throw new InvalidOperationException("Unstable separator enumeration.");
            foreach(var item in lines)separators.Add(new IntPtr(item.Hwnd));
            foreach(var line in lines){
                var matches=report.Trays.FindAll(t=>Allows(t,line.Bounds));
                if(matches.Count!=1){
                    report.Unassigned.Add(line);
                    report.Issues.Add("Line "+line.Hwnd+" exceeds taskbar edge, screen or thickness limits.");continue;
                }
                var tray=matches[0];
                Classify(line,tray);
                line.AboveTray=IsAbove(line.Hwnd,tray.Hwnd);
                tray.Lines.Add(line);
                Probe(line,tray,owners,shell,separators);
                string id="Line "+line.Hwnd+" ";
                if(!line.Layered||!line.Transparent||!line.NoActivate||!line.ToolWindow)
                    report.Issues.Add(id+"does not have all four required extended styles.");
                if(!line.AboveTray)report.Issues.Add(id+"is behind the tray.");
                if(line.Thickness>=line.Length)report.Issues.Add(id+"is not parallel to the taskbar.");
                if(!line.InsideTray){
                    if(line.PassThroughHits!=99)report.Issues.Add(id+"only "+line.PassThroughHits+"/99 samples reached a valid underlying window.");
                }else if(line.TrayHits!=99)report.Issues.Add(id+"only "+line.TrayHits+"/99 samples reached the tray.");
            }
            foreach(var tray in report.Trays){
                var list=tray.Lines;
                list.Sort((a,b)=>a.NearInset.CompareTo(b.NearInset));
                string id=tray.Class+" "+tray.Hwnd+" ";
                if(list.Count!=expected)report.Issues.Add(id+"expected "+expected+" lines, found "+list.Count+".");
                if(list.Count!=2)continue;
                var a=list[0];var b=list[1];
                if(a.ExternalLower||b.ExternalUpper)report.Issues.Add(id+"both lines lie outside the same taskbar edge.");
                tray.SameLength=a.Length==b.Length;
                tray.SameThickness=a.Thickness==b.Thickness;
                tray.Aligned=tray.Horizontal?a.Bounds.Left==b.Bounds.Left:a.Bounds.Top==b.Bounds.Top;
                tray.Separate=a.NearInset+a.Thickness<b.NearInset;
                if(!tray.SameLength||!tray.SameThickness||!tray.Aligned||!tray.Separate)
                    report.Issues.Add(id+"line spans, thickness, alignment or separation differ.");
            }
            return report;
        }finally{ SetThreadDpiAwarenessContext(saved); }
    }
}
'@
}

$snapshot = [QiGeLines053]::Capture($owners,$ExpectedLines)
if($ExpectedTrays -and $snapshot.Trays.Count -ne $ExpectedTrays){
    $snapshot.Issues.Add("Expected $ExpectedTrays taskbars, observed $($snapshot.Trays.Count).")
}
if($ExpectedLift -ge 0){
    foreach($tray in $snapshot.Trays){
        $px=[Math]::Round($ExpectedLift*$tray.Dpi/96.0,[MidpointRounding]::AwayFromZero)
        if(!$tray.BottomDock -or $tray.BottomOffset -ne $px){
            $snapshot.Issues.Add("Tray $($tray.Hwnd) expected bottom offset $px px, found $($tray.BottomOffset) px.")
        }
        if(!$tray.ContentAligned){
            $snapshot.Issues.Add("Tray $($tray.Hwnd) does not match the native content bounds. Check for clipping.")
        }
    }
}
$report = [ordered]@{
    Timestamp=(Get-Date).ToString('o')
    App=$exe.FullName
    Version=$exe.VersionInfo.FileVersionRaw.ToString()
    ProcessIds=$owners
    ExpectedPerTray=$ExpectedLines
    ExpectedLiftDip=$ExpectedLift
    Trays=$snapshot.Trays
    Unassigned=$snapshot.Unassigned
    Issues=$snapshot.Issues
    Passed=($snapshot.Issues.Count -eq 0)
}
$report | ConvertTo-Json -Depth 8 | Out-File -LiteralPath $path -Encoding utf8 -NoClobber
foreach ($tray in $snapshot.Trays) {
    $b=$tray.Bounds
    Write-Host "$($tray.Class) $($tray.Hwnd) [$($b.Left),$($b.Top),$($b.Right),$($b.Bottom)] lines=$($tray.Lines.Count) layout=$($tray.Layout) bottomOffset=$($tray.BottomOffset)"
    foreach ($line in $tray.Lines) {
        $b=$line.Bounds
        Write-Host "  [$($b.Left),$($b.Top),$($b.Right),$($b.Bottom)] length=$($line.Length) thickness=$($line.Thickness) tray=$($line.TrayHits)/99 line=$($line.SelfHits) other=$($line.OtherHits) passThrough=$($line.PassThroughHits)/99 external=$(!$line.InsideTray) below=$($line.ExternalLower) backgrounds=$($line.Backgrounds|ConvertTo-Json -Compress)"
    }
}
Write-Host "Pass=$($report.Passed) report=$path"
if (!$report.Passed) { throw ($report.Issues -join ' ') }

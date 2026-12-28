#requires -Version 7.0
# Run in a fresh x64 pwsh process. Without -Apply this only reads live state.
# -Apply moves the actual Windows taskbar, never starting or stopping QiGe.
# Keep this process alive until the final restoration and report are complete.
[CmdletBinding()]
param(
    [string]$AppDir=(Join-Path $PSScriptRoot '..\.build\compact\栖格桌面'),
    [string]$Output=(Join-Path $PSScriptRoot '..\.build\qa'),
    [switch]$Apply
)
$ErrorActionPreference='Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitProcess) {throw 'Use 64-bit PowerShell 7 on Windows.'}
$exe=(Get-Item -LiteralPath (Join-Path $AppDir '栖格桌面.exe')).FullName
$version=(Get-Item -LiteralPath $exe).VersionInfo.FileVersionRaw.ToString()
$stamp=Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$mode=if ($Apply) {'apply'} else {'readonly'}
$reportPath=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ([IO.Path]::GetExtension($reportPath) -ine '.json' -or (Test-Path -LiteralPath $reportPath -PathType Container)) {
    $reportPath=Join-Path $reportPath "taskbar-052-$mode-$stamp.json"
}
if (Test-Path -LiteralPath $reportPath) {throw "Report already exists, choose a fresh path: $reportPath"}
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($reportPath))
Add-Type -AssemblyName PresentationFramework,System.Windows.Forms
$assembly=[Reflection.Assembly]::LoadFrom($exe)
if ($assembly.Location -ine $exe) {throw 'Different QiGe assembly already loaded. Start a fresh pwsh process.'}
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$position=$assembly.GetType('QiGe.TaskbarPosition',$true)
$height=$assembly.GetType('QiGe.TaskbarHeight')
$readEdge=$assembly.GetType('QiGe.WindowsTaskbarLocation',$true).GetMethod('Access',$flags)
$readHeight=if ($height) {$height.GetMethod('Access',$flags)}
$ids=[int[]]@(Get-Process -Name '栖格桌面' -ErrorAction SilentlyContinue | Where-Object Path -EQ $exe | Select-Object -ExpandProperty Id)

# Sample physical pixels from USER32. Only read titles belonging to the target
# executable, never the contents of other windows or the user's layout file.
if (-not ('QiGeLiveTaskbar52' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class QiGeLiveTaskbar52 {
    [StructLayout(LayoutKind.Sequential)] public struct Rect {
        public int Left, Top, Right, Bottom;
        public int Width { get { return Right-Left; } }
        public int Height { get { return Bottom-Top; } }
        public bool Contains(Rect r) { return r.Left>=Left && r.Right<=Right && r.Top>=Top && r.Bottom<=Bottom; }
        public int Overlap(Rect r) {
            int w=Math.Min(Right,r.Right)-Math.Max(Left,r.Left), h=Math.Min(Bottom,r.Bottom)-Math.Max(Top,r.Top);
            return w>0 && h>0 ? w*h : 0;
        }
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Info {
        public int Size;
        public Rect Bounds, WorkArea;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Device;
    }
    delegate bool MonitorProc(IntPtr monitor,IntPtr dc,IntPtr bounds,IntPtr data);
    delegate bool WinProc(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorProc proc,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref Info info);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(WinProc proc,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    // During a shell transition EnumWindows can omit a visible tray. Resolve
    // both classes directly as well, applying identical owner/visibility checks.
    static bool VisitWindows(WinProc proc,IntPtr data){
        var seen=new HashSet<IntPtr>();
        if(!EnumWindows((h,p)=>!seen.Add(h)||proc(h,p),data))return false;
        foreach(string cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
            var h=IntPtr.Zero;
            for(int i=0;i<64;i++){
                h=FindWindowEx(IntPtr.Zero,h,cls,null);
                if(h==IntPtr.Zero)break;
                if(seen.Add(h)&&!proc(h,data))return false;
            }
        }
        return true;
    }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int max);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder name,int max);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);
    public class Pixel {
        public int Percent, X, Y;
        public int[] RGB;
    }
    // Probe the same five physical points even while the bar is elsewhere.
    // Exclude colors from stability detection because the wallpaper can move.
    public static void SampleColors(Sample sample) {
        IntPtr prev=SetThreadDpiAwarenessContext(new IntPtr(-4));
        if(prev==IntPtr.Zero)return;
        IntPtr dc=GetDC(IntPtr.Zero);
        try {
            foreach(var screen in sample.Screens)foreach(int pct in new[]{14,19,24,73,78}) {
                int x=screen.Bounds.Left+screen.Bounds.Width*pct/100, y=screen.Bounds.Bottom-42;
                uint color=dc==IntPtr.Zero?UInt32.MaxValue:GetPixel(dc,x,y);
                var point=new Pixel{Percent=pct,X=x,Y=y};
                if(color!=UInt32.MaxValue)point.RGB=new[]{(int)color&255,(int)(color>>8)&255,(int)(color>>16)&255};
                screen.Samples.Add(point);
            }
        } finally {
            if(dc!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,dc);
            SetThreadDpiAwarenessContext(prev);
        }
    }
    public class Screen {
        public List<Pixel> Samples=new List<Pixel>();
        public string Device;
        public bool Primary;
        public Rect Bounds, WorkArea;
    }
    public class Window {
        public string Device, Name;
        public int Pid;
        public long Hwnd;
        public Rect Bounds, WorkArea;
    }
    public class Tray:Window {
        public int Edge, Thickness;
    }
    public class Tile:Window {
        public bool InsideWorkArea;
        public int OverlapPixels;
        public List<string> OverlappedTrays=new List<string>();
    }
    public class Sample {
        public List<Screen> Screens=new List<Screen>();
        public List<Tray> Trays=new List<Tray>();
        public List<Tile> Tiles=new List<Tile>();
    }
    public static Sample Capture(int[] owners) {
        IntPtr prev=SetThreadDpiAwarenessContext(new IntPtr(-4));
        if(prev==IntPtr.Zero) throw new InvalidOperationException("Per-monitor DPI context unavailable");
        try {
            var result=new Sample();
            var monitors=new Dictionary<IntPtr,Screen>();
            bool ok=EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr h,IntPtr dc,IntPtr bounds,IntPtr data) {
                var info=new Info{Size=Marshal.SizeOf(typeof(Info))};
                if(!GetMonitorInfo(h,ref info))return false;
                var screen=new Screen{Device=info.Device,Primary=(info.Flags&1)!=0,Bounds=info.Bounds,WorkArea=info.WorkArea};
                monitors[h]=screen;
                result.Screens.Add(screen);
                return true;
            },IntPtr.Zero);
            if(!ok||monitors.Count==0)throw new InvalidOperationException("Unable to read monitors");
            int shell;
            GetWindowThreadProcessId(GetShellWindow(),out shell);
            ok=VisitWindows(delegate(IntPtr h,IntPtr data) {
                int pid,cloaked;
                GetWindowThreadProcessId(h,out pid);
                bool qige=Array.IndexOf(owners,pid)>=0;
                if((pid!=shell&&!qige)||!IsWindowVisible(h)||IsIconic(h))return true;
                var text=new StringBuilder(512);
                if(qige) GetWindowText(h,text,text.Capacity); else GetClassName(h,text,text.Capacity);
                string name=text.ToString();
                if(qige?!name.StartsWith("栖格 • ",StringComparison.Ordinal):name!="Shell_TrayWnd"&&name!="Shell_SecondaryTrayWnd")return true;
                if(DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked!=0)return true;
                Rect r;
                Screen screen;
                if(!GetWindowRect(h,out r)||r.Width<=0||r.Height<=0||!monitors.TryGetValue(MonitorFromWindow(h,2),out screen))return true;
                Window item;
                if(qige) {
                    var tile=new Tile{InsideWorkArea=screen.WorkArea.Contains(r)};
                    result.Tiles.Add(tile);
                    item=tile;
                } else {
                    Rect b=screen.Bounds;
                    bool wide=r.Width>r.Height;
                    bool raisedBottom=wide && r.Width==b.Width && b.Bottom>=r.Bottom && b.Bottom-r.Bottom<=r.Height/2;
                    int edge=wide?(Math.Abs(r.Bottom-b.Bottom)<=3 || raisedBottom?0:Math.Abs(r.Top-b.Top)<=3?1:-1):
                        (Math.Abs(r.Left-b.Left)<=3?2:Math.Abs(r.Right-b.Right)<=3?3:-1);
                    var tray=new Tray{Edge=edge,Thickness=wide?r.Height:r.Width};
                    result.Trays.Add(tray);
                    item=tray;
                }
                item.Name=name; item.Device=screen.Device; item.Pid=pid; item.Hwnd=h.ToInt64();
                item.Bounds=r; item.WorkArea=screen.WorkArea;
                return true;
            },IntPtr.Zero);
            if(!ok)throw new InvalidOperationException("Unable to enumerate windows");
            foreach(var tile in result.Tiles)foreach(var tray in result.Trays) {
                int area=tile.Bounds.Overlap(tray.Bounds);
                if(area>0) {
                    tile.OverlapPixels+=area;
                    tile.OverlappedTrays.Add(tray.Device);
                }
            }
            result.Screens.Sort((x,y)=>String.CompareOrdinal(x.Device,y.Device));
            result.Trays.Sort((x,y)=>String.CompareOrdinal(x.Device,y.Device));
            result.Tiles.Sort((x,y)=>x.Hwnd.CompareTo(y.Hwnd));
            return result;
        } finally { SetThreadDpiAwarenessContext(prev); }
    }
}
'@
}

function Read-QiGePreference($Method,[object[]]$Arguments) {
    if (-not $Method) {return @{Index=-1;Error='API unavailable in this version'}}
    $reason=$Method.Invoke($null,$Arguments)
    return @{Index=$Arguments[0];Error=$reason}
}
$steps=[Collections.Generic.List[object]]::new()
$report=[ordered]@{
    Mode=$mode; App=$exe; Version=$version; Started=(Get-Date).ToString('o')
    EdgeNames=@('bottom','top','left','right'); HeightNames=@('standard','small')
    Steps=$steps; HeightTest='not requested'; Restored=$null; Errors=@(); Passed=$false
}
$initial=$null
function Measure-QiGeStep([string]$Name,[int]$Edge=-1,[int]$Size=-1,[string]$ApiError='') {
    $previous=[QiGeLiveTaskbar52]::Capture($ids) | ConvertTo-Json -Depth 10 -Compress
    $stable=$false
    for ($attempt=0; $attempt -lt 10; $attempt++) {
        Start-Sleep -Milliseconds 250
        $sample=[QiGeLiveTaskbar52]::Capture($ids)
        $current=$sample | ConvertTo-Json -Depth 10 -Compress
        if ($current -ceq $previous) {$stable=$true;break}
        $previous=$current
    }
    [QiGeLiveTaskbar52]::SampleColors($sample)
    $location=Read-QiGePreference $readEdge @(-1,$null)
    $preset=Read-QiGePreference $readHeight @(-1)
    $actual=$position.GetMethod('Current',$flags).Invoke($null,$null)
    $pixels=if ($height) {$height.GetMethod('Current',$flags).Invoke($null,$null)} else {$null}
    $obstructed=@($sample.Tiles | Where-Object OverlapPixels -GT 0).Count
    $outside=@($sample.Tiles | Where-Object InsideWorkArea -EQ $false).Count
    $issues=@()
    if ($ApiError) {$issues+=$ApiError}
    if (-not $stable) {$issues+='Unstable geometry'}
    if (-not $sample.Tiles.Count) {$issues+='No visible tiles for target executable'}
    if ($obstructed) {$issues+='Tiles overlap taskbar'}
    if ($outside) {$issues+='Tiles outside work area'}
    if (($sample.Trays.Device -join ',') -ne ($sample.Screens.Device -join ',')) {$issues+='Expected one visible taskbar on each screen'}
    if ($initial -and ($initial.Tiles.Hwnd -join ',') -ne ($sample.Tiles.Hwnd -join ',')) {$issues+='Visible tile windows changed'}
    if ($Edge -ge 0 -and ($actual -ne $Edge -or $location.Index -ne $Edge -or @($sample.Trays | Where-Object Edge -NE $Edge).Count)) {
        $issues+='Taskbar edge mismatch'
    }
    if ($Size -ge 0 -and ($preset.Index -ne $Size -or $pixels -le 0)) {$issues+='Height preset mismatch'}
    if ($Name -in 'small','standard') {
        $last=$steps[$steps.Count-1]
        if ($last.Height.Index -ne $Size) {
            foreach ($bar in $sample.Trays) {
                $before=($last.Trays | Where-Object Device -EQ $bar.Device).Thickness
                if (($Size -eq 1 -and $bar.Thickness -ge $before) -or ($Size -eq 0 -and $bar.Thickness -le $before)) {
                    $issues+="Physical height did not change as expected on $($bar.Device)"
                }
            }
        }
    }
    $step=[pscustomobject][ordered]@{
        Name=$Name; At=(Get-Date).ToString('o'); ExpectedEdge=$Edge; ExpectedHeight=$Size
        Position=$location; ActualEdge=$actual; Height=$preset; ActualHeightPx=$pixels; Stable=$stable
        Screens=$sample.Screens; Trays=$sample.Trays; Tiles=$sample.Tiles
        OverlapCount=$obstructed; OutsideCount=$outside; Issues=$issues; Passed=($issues.Count -eq 0)
    }
    $steps.Add($step)
    $trays=($sample.Trays | ForEach-Object {"$($_.Device)=$($_.Edge)/$($_.Thickness)px"}) -join ' '
    Write-Host "$Name $trays tiles=$($sample.Tiles.Count) overlap=$obstructed outside=$outside pass=$($step.Passed) $($issues -join ', ')"
    return $step
}

function Invoke-QiGeChange([type]$Type,[int]$Index) {
    if (-not $Apply) {throw 'No -Apply switch'}
    try {
        $task=$Type.GetMethod('ApplyAsync',$flags).Invoke($null,[object[]]@($Index))
        return $task.GetAwaiter().GetResult()
    } catch {return $_.Exception.GetBaseException().Message}
    finally {Start-Sleep -Milliseconds 2900}
}

try {
    $initial=Measure-QiGeStep 'bottom-baseline' $(if ($Apply) {0} else {-1})
    if ($Apply) {
        if ($version -notin '0.5.2.0','0.5.3.0','0.5.4.0','0.5.5.0','0.5.6.0','0.5.7.0','0.5.8.0','0.5.9.0','0.5.10.0','0.5.11.0','0.5.12.0' -or -not $height -or -not $position.GetMethod('ApplyAsync',$flags) -or -not $height.GetMethod('ApplyAsync',$flags)) {
            throw 'Apply requires 0.5.2 through 0.5.12 with taskbar position and height support.'
        }
        if (-not $initial.Passed) {throw 'Preflight failed. Check initial position, visible QiGe windows and monitors. Nothing changed.'}
        $original=$initial.Height.Index
        $canResize=$original -in 0,1 -and -not $initial.Height.Error
        if ($canResize) {$report.HeightTest='requested'} else {$report.HeightTest="skipped: $($initial.Height.Error)"}
        try {
            if ($canResize) {
                $null=Measure-QiGeStep 'small' 0 1 (Invoke-QiGeChange $height 1)
                $null=Measure-QiGeStep 'standard' 0 0 (Invoke-QiGeChange $height 0)
            }
            foreach ($index in 1,2,3) {
                $null=Measure-QiGeStep $report.EdgeNames[$index] $index -1 (Invoke-QiGeChange $position $index)
            }
        } finally {
            # Restoration must run even if sampling or one of the API calls failed.
            $report.Restored=$false
            try {
                $bottom=Measure-QiGeStep 'bottom' 0 -1 (Invoke-QiGeChange $position 0)
            } finally {
                if ($canResize) {
                    $last=Measure-QiGeStep 'restore-height' 0 $original (Invoke-QiGeChange $height $original)
                } else {$last=$bottom}
                if ($last) {
                    $sameBars=($last.Trays.Bounds | ConvertTo-Json -Compress) -ceq ($initial.Trays.Bounds | ConvertTo-Json -Compress)
                    $sameWork=($last.Screens.WorkArea | ConvertTo-Json -Compress) -ceq ($initial.Screens.WorkArea | ConvertTo-Json -Compress)
                    $report.Restored=$sameBars -and $sameWork -and $last.ActualEdge -eq 0 -and $last.Position.Index -eq 0 -and
                        (-not $canResize -or $last.Height.Index -eq $original)
                    $report.TileBoundsRestored=($last.Tiles.Bounds | ConvertTo-Json -Compress) -ceq ($initial.Tiles.Bounds | ConvertTo-Json -Compress)
                }
            }
        }
        if (-not $report.Restored) {$report.Errors+='Original Windows taskbar and work area not confirmed'}
    }
} catch {
    $report.Errors+=$_.Exception.Message
} finally {
    $report.Passed=$steps.Count -gt 0 -and -not $report.Errors.Count -and -not @($steps | Where-Object Passed -EQ $false).Count
    $report.Finished=(Get-Date).ToString('o')
    $report | ConvertTo-Json -Depth 10 | Out-File -LiteralPath $reportPath -Encoding utf8 -NoClobber
    Write-Host "mode=$mode pass=$($report.Passed) restored=$($report.Restored) report=$reportPath"
}
if ($report.Errors.Count) {throw ($report.Errors -join ' ')}
if ($Apply -and -not $report.Passed) {throw 'Taskbar checks failed. See the per-step issues in the report.'}

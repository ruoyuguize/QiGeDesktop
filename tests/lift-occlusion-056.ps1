#requires -Version 7.0
# Use a fresh x64 pwsh session. This shows a temporary, non-topmost test
# window, never rearranges existing windows and makes no settings changes.
[CmdletBinding()]
param(
    [string]$AppDir=(Join-Path $PSScriptRoot '..\.build\compact\栖格桌面'),
    [string]$Output=(Join-Path $PSScriptRoot "..\.build\work-0509\occlusion-$(Get-Date -Format 'yyyyMMdd-HHmmss-fff').json")
)
$ErrorActionPreference='Stop'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use x64 PowerShell 7 on Windows.'}
$exe=Get-Item -LiteralPath (Join-Path $AppDir '栖格桌面.exe')
$session=(Get-Process -Id $PID).SessionId
$owners=[int[]]@(Get-Process -Name '栖格桌面' -ErrorAction Ignore | Where-Object {
    $_.SessionId -eq $session -and $_.Path -eq $exe.FullName
} | Select-Object -ExpandProperty Id)
if(!$owners.Count){throw "Start $($exe.FullName) first."}
$path=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if(Test-Path -LiteralPath $path){throw "Choose an unused report path: $path"}
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
Add-Type -AssemblyName System.Windows.Forms
if(!('QiGeOcclusion56' -as [type])){
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class QiGeOcclusion56 {
    [StructLayout(LayoutKind.Sequential)] public struct R {
        public int L,T,Rt,B;
        public int W=>Rt-L;
        public int H=>B-T;
        public bool Contains(R other)=>L<=other.L&&T<=other.T&&Rt>=other.Rt&&B>=other.B;
    }
    [StructLayout(LayoutKind.Sequential)] struct Monitor {
        public int Size;
        public R Bounds,Work;
        public int Flags;
    }
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h,int flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m,ref Monitor info);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr h,IntPtr prev,string cls,string name);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out R rect);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] struct Point {public int X,Y;}
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int mode);
    public static bool OwnsEdge(IntPtr h,R r){
        foreach(int dy in new[]{1,6,12})foreach(int column in new[]{1,2,3}){
            var target=WindowFromPoint(new Point{X=r.L+r.W*column/4,Y=r.B-dy});
            if(target!=h&&GetAncestor(target,2)!=h)return false;
        }
        return true;
    }
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int GetFrame(IntPtr h,int attr,out R value,int size);
    public static R Frame(IntPtr h){
        R r;
        if(GetFrame(h,9,out r,16)!=0&&!GetWindowRect(h,out r))throw new Exception("Test window unavailable.");
        return r;
    }
    public class Tray {
        public bool Primary,Visible;
        public R Screen,Work,Bar,Bridge;
        public int Lift=>Screen.B-Bar.B;
        public bool Aligned=>Bar.Equals(Bridge);
        public List<R> Lines=new List<R>();
    }
    static IEnumerable<IntPtr> Windows(string cls,string name){
        var seen=new HashSet<IntPtr>();
        IntPtr h=IntPtr.Zero;
        while((h=FindWindowEx(IntPtr.Zero,h,cls,name))!=IntPtr.Zero){
            if(!seen.Add(h)||seen.Count>1024)throw new Exception("Unstable window enumeration.");
            yield return h;
        }
    }
    public static List<Tray> Read(int[] owners){
        var result=new List<Tray>();
        int shell;
        GetWindowThreadProcessId(GetShellWindow(),out shell);
        if(shell==0)throw new Exception("Explorer unavailable.");
        foreach(string cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"})
        foreach(var h in Windows(cls,null)){
            int pid;
            GetWindowThreadProcessId(h,out pid);
            if(pid!=shell)continue;
            var m=MonitorFromWindow(h,2);
            var info=new Monitor{Size=Marshal.SizeOf<Monitor>()};
            var tray=new Tray{Primary=cls=="Shell_TrayWnd",Visible=IsWindowVisible(h)&&!IsIconic(h)};
            if(!GetMonitorInfo(m,ref info)||!GetWindowRect(h,out tray.Bar))continue;
            tray.Screen=info.Bounds;tray.Work=info.Work;
            var bridge=FindWindowEx(h,IntPtr.Zero,"Windows.UI.Composition.DesktopWindowContentBridge",null);
            if(bridge!=IntPtr.Zero)GetWindowRect(bridge,out tray.Bridge);
            foreach(var line in Windows("STATIC","栖格任务栏分隔线")){
                int owner,cloaked;
                GetWindowThreadProcessId(line,out owner);
                if(Array.IndexOf(owners,owner)<0||!IsWindowVisible(line)||IsIconic(line)||MonitorFromWindow(line,2)!=m)continue;
                if(DwmGetWindowAttribute(line,14,out cloaked,4)==0&&cloaked!=0)continue;
                R r;
                if(GetWindowRect(line,out r))tray.Lines.Add(r);
            }
            tray.Lines.Sort((a,b)=>a.T.CompareTo(b.T));
            result.Add(tray);
        }
        return result;
    }
}
'@
}

$steps=[Collections.Generic.List[object]]::new()
$notes=[Collections.Generic.List[string]]::new()
$report=[ordered]@{Version=$exe.VersionInfo.FileVersion; Started=(Get-Date).ToString('o'); Steps=$steps; Notes=$notes; Passed=$false}
function Measure-OcclusionStep([string]$Mode) {
    $timer=[Diagnostics.Stopwatch]::StartNew()
    $readySince=-1
    do {
        [Windows.Forms.Application]::DoEvents()
        $trays=[QiGeOcclusion56]::Read($owners)
        $tray=$trays | Where-Object Primary | Select-Object -First 1
        if(!$tray){throw 'Missing primary taskbar.'}
        $problems=[Collections.Generic.List[string]]::new()
        $frame=$null
        if($Mode -notin 'baseline','closed'){
            if($form.IsDisposed){throw 'Test window closed.'}
            $frame=[QiGeOcclusion56]::Frame($form.Handle)
        }
        # Explorer can hide the native taskbar or park it beyond the display
        # during fullscreen. Its HWND must still be present after restoration.
        $parked=($Mode -eq 'fullscreen' -and (!$tray.Visible -or $tray.Bar.T -ge $tray.Screen.B))
        if(!$parked){
            if(!$tray.Aligned){$problems.Add('Native content and tray bounds differ.')}
            if($tray.Bar.W -le $tray.Bar.H -or $tray.Bar.T -le $tray.Screen.T -or $tray.Lift -lt 0){
                $problems.Add('Requires a bottom taskbar.')
            }
        }
        if($Mode -ne 'baseline'){
            if($trays.Count -ne $baseline.Trays.Count){$problems.Add('Tray count changed.')}
            foreach($prior in $baseline.Trays){
                $current=$trays|Where-Object {$_.Screen.Equals($prior.Screen)}|Select-Object -First 1
                if(!$current){$problems.Add('Screen disappeared.');continue}
                if(!$prior.Primary -and ($current.Lift -ne $prior.Lift -or !$current.Aligned)){
                    $problems.Add("Other screen offset or alignment changed at x=$($prior.Screen.L).")
                }
            }
        }
        if($Mode -eq 'maximized'){
            if(![QiGeOcclusion56]::IsZoomed($form.Handle) -or !$frame.Contains($tray.Work)){
                $problems.Add('Test window did not maximize across the work area.')
            }
            if($tray.Lift -ne 0 -or $tray.Bar.T -lt $tray.Work.B){$problems.Add('Taskbar overlaps maximized application.')}
            if($tray.Lines.Count -ne 2){$problems.Add('Expected both separator lines.')}
            foreach($line in $tray.Lines){
                if(!$tray.Bar.Contains($line) -or $line.T -lt $tray.Work.B){$problems.Add('Separator extends into application area.')}
            }
        }elseif($Mode -eq 'fullscreen'){
            if(!$frame.Contains($tray.Screen)){$problems.Add('Test window did not cover the screen.')}
            if(!$parked -and $tray.Lift -ne 0){$problems.Add('Taskbar still raised in fullscreen.')}
            if($tray.Lines.Count){$problems.Add('Separator visible in fullscreen.')}
        }elseif($Mode -ne 'baseline'){
            if($tray.Lift -ne $origin.Lift -or $tray.Lines.Count -ne $origin.Lines.Count){
                $problems.Add('Offset or separators differ from baseline.')
            }
        }
        $bottomInput=$null
        if($Mode -in 'maximized','fullscreen' -and [QiGeOcclusion56]::GetForegroundWindow() -eq $form.Handle){
            $area=if($Mode -eq 'maximized'){$tray.Work}else{$tray.Screen}
            $bottomInput=[QiGeOcclusion56]::OwnsEdge($form.Handle,$area)
            if(!$bottomInput){$problems.Add('Application bottom edge did not receive all 9 hit tests.')}
        }
        $elapsed=$timer.ElapsedMilliseconds
        if($problems.Count){$readySince=-1}
        elseif($readySince -lt 0){$readySince=$elapsed}
        if($readySince -ge 0 -and $elapsed-$readySince -ge 300 -and $elapsed -ge 950){break}
        Start-Sleep -Milliseconds 65
    }while($timer.ElapsedMilliseconds -lt 4000)
    if(!$problems.Count -and ($readySince -lt 0 -or $elapsed-$readySince -lt 300)){$problems.Add('Insufficient stable samples.')}
    $foreground=($null -ne $frame -and [QiGeOcclusion56]::GetForegroundWindow() -eq $form.Handle)
    if($Mode -in 'maximized','fullscreen' -and $null -eq $bottomInput){$notes.Add("No foreground input check in $Mode. Only geometry was verified.")}
    $s=[pscustomobject]@{Mode=$Mode; WaitMs=$elapsed; StableFromMs=$readySince; BottomInput=$bottomInput; TestWindow=$frame; Foreground=$foreground; Parked=$parked; Trays=$trays; Issues=$problems; Passed=($problems.Count -eq 0)}
    $steps.Add($s)
    Write-Host "$Mode offset=$($tray.Lift) px aligned=$($tray.Aligned) lines=$($tray.Lines.Count) pass=$($s.Passed) $($problems -join ' ')"
    return $s
}
$saved=[QiGeOcclusion56]::SetThreadDpiAwarenessContext([IntPtr](-4))
if(!$saved){throw 'Physical pixel coordinates unavailable.'}
try{
    $baseline=Measure-OcclusionStep baseline
    if(!$baseline.Passed){throw 'Unusable baseline.'}
    $origin=$baseline.Trays|Where-Object Primary|Select-Object -First 1
    if(!$origin.Lift){
        $notes.Add('Baseline already docked. Another maximized window or zero lift can mask lift suppression and restoration. Only baseline equality can be checked.')
    }
    if($origin.Lines.Count -ne 2){$notes.Add('Baseline does not show both lines. Fullscreen suppression may be inconclusive.')}
    $work=$origin.Work
    $screen=$origin.Screen
    $normal=[Drawing.Rectangle]::new($work.L+[int]($work.W/4),$work.T+[int]($work.H/4),[int]($work.W/2),[int]($work.H/2))
    $form=[Windows.Forms.Form]::new()
    try{
        $form.Text='栖格桌面 · 任务栏遮挡测试'
        $form.StartPosition='Manual'
        $form.Bounds=$normal
        $form.TopMost=$false
        $form.BackColor=[Drawing.Color]::FromArgb(23,51,65)
        $label=[Windows.Forms.Label]::new()
        $label.Dock='Fill';$label.TextAlign='MiddleCenter';$label.ForeColor=[Drawing.Color]::White
        $label.Text='正在检查任务栏避让，完成后自动关闭'
        $form.Controls.Add($label)
        $form.Show()
        $null=Measure-OcclusionStep normal
        $form.WindowState='Maximized'
        $null=Measure-OcclusionStep maximized
        $form.WindowState='Normal'
        $form.Bounds=$normal
        $null=Measure-OcclusionStep restored
        $form.FormBorderStyle='None'
        $form.Bounds=[Drawing.Rectangle]::new($screen.L,$screen.T,$screen.W,$screen.H)
        $null=Measure-OcclusionStep fullscreen
        $form.Bounds=$normal
        $form.FormBorderStyle='Sizable'
        $form.Bounds=$normal
        $null=Measure-OcclusionStep restoredAgain
    }finally{
        $form.Close();$form.Dispose()
    }
    $null=Measure-OcclusionStep closed
    $report.Passed=(!$steps.Where({!$_.Passed}).Count)
}catch{
    $notes.Add($_.Exception.Message)
    throw
}finally{
    [void][QiGeOcclusion56]::SetThreadDpiAwarenessContext($saved)
    $report|ConvertTo-Json -Depth 8|Out-File -LiteralPath $path -Encoding utf8 -NoClobber
    foreach($note in $notes){Write-Warning $note}
    Write-Host "Report $path"
}
if(!$report.Passed){throw 'Occlusion checks failed. See report.'}

# PowerShell 7 x64. Read-only by default. No clicks, focus forcing, screenshots or file output.
# .\tests\show-desktop.ps1 -Toggle -Rounds 3
# .\tests\show-desktop.ps1 -Toggle -Pure   # enter pure/hidden mode yourself first
# Start with a normal foreground window. Leave the keyboard and mouse idle during each pair.
param(
    [string]$AppDir,
    [string]$LayoutPath=(Join-Path $HOME '.QiGeDesktop\layout.json'),
    [switch]$Pure,
    [switch]$Toggle,
    [ValidateRange(1,10)][int]$Rounds=1,
    [ValidateRange(0,800)][int]$MaxDelayMs=120
)
$ErrorActionPreference='Stop'
if (![Environment]::Is64BitProcess) {throw 'Use x64 PowerShell.'}
if (!$AppDir) {
    $AppDir=(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\QiGeDesktop_is1').InstallLocation
}
$exe=(Resolve-Path -LiteralPath (Join-Path $AppDir '栖格桌面.exe')).Path
$session=(Get-Process -Id $PID).SessionId
$apps=@(Get-Process -Name '栖格桌面' -ErrorAction SilentlyContinue | Where-Object SessionId -eq $session)
if ($apps.Count -ne 1 -or $apps[0].Path -ne $exe) {throw 'Expected one running instance from the selected directory.'}
$expected=(Get-Content -LiteralPath $LayoutPath -Encoding utf8 -Raw | ConvertFrom-Json).Tiles.Count
if (!$expected) {throw 'A saved layout with at least one tile is required.'}
if (!('QiGeShowDesktop' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
public static class QiGeShowDesktop {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Point { public int X,Y; }
    [StructLayout(LayoutKind.Explicit,Size=40)] struct Input {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
        public Input(ushort key,uint flags){Type=1;Key=key;Flags=flags;}
    }
    delegate bool Visit(IntPtr w,IntPtr context);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visit callback,IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w,StringBuilder text,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out Rect bounds);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr w,uint flag);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint SendInput(uint count,Input[] input,int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int attr,out int value,int size);

    static bool Desktop(IntPtr w){
        return w!=IntPtr.Zero && (w==GetShellWindow() || FindWindowEx(w,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero
            && GetOwner(w)==GetOwner(GetShellWindow()) && IsWorker(w));
    }
    static int GetOwner(IntPtr w){int pid;GetWindowThreadProcessId(w,out pid);return pid;}
    static bool IsWorker(IntPtr w){
        IntPtr h=IntPtr.Zero;
        while((h=FindWindowEx(IntPtr.Zero,h,"WorkerW",null))!=IntPtr.Zero)if(h==w)return true;
        return false;
    }
    static void Press(){
        foreach(int key in new[]{1,2,4,16,17,18,0x5B,0x5C,0x44})
            if(GetAsyncKeyState(key)<0)throw new Exception("Keyboard or mouse in use. Test interrupted.");
        var keys=new[]{new Input(0x5B,0),new Input(0x44,0),new Input(0x44,2),new Input(0x5B,2)};
        if(SendInput(4,keys,40)!=4)throw new Exception("Windows rejected Win+D.");
    }
    public sealed class Result {
        public int Visible,Hits,MissedSamples,Samples;
        public long DesktopMs=-1,StableMs=-1;
        public bool DesktopForeground,Ready,Restored;
    }
    static void Sample(Process app,int expected,Result r){
        if(app.HasExited)throw new Exception("Target exited.");
        r.DesktopForeground=Desktop(GetForegroundWindow());
        r.Visible=r.Hits=0;
        const string prefix="栖格 • ";
        var title=new StringBuilder(prefix.Length+1);
        if(!EnumWindows((w,context)=>{
            if(GetOwner(w)!=app.Id || !IsWindowVisible(w) || GetWindowText(w,title,title.Capacity)!=prefix.Length ||
                title.ToString()!=prefix)return true;
            r.Visible++;
            int cloak;Rect rect;
            if(IsIconic(w)||DwmGetWindowAttribute(w,14,out cloak,4)!=0||cloak!=0||!GetWindowRect(w,out rect))return true;
            var p=new Point{X=(rect.Left+rect.Right)/2,Y=rect.Top+(int)Math.Round(22*GetDpiForWindow(w)/96.0)};
            if(GetAncestor(WindowFromPoint(p),2)==w)r.Hits++;
            return true;
        },IntPtr.Zero))throw new Exception("Cannot enumerate windows.");
        r.Ready=r.Visible==expected && r.Hits==expected;
    }
    public static Result Run(Process app,int expected,bool toggle){
        var dpi=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try{
            var r=new Result();
            Sample(app,expected,r);
            if(!toggle)return r;
            var initial=GetForegroundWindow();
            if(initial==IntPtr.Zero||Desktop(initial)||GetShellWindow()==IntPtr.Zero||r.Visible!=expected)
                throw new Exception("Start with a normal window in front and the requested tile mode active.");
            var timer=Stopwatch.StartNew();
            Press();
            try{
                while(!Desktop(GetForegroundWindow()) && timer.ElapsedMilliseconds<2000)Thread.Sleep(5);
                if(!Desktop(GetForegroundWindow()))throw new Exception("Desktop did not become foreground.");
                r.DesktopMs=timer.ElapsedMilliseconds;
                // Watch past the 750 ms fallback poll. A late occlusion cancels any earlier success.
                do{
                    Sample(app,expected,r);
                    if(!r.DesktopForeground)throw new Exception("Foreground changed during sampling.");
                    r.Samples++;
                    if(!r.Ready){r.MissedSamples++;r.StableMs=-1;}
                    else if(r.StableMs<0)r.StableMs=timer.ElapsedMilliseconds-r.DesktopMs;
                    Thread.Sleep(8);
                }while(timer.ElapsedMilliseconds-r.DesktopMs<1050);
            }finally{
                // Never send another shortcut into a different foreground application.
                if(Desktop(GetForegroundWindow())){
                    Press();
                    timer.Restart();
                    while(GetForegroundWindow()!=initial && timer.ElapsedMilliseconds<1800)Thread.Sleep(15);
                    r.Restored=GetForegroundWindow()==initial;
                }
            }
            return r;
        }finally{SetThreadDpiAwarenessContext(dpi);}
    }
}
'@
}
if ($Pure) {$expected=0}
if (!$Toggle) {$Rounds=1}
for ($i=1;$i -le $Rounds;$i++) {
    if ($i -gt 1) {Start-Sleep -Milliseconds 500}
    $result=[QiGeShowDesktop]::Run($apps[0],$expected,$Toggle.IsPresent)
    $result | Select-Object @{Name='Round';Expression={$i}},DesktopForeground,Visible,Hits,Ready,Samples,MissedSamples,DesktopMs,StableMs,Restored
    if ($Toggle -and (!$result.Restored -or !$result.Ready -or $result.StableMs -lt 0 -or $result.StableMs -gt $MaxDelayMs)) {
        throw "Win+D round $i failed. Check foreground restoration and stable title hits within $MaxDelayMs ms."
    }
}

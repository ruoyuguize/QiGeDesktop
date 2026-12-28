#requires -Version 7.0
# .\tests\measure-taskbar-057.ps1 -Seconds 12 -Output .\tray.json
# Keep the desktop clear of maximized apps. Click the tray's blank areas
# manually after the prompt. Recovery means return to the initial bounds,
# not time since a click. Transitions shorter than one sample can be missed.
[CmdletBinding()]
param(
    [ValidateRange(1,120)][int]$Seconds=12,
    [string]$Output
)
$ErrorActionPreference='Stop'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use x64 PowerShell 7 on Windows.'}
if($Output){
    $path=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
    if(Test-Path -LiteralPath $path){throw "Choose a new output file. Already exists: $path"}
    if(![IO.Directory]::Exists([IO.Path]::GetDirectoryName($path))){throw 'Output directory does not exist.'}
}
if(!('QiGeTrayMonitor057' -as [type])){
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

public static class QiGeTrayMonitor057 {
    [StructLayout(LayoutKind.Sequential)] public struct Rect {
        public int L,T,R,B;
        public bool Same(Rect b)=>L==b.L && T==b.T && R==b.R && B==b.B;
    }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {
        public int Size;
        public Rect Screen,Work;
        public uint Flags;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr h,IntPtr prev,string cls,string title);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h,ref MonitorInfo info);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWaitableTimerEx(IntPtr sa,string name,uint flags,uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr timer,ref long due,int period,IntPtr callback,IntPtr state,bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    public class Change {
        public double AtMs;
        public string Kind;
        public Rect Tray;
        public long BridgeHwnd;
        public Rect? Bridge;
        public int BottomGapPx;
        public bool Foreground;
        public bool? ContentAligned;
        public double? RecoveryMs;
    }
    public class Track {
        public string Class;
        public long TrayHwnd;
        public Rect Screen;
        public int BaselineGapPx;
        public int Deviations,Recoveries,UnalignedSamples,MissingBridgeSamples;
        public bool Lost;
        public List<Change> Changes=new List<Change>();
        internal IntPtr H,Child;
        internal Rect Baseline;
        internal double? Away;
        internal void Read(double time,IntPtr foreground,bool rediscover){
            if(Lost)return;
            Rect b,c=default;
            if(!GetWindowRect(H,out b)){
                Lost=true; Changes.Add(new Change{AtMs=time,Kind="TrayLost"}); return;
            }
            if(rediscover||Child==IntPtr.Zero)
                Child=FindWindowEx(H,IntPtr.Zero,"Windows.UI.Composition.DesktopWindowContentBridge",null);
            bool found=Child!=IntPtr.Zero&&GetWindowRect(Child,out c);
            if(!found){Child=IntPtr.Zero;MissingBridgeSamples++;}
            else if(!b.Same(c))UnalignedSamples++;
            bool active=foreground==H;
            if(Changes.Count>0){
                var last=Changes[Changes.Count-1];
                if(last.Tray.Same(b)&&active==last.Foreground&&last.BridgeHwnd==Child.ToInt64()&&
                   (!found||last.Bridge.Value.Same(c)))return;
            }else{
                Baseline=b; BaselineGapPx=Screen.B-b.B;
            }
            var row=new Change{AtMs=time,Kind=Changes.Count==0?"Baseline":"Changed",
                Tray=b,BridgeHwnd=Child.ToInt64(),BottomGapPx=Screen.B-b.B,Foreground=active};
            if(found){row.Bridge=c;row.ContentAligned=b.Same(c);}
            bool atBaseline=b.Same(Baseline)&&found&&b.Same(c);
            if(!atBaseline&&!Away.HasValue){
                Away=time; Deviations++; row.Kind="Deviation";
            }else if(atBaseline&&Away.HasValue){
                row.RecoveryMs=Math.Round(time-Away.Value,3);row.Kind="Restored";
                Away=null;Recoveries++;
            }
            Changes.Add(row);
        }
    }
    public class Report {
        public string StartedUtc;
        public double DurationMs,MaxIntervalMs;
        public int Samples;
        public List<Track> Trays=new List<Track>();
    }
    static void Discover(Report data){
        uint owner;
        if(GetWindowThreadProcessId(GetShellWindow(),out owner)==0)return;
        foreach(var cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
            var h=IntPtr.Zero;
            for(int n=0;n<64;n++){
                h=FindWindowEx(IntPtr.Zero,h,cls,null);
                if(h==IntPtr.Zero)break;
                uint pid;
                if(GetWindowThreadProcessId(h,out pid)==0||pid!=owner||data.Trays.Exists(t=>!t.Lost&&t.H==h))continue;
                var m=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
                if(GetMonitorInfo(MonitorFromWindow(h,2),ref m))
                    data.Trays.Add(new Track{Class=cls,TrayHwnd=h.ToInt64(),H=h,Screen=m.Screen});
            }
        }
    }
    public static Report Capture(int seconds){
        var old=SetThreadDpiAwarenessContext(new IntPtr(-4));
        if(old==IntPtr.Zero)throw new InvalidOperationException("Physical pixel coordinates unavailable.");
        var timer=IntPtr.Zero;
        try{
            var result=new Report();
            Discover(result);
            if(result.Trays.Count==0)throw new InvalidOperationException("Native taskbar unavailable.");
            // A private one-shot timer avoids changing global clock resolution.
            timer=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x100002);
            result.StartedUtc=DateTime.UtcNow.ToString("o");
            var watch=Stopwatch.StartNew();
            double last=0,nextScan=0;
            while(true){
                double now=Math.Round(watch.Elapsed.TotalMilliseconds,3);
                bool scan=now>=nextScan;
                if(scan){Discover(result);nextScan=now+250;}
                var fg=GetForegroundWindow();
                foreach(var t in result.Trays)t.Read(now,fg,scan);
                result.Samples++;result.MaxIntervalMs=Math.Max(result.MaxIntervalMs,now-last);last=now;
                if(now>=seconds*1000){result.DurationMs=now;break;}
                long delay=-50000; // 5 ms
                if(timer==IntPtr.Zero||!SetWaitableTimer(timer,ref delay,0,IntPtr.Zero,IntPtr.Zero,false)
                    ||WaitForSingleObject(timer,50)!=0)Thread.Sleep(5);
            }
            result.MaxIntervalMs=Math.Round(result.MaxIntervalMs,3);
            return result;
        }finally{
            if(timer!=IntPtr.Zero)CloseHandle(timer);
            SetThreadDpiAwarenessContext(old);
        }
    }
}
'@
}
Write-Host "开始记录 $Seconds 秒。请手动点击任务栏左、右两侧空白，最后留两秒观察复位。"
$report=[QiGeTrayMonitor057]::Capture($Seconds)
if($Output){
    $report|ConvertTo-Json -Depth 8|Out-File -LiteralPath $path -Encoding utf8 -NoClobber
    Write-Host "报告 $path"
}
Write-Host "实际时长 $($report.DurationMs) ms，采样 $($report.Samples) 次，最长间隔 $($report.MaxIntervalMs) ms。"
foreach($tray in $report.Trays){
    Write-Host "$($tray.Class) HWND=$($tray.TrayHwnd) 基线上移 $($tray.BaselineGapPx) px，偏离 $($tray.Deviations) 次，恢复 $($tray.Recoveries) 次。"
    $tray.Changes|Select-Object AtMs,Kind,@{n='Top';e={$_.Tray.T}},@{n='Bottom';e={$_.Tray.B}},
        BottomGapPx,Foreground,ContentAligned,RecoveryMs|Format-Table -AutoSize
}
Write-Host '恢复时间从首次观测到偏离开始计算。短于采样间隔的变化可能漏记，切换最大化窗口也会引起偏移。'

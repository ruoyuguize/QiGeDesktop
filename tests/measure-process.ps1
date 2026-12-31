# Read counters for one running instance only. No window activation or document contents.
param(
    [string]$AppDir,
    [ValidateRange(5,3600)][int]$Seconds=120,
    [string]$Output
)
$ErrorActionPreference='Stop'
if(!$AppDir){
    $AppDir=(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\QiGeDesktop_is1').InstallLocation
}
$exe=(Resolve-Path -LiteralPath (Join-Path $AppDir '栖格桌面.exe')).Path
$instances=@(Get-Process -Name '栖格桌面' -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)
if($instances.Count -ne 1){throw '请先启动待测目录的栖格桌面，保持一个实例。'}
if(!$Output){$Output=Join-Path (Split-Path -Parent $PSScriptRoot) '.build\qa'}
$Output=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
[void][IO.Directory]::CreateDirectory($Output)
if(-not ('QiGeMetrics.Resources' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace QiGeMetrics {
    public static class Resources {
        [DllImport("user32.dll")]
        public static extern uint GetGuiResources(IntPtr process, uint kind);
    }
}
'@
}
$p=$instances[0]
try{
    $version=$p.MainModule.FileVersionInfo.FileVersion
    $lifetime=[math]::Round(((Get-Date)-$p.StartTime).TotalMinutes,1)
    $handle=$p.Handle
    $timer=[Diagnostics.Stopwatch]::StartNew()
    $samples=@(foreach($i in 0..$Seconds){
        $p.Refresh()
        if($p.HasExited){throw '采样期间进程已退出，请重新测量。'}
        [pscustomobject]@{
            ElapsedMs=$timer.ElapsedMilliseconds
            CpuMs=$p.TotalProcessorTime.TotalMilliseconds
            WorkingSet=$p.WorkingSet64
            PrivateBytes=$p.PrivateMemorySize64
            Handles=$p.HandleCount
            Threads=$p.Threads.Count
            GDI=[QiGeMetrics.Resources]::GetGuiResources($handle,0)
            USER=[QiGeMetrics.Resources]::GetGuiResources($handle,1)
            Responding=$p.Responding
        }
        if($i -lt $Seconds){Start-Sleep -Milliseconds 1000}
    })
    $name='process-'+$version+'-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff')+'.csv'
    $file=Join-Path $Output $name
    $samples|Export-Csv -LiteralPath $file -NoTypeInformation -Encoding UTF8
    $duration=$samples[-1].ElapsedMs-$samples[0].ElapsedMs
    [pscustomobject]@{
        FileVersion=$version
        UptimeMinutesAtStart=$lifetime
        DurationMs=$duration
        CpuPercentOfOneCore=[math]::Round(100*($samples[-1].CpuMs-$samples[0].CpuMs)/$duration,3)
        AverageWorkingSetMiB=[math]::Round(($samples|Measure-Object WorkingSet -Average).Average/1MB,1)
        AveragePrivateMiB=[math]::Round(($samples|Measure-Object PrivateBytes -Average).Average/1MB,1)
        HandleChange=$samples[-1].Handles-$samples[0].Handles
        GdiChange=[int]$samples[-1].GDI-[int]$samples[0].GDI
        UserChange=[int]$samples[-1].USER-[int]$samples[0].USER
        NotRespondingSamples=@($samples|Where-Object {-not $_.Responding}).Count
        CsvPath=$file
    }
}finally{$p.Dispose()}

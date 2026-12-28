#requires -Version 7.0
# Offline only. Input is a text trace with one "Click Shell_... at ..." header
# per trial, not the JSON produced by measure-taskbar-057.ps1.
# .\tests\analyze-positions-059.ps1 -Path .\popup.txt,.\rapid.txt -RequireNoReset
# The old sampler confirms the cancel click but does not query the popup again.
# New traces may add "menuClosed=True" or "menuClosed=False" after desktop up.
[CmdletBinding()]
param(
    [Parameter(Position=0,Mandatory)][string[]]$Path,
    [switch]$RequireNoReset,
    [Nullable[int]]$ExpectedBottom
)
$ErrorActionPreference='Stop'

function Read-PositionTrial([string]$file,[int]$trial,[string[]]$lines) {
    if($lines[0] -notmatch '^Click (Shell_(?:Secondary)?TrayWnd) at (-?\d+),(-?\d+) '){
        throw "Invalid trial header in $file, trial $trial"
    }
    $tray=$Matches[1]; $x=[int]$Matches[2]; $y=[int]$Matches[3]
    $top=$bottom=$away=$menu=$closed=$null
    $maxMs=0.0; $changes=0; $phase='Before'
    $recovery=@{}
    $peak=@{Before=0;Right=0;Desktop=0;Left=0}
    $notices=$noticeMoves=$allMoves=$samples=$leftDown=$leftUp=0
    $frames=$unknown=$min=$max=$shifted=$null
    $hook=$false; $state='Start'
    $issues=[Collections.Generic.List[string]]::new()
    foreach($line in $lines){
        if($line -match '^loc=(-?\d+) '){$hook=([long]$Matches[1] -ne 0)}
        elseif($line -match '^([\d.]+) ms tray=-?\d+,(-?\d+),-?\d+,(-?\d+) content=-?\d+,(-?\d+),-?\d+,(-?\d+) '){
            $ms=[double]$Matches[1]; $t=[int]$Matches[2]; $b=[int]$Matches[3]
            if($null -eq $top){
                if($phase -ne 'Before' -or $b -le $t){$issues.Add('Invalid baseline')}
                $top=$t; $bottom=$b
            }
            $peak[$phase]=[Math]::Max($peak[$phase],[Math]::Abs($b-$bottom))
            # As with measure-taskbar-057, recovery starts at the first
            # observed deviation, not at the click or the event callback.
            if($t -ne $top -or $b -ne $bottom -or [int]$Matches[4] -ne $top -or [int]$Matches[5] -ne $bottom){
                if($null -eq $away){$away=$ms; $cause=$phase; $changes++}
            }elseif($null -ne $away){
                $recovery[$cause]=[Math]::Round([Math]::Max([double]$recovery[$cause],$ms-$away),2)
                $maxMs=[Math]::Max($maxMs,$ms-$away); $away=$null
            }
        }elseif($line -match '^[\d.]+ ms notice (\w+) obj=0 sub=0 t=(-?\d+) '){
            # Even a focus event can contain a displaced top. Only 800B
            # counts as a location event, and it may arrive after recovery.
            $moved=($null -ne $top -and [int]$Matches[2] -ne $top)
            if($moved){$allMoves++}
            if($Matches[1] -eq '800B'){
                $notices++
                if($moved){$noticeMoves++}
            }
        }elseif($line -match '^[\d.]+ right down$' -and $state -eq 'Start'){
            $phase='Right'; $state='RightDown'
        }elseif($line -match '^[\d.]+ right up$' -and $state -eq 'RightDown'){
            $state='RightUp'
        }elseif($line -match '^[\d.]+ (Xaml_WindowedPopupClass|#32768)$' -and $state -eq 'RightUp'){
            $menu=$Matches[1]; $state='Popup'
        }elseif($line -match '^[\d.]+ desktop down$' -and $state -eq 'Popup'){
            $phase='Desktop'; $state='DesktopDown'
        }elseif($line -match '^[\d.]+ desktop up$' -and $state -eq 'DesktopDown'){
            $state='DesktopUp'
        }elseif($line -match '^(?:[\d.]+ )?menuClosed=(True|False)$' -and $state -eq 'DesktopUp'){
            $closed=($Matches[1] -eq 'True')
            if(!$closed){$issues.Add('Menu still open')}
        }elseif($line -match '^[\d.]+ ms down$' -and $state -in 'Start','LeftUp'){
            $phase='Left'; $state='LeftDown'; $leftDown++
        }elseif($line -match '^[\d.]+ ms up$' -and $state -eq 'LeftDown'){
            $state='LeftUp'; $leftUp++
        }elseif($line -match '^samples=(\d+)$'){
            $samples=[int]$Matches[1]
        }elseif($line -match '^startPixels frames=(\d+) unknown=(\d+) min=(-?\d+) max=(-?\d+) shifted=(\d+) failure=(.*)$'){
            $frames=[int]$Matches[1]; $unknown=[int]$Matches[2]
            $min=[int]$Matches[3]; $max=[int]$Matches[4]; $shifted=[int]$Matches[5]
            if($Matches[6]){$issues.Add($Matches[6])}
        }elseif($line -match '(?:skipped|input changed|no popup|^(?:[\d.]+ )?(?:right|desktop|ms) (?:up|down)$|^menuClosed=| ms tray=)'){
            $issues.Add($line)
        }
    }
    if($state -notin 'DesktopUp','LeftUp' -or $leftDown -ne $leftUp){$issues.Add("Incomplete sequence ($state)")}
    if(!$hook -or !$samples -or $null -eq $top){$issues.Add('Missing position data or hook')}
    if($null -ne $ExpectedBottom -and $ExpectedBottom -ne $bottom){$issues.Add('Wrong baseline')}
    if(!$frames -or $unknown -or $min -lt 0 -or $max -lt $min){$issues.Add('Incomplete pixel data')}
    $stable=(!$issues.Count -and !$changes -and !$allMoves -and !$shifted -and $max -eq $min)
    [pscustomobject]@{
        File=$file; Trial=$trial; Tray=$tray; X=$x; Y=$y; Samples=$samples; BaselineBottom=$bottom
        NativeMenu=$menu; CancelClick=if($phase -ne 'Left'){$state -eq 'DesktopUp'}; MenuClosed=$closed
        LeftClicks=$leftUp; RightBottomDeltaPx=$peak.Right; DesktopBottomDeltaPx=$peak.Desktop; LeftBottomDeltaPx=$peak.Left
        Deviations=$changes; MaxRecoveryMs=if($changes -and $null -eq $away){[Math]::Round($maxMs,2)}
        RightRecoveryMs=$recovery.Right; DesktopRecoveryMs=$recovery.Desktop; LeftRecoveryMs=$recovery.Left
        LocationNotices=$notices; LocationResetNotices=$noticeMoves; AllDisplacedNotices=$allMoves
        Frames=$frames; Unknown=$unknown; MinPx=$min; MaxPx=$max; Shifted=$shifted
        Issues=$issues -join ', '; NoReset=$stable
    }
}

$failed=0
foreach($name in $Path){
    $file=Get-Item -LiteralPath $name
    $raw=[IO.File]::ReadAllText($file.FullName)
    $blocks=[regex]::Split($raw,'(?m)(?=^Click )')
    $trial=0
    foreach($block in $blocks){
        if(!$block.Trim()){continue}
        $trial++
        $row=Read-PositionTrial $file.Name $trial ($block -split '\r?\n')
        if(!$row.NoReset){$failed++}
        $row
    }
    if(!$trial){throw "No trials in $name"}
}
if($RequireNoReset -and $failed){throw "$failed trial(s) with displacement or incomplete data."}

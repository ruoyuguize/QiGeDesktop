param([Parameter(Mandatory=$true)][string]$Output,[string]$Archive,[string]$Compiler)
$ErrorActionPreference='Stop'
$Output=[IO.Path]::GetFullPath($Output)
$work=Join-Path $Output 'native-build'
[void][IO.Directory]::CreateDirectory($work)
$archiveHash='7C0007CC1A1A1F6A3124FEE3551FC3653A301D3162AEBA78ED9ECF4CDD16AEA3'
$tapHash='EE4051D9E1805DC9B940CAA77816423F9CBA31A9F9B5EA51DB840405D365D19C'
if(!$Archive){$Archive=$env:QIGE_TTB_ARCHIVE}
if(!$Archive){
 $Archive=Join-Path $work 'TranslucentTB-portable-x64.zip'
 if(!(Test-Path -LiteralPath $Archive)){
  Invoke-WebRequest -Uri 'https://github.com/TranslucentTB/TranslucentTB/releases/download/2026.4/TranslucentTB-portable-x64.zip' -OutFile $Archive
 }
}
if((Get-FileHash -LiteralPath $Archive).Hash -ne $archiveHash){throw 'Unexpected upstream package'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=[IO.Compression.ZipFile]::OpenRead($Archive)
try{
 $tap=@($zip.Entries|Where-Object Name -eq 'ExplorerTAP.dll')
 if($tap.Count -ne 1){throw 'ExplorerTAP not found'}
 $bin=Join-Path $Output 'ExplorerTAP.dll'
 [IO.Compression.ZipFileExtensions]::ExtractToFile($tap[0],$bin,$true)
 if((Get-FileHash -LiteralPath $bin).Hash -ne $tapHash){throw 'Unexpected ExplorerTAP.dll'}
}finally{$zip.Dispose()}

# Only compile the XAML branch, with the upstream brush and service contracts.
$worker=[IO.File]::ReadAllText("$PSScriptRoot\TranslucentTB\taskbar\taskbarattributeworker.cpp").Replace("`r`n","`n")
$sha=[Security.Cryptography.SHA256]::Create()
try{$digest=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($worker))).Replace('-','')}finally{$sha.Dispose()}
if($digest -ne 'D6385505D0CEC5EE7D4A7E8197410990A3D11BB00275FE860B5206558CB6A4B3'){throw 'Upstream worker changed, review the pinned source'}
$start=$worker.IndexOf('void TaskbarAttributeWorker::SetAttribute(')
$begin=$worker.IndexOf('if (m_TaskbarService)',$start)
$end=$worker.IndexOf("`n`telse`n",$begin)
if($start -lt 0 -or $begin -lt 0 -or $end -le $begin){throw 'SetAttribute branch missing'}
[IO.File]::WriteAllText("$work\taskbar-xaml.inc",$worker.Substring($begin,$end-$begin))
$contract=""
foreach($name in 'ITaskbarAppearanceService','IVersionedApi'){
 $idl=[IO.File]::ReadAllText("$PSScriptRoot\ExplorerTAP\$name.idl")
 $iid=[guid]([regex]::Match($idl,'uuid\(([\da-f-]+)\)').Groups[1].Value)
 $constant=if($name -eq 'IVersionedApi'){'VersionIID'}else{'ServiceIID'}
 $contract+="constexpr GUID $constant = "+$iid.ToString('X')+";"+[Environment]::NewLine
 $contract+="struct $name : IUnknown {"+[Environment]::NewLine
 foreach($m in [regex]::Matches($idl,'HRESULT\s+\w+\([^\)]*\);')){
   $method=$m.Value -replace '\[(in|out)(, string)?\]\s*','' -replace '^HRESULT ','virtual HRESULT STDMETHODCALLTYPE ' -replace ';$',' = 0;'
   $contract+="    $method"+[Environment]::NewLine
 }
 $contract+="};"+[Environment]::NewLine
}
[IO.File]::WriteAllText("$work\service-contract.inc",$contract)
if(!$Compiler){$Compiler=(Get-Command g++.exe -CommandType Application).Source}
$tool=Join-Path (Split-Path -Parent $Compiler) 'dlltool.exe'
[IO.File]::WriteAllText("$work\appearance.def","LIBRARY ExplorerTAP.dll`nEXPORTS`nInjectExplorerTAP`n")
Push-Location -LiteralPath $work
try{
 & $tool -m i386:x86-64 -d appearance.def -l libTaskbar.a
 if($LASTEXITCODE){throw 'Failed to link official taskbar API'}
 # No C++ exceptions or RTTI cross the external COM vtables. Keep calls
 # indirect, including when the only implementation is in the shell.
 & $Compiler -std=c++17 -m64 -O2 -fno-exceptions -fno-rtti -fno-devirtualize -Wall -Wextra -static -shared -s -D_M_AMD64=100 '-Wl,--no-insert-timestamp' '-Wl,--dynamicbase,--nxcompat,--high-entropy-va' '-I.' "-I$PSScriptRoot\Common" "$PSScriptRoot\qige-appearance.cpp" '-L.' -lTaskbar -luser32 -lole32 -o "$Output\QiGeAppearance.dll"
 if($LASTEXITCODE){throw 'Failed to compile QiGeAppearance'}
 & $Compiler -std=c++17 -m64 -O2 -fno-exceptions -fno-rtti -Wall -Wextra -static -shared -s '-Wl,--no-insert-timestamp' '-Wl,--dynamicbase,--nxcompat,--high-entropy-va' "$PSScriptRoot\qige-tray-position.cpp" -luser32 -lcomctl32 -o "$Output\QiGeTrayPosition.dll"
 if($LASTEXITCODE){throw 'Failed to compile QiGeTrayPosition'}
}finally{Pop-Location}
$license=Join-Path $Output 'TranslucentTB-LICENSE.md'
[IO.File]::Copy("$PSScriptRoot\LICENSE.md",$license,$true)
if(Test-Path -LiteralPath "$PSScriptRoot\licenses"){
 $notice=Get-ChildItem -LiteralPath "$PSScriptRoot\licenses" -File |Sort-Object Name|ForEach-Object { $_.Name;[IO.File]::ReadAllText($_.FullName) }
 [IO.File]::WriteAllText("$Output\TranslucentTB-NOTICES.txt",($notice -join [Environment]::NewLine))
}
"Native appearance engine $((Get-FileHash -LiteralPath "$Output\QiGeAppearance.dll").Hash)"

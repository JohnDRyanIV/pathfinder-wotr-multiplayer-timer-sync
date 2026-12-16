@echo off
setlocal
set "WOTR_TEST_ROOT=%~dp0bin\stack-test"
set "WOTR_TRACE_STACKS=1"
if /I "%~1"=="--aoo" set "WOTR_TRACE_AOO=1"
set "WOTR_CHECK_ONLY="
if /I "%~1"=="--check" set "WOTR_CHECK_ONLY=1"
powershell.exe -NoProfile -Command ^
  "$ErrorActionPreference='Stop';" ^
  "$roles='Host','Client'; $hashes=@{};" ^
  "foreach($role in $roles) {" ^
  "  $game=Join-Path $env:WOTR_TEST_ROOT $role; $exe=Join-Path $game 'Wrath.exe';" ^
  "  if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw ('Missing '+$exe)};" ^
  "  $mods=Join-Path $game 'Mods\00_WOTRMultiplayer';" ^
  "  foreach($file in 'WOTRMultiplayer.dll','WOTRMultiplayer.Networking.dll','WOTRMultiplayer.Logging.dll','WOTRMultiplayer.Localization.dll') {" ^
  "    $hash=(Get-FileHash -LiteralPath (Join-Path $mods $file)).Hash;" ^
  "    if($hashes[$file] -and $hashes[$file] -ne $hash){throw ('Host and client differ: '+$file)}; $hashes[$file]=$hash;" ^
  "  };" ^
  "};" ^
  "$dll=Join-Path $mods 'WOTRMultiplayer.dll'; $metadata=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll));" ^
  "$build=if($metadata.Contains('SelectEnvironmentalTrack')){'Gate and timer sync'}elseif($metadata.Contains('TickEnvironmentalDelay')){'Timer sync'}else{'No environmental sync'};" ^
  "Write-Host $build ' - matching DLLs -' $hashes['WOTRMultiplayer.dll'].Substring(0,12);" ^
  "foreach($role in $roles) {" ^
  "  $game=Join-Path $env:WOTR_TEST_ROOT $role; $exe=Join-Path $game 'Wrath.exe';" ^
  "  if(Get-Process -Name Wrath -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $exe}){Write-Host $role 'already running'; continue};" ^
  "  if($env:WOTR_CHECK_ONLY){Write-Host $role 'ready'; continue};" ^
  "  Write-Host 'Opening' $role;" ^
  "  Start-Process -FilePath $exe -WorkingDirectory $game -WindowStyle Normal -ArgumentList ('-force-d3d11 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile Player-'+$role+'.log');" ^
  "}"
if errorlevel 1 (
    echo Could not start the test pair. Check the paths and builds above.
    if not defined WOTR_CHECK_ONLY pause
    exit /b 1
)
if not defined WOTR_CHECK_ONLY powershell.exe -NoProfile -File "%~dp0tools\Place-TestWindows.ps1"
exit /b 0


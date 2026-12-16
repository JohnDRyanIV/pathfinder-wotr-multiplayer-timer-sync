param([ValidateSet('current','upstream')][string]$Version='current',[int]$Timeout=150)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/build.ps1"
if (Get-Process Wrath -ErrorAction SilentlyContinue) {throw 'Close the existing test pair first'}
$roles=@('Host','Client')
$run=Join-Path $root ("bin/regression/"+(Get-Date -Format yyyyMMdd-HHmmss)+"-"+$Version)
$saveRoot=Join-Path $env:USERPROFILE 'AppData/LocalLow/Owlcat Games/WotR Multiplayer Test Host_______/Saved Games'
$save=Get-Item "$saveRoot/Manual_457_Blackwater__*.zks"
if (@($save).Count -ne 1) {throw 'Expected one isolated Blackwater test save'}
$source=if ($Version -eq 'upstream') {"$live/upstream-640a7a49-20261214-123117/Host"} else {"$root/src/WOTRMultiplayer/bin/Release/net481"}
$files=Get-ChildItem "$source/WOTRMultiplayer*.dll"
if ($files.Count -ne 4) {throw 'Expected four mod libraries'}
$jobs=@()
$offsets=@{}
New-Item -ItemType Directory $run | Out-Null
Write-Output $run
$save.FullName | Set-Content -Encoding ASCII "$run/save"
(Get-FileHash $save.FullName).Hash | Set-Content "$run/save.sha256"
$files | ForEach-Object { "$($_.Name) $((Get-FileHash $_.FullName).Hash)" } | Set-Content "$run/build.txt"
foreach ($role in $roles) {
    $mods="$live/$role/Mods"
    if (Test-Path "$mods/LocalRegression") {throw 'Previous driver still present'}
    New-Item -ItemType Directory "$run/$role" | Out-Null
    foreach ($file in $files) { Copy-Item -LiteralPath "$mods/00_WOTRMultiplayer/$($file.Name)" -Destination "$run/$role" }
    Get-ChildItem "$mods/00_WOTRMultiplayer/logs/*.log" | ForEach-Object {$offsets[$_.FullName]=$_.Length}
}
$env:WOTR_PAIR_RUN=$run
$env:WOTR_TRACE_DELAYS='1'
'1' | Set-Content "$run/active"
try {
    foreach ($role in $roles) {
        $mods="$live/$role/Mods"
        foreach ($file in $files) {
            Copy-Item -LiteralPath $file.FullName -Destination "$mods/00_WOTRMultiplayer" -Force
            if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash "$mods/00_WOTRMultiplayer/$($file.Name)").Hash) {throw 'Build mismatch'}
        }
        New-Item -ItemType Directory "$mods/LocalRegression" | Out-Null
        Copy-Item "$build/LocalRegression.dll" "$mods/LocalRegression"
        '{"Id":"LocalRegression","DisplayName":"Local regression","Author":"Local","Version":"1.0.0","ManagerVersion":"0.32.4","AssemblyName":"LocalRegression.dll","EntryMethod":"LocalRegression.Driver.Load","Requirements":["WOTRMultiplayer"]}' | Set-Content -Encoding ASCII "$mods/LocalRegression/Info.json"
    }
    foreach ($role in $roles) {
        $jobs+=Start-Process -FilePath "$live/$role/Wrath.exe" -WorkingDirectory "$live/$role" -ArgumentList "-force-d3d11 -screen-fullscreen 0 -screen-width 960 -screen-height 540 -logFile Regression-$role.log" -WindowStyle Hidden -PassThru
    }
    $until=(Get-Date).AddSeconds($Timeout)
    $prev=''
    do {
        Start-Sleep 2
        $state=foreach ($role in $roles) {
            if (Test-Path "$run/$role.trace"){Get-Content "$run/$role.trace" -Tail 1} else {'boot'}
        }
        $now=$state -join ' | '
        if ($now -ne $prev) {Write-Output $now; $prev=$now}
        if ($now -match 'failed' -or @($state -match ' done$').Count -eq 2 -or ($jobs | Where-Object HasExited)) {break}
    } while ((Get-Date) -lt $until)
} finally {
    '1' | Set-Content "$run/stop"
    foreach ($proc in $jobs) {if (!$proc.WaitForExit(12000)) { $null=$proc.CloseMainWindow(); $null=$proc.WaitForExit(6000) }}
    $env:WOTR_PAIR_RUN=$null
    $env:WOTR_TRACE_DELAYS=$null
    foreach ($role in $roles) {
        $mods="$live/$role/Mods"
        foreach ($file in Get-ChildItem "$mods/00_WOTRMultiplayer/logs/*.log" | Sort-Object Name) {
            if ($file.Length -le [long]$offsets[$file.FullName]) {continue}
            $stream=[IO.File]::Open($file.FullName,'Open','Read','ReadWrite')
            $dest=[IO.File]::Open("$run/$role.log",'Append','Write')
            try {$stream.Position=[long]$offsets[$file.FullName];$stream.CopyTo($dest)} finally {$stream.Dispose();$dest.Dispose()}
        }
    }
    if ($jobs | Where-Object {!$_.HasExited}) {throw "Test process still open. Backups are in $run"}
    foreach ($role in $roles) {
        $mods="$live/$role/Mods"
        foreach ($file in $files) {Copy-Item -LiteralPath "$run/$role/$($file.Name)" -Destination "$mods/00_WOTRMultiplayer" -Force}
        if (Test-Path "$mods/LocalRegression") {Move-Item -LiteralPath "$mods/LocalRegression" -Destination "$run/$role/LocalRegression"}
    }
}
if (@($state -match ' done$').Count -ne 2) {throw 'Incomplete test. Inspect traces.'}


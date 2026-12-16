param(
    [string[]]$Legacy = @(),
    [string]$FirstTimer,
    [string]$BeforeEffects,
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$tests = "$root/src/WOTRMultiplayer.UnitTests"
$bin = "$tests/bin/Release/net481"
if (!$env:WOTR_PATH) { $env:WOTR_PATH = "$root/bin/live/Host" }
if (!$SkipBuild) {
    dotnet build "$tests/WOTRMultiplayer.UnitTests.csproj" -c Release --no-restore -p:LangVersion=preview -v:q
    if ($LASTEXITCODE) { throw 'Build failed' }
}
$csc = Join-Path (Split-Path (Get-Command dotnet).Source) "sdk/$(dotnet --version)/Roslyn/bincore/csc.dll"
$fx = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
$work = "$root/bin/regression/mock-$([guid]::NewGuid())"
function Invoke-RollReplay([string]$Source, [string]$Mode) {
    $sourcePath = (Resolve-Path -LiteralPath $Source).Path
    Write-Host "$Mode $sourcePath"
    foreach ($name in 'WOTRMultiplayer','WOTRMultiplayer.Networking','WOTRMultiplayer.Logging','WOTRMultiplayer.Localization') {
        Copy-Item -LiteralPath "$sourcePath/$name.dll" -Destination $work -Force
    }
    Write-Host "SHA256 $((Get-FileHash -LiteralPath "$work/WOTRMultiplayer.dll").Hash)"
    $refs = @("$fx/mscorlib.dll","$fx/System.dll","$fx/System.Core.dll","$env:WOTR_PATH/Wrath_Data/Managed/netstandard.dll")
    foreach ($name in 'WOTRMultiplayer','WOTRMultiplayer.Networking','FakeItEasy','Microsoft.Extensions.Logging.Abstractions','Assembly-CSharp','UnityEngine.CoreModule') {
        $refs += "$work/$name.dll"
    }
    # The mod exposes its internals to this assembly name.
    $exe = "$work/WOTRMultiplayer.UnitTests.exe"
    dotnet $csc /nologo /target:exe /langversion:latest "/define:$Mode" "/out:$exe" ($refs | ForEach-Object {"/reference:$_"}) "$PSScriptRoot/BlackwaterReplay.cs"
    if ($LASTEXITCODE) { throw 'Replay compilation failed' }
    & $exe
    if ($LASTEXITCODE) { throw "Replay failed for $sourcePath" }
}

New-Item -ItemType Directory -Path $work | Out-Null
try {
    Get-ChildItem -LiteralPath $bin -Filter '*.dll' | Where-Object Name -ne 'WOTRMultiplayer.UnitTests.dll' | Copy-Item -Destination $work
    Copy-Item -LiteralPath "$bin/WOTRMultiplayer.UnitTests.dll.config" -Destination "$work/WOTRMultiplayer.UnitTests.exe.config"
    foreach ($old in $Legacy) { Invoke-RollReplay $old LEGACY }
    if ($FirstTimer) { Invoke-RollReplay $FirstTimer 'LEGACY,FIRST_TIMER' }
    if ($BeforeEffects) { Invoke-RollReplay $BeforeEffects BEFORE_EFFECTS }
    Invoke-RollReplay $bin CURRENT
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
$filter = 'FullyQualifiedName~EnvironmentalDelaySyncTests|FullyQualifiedName~EnvironmentalGateTests|FullyQualifiedName~TeslaTrapTests|FullyQualifiedName~MechanicalEventTests|FullyQualifiedName~MechanicalComparisonTests|FullyQualifiedName~AreaRoundExecutionTests|FullyQualifiedName~TurnSpeedTests|FullyQualifiedName~EffectRollTests'
dotnet test "$tests/WOTRMultiplayer.UnitTests.csproj" -c Release --no-build --no-restore --filter $filter -v:minimal
if ($LASTEXITCODE) { throw 'Multiplayer regression tests failed' }


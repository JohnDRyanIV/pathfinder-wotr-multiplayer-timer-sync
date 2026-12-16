$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
Set-Location -LiteralPath $root
$live=Join-Path $root 'bin/live'
$managed=Join-Path $live 'Host/Wrath_Data/Managed'
$build=Join-Path $root 'bin/regression/driver'
New-Item -ItemType Directory -Force -Path $build | Out-Null
$refs=@("$managed/Owlcat.Runtime.UI.dll","$managed/Assembly-CSharp.dll","$managed/UnityEngine.CoreModule.dll","$managed/UnityModManager/UnityModManager.dll","$managed/UnityModManager/0Harmony.dll","$managed/netstandard.dll","$live/Host/Mods/00_WOTRMultiplayer/WOTRMultiplayer.dll","$live/Host/Mods/00_WOTRMultiplayer/WOTRMultiplayer.Networking.dll")
$csc=Join-Path (Split-Path (Get-Command dotnet).Source) "sdk/$(dotnet --version)/Roslyn/bincore/csc.dll"
$fx="$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
$refs+=@("$fx/mscorlib.dll","$fx/System.dll","$fx/System.Core.dll")
dotnet $csc /nologo /target:library /langversion:latest /optimize "/out:$build/LocalRegression.dll" ($refs | ForEach-Object {"/reference:$_"}) "$PSScriptRoot/Driver.cs"
if ($LASTEXITCODE) {throw 'Driver compilation failed'}


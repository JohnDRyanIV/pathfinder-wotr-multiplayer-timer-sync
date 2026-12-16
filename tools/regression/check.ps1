param([switch]$Historical, [switch]$Engine)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$logs = Join-Path $root "bin/regression-logs/$(Get-Date -Format yyyyMMdd-HHmmss-fff)"
New-Item -ItemType Directory -Path $logs | Out-Null
Write-Host "Full logs in $logs"

function Invoke-RegressionStage([string]$Name, [scriptblock]$Action) {
    $log = Join-Path $logs "$Name.log"
    Write-Host "Running $Name"
    try {
        & $Action *>&1 | ForEach-Object { $_.ToString() } | Out-File -FilePath $log -Encoding utf8
        if ($LASTEXITCODE -ne 0) { throw "Exit code $LASTEXITCODE" }
        if ($Name -in @('solution','replay')) {
            $minimum = if ($Name -eq 'solution') { 3 } else { 1 }
            $runs = @(Select-String -LiteralPath $log -Pattern 'Passed!\s.*Total:\s+[1-9]')
            if ($runs.Count -lt $minimum) { throw "Expected at least $minimum NUnit results. Check test discovery." }
        }
        if ($Name -eq 'python' -and !(Select-String -LiteralPath $log -Pattern 'Ran [1-9][0-9]* tests? in ' -Quiet)) {
            throw 'No Python test run was reported. Check discovery and the Python interpreter.'
        }
    } catch {
        $_ | Out-String | Out-File -FilePath $log -Encoding utf8 -Append
        Get-Content -LiteralPath $log -Tail 28 | ForEach-Object {
            Write-Host ($_.Substring(0, [Math]::Min(260, $_.Length)))
        }
        throw "$Name failed. See $log"
    }
    Get-Content -LiteralPath $log |
        Where-Object { $_ -match '^\s*(Build succeeded|\d+ Warning\(s\)|Passed!|REPRODUCED|Archived area round|Area round sequences|Spiked Pit scoped|Ran \d+ tests?)' } |
        Select-Object -Last 14 | ForEach-Object { Write-Host ($_.Substring(0, [Math]::Min(200, $_.Length))) }
}

$archives = @{}
if ($Historical) {
    $archives.Legacy = @('bin/live/upstream-640a7a49-20261214-123117/Host', 'bin/live/pre-tesla-cast-20261214-171328/Host')
    $archives.FirstTimer = 'bin/live/prior-run-20261214-120807/Host'
    $archives.BeforeEffects = 'bin/live/pre-spider-20261215-024525/Host'
}

$originalPath = $env:WOTR_PATH
Push-Location $root
try {
    if (!$env:WOTR_PATH) { $env:WOTR_PATH = Join-Path $root 'bin/live/Host' }
    Invoke-RegressionStage 'build' {
        dotnet build src/WOTRMultiplayer.sln -c Release --no-restore -p:LangVersion=preview -v:q
    }
    Invoke-RegressionStage 'replay' {
        & ./tools/regression/mock.ps1 -SkipBuild @archives
    }
    Invoke-RegressionStage 'solution' {
        dotnet test src/WOTRMultiplayer.sln -c Release --no-build --no-restore -v:minimal
    }
    Invoke-RegressionStage 'python' {
        # Windows PowerShell treats unittest's progress on stderr as error records.
        $ErrorActionPreference = 'Continue'
        python -B -m unittest discover -s tools/regression -p 'test_*.py'
    }
    if ($Engine) {
        Invoke-RegressionStage 'engine' {
            dotnet build tools/engine -c Release -v:q
            if ($LASTEXITCODE) { throw 'Engine tool build failed' }
            $tool = "bin/engine/Release/net$((dotnet --version).Split('.')[0]).0/Engine.dll"
            foreach ($probe in @(
                @('shape','Components.AddIncomingDamageTrigger','ITargetRulebookHandler`1<Kingmaker.RuleSystem.Rules.Damage.RuleDealDamage>'),
                @('callers','AreaEffectEntityData::HandleTimeChanged','AreaEffectEntityData::Tick '),
                @('callees','AbilityAreaEffectRunAction::OnRound','AreaEffectEntityData::get_InGameUnitsInside'),
                @('patches','AbilityAreaEffectLogic::HandleRound','AreaEffectEntityPatches.cs')
            )) {
                # The index prints the assembly fingerprint to stderr.
                $ErrorActionPreference = 'Continue'
                $lines = @(dotnet $tool $probe[0] $probe[1] 20 2>&1)
                $ErrorActionPreference = 'Stop'
                $lines
                if ($LASTEXITCODE -ne 0 -or !($lines | Select-String -SimpleMatch -Pattern $probe[2])) {
                    throw "Check engine index and game version for $($probe[1])"
                }
            }
            if ($env:RT_PATH) {
                # Exercise separate modules and return to WotR without changing WOTR_PATH.
                $ErrorActionPreference = 'Continue'
                $shape = @(dotnet $tool --game rt shape Kingmaker.Networking.UnitCommandMessage 8 2>&1)
                if ($LASTEXITCODE -or !($shape -like '*unitCommandList*<Kingmaker.UnitLogic.Commands.Base.UnitCommandParams>*')) { throw 'RT command payload failed' }
                $shape
                $calls = @(dotnet $tool --game rt callers CommandNetManager::SendAllCommands 5 2>&1)
                if ($LASTEXITCODE -or !($calls -like '*NetworkingManager::SendPackets*')) { throw 'RT command index failed' }
                $rng = @(dotnet $tool --game rt --assembly Kingmaker.Utility.Random methods PFStatefulRandom::GetStates 5 2>&1)
                if ($LASTEXITCODE -or !($rng -like '*PFStatefulRandom::GetStates*')) { throw 'RT stream index failed' }
                $dice = @(dotnet $tool --game wotr callees RulebookEvent+Dice::D 5 2>&1)
                if ($LASTEXITCODE -or !($dice -like '*UnityEngine.Random::Range*')) { throw 'WotR dice index failed' }
                $ErrorActionPreference = 'Stop'
                $calls
                $rng
                $dice
            }
        }
    }
    Write-Host 'Regression checks completed.'
} finally {
    Pop-Location
    $env:WOTR_PATH = $originalPath
}

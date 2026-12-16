# Multiplayer regression checks

Use the [connected runner](connected.md) for the Acture TCP pair, captured Blackwater regression, fault controls and PID-restricted Unity probes. Run `python -B tools/regression/paired.py suite` after refreshing Release.

## Complete checks and failure logs

Run from the repository root in PowerShell with restored .NET Framework 4.8.1 dependencies, a .NET SDK and Python 3.9+. Set WOTR_PATH to the game folder or use the default bin/live/Host. Release avoids the Debug deployment step.

```powershell
& ./tools/regression/check.ps1
& ./tools/regression/check.ps1 -Historical -Engine
```

The first command builds the solution, runs the current compiled replay and focused fixtures, runs all NUnit suites and discovers Python tests. The focused count overlaps the solution total. `-Historical` adds the four local archives listed below. A missing archive fails the check. Use `mock.ps1` directly for custom paths. `-Engine` builds the [standalone metadata tool](../engine/README.md) with SDK 8+ and probes caller, callee and patch lookup. A changed game can invalidate the probes. Check the [engine fingerprint](../../docs/dev/engine-index.md) before updating expectations.

Each stage stops on failure. The console shows selected lines or a bounded failure tail. Full stage logs, including archive hashes and traces, are under the printed `bin/regression-logs/<run>/` path. Search that stage for the first failing test or exception. Logs can include machine paths. Keep them local. These commands never launch or deploy the game.

## Find the earliest aligned discrepancy

With `WOTR_TRACE_ATTACKS=1` on both peers the comparator checks host sends against client processing and separately counts `Stage=rule` entries by unit, index and target. For a unique host-only entry it reports any single corresponding client approval in that window. This is contextual evidence. The prefix has no command ordinal and can run before a dead-target check. Inspect the roll, impact and `Full attack end` trace as well. The latter records the bound command ordinal, final index, last approval, last rule, interrupt flag and result. Short commands include up to 16 method names. Timeout or stale bindings can be released before this trace.

When `RT_PATH` is set, `-Engine` also probes Rogue Trader's command and RNG modules and switches back to WotR dice. Leave the variable unset for WotR-only checks.

```powershell
$h = 'bin/live/Host/Mods/00_WOTRMultiplayer/logs/wotr-multiplayer-20261215.log'
$c = 'bin/live/Client/Mods/00_WOTRMultiplayer/logs/wotr-multiplayer-20261215.log'
python -B tools/regression/compare_mechanics.py $h $c
python -B tools/regression/compare_mechanics.py $h $c --match Sirocco
rg -n '^' $c | Select-Object -Skip 20784 -First 9
```

Choose logs from the same test. The comparator uses the last mod session in each file, pairs adjacent turn starts by area instance, area seed, unit and turn seed, and preserves raw 1-based line numbers. Check open tails, unaligned windows, early startup and missing probes manually. The tool excludes host-only SkillPerception, collapses repeated spider death observations and skips description helpers. It reports the first affected **window** per category. Multiple events within that window can interleave. A count difference may reflect timing. A missing log entry cannot establish a missing native action.

- RNG compares result and numeric turn seed per rule stream. Execution counts flag extra or missing observations. Use `--match` for literal, case-insensitive event keys or warning text. A filtered clean result applies only to the selected evidence.
- Membership compares requested target lists. Inspect missing-target warnings for actual resolution. Lifecycle and buff traces currently cover Clemency spiders and selected snapshot warnings. Pre-correction state differences are diagnostic only. See [trace switches](../../docs/dev/synchronization.md#diagnostics-and-limits).
- Exit 0 means shared aligned evidence without observed differences, 1 means findings and 2 means inconclusive input or usage error. A report of incomplete alignment still matters when findings exist. Each input is limited to 64 MiB, 500,000 lines and 1 MiB per line. Extract paired runs if necessary and preserve offsets.
- December 15 control data contains the first pit roll mismatch at host 20910 and client 18563. With `--match Sirocco` expect the extra client save at 20789. These are older DLLs.

## Current build replay

Run from the repository root in Windows PowerShell with the usual restored .NET Framework 4.8.1 build environment. Set WOTR_PATH to the game folder if bin/live/Host is unavailable. The replay uses the local managed game assemblies. No running game, Steam session, saves or network connection is required.

```powershell
.\tools\regression\mock.ps1
# Reuse existing Release binaries only when they are up to date
.\tools\regression\mock.ps1 -SkipBuild
```

The default command builds the Release unit test project and its dependencies, runs the console replay and then runs focused timer, gate, Tesla, effect, speed, mechanical event and diagnostic NUnit fixtures. A failure stops the script. Each build runs in a fresh process with copies of its four mod DLLs and shared test dependencies under bin/regression. The script prints the main DLL SHA-256. It never deploys to the game. The separate experimental pair.ps1 launches real game windows and is unnecessary here.

## Historical comparison

Use trusted archives from the same game and dependency versions. These example directories are local captures, excluded from Git. Each must contain WOTRMultiplayer.dll and its Networking, Localization and Logging DLLs.

```powershell
$old = @(
    'bin/live/upstream-640a7a49-20261214-123117/Host'
    'bin/live/pre-tesla-cast-20261214-171328/Host'
)
.\tools\regression\mock.ps1 -Legacy $old -FirstTimer bin/live/prior-run-20261214-120807/Host
```

Legacy expects the two-argument RollDice method and the recorded divergence. FirstTimer additionally expects the original three-argument Tick method. Omit either option if those snapshots are unavailable. The current build always runs. A missing DLL or incompatible API is an error.

Use `-BeforeEffects bin/live/pre-spider-20261215-024525/Host` for an intermediate build that has the Tesla fix and still uses the current turn for pit saves. The replay invokes the older roll processor directly. The current build gets a separate control and a simulated pit callback with the captured effect ID.

## What the checks establish

* For A, B, A the four archived effect sets preserve only the first A and B. Current mechanical recording assigns 1, 2, 3. This tests storage in each assembly. The client replay and Harmony tests run separately.
* The December 15 spider replay uses the first Spiked Pit save from 02:51:59.013 and .126. The baseline must roll 2 and 12. The new scoped rolls must agree across the same boundary. The later client-only 17 at 02:52:06.119 is a separate check.


* Blackwater uses the paired 16:07:00.762 and .771 Lightning Bolt log entries for target 55FD. Each peer gets a separate actor, generator and ability context. The old mod and the current unregistered control must reproduce resistance, Reflex and damage rolls of (3, 3, 25) and (16, 12, 33). The registered peers must agree across the same combat turn boundary. The test supplies a shared trap key and area instance directly. Exact registered numbers depend on those inputs.
* The timer replay submits A, A, B to the host. The original implementation publishes sequences 1, 2, 3. The current implementation must publish 1, 2. The repeated callback is synthetic.
* These checks exercise the compiled roll processor, hash and random generator and timer service. They bypass live Harmony dispatch, target selection, game scheduling and transport. Confirm actual registration, targeting, hit sets and final effects in paired games when those paths change.


## Compare paired game logs

Run `python tools/regression/compare_effects.py HOST_LOG CLIENT_LOG` on the mod logs from the same session. The tool compares ordered results within each effect and roll identifier. It reports count mismatches and the first differing value per stream. Exit codes are 0 for agreement, 1 for differences and 2 for no matching rolls or invalid usage. For older logs add `--legacy SpikedPit`. Older identifiers omit the pit ID, so repeated casts can share a group. Compare the same completed turns on each side.

## Follow-up attacks

Use two isolated copies with the same new Release and set `WOTR_TRACE_ATTACKS=1` before launching both. Check for `Attack trace Stage=rule` on each. Load Place of Execution (1 Gozran 4717, 14:56:57). Have Arueshalae full attack a nearly defeated target with a second legal enemy nearby. Repeat with a melee full attack in reach of two enemies. Keep speed settings equal initially. Compare `python -B tools/regression/compare_mechanics.py $h $c --match F8C33` or substitute the melee attacker ID.

Check host `Sending NotifyFullAttackDecision` and client `Full attack decision.` against the actual rule targets. On the Balor turn compare both later attacks, spider survival and the following turn through completion. On Arueshalae's turn compare the second shot and damage after the first impact. IDs and seeds can change. An interrupted scan, grouped attack, timeout, conflict, missing host target or absence of decisions needs investigation even if hit rolls match. Test reversed ownership and speed differences separately. The comparator excludes the last open turn, so inspect that tail manually on stalls.

The attack-target report compares unique indexed melee or ranged hit keys within aligned windows. It requires matching seeds and consistent target fields. Ambiguous repeats retain raw RNG/count checks. Compare Stage=rule with the first damage roll locally on each peer. Check Stage=retarget/failed, previous health flags, elapsed time, animation variant, clip presence and speed. Index counts command attacks and NextRule predicts the roll number. Frame numbers are process-local. HitFlags counts projectile flags and cannot establish applied damage. Missing traces are inconclusive.

For equal-distance candidates (including riders), verify the same IDs exist and native eligibility agrees. The tie-break assumes unique peer-stable IDs. It cannot repair different distances, late deaths or mismatched candidate sets.

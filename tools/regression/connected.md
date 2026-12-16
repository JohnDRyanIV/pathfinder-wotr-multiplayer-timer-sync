# Connected regression runner

### Encounter comparison

Use native_trials.py encounter with a frozen build. Pass --seed-source with a prior unity run name from the same save. Compare both directories with native_trial_report.py --pair. Only interpret the common seeded turn prefix and check submissions separately. native_occurrences.py distinguishes ability stages, damage callbacks and recipient state. Local cast, rule and frame numbers do not identify actions across peers. Empty categories in older logs lack coverage.

Keep --opening-health, --common-first, --zone-entry, --shared-damage, --preserve-disengage, --retired-edges and --end-hands independent. For placement tests toggle --pet-placement and --summon-placement separately. Compare native and selected directions, actual unit positions and target eligibility. A missing separation draw means that condition was unexercised.

For a long disposable fight --combat-limit accepts up to 960 seconds. Only limits above 540 extend the bridge watchdog. Keep --group-placement separate from --summon-placement. Compare the ordered native obstacle list, selected vectors and actual positions for each spawned slot. A paired GameOver is terminal evidence and still fails the completion check.

For an idle matrix, --ready-areas requires --area-steps --gate-load --sustained and excludes the fixed --prime-areas control. The bridge observes the rotating list until it returns to the same cursor, membership, countdown and unit/aura state with all entries visited again. It checks the complete state across peers before advancing time and fails closed after 90 frames. This is a measurement in disposable players only.

### Mechanical time

Use the [clock report](../../docs/dev/world-clock.md) with Release builds. Preserve the original strict pre-buff and mechanics checks. An individual transition can match in a failing run.

```text
python -B tools/regression/paired.py sirocco --seed 17 --latency 20 --jitter 5 --interval 2 --direct-cast --exit-rounds --timeline --exit-stall 400 --completion --settle --prebuff
python -B tools/regression/world_clock_report.py RUN_DIRECTORY
python -B tools/regression/paired.py ticks --barrier on --latency 70 --jitter 35 --stall 250 --accelerate --repeat-speed --pause-ms 200
```

Repeat the first command with --world-clock and separately --prepare-first. Use --host-stall 200 with --exit-stall 0 or change only --client-latency 55. Check world-clock.json, timeline.json, mechanics.log and prebuff.json. Host and client .clock samples use local Stopwatch frequency and substitute Unity time. The native clock-probe scenario requires the existing disposable comparison pair, WOTR_PROBE_KEEP_DLLS=1 and --save with a compatible copy. Run native_clock_report.py on the resulting folder. Never target a regular player.

For the full two-fight control add --world-clock --prepare-first --align-tail to the first command. Then add --overdue for the experimental correction. The common +990 ms sample still requires exact duration equality and records the unaligned tails in each .combat file. Check for exactly one 24cf3deb application to C, one service six seconds overdue and one removal. Keep the independent endpoint run without --align-tail. The separate --early-round fixture requires --timeline --world-clock --prepare-first and moving seed 17. Its local rendezvous can wait for three seconds on a worker thread and deliberately bypasses the standard replay log. Never apply that fixture to a player.

### Synchronized tick experiment

Run from the repository root after a Release build and the normal Acture setup. Commands are sequential and use the shared fixture lock.

```powershell
python -B tools/regression/paired.py ticks --latency 70 --jitter 35 --offset 825 --stall 300
python -B tools/regression/paired.py ticks --latency 70 --jitter 35 --offset 825 --stall 300 --width 1
python -B tools/regression/paired.py ticks --latency 70 --jitter 35 --offset 825 --stall 300 --tick-fault expiry
python -B tools/regression/paired.py ticks --latency 70 --jitter 35 --offset 825 --stall 300 --accelerate
```

The first run grants 8 ticks at 50 ms. Change --step to 25 or 100, --width to 1, 4, 8 or 12, and --host-frame / --client-frame to vary synthetic worker polling in milliseconds. The stall is applied before client tick 7. The acceleration script changes pacing for 8 ticks. No Unity renderer or Space key is driven here. A separate attack-probe requests 60 and 15 FPS on existing disposable headless players.

Read `Host.ticks`, `Client.ticks` and `tick-report.json` in the printed evidence folder. Replay with `python -B tools/regression/tick_report.py FOLDER`. The original *.trace comparison covers the mod session and existing controls. The fault run must find a tick 6 difference in the buff, then stop at the next window boundary. Tick traffic counts a separate loopback channel with a length prefix. *.wire records the original mod connection only. See the [results and implementation limits](../../docs/dev/mechanical-ticks.md).

Use [completion trials](../../docs/dev/completion.md) for exact commands, evidence and scope. With ticks use --barrier on and optionally --event-delay 150 --pause-ms 297. Negative controls missing, premature and disconnect must stop after two released windows. With direct Sirocco seed 17 use --timeline --exit-rounds --exit-stall 400, compare --completion and --settle independently. Inspect timeline.json even on failure. Lifecycle assertions run alongside the original strict checks. Set WOTR_PROBE_KEEP_DLLS=1 to reuse the two existing disposable headless players' mod copies for attack-probe. Their hashes must agree.

### Sirocco combat control

`python -B tools/regression/paired.py sirocco --seed 3 --latency 70 --jitter 35 --interval 2` uses the worker's pointer input. The action request by itself cannot prove a cast. Use the same command with `--direct-cast` for a separate experiment. Only the host's Sirocco issue path bypasses the cursor. The client must still receive the actual command. Both combat probes skip an unavailable UI sound emitter. The direct probe adapts the offline area view factory on both workers to invoke the installed mod allocator using an Acture name derived from the blueprint. The name is fixture-specific. Do not compare the resulting IDs to a real game's asset names.

Add `--stationary` with `--direct-cast` to stop requesting subsequent mage attacks and end available turns instead. These probes exercise the current turn protocol independently of grants. Keep strict worker log, combat exit, pending event, final-state and pre-correction comparison gates. See [known failing seeds](../../docs/dev/mechanical-ticks.md#new-connected-combat-regression).

For seed 17 compare the direct run with `--exit-rounds` under the same pacing. The direct client pumps through subsequent engagements until the script finishes. The host exit counter runs before publication. Require a matching receipt for every nonempty batch and matching scoped ordered rolls in `exit-rounds.json`. Other scenarios still require zero pending events.

Add `--prebuff` to apply timed Arcane Weapon to C independently on both workers immediately before combat. This exercises preservation, not network casting. Each .prebuff row records identity and local game time, deadline and remaining ticks before or after both combats. Sync rows record old and new deadline, requested and actual remaining ticks. Check instance, caster, context, exact duration after each correction, both exits and final remaining duration. These diagnostics do not waive the strict mechanics check.

### Targeted native checks

Build the Release mod first and use the pinned local Acture checkout. Run `python -B tools/regression/paired.py effects` for the offline native buff and Clemency cases. It creates a separate generated test project with its own build and runtime logs. It does not run a Unity player.

The headless probes use existing marked `compareHost` and `compareClient` players under `bin/acture-audit`. They refresh the Release mod there and use fresh profiles and evidence folders while keeping both executable paths stable. A missing comparison player stops the probe. Use the Place of Execution save stem from the Stack Check host. Both verify transfer bytes and native area before testing. Discard the sessions after testing.

- `python -B tools/regression/paired.py attack-probe --save SAVE_STEM` issues a same-position move against a staged attack in a detached native queue. Checks interruption, the untouched control and the still-empty real queue. No combat animation.
- `python -B tools/regression/paired.py clemency-probe --save SAVE_STEM` applies controlled damage locally to 2CE969 on each disposable player in exploration. It checks temporary HP, native threshold results at 1 and 0 HP, parent and child IDs, OnSpawn replacement, summon lifetime and disposal. This cannot reproduce the original turn order.

Run from the repository root in Windows PowerShell. The CLI selects a backend by scenario.

```powershell
python -B tools/regression/paired.py regression
python -B tools/regression/paired.py pair
python -B tools/regression/paired.py history
python -B tools/regression/paired.py controls
python -B tools/regression/paired.py suite --latency 70 --jitter 35 --interval 4 --offset 825
```

- `regression` uses check.ps1 with historical and engine checks. Run first to refresh Release. All connected scenarios use existing binaries. No deployment.
- `pair` uses two fresh Acture Mono workers with the current Release. `history` first runs the pinned pre-spider archive. `controls` adds deliberate scope and timer faults after the current pair. `suite` includes all four connected cases. The archive and controls pass only if their intended failures are detected and other compared state agrees.
- `unity-frames --pid <audit PID>` attaches only to the dedicated audit executable. Requires the local patched test host. `unity-menu --pid <audit PID>` uses MenuProbe.cs to select keyboard mode in batch mode, wait for MainMenuVM and require a real MainThreadAccessor.Post callback on the Unity thread. This can advance startup on the specified disposable player. No automatic game launch. `pit-native` reports unsupported and fails closed until a native loaded area and both multiplayer roles can be proved. Never count a captured roll as a native pit test.

## Prerequisites and separation

Use the local [Acture audit checkout](../../docs/dev/acture-audit.md) under ignored `bin/acture-audit`. This environment is provisioned on the development PC. A fresh mod clone alone is insufficient. Requires the pinned source checkout, isolated game inputs in game, UMM Harmony, SDK, net48 references, restored packages, staged dependency set in adapted with normalized Info.json and the documented GameSession presentation guard. Keep real games closed for offline tests. No external framework code, player assets or adapters belong in mod packages. See the audit's licensing section before sharing combined tooling.

The command generates WotrPairHost and WotrPairClient under the external checkout's tests/fixtures from its BattleTests template, bypassing BuildRuleMod. It serializes builds and uses a Windows file lock to prevent competing CLI pairs. For each run it copies the dependency set and overlays all four multiplayer DLLs from Release or bin/live/pre-spider-20261215-024525/Host. Evidence is local under runs/<timestamp>. Preserve that folder to reproduce a failure. It contains private paths and binaries. The archive check identifies the main DLL by SHA-256. Each worker verifies the loaded mod and networking DLL files against the staged hashes.

## What the checks exercise

1. Separate Unity Mono processes initialize independent burning Kenabres battles, seed 3, fighter and three cultists. One process owns each game singleton, entity collection, time controller, RNG and message queue. The fixture sets only local endpoint, ports and player name in multiplayer settings. Both call the real DI actors via reflection so the old DLL can run without recompilation.
2. MultiplayerHost.Create binds loopback. MultiplayerClient.Connect uses a loopback relay. The relay handles opaque TCP bytes, one writer per direction. It never serializes, drops, duplicates or reorders packets. Latency and symmetric jitter in ms apply per read chunk, clamped to zero, with deterministic jitter generators. TCP segmentation and scheduling can change, so this is approximate delay with backpressure. The files ready and release coordinate listener discovery and shutdown only.
3. Require actual Current role, two named players, distinct local IDs, controls delivered, same session and area generation, lifted forced pause and three ordered timer sends, receipts and releases. Client local completion is false and its normal elapsed offset is zero. No fallback can satisfy this test. Repeated polls must be idempotent. The wrong-stream control adds a separate synthetic five-second timeout and checks that normal delivery still works.
4. The fixture supplies lobby sync success in place of a save transfer, calls the actor area callbacks for an existing world, substitutes a portrait name for unavailable bundles and suppresses the global map loading modal. It leaves lobby, transport, serialization, consumption, actor handlers and timer state machines in place. No actual cutscene starts. Main-thread work may drain during teardown. UI, save transfer and pause rendering are outside coverage.
5. `--offset` changes client start time in ms. `--interval` multiplies the client's 10 ms timer pacing. Neither implies live simulation speed coverage. Advancing a connected turn after loading hit BattleModeGuard's unsupported Pause mode. A pre-load lobby step timed out on host and encountered a missing MakeModalMessageInteractable UI object on client. The working scenario observes the battle without stepping it. These failures remain visible in local runs 20261215-052207-062925 and 20261215-052248-716686.
6. At the final checkpoint the fixture temporarily installs captured Blackwater seeds and combat under ActionLock and restores them in finally. This calls the actual roll processor with a synthetic context. The current fixture explicitly opens EffectRollScope, so it cannot detect a missing native scope hook. The control omits that scope. The roll inputs and results are local to each worker. No pit movement, turn handshake, MechanicalEvents batch or target replay occurs.

## Reading results

Use comparison.json and the one-based Host.trace and Client.trace lines first. The comparator checks build identity, session, area, ordered occurrences, readiness, entity set, HP, buff GUIDs and ranks, and the raw deterministic saving throw. It excludes intentional local ID, clock and endpoint differences. Host.log and Client.log contain actual dispatch evidence, including Delay sent/received/released and roll identifiers parsed with compare_effects. The .wire files record monotonic timestamps, lengths, requested delays and chunk hashes. Environment reports and build logs distinguish infrastructure errors from desyncs. Use compare_mechanics.py separately on full gameplay logs with completed turns. An empty turn window cannot certify synchronization.

On 2026-12-15 the reviewed suite at 70 +/- 35 ms and 825 ms clock offset recorded these results.

| Local run | What was required | Observed |
| --- | --- | --- |
| 052826-832024 | Archive 4D159D3EBAF3 with captured different turn seeds | RNG 2 vs 12, first difference Host.trace 16 / Client.trace 15 |
| 052857-838913 | Release 4597CED22779 | 8 vs 8 with scoped identifier, no observed difference |
| 052929-124858 | Same Release, disable scope | 2 vs 12, same first difference |
| 053000-125604 | Same Release, add wrong client timer | Fallback at Host.trace 9 / Client.trace 8, normal three releases and 8 vs 8 |

All four pairs passed validation and teardown. A prior 40 +/- 25 ms matrix also passed before the stricter checks. These are local process tests over TCP. Separate PCs remain unverified. Later experiments reached [connected Unity load and combat entry](../../docs/dev/acture-audit.md#connected-follow-up).

## Exploration throughput and held-out encounters

Use Release. The [worker benchmark](../../docs/dev/connected-benchmark.md) and [Unity measurements](../../docs/dev/exploration-benchmark.md) exercise different paths. Run from the repository root.

```powershell
python -B tools/regression/clock_matrix.py --profiles 0/0/0 70/35/250
python -B tools/regression/clock_matrix.py --recheck $matrixName
python -B tools/regression/paired.py ticks --barrier on --pipeline --host-frame 17 --client-frame 67 --latency 70 --jitter 35 --stall 250 --width 4
python -B tools/regression/compare_transition.py $runFolder
```

A recheck reads the preserved traces and emits a new report. Use relative worker timings. Never subtract two Mono stopwatch origins. The transition check reads an existing two-fight world-clock.json and can report missing evidence even when the aligned combat comparison passes.

Native tests require the marked comparison players and the existing audit test host. The supplied save stem omits the extension. By default the source is the test profile. The campaign switch reads the local campaign save into a new isolated host profile. The client receives that copy over multiplayer. Freeze once before any new holdouts and retain the printed folder name. Omit the frozen argument for the preserved control. Keep each pair sequential, including unrelated native probes.

```powershell
python -B tools/regression/native_trials.py freeze
python -B tools/regression/native_trials.py matrix --save $saveStem --campaign --frozen $freezeName
python -B tools/regression/native_trials.py matrix --save $saveStem --campaign --frozen $freezeName --sustained --gate-load --rate 60/15 15/60 --stall 250
python -B tools/regression/native_trials.py encounter --save $saveStem --campaign --explore 60
python -B tools/regression/native_trials.py encounter --save $saveStem --campaign --explore 60 --frozen $freezeName
python -B tools/regression/native_trial_report.py --pair $controlFolder $candidateFolder
```

The optional area-steps switch requires the sustained load gate. Compare the same settings with and without it. An encounter can use --approach X Y Z for a fixed ground click if no target was discovered. The native handler checks ownership, availability and range. No teleport or forced combat start. --disable takes one or more of EXIT, COMPLETION, SETTLE, CLOCK, PREPARE, OVERDUE. CLOCK requires COMPLETION for post-exit timing.

Check the load digest, submitted actions, turn sequence, timer records, comparison.log and restored marker. A completed marker only means that the scripted actions finished. The verified-service marker requires the gated service checks. A stopped encounter can still have useful partial observations. A failed menu, handshake or load supplies no encounter evidence. Session seeds may differ across launches.

For the seed 17 aligned two-fight test add --host-stall 650 --trace-path and toggle --retire-turn. The enabled case checks that the retiring combat skipped a turn and that the expected next combat seed arrived before another start. This seed is specific to the fixture. Do not combine with --exit-credit for the primary comparison.

Use --area-steps to restrict area pool advancement to positive steps in the gated exploration test. --prime-areas adds a zero-time initialization trial that failed the four-area comparison. Keep both in the disposable bridge. For a frozen encounter, --preserve-disengage retains native turn-based attack history on engagement refresh. It has no dependency on the exit experiment. Run python -B tools/regression/native_occurrences.py $candidateFolder to compare spawn/lifetime pairs, first observed deaths per ID, teardown calls, opportunity action entries and hit roll identifiers. Empty matching streams provide no coverage. Check raw game mode before diagnosing a stall.

Use --common-first with a frozen encounter to test eligible Common area callbacks before the turn snapshot. Check for Replaying common rounds before correction on the client and compare the pre-hit HP and threshold on both peers. native_occurrences.py now distinguishes recipient_damage from threshold and includes late rejections and spawn_context. A local rejection must follow that actor's local end inside the observed turn. --combat-limit SECONDS (1 to 420) caps the combat observation. A capped trial is partial evidence even if no differences were found.

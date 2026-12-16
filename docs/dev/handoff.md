# Current handoff

2026-12-15. [Session synopsis](session-synopsis.md) covers the project history, test evidence and [Regill timeline](session-synopsis.md#regill-and-the-missing-spider). See [status](status.md), [synchronization](synchronization.md) and [engine index](engine-index.md) as needed.

## Native controller order

[232149](battlebliss-mechanics.md#second-seed-with-scoped-duration) reproduced the same-ID spider discrepancy in the opposite direction. [232604](battlebliss-mechanics.md#three-event-ordering) proved independent script zone and area buff attachment stacks and a third event, breath delivery. Next compare native service phases around creation including in-flight spells. Do not impose aura-first priority or change pre-buff timing. Use attachments.txt, attachment-paths.txt, unity.log and the spawn_context table. The first two files are captured by the encounter bridge. No deployment or separate-PC run. All four comparison trials restored.

Frozen d2f4bb982a90 includes the narrow opening context and optional area movement preservation. Release 232228-353 passed 339 NUnit, 48 Python, both archives and engine checks. Acture 232253-138117 passed 38 cases. Sirocco 232323-919691 passed ten windows and both exits.

## Narrow opening context

[231937](battlebliss-mechanics.md#scoped-duration-replay) now uses the authorization already shared by the opening saving throws. With identical commands and turn keys to 231218, 102 seconds matched before reconciliation. This supersedes the broader CombatSeed exclusion. The new attachment capture verified a two-vs-three frame wait for the first spider lava hit with zero elapsed game time on either side. Confirm the actual source of 44469ce2 before changing scheduling.

## Area movement and attachment order

[Acture movement](battlebliss-mechanics.md#movement-inside-an-area) demonstrated an omitted native movement trigger after snapshot correction. --area-movement is experimental. Release 231857-438 passed 338 NUnit and 48 Python with archived and engine checks. 231920-557137 passed 38 Acture cases. [231518](battlebliss-mechanics.md#same-spawn-id-from-different-victims) proved that identical spider and lifetime IDs can come from different victims. Check native attachment order before repairing IDs. The disposable encounter bridge records attachment event index, frame, relative game ticks, unit, fact, blueprint and source area in attachments.txt.

## Opening duration replay

[231001 and 231218](battlebliss-mechanics.md#opening-buff-duration) isolated a combat seed timing difference in Frightful Presence. Frozen def1ad70f569e3 with --opening-effects matched the 108-second timer before correction. Disabled reproduced 72 vs 84. This option is experimental and requires the same settings on both peers. Check a second seed, other ability-free effects at admission and native expiration. Continue tracing aura coverage before a new summon takes damage. No causal link to the original interrupted attacks.

Release 231302-500 passed 338 NUnit, 48 Python, historical and engine checks. The same production source passed Acture 230906-514732 and paired Sirocco 230937-162955. All disposable players restored. No deployment.

## Retired engagement control

[225726 and 230550](battlebliss-engagement.md#controlled-retirement-replay) exercised the same stale skeleton edge. The cleanup-enabled run preserved a shared opportunity and had no reach failures. Without cleanup the host missed it and both native scans threw. First 39 turn keys matched across trials. Keep the narrower cleanup distinct from history preservation and from attack admission before initiative. Both players restored.

## Combat restart after group placement

[224712](battlebliss-mechanics.md#group-placement-and-combat-restart) improved skeleton placement, yet movement still changed obstacle samples. First combat closed with matching damage and different Clemency eligibility observations. The next combat had a pre-turn client-only opportunity from 2D2149 to the protagonist. Trace the request before combat admission and compare actual motion at native Tick. The existing trace filters requests outside combat. Do not force the ring count, snap moving units or reject valid attacks to match this observation. The occurrence comparator now clears turn ownership at combat boundaries and compares native opportunity decisions separately.

Release 225853-366 passed 334 NUnit, 48 Python, both historical controls and both engine checks. Acture 225918-833848 passed 37 cases. Delayed paired Sirocco 225949-677073 passed ten windows and both exits. The candidate remains opt-in and undeployed. Original Regill and missing spider remain separate.

## Stable area rotation

[224517](area-rotation.md#observed-readiness-instead-of-fixed-controller-visits) passed an observed seven-frame rotation on both players after 12 frames and two swapped frame-rate windows. Only the disposable bridge uses the gate. All 21 observed membership transitions and roster snapshots agreed. A 328 ms refresh difference vs one passive control remains. Verify natural expirations and moving aura boundaries before production use.

## Group placement and readiness controls

223103 reached Game Over on both peers after 146 matching actor/seed records but had a client-only spider lava hit. See [pre-admission evidence](battlebliss-mechanics.md#zone-activation-before-combat-admission). The early zone roll changed the constructor signature used by the reflection-based Sirocco worker. Failed run 223612-628856 exposed it. The original four-argument constructor is restored, paired worker 223831-357585 passed ten aligned windows and both exits. Frozen f98a5ccf7136 adds obstacle diagnostics and --group-placement, with Release 223948-136 (333 NUnit, 46 Python, both engines and archives) and 37 Acture 224014-012606. Use --ready-areas only in a disposable gated exploration matrix.

## Native scope checks

[Breath 222830](battlebliss-mechanics.md#controlled-breath-replays) reproduced the reversed first target with a shared result on both players. [Zone admission](battlebliss-mechanics.md#zone-activation-before-combat-admission) now has a narrow exception behind the existing zone flag. Release 222856-554 passed 332 NUnit, 46 Python, engine checks and archives. [Acture controls](battlebliss-engagement.md#offline-native-controls) 223333-215228 passed 37 cases including disposed target and replay admission controls. No deployment.

## Cross-encounter evidence

[Grimwood 221912](holdouts.md#grimwood) completed both combats. Matching 57 turn records but two buff corrections, including permanent next service in zero vs six seconds before the first closed window. Investigate that deadline and the equivalent initial aura phase in Midnight Fane before changing timers. The paired report binds each turn to combat ordinal and seed so a second combat no longer hides the first common prefix. Final Release 222432-671 passed 331 NUnit, 46 Python, archived regressions and engine checks. The experimental switches remain off by default. No live deployment.

## Midnight Fane paired control

[221713](area-rotation.md#paired-placement-trial) matched service steps, membership changes and four unit/aura samples with pet placement enabled at 60/15 and 15/60. Six-child refresh time differed from the single-player sample by 559 ms. Do not promote a fixed frame count to a readiness criterion.

## First completed Battlebliss combat

[220458](battlebliss-mechanics.md#first-combat-completed-220458) ended combat one on both sides in round 13. Same 127 turn keys, 129 damage events with matching pre/post states, 110 attack hit identifiers, ten opportunity actions and nine spider spawn contexts. Strict comparison still fails on buff, position and membership reports and one client-only logged RNG draw. Combat two ran into the time cap. Keep the broader b7e7fb981236 frozen candidate separate from f1e46984e712. The narrower opening guard worked again at 221527 C860-902 (94 to 88). No deployment.

## Narrowed eligibility

Frozen f1e46984e712 limits deferred opening health to increased damage on members of available triggered areas. Release 220642-352 passed 331 NUnit, 45 Python, archives and both engines, 33 Acture cases 220717-211764 and paired Sirocco 220800-983444 with a stalled host. Gated exploration records membership and permanent aura ownership in membership.txt.

## Opening health experiment

Same-build switch-off 220311 repeated 88 to 82 on client with identical submissions and six seeded host turns. 220122 matched the full pre-command damage history including the fourth target. See [native comparison](battlebliss-mechanics.md#opening-area-and-companion-placement). Frozen b7e7fb981236 passed Release 220106-194 (330 NUnit and 45 Python), archives, engine checks and 33 Acture cases 220130-349085. The disposable encounter runner now accepts up to 540 seconds within its existing watchdog. Default remains 420 seconds.

## Opening hit

[215813](battlebliss-mechanics.md#opening-area-and-companion-placement) confirms a generated companion with matching position and damage roll starting the opening hit at 94 vs 88 HP. Keep --pet-placement fixed when toggling --opening-health. The former uses the existing seeded generator only for native single-pet separation. The latter defers differing accumulated damage during an unmixed Common initialization. Summons are separately configurable. Test aggregate counts against keyed histories. See [campaign exposure](holdouts.md#campaign-exposure-sample).

## Placement controls

Frozen a43f39e7de38 passed Release 215334-272, Acture 215358-844216 and paired Sirocco 215436-730219. Test native separation at AddPet and ContextActionSpawnMonster independently. Check the first damage callback and membership before the opening turn. See [engine index](engine-index.md) and [214753](battlebliss-mechanics.md#script-zone-damage). The diagnostic death callback can run tens of thousands of times on the same entity. Subsequent traces sample identical polls at powers of two while preserving HP and finality transitions. No game callbacks suppressed.

## Generated companion at load

Read [area rotation](area-rotation.md) and [Battlebliss](battlebliss-mechanics.md). Single-player controls differ in starting companion position. Seed replay 214753 against 213206 exposed an opening host-only 6 damage on that same blueprint before the first turn. Investigate AddPet placement before altering service timing. Release 215006-237 passed 329 NUnit, 45 Python, archives and both engine checks. Acture 215031-262506 passed 33 including the Lava script zone blueprint pair. No deployment.

## Battlebliss shared damage

[Investigation](battlebliss-mechanics.md) identifies first-target seeding of a native shared roll in 210004. Release 00dd670cf9fd passed 213027-320 with 328 NUnit, 43 Python, archives and engine checks. Flags shared-damage, retired-edges and end-hands remain experiments in native_trials.py. Check Quickened Enervation separately from the breath. No live deployment.

## Latest area damage evidence

Release daf21f2eb89b passed regression 210129-017 (325 NUnit, 43 Python, archives and engine checks), 31 Acture Mono cases 205956-718204 and delayed paired combat 210026-826019. No live deployment. Read [Battlebliss 204729](holdouts.md#same-roll-different-crossing) first. Even matching attack identifiers and area damage rolls can hide a missing spawn. Host 1 to -8 HP triggered the ring. Client already had -8 from a post-damage correction, then took the same hit. This is a separate path from the old Regill attack.

WOTR_EXPERIMENT_COMMON_FIRST is a client ordering experiment for guarded, unmixed turn-start Common callbacks. Keep it, DISENGAGE and RETIRE_TURN off by default. Do not manually recreate ring children. The offline damage-order control now exercises the actual health assignment. Watch pre-hit HP and the owner of each marker and spawn. The short rider diagnostic 205600 reached round three without reproducing the 20 s timeout.

In headless Battlebliss 210004 the same area effect hit the same recipient from 1 to -5 HP on both players with early replay. The marker was already present, so this did not reproduce the original spawn conditions. Strict comparison still failed on an earlier breath attack. Check Vavakia target selection and saves first. The trial stopped at the 150 s observation limit. All disposable players were restored.

## Remote death and encounter evidence

728621cd27c2 passed Release regression 205152-414 (322 NUnit, 42 Python, archived controls, both engines), 29 offline cases 205224-167303 and paired seed 17 two-fight 205254-844089. The latter checks for a skipped retiring turn and the correct next seed under a 650 ms host stall. Keep the switch off in normal play.

OnNotifyUnitKilled now releases only the turn it acquired, abandons work on encounter or area replacement and cannot reset a replacement turn with the same actor. Three red unit cases before the change, four green including reentrant kill afterward. No live death-callback proof. The repeated 20 s waits on 388F1 began without a remote death. Trace the remaining rider checks before changing a timeout.

Read [Battlebliss](holdouts.md#battlebliss). In control 203808 all five decisions arrived after local end. Matching spider and lifetime IDs concealed different triggering hits. Frozen 202952 matched ten spawn contexts but diverged on opportunity actions. These sessions used different seeds. Use native_occurrences.py alongside closed comparisons. Keep the original Regill case independent. Test on two PCs with pre-buffs, overlapping auras, a mobile full attack, summons and a second encounter before expiry.

## Host combat exit and Battlebliss

Release d23ee1ccd49c added opt-in WOTR_EXPERIMENT_RETIRE_TURN with EXIT. Keep off by default. The same 650 ms host stall failed without it (203753-414251) and passed twice with it (203659-448709 and 203838-737248). See [exit race](world-clock.md#host-exit-race). Full regression 203625-040 passed. Battlebliss 202952 paired ten spider IDs yet the client entered 40 extra opportunity actions before both players lost. Investigate native disengagement history separately from summon identity. The new experimental switch is independent of the frozen benchmark.

## Frozen benchmark and holdouts

Unity-261215200505 reached 98.09 to 99.93% at six frame-rate pairs with equal initial game times and 792 matching buff callbacks per peer. See [benchmark](exploration-benchmark.md) before using this harness outside idle exploration. The ungated run matched elapsed increments but disagreed on callback order. [TCP matrix](connected-benchmark.md) verified 36/36. [Controlled feature removal](world-clock.md#controlled-feature-removal) still exposes late area service even on a clean strict comparison. Effects 195943-671834 passed 24 cases. Release regression 201116-202 passed 318 NUnit, 37 Python, archives and engine checks. Grimwood 195803 stopped at a shared Acting turn after five successful end submissions. Do not force a turn end on this evidence.

Frozen b56b2bac3791 at 19:42:28 before [selection tests](holdouts.md). Keep all new timing experiments confined to the harness. [Native performance](exploration-benchmark.md) records the first 18 cases. In unity-261215195226 both peers consumed 3960 ms at 60/15 in 4230 ms vs 9366 ms bounded. Equal increments do not align pre-existing deadlines. Inspect per-effect service and callback order. Midnight Fane 194540 removed all eight existing summon lifetimes in order. Combat and creation were unexercised. The first older-build retry failed during startup. All 35 Python tests passed.

## Mechanical clock investigation

Read [world-clock](world-clock.md) and the [paired commands](../../tools/regression/connected.md#mechanical-time). Release b56b2bac3791 passed 318 NUnit and 28 Python tests, archived controls and both assembly probes in 192246-189. Effects 192218-274587 passed 23 cases. Two-fight worker 191937-581196 passed. Identical DLLs and options apart from --overdue reproduced the failure when off (192033-298364) and passed when on (192125-562474). Keep the command timing, preparation, completion, settlement and overdue experiments opt-in. Preserve raw endpoint samples. The aligned tail is fixture-only. Native unity-261215191106 used the existing 27eb19bc78f0 mod and test bridge, verified both pause cycles, bounded elapsed time and unit-only spider expiry. No live build deployment.

Next test separate PCs from a shared save with pre-buffs, 60/15 FPS, prone recovery after the first fight and another encounter within the area duration. Check first initiative selection, C's outgoing engagement, deadline order and callback counts before correction. Normal client Sirocco replay can still arrive 4167 ms after the suppressed event even where turn comparisons pass. Test a nonblocking grant before service and never port the blocking --early-round fixture into multiplayer. The bounded native trial was too slow for production. Reproduce Regill's attack interruption and the subsequent Clemency eligibility separately. Keep autonomous play on hold.

## Completion and timing follow-up

[Completion experiments](completion.md) document the controls and residual failures. Final Release 183748-918 (6be1132b481e) passed 306 NUnit and 26 Python cases plus archives and both assembly probes. Native effects 183716-200373 passed 23 cases. Headless unity-261215182950 held a detached movement for four frames and released after scripted impacts and completion on both players. Run 183631-150938 timed out. Completion alone 183406-109598 finished both fights with an extra B entry. Combined 183541-982411 eliminated that entry and premature attack. Keep the completion and settlement flags off by default. Run 183911-288792 measured equal remaining area duration at the first exit, then 528 ms drift at second entry and different expiry order around C447. Next trace exploration movement and game-time increments between the matched 12.142-second round and second entry. Keep the final pre-buff and mechanics failures visible. Keep strict comparisons enabled for timer, engagement and area lifetime differences. No deployment.

## Completion experiments

Release checks 182221-244 passed 299 NUnit and 25 Python tests with archives and indexes. The native effects run 181948-000882 passed 23 cases. A synthetic 297 ms expiry crossing changed the result of native damage. A late ring parent could not retroactively create the two child effects. These are controlled mechanisms only.

The connected barrier rejected missing events, a false acknowledgment and peer loss. See [completion experiments](completion.md) for options and scope. Keep all production changes experimental. Follow-up testing targets combat teardown and the earlier client-only re-entry of B.

## Experimental tick investigation

[Mechanical simulation](mechanical-ticks.md) documents the isolated workers, clock and command probes. Final Release 091708-411 passed 285 NUnit and 25 Python checks, archives and indexes. Pair 091726-634525 passed all 24 ticks. No production tick patch. The headless attack guard held a staged seven-of-nine prefix at different frame rates. Regill and Clemency causality remains open.

**Exit pilot.** Release 094454-515 passed 291 NUnit, 25 Python, archives and both indexes. DLL checkpoint `bin/overnight-checkpoints/Release-63a2ecc58862.zip` is experimental. No installation. [Matched Sirocco runs](mechanical-ticks.md#exit-delivery) recovered a missing round and matched final HP and buff lists twice. The strict test remains red. Reproduce with `python -B tools/regression/paired.py sirocco --direct-cast --seed 17 --latency 70 --jitter 35 --interval 2` and add `--exit-rounds` for the intervention. Add `--prebuff` to inspect a timed effect across two fights.

Next trace B's removal from local area membership and buffs at C233, then C's prone change and six-second timer corrections at turn boundaries. Compare clock and expiry order before changing duration logic. Keep the exit flag off by default. In a matched manual run enable `WOTR_EXPERIMENT_EXIT=1` on both peers only for this test. Check completion, duplicate saves, area exit and the next combat. Keep Regill command-end tracing and Clemency threshold checks independent.

**Pre-buff result.** Run 095019-651429 matched both exit durations exactly. The host then advanced 297 ms longer before the worker stopped. Keep that final check visible and measure expiry on aligned world time in the next experiment. Do not reset buff deadlines at combat boundaries.

## Resume here

**Candidate.** Verified source checkpoints and the four mod DLLs in `bin/overnight-checkpoints` include `Release-27eb19bc78f0.zip`. The archive is a DLL update for existing mod copies only. See [overnight report](overnight-report.md). Ten tests cover active membership, stale callbacks, delayed messages and dead-unit responses. Optional stamps preserve legacy compatibility with weaker protection. An absent summon still requires investigation. Never invoke the dead-unit callback for a missing entity.

Read [overnight report](overnight-report.md) and [architecture comparison](rogue-trader-comparison.md). Retain deterministic execution with selective authority. Use the existing WotR checkout, branch `environmental-trap-coverage`, HEAD `f8ffd080`. Read AGENTS.md and check `git status -sb`. Preserve all local work including untracked files. Release only. Debug auto-deploys. Leave installations, games and saves untouched. Use disposable profiles for isolated probes.

**Comparison.** The [command and hash findings](rogue-trader-comparison.md) support selective authority. Release `20261215-075656-673` passed 275 NUnit, 23 Python, archives and both engine probes including declared generic interfaces and fields. A default collection hash can hide per-player contents. Headless `unity-261215072059` confirmed move cancellation on detached staged attacks on 388F1 in both processes. Keep autonomous play paused.

**Buffs.** Sixteen native Mono cases cover stack matching, parent context and damage. Headless `unity-261215075242` confirmed the actual threshold and OnSpawn replacement in exploration. Use fixed comparison players for further probes. No firewall changes.

**Current problem** After the full-attack targeting change, both games switched Regill's target correctly but the host executed nine attacks and the client seven. Both ended Regill's turn and completed eight more turns. The hang came when the host selected a newly summoned spider missing from the client. The user explicitly corrected the timing. The evidence does not establish why the last two attacks were lost or whether they caused the later buff mismatch.

**First evidence** Use the preserved `bin/regression-logs/regill-stall-20261215-065826` pair. Inspect H9690-9760 / C8563-8617 and H10076-10112 / C8843-8873. Compare client decision receipt, approval and actual attack separately. The earlier Balor stall is a distinct case.

## Next steps when asked to resume

1. Compare Full attack move before/configured/applied with bound Full attack end, rule indices and the caller stack. This separates movement limit and attack mode updates from native queue replacement. Distinguish legitimate interruptions. Require a failing combat sequence before changing scheduling.
2. Independently compare Clemency recipient before/threshold/after on 2CE969, source, HP and temporary HP, the actual predicate, LastStand, marker replacement and spider registration. Avoid synthesizing either child.
3. Retest **Place of Execution, 1 Gozran 4717 at 14:56:57** manually. Use matched copies of Release `27EB19BC78F0` and networking `5C88DC7EEB8C` with `WOTR_TRACE_ATTACKS=1`, `WOTR_TRACE_DELAYS=1` and `WOTR_TRACE_MECHANICS=1`. Stack Check still has the older candidate. No installation or live deployment was performed. Verify both buffs, spider ID and progression beyond its turn.
4. After code changes run `& ./tools/regression/check.ps1 -Historical -Engine`. Use the [connected probes](../../tools/regression/connected.md) as appropriate.

Stay focused on one live issue. Use agents selectively for independent read-only work. Keep autonomous play on hold. Later Blackwater leads include Sirocco H23144-23214 / C20709-20798 and pit H20910 / C18563 in the December 15 bin/live logs. Separate-PC testing is pending.

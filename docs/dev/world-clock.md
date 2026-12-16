# Mechanical time between encounters

December 15, 2026. Experiments only. Keep normal play on the existing clock. WotR lets players cast before initiative and carry a timed area into the next fight. A combat-only readiness check leaves both intervals exposed.

## Where the 528 ms came from

Two Acture workers, seed 17, scripted Sirocco, host attack on C, 20 ms each way with 5 ms jitter, 400 ms delay before client terminal replay. Both completion and consequence settlement enabled. These are game assemblies under the offline fixture with substitute frames. Local run IDs below omit the date prefix.

| Boundary | Host | Client 184551-596823 | Client 185051-463776 with command timing |
|---|---:|---:|---:|
| Live area remaining at first exit | 18000 ms | same | same |
| Attack issued since exit | 2921 ms | 0 ms | 2921 ms |
| First movement | 3482 ms | 2954 ms | 3482 ms |
| Second combat entry | 10082 ms | 9554 ms | 10082 ms |
| Area remaining at entry | 7918 ms | 8446 ms | 7918 ms |
| Remaining when the next round was requested | 6085 ms | 2446 ms | 1918 ms |

The host logged combat end 543 ms before the client in the control and issued the next command after 197 ms of wall time. The client retained it until teardown. At release the mage was still prone. Both native prone flags cleared at +2921 ms. The view still reported getting up for 16 more 33 ms steps. A command already queued could move on the next step. The command submitted during recovery moved only after that interval. All 201 position samples agreed spatially. The time difference was already 528 ms at the first move and stayed constant through entry. The experimental run waited 386 ms of client wall time for the scheduled command. Its entire path matched, despite 540 ms between exit log lines. Run 185611-602982 without the injected stall also matched.

This accounts for the measured discrepancy in this fixture. It does not attribute Regill's original interruption or the later spider to this mechanism. Actor log timestamps approximate cross-process order on this machine. Stopwatch samples are relative within one process.

## Separate sources

In 185611-602982 the 30-minute pre-buff matched at both exits. After the second exit the workers ran another 297 and 99 ms respectively. Each buff lost exactly that much with no deadline edit in that interval. The strict final comparison remains red. Earlier the client changed the deadline seven times, alternating by six seconds. Corrected snapshots alone hide these changes.

The host chose C after two initiative rolls on second entry. The client chose the mage before either roll, then obtained the same rolls. When the host requested the next Sirocco round, 6085 ms remained. On client replay only 1918 ms remained. Both serviced area exit 15 ms beyond their deadlines. At the earlier comparison the client had already crossed expiry. Check controller phase, initiative and replay order before changing a deadline or recreating an area. The C engagement membership difference is separate from the loss of timestamp precision during correction.

## Native Unity observation

Two fixed disposable batch players, copied Place of Execution save, real loopback multiplayer. Run unity-261215184639 used the same existing mod on both peers. The initial pause worked. The first resume driver failed. No data beyond that first pause is implied.

| Sample | Host / client frames | Game milliseconds | Peak unscaled ms |
|---|---|---|---|
| 12 s at 60/60 | 710 / 720 | 12099 / 12243 | 185 / 18 |
| 12 s at 60/15 | 720 / 180 | 12240 / 7200 | 17 / 67 |
| 4 s split, host sleeps 700 ms | 188 / 60 | 3252 / 2400 | 710 / 80 |
| 4 s split, client sleeps 700 ms | 241 / 51 | 4097 / 2040 | 17 / 707 |
| Manual pause | 102 / 26 | 0 / 0 | 17 / 67 |

The split window measured 12001.53 / 12000.17 ms monotonic and 12001.50 / 7200 ms Unity scaled. Unity capped delta at 40 ms. Per-frame rounding from about 16.67 to 17 ms on the host added another 240 ms. For every observed unpaused frame rounding that frame's game delta to milliseconds predicted the exact player-clock increment. During manual pause GameDeltaTime could remain nonzero while GameTime stopped. Never derive expiration from wall time, nominal FPS or the sum of raw deltas alone. These are separate windows started by paired commands, not a common absolute timestamp.

## Interventions and controls

* 185522-117874 without completion closed transport before the two-fight check. Keep the failed run. 185428-146688 with a 200 ms host stall and 55 ms reverse latency had no pending terminal occurrence, no seal, first client issue at +1733 ms and a 528 ms movement error. This motivated the additional drained-boundary experiment. Never fabricate a dummy round just to get an acknowledgment.
* 190301-781176 enabled the first-initiative-pass wait and exact engagement ages with the command clock. Both chose mage then C after the same three and two initiative rolls respectively. The seven pre-buff sync calls all preserved its deadline. The client restored six and twelve seconds of engagement age exactly in the later snapshots. Area membership no longer differed at expiry. The new disagreement was the outgoing C-to-mage edge immediately after knockdown and four buff fields at the subsequent comparison. This run combined changes. It does not isolate their individual effects.
* The same run recorded a suppressed native callback at client GameTime 432302310000 ticks. Replay arrived at 432343980000. The 4167 ms delay was the time from the suppressed round to the next synchronization point. Host and client could reach the same deadline and still apply an event at different ages.
* 190622-457204 tested a single earlier authorization in disposable workers. The host published its completed second-encounter Sirocco enumeration in the run directory. The client waited at its native callback for at most three wall seconds, ran once under that event sequence and compared the actual enumerated order, source, blueprint, combat seed and sequence against the normal batch before suppressing re-execution. Both requested all five rounds with 30000, 24000, 18000, 12142 and 6085 ms remaining. C took 21 damage once. The standard comparator reported missing replay telemetry because its usual replay method was bypassed. Keep that report. The experiment also allowed a native disengagement pass before correction. Engagement matched, but buff 24cf3deb and three recurring timers still differed. A file rendezvous on a game thread is strictly a fixture experiment. It cannot ship, and matching after execution would be too late to prevent a different target list in an arbitrary fight.

## Design limits

Use WOTR_EXPERIMENT_CLOCK only in matched test sessions with WOTR_EXPERIMENT_EXIT and WOTR_EXPERIMENT_COMPLETION. Admission is FIFO on the main thread, bounded to 32 entries and five seconds per queued command. The stamp contains an exit identity, sequence and host elapsed ticks. Client game time can already be ahead, in which case execution is late. No rewind, forced tick or callback replay is attempted. A missing receipt or stale epoch can reject a command. The existing gate handles a pending sealed exit. A drained turn identity alone cannot hold an early packet during client teardown. The optional exact age uses protobuf field 3 and keeps the legacy conversion when unavailable or inconsistent. Matching peers must enable the same experiments.

WOTR_EXPERIMENT_PREPARE lets the client admit one UnitCombatPrepareController.Tick before allowing CombatController.Tick to select the first unit. The two controller prefixes are synchronous. A one-second wall timeout restores normal behavior. This proves admission only. It cannot guarantee initiative for late reinforcements. With settlement enabled, a prone target still engaging an enemy after replay can wait for the ordinary disengagement controller when the host has no outgoing edge. This shares the existing 64-poll, one-second bound.

## Bounded Unity pilot and summon

Run unity-261215191106 passed on the same PC using two fixed comparison players, preserved mod 27eb19bc78f0 and a test-only Harmony bridge. Preceding attempts 185707, 185926 and 190358 stopped at menu or startup. Run 190719 entered unscripted combat and correctly aborted the exploration sample. The successful run started both processes before attaching serially.

During idle exploration only, the bridge changed the first DeltaTime input inside TimeController.Tick. No Unity global time patch. At 60/15 FPS the host authorized eight 33 ms steps at a time over local marker files, with at most one per native frame and a 30-second fail limit. Each peer verified the accumulated native clock on each sampled frame before reporting a completed window. Both advanced exactly 3960 ms over 120 steps. Wall times were 9024 and 9074 ms. There were 422 and 17 zero-delta passes respectively. Rendering frames and the test command loop continued. The initial clocks already differed, and equal increments preserve that offset. This does not prove that other frame subscribers are inert at zero or that a connected turn can safely wait this way. No production clock patch.

After unpatching, both manual pause cycles froze GameTime. Each 1.7 s resume gave 1734 / 1040 ms. The 12 s same-rate control gave 12248 / 12076 ms, the split control 12077 / 7200 ms. Host and client stall trials gave 3411 / 2400 and 3916 / 2040 ms. All eight samples had consecutive frame numbers and zero mismatches with the pause-aware per-frame rounding model. The sustained split cost 4877 ms of relative time. The earlier 5040 ms result is another sample, not an invariant.

Afterward the scripted threshold hits of 220 and 1 caused both ring children. The same spider and lifetime IDs appeared on both players. The harness joined just that spider to combat on the due lifetime callback, then left combat in the finalizer. Party combat stayed false. One expiry each, 3 ms late on host and exactly due on client, followed by native removal, deactivation and disposal. Their absolute deadlines differed by 9606 ms. This is a controlled unit transition after the clock trial, not an organic encounter or a test of the new gameplay DLLs.

## Overdue buff ordering

Run 191514-379538 kept the clocks aligned at both exits and the independent final samples. The extra bounded disengagement wait removed the edge discrepancy. The strict comparison still found four differences around C's 24cf3deb buff. Native service stacks show CombatController.StartTurn calling BuffCollection.Tick on each side. On the host the mage's effect was six seconds overdue. The client saw zero overdue and retained it during the mage's turn. Three recurring timers also lagged by one round. The host removed it before the next snapshot, while the client waited for C's turn.

The installed Buff.TimeLeft clamps overdue values to zero. The mod transmitted that value and called SetDuration, which rebased expiration to the receiving clock. BuffCollection.UpdateNextEvent selects the earliest absolute event, retaining the first on ties. In turn-based mode Tick can return before processing anything if neither owner nor the earliest event's caster is current. Deadline order therefore matters even when the displayed time left agrees. See [engine index](engine-index.md).

WOTR_EXPERIMENT_OVERDUE adds optional field 14 on NetworkBuff. For an existing finite instance matched by blueprint, exact ID and nonempty caster, both sides must already report zero. Accept only positive lateness up to one round and no greater than local game time. Pass the signed offset into the normal duration setter. Leave creation, permanent buffs, future deadlines and unmatched stacks on the original path. The engine still owns service and removal. No extra TickBuff invocation. A late delivery cannot undo a previously executed action.

Run 191810-329352 restored that exact six-second offset, removed the effect once and cleared all compared warnings in ten windows. The unaligned final sample remained red at 297/198 ms past exit. Run 191937-581196 retained the 297/99 ms raw endpoints and then advanced each worker one ordinary frame at a time to +990 ms. Both had 1752.862 s remaining with unchanged identity, zero deadline shifts across seven client sync calls, four matching terminal rolls and ten aligned turn windows. The full comparison passed at that common boundary. This test establishes a shared sampling point. It does not pace live exploration.

A matched control on the final DLLs, 192033-298364, reproduced the missing 24cf3deb warning. Run 192125-562474 passed all checks including service count and the signed deadline. Both hashes manifests matched and the only difference in the option records was --overdue. This isolates the correction within the combined test configuration.

The asymmetric trial 191646-672377 matched movement, command admission (+2921 ms, 208 ms client wait) and area entry using the drained turn identity. No pending terminal occurrence existed, so the strict terminal replay test failed for missing evidence. Keep that failure. The 24-step TCP trial 191608-326469 matched every digest across two scripted acceleration intervals, a 200 ms pause, 250 ms client stall and 70 ms delay with 35 ms jitter. It ran in 1259/1265 ms with 438/209 framed bytes. This is worker pacing, separate from native turn acceleration.

## Recommendation

Keep deterministic local rule resolution. Use host order and elapsed epochs across exploration and combat, plus explicit acknowledgments at meaningful boundaries. Carry duration relative to an agreed epoch when an effect starts, including pre-buffs. Verify initial remaining duration, next periodic service, source and occurrence count. Use clock comparisons to stop and diagnose divergence. Rewriting GameTime periodically or moving EndTime after a missed hit cannot restore its callbacks. A host wall clock can authorize a maximum advance but must honor pauses and actual speed changes.

The native one-step-per-frame trial loses more than half of real-time pace at 15 FPS. Do not ship it. Before considering bounded catch-up, isolate a repeatable mechanical pass that preserves every deadline and recurring callback in order, including command effects and environmental timers. Never loop the entire Unity game tick. Permit presentation and network service during a wait, bound the wait and invalidate stale grants. A terminal receipt alone cannot order a pre-buff or an in-flight attack against an area pulse. Keep a common save as the recovery option for missing or conflicting occurrences.

## Controlled feature removal

December 15. Seed 17, 20 ms delay, 5 ms jitter, 400 ms exit stall, pre-buff and aligned observation at +990 ms. Same frozen mod on each side. These are Acture comparisons. The [native load tests](exploration-benchmark.md) exercise a different clock.

| Change from full two-fight test | Local run | Observation |
|---|---|---|
| None | 200019-556148 and 200720-603930 | Ten shared windows pass. The second area request still trails by 4167 ms. |
| Remove PREPARE | 200113-342349 | Before selection the client recorded zero initiative rolls instead of three and two. It chose the mage instead of C for fight two. Six buff warnings, one engagement and one area membership difference. The switch also controls an extra engagement check so this cannot isolate the engagement cause. |
| Remove CLOCK | 200202-653475 | The path matched, but all 201 client positions occurred 528 ms early. Ordinary aligned turn comparison passed. CLOCK covers both post-exit command timing and engagement age. |
| Remove COMPLETION as well as CLOCK | 200255-105861 | No second client initiative selection. The battle worker timed out waiting for a controlled turn and the transport closed. Compare against 200202, since CLOCK requires COMPLETION. |
| Remove SETTLE | 200342-843234 | Client retained B in area membership and a buff. C's damage flags differed even though both had 21. |
| Remove OVERDUE | 200628-318307 | Two warnings on C's 24cf3deb. Both workers shut down cleanly. An earlier attempt 200434-081390 also had a cleanup exception in ShowModalMessage. Client retirement now precedes host reset after successful release. |
| Add blocking early grant | 200526-950331 | Both recorded the same five round times and one 21-damage event on C. The regular batch confirmed the order but the strict membership trace lacked the client event and the second settlement was unobserved. Failed. |

Use compare_transition.py on saved run directories for a separate check of initiative evidence, issue time, path timing, re-entry and area service. A green aligned combat comparison does not guarantee a green transition. Keep the original evidence and both verdicts. Never block a live game thread waiting for these file markers.

### Nonblocking occurrence observation

Runs 201019-199444 and 201227-268751 checked the same fixture-local file exactly once at the original service opportunity, with no sleep. In both cases the host occurrence was already available, the client admitted the action, and the later batch confirmed its exact sequence, identity and targets. The standalone transition check passed. In 201227 the client admitted on frame 4949 and confirmed on frame 5013. PendingRoundConsequence returned clear on that first check. A missing second wait here is consistent with the consequence already having run. Both tests remain red under the original settlement and membership requirements. The early path produced no ordinary client replay line. Preserve that distinction. This is a same-machine, single-seed test with a shared file outside the network latency model. A real protocol would need the grant before dispatch, a safe fallback, duplicate suppression and explicit confirmation.

### Clemency at an expiry boundary

Acture effects-201914-214184 passed 27 cases, including three new paced variants. With the recipient effect given a synthetic five-second deadline, a crossing hit at 4923 ms created Last Stand and OnSpawn. At 5000 ms after native expiry service neither appeared. At exactly 5000 ms with the same zero time left, hitting before service created both. Servicing the parent immediately afterward removed Last Stand, replaced the marker and entered ContextActionSpawnMonster.RunAction once. The first offline test reached an unavailable Unity resource and was rejected by the worker error check despite passing assertions. The final test intercepts the request only within that single parent service and verifies clean teardown. This distinguishes trigger eligibility from actual entity creation. The archived Regill incident has no evidence of this exact expiry ordering.

## Host exit race

Changing the **host** service delay exposed a second problem. On the frozen build, runs 202427-762751 and 202512-216644 delayed the first host exit 650 ms. All 201 movement positions matched, yet the client lagged by 1485 and 1386 ms. A local file grant after one second of speculative client progression restored movement timing in 202700-901182 but the host still failed a native path check. The same failure occurred at 400 ms with and without the grant. No need to ship a blocking file grant.

In 203048-689873 the host received the final synchronization response and sent turn seed 18198519 while the combat-ended handler was delayed. The game never played that turn. The second combat then used -295016403 instead of 18198519. Both peers agreed on initiative, but the mage won 20 to 19 instead of losing 3 to 10. Host.clock.path captured PathVisualizer.CalculatePathForCommand through TurnController.UpdateActionPredictions on frame 82052. The native prediction diagnostic failed the worker. It does not establish a bad movement commit. The seed stream in this experiment is a controlled fixture. No claim that a particular live roll should be fixed.

A fixture-only guard on the exact retiring combat passed with and without the credit (203325-332071, 203418-771664). Then the hook was removed. Release d23ee1ccd49c instead publishes an opt-in volatile flag on the retiring combat before taking the exit lock. TryStartTurn checks inside ActionLock and defers only when all synchronized recipients support the existing complete exit batch or that batch already has a receipt key. The guard clears even on failure. The existing host exit path owns delivery and acknowledgment.

Run paired.py with the normal moving seed 17 aligned test plus --host-stall 650 --trace-path and toggle --retire-turn. Same Release, same delay injection immediately before teardown work. On 203659-448709 and 203838-737248, the host rejected the late start, sent the exit batch, got the receipt and passed the aligned comparison. Off 203753-414251 reproduced the prediction failure. On 203931-316689 passed at 100 ms. Normal control 204022-415003 passed. Asymmetric client latency 110 ms on the earlier build passed in 202331-610556. The normal four-second service delay remains visible in the separate transition check. No live deployment.

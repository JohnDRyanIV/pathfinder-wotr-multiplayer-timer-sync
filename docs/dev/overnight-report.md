# Overnight stability report for December 15

**Latest finding.** [Same spider ID, different victims](battlebliss-mechanics.md#same-spawn-id-from-different-victims) reproduced in both directions. Native traces separate lava, aura entry and breath delivery. Matching health concealed different histories. Test summons during ongoing spells and while standing in hazards on separate PCs. No scheduling change yet.

**Improvements.** The existing opening event scope aligned Frightful Presence at 102 and 120 seconds across two seed families. A snapshot now optionally retains movement toward native five-foot triggers. Offline native dispatch matched the uninterrupted control. Verify real movement effects and re-entry before adoption.

**Earlier trials.** [Retired edge cleanup](battlebliss-engagement.md#controlled-retirement-replay) prevented a native scan failure and preserved a valid reaction in a controlled replay. Both players reached Game Over after 122 matching turns. [Opening effect rolls](battlebliss-mechanics.md#opening-buff-duration) matched a previously divergent duration before correction. Verify in other opening auras, pre-buffed pulls and chained fights. One missing nonlethal Clemency callback remains even with equal damage. Regill's historical interruption remains independent.

Release 232228-353 passed 339 NUnit and 48 Python tests, archived controls and both engine checks. Acture 232253-138117 passed 38 native cases. Paired Sirocco 232323-919691 passed ten windows and both exit samples. Experimental flags remain off by default.

**Battlebliss.** [224712](battlebliss-mechanics.md#group-placement-and-combat-restart) matched all four skeleton positions and 137 damage events in combat one. A Clemency callback still differed despite identical damage. At restart only the client spent an opportunity, changing the attack that triggered a skeleton group. The client reached Game Over alone. Both players restored. Compare pre-combat movement and reaction admission in a live chained fight. Repeat with pre-buffs expiring at entry. No separate-PC verification.

**Latest controlled tests.** [Vavakia 222830](battlebliss-mechanics.md#controlled-breath-replays) reproduced reversed recipients with matching saves and post-hit values. [223103](battlebliss-mechanics.md#zone-activation-before-combat-admission) reached Game Over on both peers, 146 matching turns but 143 vs 144 damage events. A pre-admission lava roll was synchronized locally, only one spider entered. [Offline engagement tests](battlebliss-engagement.md#offline-native-controls) reproduced an aborted native scan and two reopened attack requests. Neither proves the specific culprit for every extra attack in 202952. Original Regill and missing spider remain separate.

**Other encounters.** [Grimwood](holdouts.md#grimwood) completed two combats with matching 57 turn keys and five hits. Two buff timing discrepancies remain. [Midnight Fane](area-rotation.md#paired-placement-trial) matched the 94-event initialization and both swapped frame-rate windows on the peers. Aura refresh timing differed from the six-recipient single-player sample. No general vanilla parity claim.

**First combat completed.** [Battlebliss 220458](battlebliss-mechanics.md#first-combat-completed-220458) reached round 13 and ended on both peers. All 127 turn keys, 129 damage histories, 110 attack-roll identifiers, ten opportunity actions and nine observed spider spawn contexts matched. Strict comparison still flagged differences in timers, positions, membership and one zone draw. Combat two exceeded the observation window. The newer narrower guard also passed the opening at 221527. Release 220642-352 passed 331 NUnit, 45 Python, archive and engine checks, 33 Acture cases and a delayed two-fight Sirocco test. No separate-PC evidence for these changes.

**Controlled opening.** Same build 220311 and 220122, same actions, initial seeds and six seeded host turns. Delaying accumulated damage until the opening Common effects resolved prevented a duplicate six damage on the generated companion. The client started at 94 HP and finished at 88 without correction. [Evidence and limits](battlebliss-mechanics.md#opening-area-and-companion-placement). Release 220106-194 passed 330 NUnit, 45 Python, archive and engine checks. Acture 220130-349085 passed 33. No deployment.

**Battlebliss and coverage.** [Damage ordering](battlebliss-mechanics.md) now has a positive native lava entry at 113 to 74 HP on both peers. A later matching spider spawn preceded a client retarget failure. [Midnight Fane](area-rotation.md) showed different companion positions at load even without multiplayer. Grimwood covers pre-buffed approach and mounted turns. These are distinct exposures. No campaign-wide pass. Release 215334-272 passed 329 NUnit and 45 Python tests, archives and both engine checks. Acture 215358-844216 passed 33 cases. Paired Sirocco 215436-730219 matched ten measured windows and both exits through a host stall. Live priorities are pre-buffed entry with a generated companion, overlapping auras, an ally hitting zero HP inside a persistent effect, and a follow-up attack on the resulting summon. Keep Regill and the historical missing spider separate.

**Keep native deterministic mechanics with selective host control of command order and completion.** [Rogue Trader](rogue-trader-comparison.md) uses fixed simulation steps, per-player command queues, separate RNG streams and shared-state verification. Its player command collection returns a default hash in the installed build. Compare execution directly. The [stability mod review](rogue-trader-stability.md) also points to extra callbacks preceding divergent IDs. No external code imported.

## Latest results

- [Pacing](exploration-benchmark.md) reached 98.09 to 99.93% on six same-PC idle frame-rate pairs. Both players logged 792 matching buff events. [Connected workers](connected-benchmark.md) passed 36 cases. Large delays still pushed eight-step batches below 95%. Four active areas exposed up to 615 ms of service drift, and holding rotation changed initialization.
- [Fresh saves](holdouts.md) exercised mounted combat, timed effects, pre-existing summons and actual ring spawns. Neither build lost a due Midnight Fane lifetime. Battlebliss exposed late attack decisions, reused IDs for different damage events and a separate opportunity attack discrepancy. Keep comparing the first different event before correcting state.
- [Host exit](world-clock.md#host-exit-race) preserved the following initiative seed with a controlled 650 ms delay. Disengagement history changed native eligibility in Acture. Both options remain experimental. The remote death handler now releases only its own turn lock.
- [Battlebliss](holdouts.md#same-roll-different-crossing) reproduced a missing spider with equal hit-roll identifiers. Applying the host's post-hit damage before replay prevented the client's threshold crossing. Two offline controls reproduced the lost spawn request. Test early Common area replay separately from interrupted attacks.
- Release daf21f2eb89b passed 325 NUnit, 43 Python, historical and engine checks, 31 native Mono cases and the delayed two-fight worker. No deployment. Repeat on two PCs with different frame rates, pre-casts, overlapping areas, a moving full attack and a rapid second pull. Compare command execution and damage brackets before spider identity.

In headless Battlebliss 210004 the same area effect hit the same recipient from 1 to -5 HP on both players with early replay. The marker was already present, so this did not reproduce the original spawn conditions. Strict comparison still failed on an earlier breath attack. Check Vavakia target selection and saves first. The trial stopped at the 150 s observation limit. All disposable players were restored.

## Mechanical time follow-up

[Clock investigation](world-clock.md) isolated early post-combat command admission, premature initiative selection and the loss of overdue buff ordering. An opt-in two-fight worker run passed at aligned endpoints. Disabling the overdue correction reproduced the buff disagreement. Final samples taken at different game times still drift. The headless 60/15 FPS pilot aligned elapsed time at a substantial speed cost. Both native spider expiries ran once. Leave clock changes off by default. Test two machines with pre-casts, a prone recovery and a second encounter before Sirocco expires. Capture the original Regill and Clemency sequence independently.

## Changes and evidence

- Added independent engine indexes, typed field and interface queries, attack-end and movement traces, native Clemency tracing and controlled fixtures.
- Reproduced swapped same-caster timers, accidental permanence, wrong removal and an invalid parent context. Fixed matching and validated creation within the existing two-effect allowlist. No ring recreation. Concurrent duration drift and stack reordering remain ambiguous.
- Fixed connection registration and reset races. Three failing turn tests motivated RT-style active membership checks and a game-thread recheck on disconnect. Turn-end packets identify the snapshot, seed and actor. A dead-unit response requires a pending correction and revalidation on the game thread. Legacy packets lack full stamp protection.
- Release `20261215-075656-673` passed 275 NUnit and 23 Python tests including Harmony installation, both engine checks and historical controls. The 49 replay tests overlap NUnit. Archived A,B,A loses the last occurrence. Current sequences are 1,2,3.
- Offline `effects-20261215-075709-509061` passed 16 cases. Use UMM Harmony as documented in the [audit](acture-audit.md). The shipped game Harmony lacks CodeMatcher.
- Four TCP worker pairs `20261215-075729-840765` through `075840-674851` passed at 70 ? 35 ms, interval 4 and 825 ms offset. Archived and scope-disabled rolls were 2/12, current rolls 8/8. The injected timer fault was detected despite matching rolls. The earlier teardown errors did not recur.

## Regill and Clemency

The [archive](session-synopsis.md#regill-and-the-missing-spider) shows nine rules versus seven despite both final decisions arriving. The client approved index 7. Eight later turns completed before a host-only spider stalled combat. The causal link remains open.

- Same-PC Unity `261215072059` confirmed that a same-position move can interrupt a staged attack on Regill in a detached queue. No combat timing or animation.
- Unity `261215075242` on main `0558566806F2` confirmed the recipient trace in two disposable players. At 207 HP plus 14 temporary HP, 220 damage left 1 and the native threshold returned false. One further point returned true. Both applied the same two children. Six seconds later LastStand removal spawned the spider and OnSpawn changed from instance 1 to 2. The lifetime expired after 18 game seconds, followed by disposal. Damage was injected independently in exploration.

## Subsequent tick investigation

The [tick prototype and benchmarks](mechanical-ticks.md) are isolated to tests. Buffered grants passed under jitter and a client stall. The headless attack probe ran with different frame limits and retained a staged attack while holding movement. Connected Sirocco combat exposed an undelivered area event on exit. The seed 17 combat regression remains red independently of the passing 285 NUnit and 25 Python checks. Prioritize an acknowledged final event boundary.

## Wrath combat exit follow-up

Release 094940-063 passed 291 NUnit and 25 Python tests, historical checks and both engine probes. Separate native worker effects-094638-293257 passed 17 cases. Experimental DLL checkpoint `Release-63a2ecc58862.zip` is separate from the earlier candidate. No deployment.

Two same-PC matched Sirocco comparisons recovered a dropped final round, all four scoped rolls and the missing 11 HP of damage on A. Final HP and buff lists matched. Strict checks still fail on earlier membership, buffs and prone state. Keep delivery opt-in while testing real combat exit and re-entry. [Pre-combat timing](mechanical-ticks.md#pre-combat-timing) shows why Wrath needs checks spanning exploration and combat. Repeat a short-duration buff near expiry, then trace Regill and the ring independently.

## Completion follow-up

The [new comparison](completion.md) reproduced a second-combat timeout twice with delayed exit delivery. Holding the next host attack until local exit let both fights finish. Waiting for native settlement separately eliminated a client-only area entry. Keep both off by default. Timer, engagement and area lifetime comparisons still fail. A controlled 297 ms expiry crossing altered the next damage trigger. The detached movement test passed at 60 and 15 FPS targets with scripted attack completion. No historical attribution or live deployment.

## Next live checks

Verified source ZIPs and the DLL update `Release-27eb19bc78f0.zip` are under `bin/overnight-checkpoints`. No live deployment, remote push, firewall change or original save change. Fixed comparison player paths avoid per-run executable copies.

Use the [handoff](handoff.md) for matched builds and trace settings. Repeat Place of Execution manually, including movement before and after native command replacement, actual last swings, the ring predicate and spider turn completion. Test three-player departures during synchronization. The final movement trace and separate-PC play remain unverified.

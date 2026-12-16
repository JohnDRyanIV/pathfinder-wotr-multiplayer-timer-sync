# Encounter selection for the frozen trial

This is a pre-test inventory. Count a generalization result only after running the same save and scenario on a recorded baseline and frozen candidate. Keep the candidate DLL hashes, enabled switches, save digest and action plan fixed. Report a failed load separately from an encounter. If either run misses the intended mechanic, classify it as unexercised. Once used to tune a fix, a case becomes a regression.

## Selection evidence

The first screening inspected 328 selected campaign saves using archive metadata and serialized records only. No game process was required. The shortlist below had no area GUID, area part GUID or exact save stem hit in 42 prior live logs, four stack logs, 40 native player logs, 28 action journals or two archived issue logs. Positive controls found Blackwater and Place of Execution. This search cannot exclude undocumented testing. Wintersun had a different save named as a possible stack test. Keep Iz out of the fresh set because of the existing Blood Rain issue. Multiple saves from one map do not establish independent area coverage.

The counts apply at the saved instant. Timed buffs belong to the six party characters, with a future serialized deadline. The next column counts those deadlines within 60 game seconds. Summons count units with an unexpired lifetime buff. Overlap is the maximum number of area records listing a single party member after excluding forced endings and past nominal deadlines. The Mobs count uses the installed Mobs faction and excludes explicitly dead or absent records. No count establishes runtime visibility, aggro, a valid path, callback dispatch or actual damage.

| Area and scenario | Timed buffs | Due in 60 s | Summons | Overlap | Mobs | Validation target |
|---|---:|---:|---:|---:|---:|---|
| Midnight Fane, summons | 5 | 4 | 8 | 3 | 15 | Three existing ring spiders and five summoned skeleton champions, plus Acid Fog |
| Midnight Fane, auras | 7 | 0 | 0 | 15 | 44 | Repeated Courage, Resolve and Faith areas, combat membership and opportunity attacks if reached |
| Grimwood | 44 | 18 | 0 | 1 | 1 | Pre-buff retention during approach and first initiative pass |
| Battlebliss Arena | 35 | 16 | 0 | 6 | 2 | Short buffs, first deadline at 3.052 seconds and possible melee |
| Ivory Sanctum | 51 | 30 | 0 | 2 | 0 | Dense expiration during exploration, first deadline at 33.362 seconds |
| Wintersun | 42 | 21 | 6 | 4 | 2 | Mixed summon types including three simultaneous deva deadlines |
| Threshold | 143 | 6 | 2 | 3 | 0 | High fact count and paired mastodon deadlines |

## What to observe

In the first Midnight Fane case, compare loaded identities and initial remaining times immediately. The three PortalStoneSpiderRingSummonedSpider units are already present, with lifetimes due 1.724, 7.713 and 13.715 seconds after save time. All five skeleton lifetimes are due at 53.734 seconds. Check native removal, deactivation, disposal, ordering among equal deadlines and subsequent turns separately. This can test persistence and expiry. It cannot prove a missing trigger would create a new spider. Acid Fog has 31.164 seconds of nominal duration remaining and no serialized occupants. Blade Barrier in the same save and Cloudkill at Wintersun were already past their nominal deadlines. Confirm actual area existence and target entry before counting any hazard test.

Use event order and elapsed game time at shared logical boundaries. Record unsynchronized end samples separately. Verify rolls only for actions that actually occurred. Keep baseline and candidate outcomes distinct, including both-pass coverage, both-fail cases and candidate regressions. Use another encounter for consecutive combat if a held-out save cannot reach a second fight.

## Reproducing the inventory

Run `python -B tools/regression/holdout_inventory.py SAVE_DIRECTORY --match 'Midnight_Fane|Grimwood' --inspect` on local saves. Omit `--inspect` for headers only. The script opens ZIPs read-only and prints JSON lines including local save stems, IDs and coordinates. Keep the output private. The selected saves had empty turn-state payloads and no ModList sidecar. Neither observation proves compatibility. Use a disposable profile and preserve the originals.

## Campaign exposure sample

December 15. Separate from the original shortlist, a read-only scan of 928 manual saves selected the latest filesystem modification time per Area GUID (name broke ties). All 96 selected records parsed with holdout_inventory.scan. No weighting by number of saves per area. One campaign and one snapshot per area cannot estimate encounter frequencies or fix rates.

| Saved condition | All 96 areas | 22 with at least one eligible Mobs faction unit |
|---|---:|---:|
| Timed party buff | 67 | 18 |
| Party deadline within 60 seconds | 26 | 8 |
| Party member in an open effect | 73 | 16 |
| Party member in at least two open effects | 62 | 14 |
| Active summon lifetime | 7 | 2 |

These are serialized conditions. An aura can be friendly. A timed buff need not be a deliberate pre-buff. The faction filter misses some enemies and does not establish a pending fight. The overlap and timer findings make pre-initiative state worth testing across the campaign. They give no coverage count for a specific trigger, shared roll or retarget.

## Observed coverage

The four mod assemblies were frozen at 19:42:28, before the first encounter. Candidate b56b2bac3791 and preserved baseline 27eb19bc78f0 used separate disposable profiles. The bridge and diagnostics evolved between tests. Session seeds vary across launches, so even the same save need not produce the same initiative order. No mod code was tuned to a particular saved encounter.

### Grimwood

Runs unity-261215195803 (candidate) and 201302 (baseline) loaded the identical 0158d6535ba6 save. Both saw 66 timed effects across loaded units, discovered a visible enemy and issued the same opening attack. Each pair agreed on its own observed turn sequence. They reached six and eight observed turns respectively before the same mounted actor stayed in Acting. On the baseline neither side reported a running command. The turn probe had excluded Acting unconditionally. Native CanEndTurnAndNoActing permits an idle rider and mount in that phase. See [engine notes](engine-index.md). The probe now accepts only an end request there, retaining local ownership, token and native queue checks. This is a harness issue. Neither run demonstrates a multiplayer combat fix.

Candidate 201951 progressed past that actor to round four and 34 shared turn observations. Both players entered three opportunity attack actions with the same attacker and target pairs. Client line 898 already reported a permanent effect at 0 versus 6 seconds to next service and a second buff at 840 versus 839 seconds. This was before the first closed comparison window. Instance A8A60 had one extra early client service at +5.676 s. The trace did not establish its relationship to those warnings. Both players made 28 matching attach/remove calls. At client line 1704 enemy 16AF32 had different rounded X/Z coordinates before correction following movement. No proof of an altered roll. The harness rejected an end request 52 frames after a ready sample. The runner now rechecks state on an explicit unsent stale or unavailable unscripted request. It never retries a successful submission or an ambiguous response.

Grimwood 221912 (f1e46984e712) completed both combats with the same 57 actor/seed records across the two peers. All 12 ability stages, five damage events with before/after values and four attack hit identifiers matched. No spider or opportunity attack was observed. The comparator failed on a buff deadline rounded to 119 vs 120 seconds in the second combat (C1956). C904 already had a permanent effect due in zero vs six seconds in the opening. Two nonempty reconciliation reports. Compare only the first 20 seeded turns with 201951. Submissions differed across sessions. No evidence the experimental switches caused the two completions.

The first deadline was InspiredRageAllyToggleSwitchBuff on the skeleton. In 221912 the lifecycle trace C6 shows an extra service at +5495 ms, 36 ms before combat freeze and seven milliseconds beyond the host freeze in absolute game time. Both service it again on the skeleton turn, H9/C10. The blueprint has deactivation actions but no round action. Service entry alone does not demonstrate a changed mechanic. Preserve this case as a boundary control.

### Midnight Fane

The preserved control 202551 and candidate 194540 transferred the same c78c1df6fcf3 save. Neither saw a visible enemy. Both removed all 24 due timers in matching order on each peer, including all eight summon lifetimes. This is regression coverage only. The old build had 2285 and 2274 raw service observations. The different sample lengths and starting phases preclude interpreting the raw count difference as missing world events.

Candidate 194540 saw 25 timed effects across all loaded units. Both peers removed the same 24 due instances in order over the shorter observed interval of 104.027 game seconds. This included three already-existing Clemency summons and five skeleton lifetimes at the same deadline. No visible target was found. Raw service counts differed, 2284 and 2278, so shared removals are not evidence of identical intermediate service. See [four-area tests](exploration-benchmark.md#four-active-effects-three-pre-existing-ring-spiders). A separate zero-time initialization experiment 202356 produced 97 versus 90 changes before positive time and 301 versus 299 buff events in window two. Both windows matched area steps. The verifier rejected it. An arbitrary number of warm-up frames cannot establish readiness.

### Battlebliss

The arena save digest starts f42817de139a. Both builds used the same approach click and attack policy. Independent session seeds, different turn order and different subsequent submissions prevent a causal estimate of the improvement. Neither pair passed a full mechanical comparison. Use native_occurrences.py alongside compare_mechanics.py. The former separates actual action entry, hit roll identifiers and observed damage brackets from entity and lifetime IDs. Death counts cover first observations by entity. A matching bracket does not prove equal damage or remaining time.

| Run | Spider spawns H/C | Opportunity actions H/C | Hit rolls H/C | End condition |
|---|---|---|---|---|
| Frozen b56b2bac3791, 202952 | 10/10 | 4/44 | 82/119 | Both entered GameOver in round 13. The original runner mistook this for a stalled turn. |
| Older 27eb19bc78f0, 203808 | 10/9 | 13/13 | 91/85 | 420 s timeout. Last samples had no actor, host round 9, client round 10. |

On 203808 the first aligned turn already had damage and buff discrepancies. Later the client started 2D2149 at line 18524, received AttackAiAction and sent its local end at line 18870 (20:46:00.260). The first full attack decision arrived 175 ms later. All five indices 1-5 were rejected by C19532. MultiplayerClient.OnFullAttackDecision requires Initialization or Playing. The client had already entered Ending. Do not allow stale decisions through. The reason for that early local end remains open.

H35120-27 and H35709-21 show damage from attacks 1 and 2 crossing the thresholds on 2197F and 5717, bracketing spider spawns 8 and 9. Host attack 2 by the next attacker 2D2190 on F8C33 produced spawn 10 at H39595. On the client, 2D2190 attacks 2 and 3 on F8C33 and 5717 bracketed spawns 8 and 9 instead (C21929-37, C22228-43). The first nine entity and lifetime ID pairs agreed even though the last two referred to different hits. The tenth was host-only. Compare the [Regill case](session-synopsis.md#regill-and-the-missing-spider) separately. There both decisions arrived before end and one was approved. Neither approval nor a matching ID proves execution.

In 202952 all ten spawn brackets and IDs matched. Both sides recorded six unique deaths, eight removals, eight deactivations and seven disposals. Yet 2D2190 logged 35 extra client opportunity actions against spider 2 and 35 extra hit rolls for that pair. At 20:32:51 the client reported lost reach at 2.26 m. The next correction showed the missing link and one fewer opportunity remaining. A later correction at 20:32:54.341 preceded another lost reach at 6.94 m two milliseconds later with both movement flags false. F8C33 also received two rejected decisions after local end on seed 673116787. No evidence that extra actions were the first divergence.

The opt-in WOTR_EXPERIMENT_DISENGAGE keeps local turn-based disengagement history during graph refresh. In paired.py effects 204516-552574 a stationary unit after two resets with one restored edge passed native ShouldAttackOnDisengage when the record was erased and failed it when retained. This checks native eligibility without synthesizing attacks. It cannot repair the first erroneous disengagement or a peer missing the original action. No changes to real-time cooldowns or native turn reset.

### Same roll, different crossing

Run 204729 with Release 0e15cde54a23 enabled the disengagement experiment. At the 420 s limit both peers had 13 opportunity action entries and 51 hit-roll identifiers in the same order. No late attack decision rejections. No evidence of a repeated disengagement rejection from retained history. The different session seed and combat path do not demonstrate prevention. The first closed turn already differed on breath damage. Six host waits reached the 20 s command timeout. A 92 s diagnostic sample 205600 on 728621cd27c2 reached round three without reproducing that wait. The diagnostic adds movement, hands, projectile and AI state to Ending. Do not bypass the wait.

The seventh spider appeared only on host. Six entity/lifetime ID pairs matched, but spider 6 had different surrounding events. The smaller window below is independent of the earlier five late decisions on 203808.

| Evidence in 204729 | Observation |
|---|---|
| H6994-7006 | 55FD dealt 9 to 5717 from AE_-1319963689_1 HandleRound. HP went from 1 to -8, crossing true. The existing LastStand was present, OnSpawn absent. Spider 6 appeared inside damage, OnSpawn was present afterward. |
| C6219-6237 | Turn-start correction saw damage 137 on host vs 128 locally and missing OnSpawn. The client logged completion of the snapshot before triggering the list of eight areas including this effect. |
| C6238-6241 | Same area, target, roll and 9 damage. Starting HP was already -8. Final HP -17, crossing false, no marker. |
| C6295-6300 and H7651-58 | Client LastStand removal bracketed spider 6 outside damage. Later host LastStand removal bracketed spider 7. Client had reported the missing LastStand at C6335. |

CombatInteractionService.UpdateCombatStateAsync already replays ordered Events before corrections. The remaining TriggerAreaEffects list ran after UpdateCombatState including UpdateUnitHealth. The latter assigns accumulated damage. Native RuleDealDamage still ran locally. A matching area roll therefore did not preserve the pre-hit state. This is a demonstrated mechanism in this arena, not evidence that Regill's original melee swings or every missing spider followed the same path.

In Acture 205956-718204 the mod's actual UpdateUnitHealth and ApplyRoundAndSnapshot ran with a real recipient effect and a controlled Diehard fighter at 1 HP with a prior LastStand and no marker. A two-point hit avoided outright death. Snapshot first produced -1 then -3 HP, no immediate spawn request and one at removal. Replay first produced -1 HP, a new marker, replacement LastStand and one request each at impact and removal. The fixture stops at ContextActionSpawnMonster.RunAction before Unity asset access. It counts requests, not entities. No commands, IDs, hit results or buffs were fabricated in the multiplayer mod.

WOTR_EXPERIMENT_COMMON_FIRST is off by default. It moves an entire nonempty list of Common effects before the turn snapshot only when guarded, outside initialization and without ordered Events. It rechecks the original turn between effects and before correction. A full update, mixed type or recorded event batch retains its prior ordering. No claim that local membership, positions or caster state are correct in advance. Delayed effects can still resolve after correction. Do not extend this to arbitrary effects without testing those inputs.

Native 210004 used daf21f2eb89b, --common-first and a 150 s cap, without the disengagement switch. The client ran five early batches of 1, 10, 10, 10 and 10 entries. H3452-55 and C3328-31 capture the same effect AE_-1319963689_1, source 55FD and target 5717 as the nine-damage failure. Both now started at 1 HP, rolled 6 and reached -5 with crossing true. Both already had the marker and LastStandEffect, unlike 204729. This is positive coverage of the threshold, not a paired proof that the missing spawn was restored. An unrelated hit generated the same spider and lifetime on both sides, with a 1 ms deadline offset. Death, deactivation, removal and disposal each matched once. Seven opportunity actions and 37 hit roll identifiers agreed in order. The strict comparison still failed in 53 closed windows starting with a Vavakia breath damage roll present only on host for 55FD. The two lists of 38 recipient observations differed. The 150 s cap expired during the encounter. For the next controlled capture record breath target enumeration before resolution, saves, damage and actual health change separately.

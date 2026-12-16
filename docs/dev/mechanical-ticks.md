# Synchronized mechanical simulation experiment

**Expand selected mechanical domains. Keep the game loop native.** Read the [two clock implementations](tick-boundaries.md), [subsystem map](tick-native.md) and [RT comparison](rogue-trader-comparison.md). WotR's turn controller can revise both delta and game time. Animation callbacks, path results, Unity frame stamps and commands can still alter future actions while a clock waits.

## Scope

The `ticks` scenario compiles [MechanicalWindow](../../tools/regression/MechanicalWindow.cs) and [TickProbe](../../tools/regression/TickProbe.cs) only in disposable Acture fixtures. The mod supplies a connected session, area and synced player IDs. A second loopback TCP stream isolates framing from the shipping protocol. The host sends a bounded grant with an epoch, first tick, fixed interval, window length, ordered tick and sequence numbers, action names and SHA-256. No game DLL injection, network schema change or live authority switch. The script knows the future actions in advance. Interactive inputs would require a cutoff and later grant for late arrivals.

Each worker validates a complete envelope before advancing. Duplicate or skipped grants, gaps in a tick's zero-based sequence, wrong context and corrupted envelopes stop execution. A partial native action poisons the clock. A digest checks transmission integrity, without establishing that an order omitted before sealing ever existed. The roster is checked again at each tick. One outstanding grant bounds lead. Acknowledgments cover all intermediate snapshots, then the host releases another grant. A missing connection or reply times out. There is no rollback. Discard the session on uncertainty.

## Native controls

Game.AdvanceGameTime raises time events but left an expired test buff attached. Calling BuffCollection.TickBuff serviced it. The script applies one actual Arcane Weapon buff and deals one point through RuleDealDamage on tick 2, expires the buff on tick 6 and heals through RuleHealDamage on tick 10. Native clock deltas are relative to the start because the client begins 825 ms ahead. The probe does not drive every game controller.

The hierarchical digest hashes unit ID, HP and temporary HP together, remaining test buff duration, occurrence counts and relative time separately, then combines the tick roots with the grant. Full rows remain local. Deliberately skipping tick 6 expiry yielded an attached zero-duration instance on the client versus no instance on the host. Both matched again by tick 7. The window still stopped at tick 8. Continuous state equality at the end of a window cannot establish occurrence equality.

## Connected measurements

All runs used the same Release candidate and the original lobby, area and three environmental timer barriers. Grant and acknowledgment writes each incur injected 70 ± 35 ms delay. The client stalls once for 300 ms before tick 7. Worker polls sleep for the indicated intervals while ahead. Behind schedule the workers consume outstanding ticks in order, limited to the grant. The 24 ticks include native damage, buff expiry, two area dispatches and healing. [Reproduction commands](../../tools/regression/connected.md#synchronized-tick-experiment) and dated run IDs identify the local evidence.

| December 15 run | Step / width | Host / client poll ms | Client elapsed ms | Ticks/s | Hit / heal ms | Peak lateness ms | Total frames / bytes |
|---|---|---|---:|---:|---|---:|---|
| 090415-598773 | 50 / 8 | 8 / 67 | 1278 | 18.78 | 177 / 832 | 380 | 6 / 573 |
| 090440-417400 | 50 / 1 | 8 / 67 | 4233 | 5.67 | 287 / 1900 | 2924 | 48 / 4409 |
| 090325-198861 | 25 / 8 | 8 / 107 | 920 | 26.09 | 100 / 706 | 480 | 6 / 564 |
| 090349-596809 | 100 / 8 | 40 / 12 | 2490 | 9.64 | 224 / 1097 | 209 | 6 / 576 |
| 090236-147364 | 50 / 8 with acceleration | 8 / 67 | 1124 | 21.35 | 177 / 834 | 382 | 6 / 593 |

Times run from each worker's clock start. Hit and heal are observed execution offsets for tick 2 and tick 10, including scheduling delay. These are preplanned actions, so the offsets do not measure interactive input latency. Frames count length-prefixed application messages in both directions on the experimental connection, excluding TCP headers and the initial connection. The ordinary pair control 085712-971646 transferred 2332 bytes across 8 relay chunks over 3.557 s. The 50/8 run transferred 2332 bytes across 9 chunks over 3.631 s on that same mod path **plus** 573 experimental bytes. The relay covers setup and timers. The control has no corresponding 24-tick workload. Single samples, unequal virtual durations and different polling intervals cannot establish an optimal step or predict game FPS.

One grant per tick is too costly here. Eight ticks at 50 ms allow 400 ms of unverified progress and can delay new input if the window is already sealed. Try shorter rolling grants and separate acknowledgment cadence before admitting interactive actions. The acceleration run schedules a host pace change at tick 9 and restoration at 17. The native step size and event order stay fixed. This tests pacing only. Existing Harmony and turn-speed tests cover the Space hooks separately.

## Recurring effects

[AreaTickProbe](../../tools/regression/AreaTickProbe.cs) invokes actual AreaEffectEntityData.HandleTimeChanged on two detached entities with the Sirocco blueprint. A scoped Harmony prefix counts BlueprintAbilityAreaEffect.HandleRound calls and prevents actions on these incomplete entities. The experiment covers dispatch, without target membership, saves, resistance, knockdown or damage. In each connected grant script the two partly elapsed rounds fire at tick 2 and tick 5. Their history enters the per-tick digest.

A separate control begins with one and two seconds left. Thirteen one-second steps dispatch A,B,A,B,A. One 13-second advance dispatches A,B. Both run the same native method. After thirteen seconds of repeated float subtraction, 50 ms dispatches at ticks 20,41,140,161,260. The 25 ms and 100 ms runs each dispatch four times by that boundary (41,81,281,321 and 10,20,71,81). At 15 seconds all three intervals give six calls. Agreement between peers does not imply independence from step size.

A fixture alternative tracked each absolute deadline in integer milliseconds. At each due boundary it supplied the elapsed scheduled period to the same native method once. This produced A1000,B2000,A7000,B8000,A13000 for 25, 50 and 100 ms on both workers in 090512-226394. The ordinary fixed step still performs the two in-window callbacks. The exact-deadline variant is a preflight experiment. Between callbacks its native countdown field is stale, so other readers, turn-mode changes, saving and expiry must be audited before live use. Avoid running both schedulers on one entity.

Fault 090537-045845 found the first buff difference at line 13 of each .ticks log. The same inputs were restored by tick 7 through ordinary expiry. The host rejected the digest and ended the experiment at tick 8. No turn was skipped and no missing work was synthesized.

## Attack completion

The NUnit replay uses FullAttackSync for decision serialization, the real retarget after four attacks on 2CC0E8, and five later attacks on 2CE969. Index 4 waits for prior death. The [command fence](../../tools/regression/CommandFence.cs) compares local rule entries against an explicitly sealed target prefix. Movement waits for the prefix, native end and zero pending impacts. Authorized short cancellation uses a shorter host prefix. A premature end, target conflict or deadline stops the script. A production deadline must advance on wall time even if ticks stop. The mod currently has no such wire contract.

In headless pair unity-261215085746 the host ran 91 frames in 1505 ms and client 24 in 1538 ms. Both staged a started, acted standard command on 388F1 in a detached queue. An immediate same-position move interrupted both. A synthetic seven-of-nine prefix held the same move on another queue, retaining both attacks. The real command slots stayed empty. This demonstrates prevention of the staged replacement only. Neither actual final swing was driven. The two absent historical rule entries and the later missing spider remain separate open issues.

## New connected combat regression

All IDs below are December 15 worker runs using the existing turn protocol independently of grants. Reproduce with `python -B tools/regression/paired.py sirocco --direct-cast --seed 17 --latency 70 --jitter 35 --interval 2`. This is a **known failing test**. Preserve the errors and raw logs.

- Original cursor test 090601-291942 hit an absent UI sound emitter. With the sound adapter 090736-494578 finished but logged a bad path toward the origin. A command request does not prove a cast. The separate direct command fixture uses the actual host UnitUseAbility. Acture substitutes an area factory that calls Player.GetNewUniqueId. The direct fixture supplies a blueprint-derived detached view name through Acture and calls the original mod allocator. See [fixture boundaries](../../tools/regression/connected.md#sirocco-combat-control).
- Seed 3 direct run 091227-234804 hit a bad path to distant cultist C after the spell. Add `--stationary` to end the mage's later turns instead of requesting attacks. In 091519-096266, the host left combat in Starting with one pending event targeting mage,A,B. The fixture exhausted 60 steps. This is not proof of a permanent live hang.
- Seed 17 direct runs 091411-966892 and 091552-572564 each ended with A at −9 HP on host and 2 on client. Both shared area ID AE_-86432211_1. In the latter run the first aligned membership warning C233 already includes B locally after host exclusion. H261/263/265 and C226/228/230 show saves on occurrence 1. H358/360 show mage and A saves for occurrence 2 of combat 1892557430 with no corresponding client entries. Host.combat lines 11–12 report that exact pending occurrence and targets at the first combat exit in Starting. H370 and C305 log combat end. A second combat also ran. These are distinct observations. The undelivered event need not explain the earlier membership discrepancy or the entire HP difference.
- MultiplayerHost.OnAreaEffectTriggered records rounds between turns. TryStartTurn drains after all participants initialize. MultiplayerActorBase.CombatEnded clears Game.Combat without a terminal drain. MechanicalEvents.Accept requires a current matching unseeded turn in Initialization. The new SiroccoLastRound test uses the actual batch serializer and acceptor to preserve sequence 2 before teardown, reject duplicates and refuse another combat. This is a protocol test, without native terminal action replay. Simply sending the current start message after exit would race both the turn and combat guards.

## Exit delivery

Release 094454-515, same-PC TCP workers, seed 17, 70 ms per direction with 35 ms jitter, client interval multiplier 2. The direct fixture now keeps pumping the client across the first exit until the host script finishes. Both arms used that change. The marker is local fixture coordination only.

| Run | Exit occurrence 2 | Final HP for A (host / client) | Other checks |
|---|---|---|---|
| 094558-305688 control | Host only | −9 / 2 | A's final buff list differed |
| 094517-690551 with `--exit-rounds` | Both, one positive receipt after 226 ms | −9 / −9 | All four final HP and buff blueprint/rank lists matched |
| Earlier 094126-863272 / 094046-261958 | Same control / intervention pattern | −9 / 2 then −9 / −9 | Same earlier membership discrepancy |

In the enabled run the host recorded one pending round before cleanup. Both sides rolled saves and damage in mage,A order for AE_-86432211_1 in combat 1892557430, sequence 2. Results were 6, 15, 18 and 17. The receipt only confirms replay enumeration. `exit-rounds.json` separately compares ordered scoped roll identifiers and values. The strict comparison **still fails**. C233 shows B locally inside the area and retaining buffs after host exclusion. C403 shows 21 damage on both with different prone state for C. Investigate the native removal and state update order before broadening. Seed 3 stationary 093824-358873 exhausted the step limit even with a receipt.

The pilot uses native actions within the existing turn protocol. It does not require the tick worker. A client that has already torn down combat cannot safely apply late damage. Keep the pilot opt-in pending live exit timing, local duplicate action checks and missing target tests.

## Pre-combat timing

Wrath can enter combat with an existing effect. In effects-094638-293257 the five-second Arcane Weapon survived six snapshot applications out of combat through 4999 ms. The native collection removed it at 5000 ms. That case uses fresh snapshots on a single clock.

With `--prebuff --exit-rounds` both workers independently give C a 30-minute buff before combat. First run 094659-799056 falsified the assumption of a fixed local client deadline. In 094807-522990 and 094859-664911 the same instance, context, ID and caster survived two fights on each peer. Client UpdateExistingUnitBuff applied all seven requested remaining durations exactly. EndTime moved +5.472 s, then −6 and +6 s three times. Host EndTime stayed fixed. The first pair finished with 1753.555 s remaining on both sides. The repeat had 1753.555 vs 1753.456 s. Its client sampled 99 ms later in game time relative to the prior run. The final duration check remains red. These observations were after independent worker loops, without a shared stop tick. Measure at the same mechanical instant before attributing drift to gameplay. Test a buff near expiry during a six-second adjustment. No global change to buff clocks or combat entry.

Run 095019-651429 recorded the native CombatEnded prefix for both combat seeds. The buff had exactly 1781.934 s then 1753.852 s left on **both** peers. After the second exit the host advanced another 297 ms and the client advanced zero before final observation. This explains that run's final difference. Keep both measurements. An unequal endpoint alone cannot establish that an expiry diverged during combat.

## Recommendation and limits

1. Expand deadline scheduling for one observed recurring-effect domain under explicit negotiation. Scope a deadline by session, area generation, entity instance, source and occurrence. Retain fractional debt and service each overdue boundary separately in host order. Stop for an unresolved prior effect. Compare ordered mechanical target IDs before resolving and capture saves, damage and follow-up effects afterward. Do not run an independent live countdown in parallel.
2. Keep command completion separate from rendering. Capture initial hand order, target switches, asynchronous projectile impacts and terminal cause. Put the check before movement-limit and attack-mode writes. Compare against the owner's executed prefix and allow a deliberate, authenticated cancellation. Never infer nine hits from nine approved targets. Keep combat timeouts independent of Space.
3. Extend the local state comparison with persistent IDs, source and effective attributes, native position and path completion, initiative rider, action budget, ordered commands, outstanding impacts, summon parent, lifetime and disposal, mechanical RNG stream counters and ordered event history. These are proposed additions. The worker digest currently includes the scripted unit, damage counters, remaining test duration, area dispatch history, pacing and clock only. It does not hash the entire save or intercept presentation RNG.
4. Keep the first difference and compare at the next equivalent boundary. A transient visual offset can be logged separately from a missed mechanical event that has already changed a dice stream. On an unacknowledged grant stop issuing new work. Reuse a grant only if no actions ran. On partial application or persistent mechanical disagreement require a shared save reload. Automated rollback, reconnect, host migration and malicious input handling are outside this isolated protocol.

The unchanged historical harness still shows A,B,A losing the second A on archived builds and preserving all three events on the existing candidate. Spiked Pit still gives 2/12 with captured unscoped inputs and 8/8 with the existing scoped fix. Neither result is attributed to this prototype. There is no native pit fall, summon initiative, cutscene, NavMesh interpolation, general AI or full Unity lockstep coverage. The [Clemency pair](overnight-report.md) exercised creation and expiry separately from grants. No causal link to Regill was established.

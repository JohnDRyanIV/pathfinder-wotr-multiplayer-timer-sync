# Battlebliss engagement evidence

## Native controller failures

Same-PC disposable Unity run 202952 used matching four-DLL manifests, mod b56b2bac3791 and one mod load per role at line 165. The native player profiles retain GameLogFull.txt separately from the pair runner's unity.log. Both are needed here. Count stacks by the occurrence of UnitHelper.IsAttackOfOpportunityReach, once per exception. Line references use LF boundaries.

| Native GameLogFull.txt | Host | Client |
|---|---|---|
| Four SummonedSkeletonChampion death observations at game time 07:06:43 | 51639-51642 | 45513-45516 |
| First null reference and stack | 52485-52489 | 46519-46523 |
| Reach failures on existing engagement scan | 58,263 | 576 |
| First to last local log seconds | 165.1297 to 418.3735 | 161.5806 to 268.5122 |

Every such stack has UnitCombatEngagementController.TickUnit at 00F3 and UnitHelper.IsAttackOfOpportunityReach at 0011. In Assembly-CSharp 2CB7160B, TickUnit 0600AE25 scans potential new enemies at 0060-00B8, then existing outgoing edges at 00D6-0119. UnitEngagementExtension.IsEngage 0600AE32 calls reach before concealment. Reach 0600BEE7 reads the **enemy view's corpulence** at 0011. A missing view there interrupts the existing-edge scan, before processing pending disengagements at 013D or clearing the shared m_UnitsForDisengage list at 015D. The attempt can leave both stale edges and pending removals. The exception reaches GameMode.Tick. The stacks do not identify the individual target.

Neither profile recorded this reach error in runs 201951, 203808, 204729, 205600 or 210004. Different sessions, actors and timing make these negative observations insufficient to attribute a fix.

## From stale edges to extra attacks

These are **unity.log** references. The first closed comparison window already reported different damage and buffs at C1347. The opportunity problem is a later independent divergence. Session -1511365320, area seed -297710849, combat seed 1865743493.

1. H2665-66 recorded 2D2190 entering reach of UN_1559552492_1 and _2. H2700-03 and C2599-2602 reported all four kills of that group. C2564 already lacked the host's _1 edge. C2590-93 recorded lost reach after correction, then a native rejection because _1 was dead. From C2631 onward the client could no longer resolve _1 by ID during reconstruction. It logged 56 missing imports for each of _1 and _2 from 2D2190. The killed group is a strong candidate for the first null view. Confirm the specific reference before attributing it.
2. Turn seed 1294605403 spans H2871-2918 and C2715-2784. H2873 and C2717 recorded successful reach and no concealment against spider UN_-1797739360_2. C2718 recorded a moving loss at 2.259727 m, C2719-22 a command start, acceptance, action entry and hit roll. The client spent one of 14 opportunities. H2873 has no corresponding loss or attack. C2741 reported damage 0 host vs 42 local, two extra local buffs, and a host edge absent on client. C2755 still reported the edge and opportunity difference after end correction had removed the damage difference.
3. C2763 finished the start snapshot. C2767 lost the reimported edge at 6.944158 m. C2772-74 recorded another acceptance and action entry. Across the capture **34 distinct completed snapshot updates** were each followed within 0-11 ms by this pair losing reach at exactly that same distance. In every preceding start comparison the host had the edge and the client lacked it. Both movement flags and both position-suppression flags were false at all 34 losses. The moving loss plus these 34 stationary losses produced 35 client-only accepted disengagements, action entries and hit-roll identifiers for this pair. The other five extra opportunity actions require separate attribution.
4. The 35 spends group into 7, 10, 13 and 5 by consecutive attacker turns starting C2472, C3155, C3817 and C4786. Remaining counts fell from 14 to 7, 4, 1 and 9 respectively. The counter is observed in GetUnitCombatState. UpdateUnitCombatState does not restore that counter. Position suppression alone cannot cover the stationary corrections.

The distance logged by OpportunityTrace is 3D. Native reach uses both view radii plus threat range, a strict squared mechanical distance comparison and HasLOS 0600A0CF. Owlcat.Runtime.Core 76FCEF05 GeometryUtils.SqrMechanicsDistance 06000493 uses horizontal squared distance up to 1.5 m of height difference, then the greater of that distance and one quarter of squared vertical separation. The paired action journals at frames H663254 and C679490 agree on both positions. Their horizontal separation is about 6.72 m. No native radii or cached line-of-sight results were logged. The 0.6096 m threat component alone cannot diagnose the moving loss.

## Narrow tests and constraints

- Reproduce a disappearing summon with outgoing edges still held by a surviving attacker. Trace both object IDs, destroyed and in-game state, view presence and reciprocal link at TickUnit entry. In a controlled case put a legitimate moving enemy behind the stale entry. The control should reach the failure at 0011. The candidate must still process the moving enemy once.
- Remove only confirmed retired links before the scan, in both dictionaries, without spending an attack. UnitCombatState.Clear 0600AE8A removes reciprocal links at 0070-0112 during teardown. Do not call the whole Clear on a surviving unit. Preserve temporary unloaded live targets, normal sight checks, legitimate departures, forced opportunities and feat exceptions. Avoid a catch-and-continue after the shared pending list has already been populated.
- CombatInteractionService.UpdateEngagements resets the graph and calls Engage for imported edges. Preserve native attack history as an independent toggle. ShouldAttackOnDisengage 0600AE87 checks it on the ordinary path. Native TurnController.Prepare 06000F0A resets the history on the attacker's own turn. Preserving it alone cannot repair the first divergent loss or a stale edge reintroduced after each native reset. Test two snapshots inside one attacker turn, a real departure after the next Prepare and the DuelistNoRetreat bypass separately.
- A successful comparison must include native profile exceptions, pre-correction edges, first reach and loss, combat turn identity, remaining opportunities, command entries, hit rolls, damage and triggered effects. Equal action totals in a different session do not establish equivalence. No separate-PC or unmodified vanilla reproduction of this exception is established here.

## Offline native controls

223213-101755 exercises the actual UnitCombatEngagementController.TickUnit on a surviving attacker with a disposed viewless target and a second live target out of reach. The unprotected visit raises NullReferenceException inside IsAttackOfOpportunityReach and sends no disengagement. Running RemoveRetired before another fresh visit reaches Disengage once for the correct live target. The fixture intercepts that call before command submission.

223333-215228 also exercises native Engage, TickUnit and Disengage after two repetitions of the mod's graph reset. The fixture starts with an already recorded target. With history cleared on correction it reaches AttackOfOpportunity twice. With history preserved it reaches zero. After modeling the history clear at the next Prepare both issue one request. Interception stops at request, so this isolates admission from command execution, remaining budget and actual hit rolls. Native DuelistNoRetreat still bypasses history and removing the flag restores normal eligibility. These tests demonstrate a mechanism, not attribution of every extra attack in 202952.

## Controlled retirement replay

Same-PC headless 225726 and 230550 used f98a5ccf7136, save 653 and seed source 202952. The second run disabled only --retired-edges and stopped at its shorter 160 s limit. Shared prefix of 39 admitted host turn keys. All 39 accepted host inputs of the shorter run matched the longer prefix by command, round and actor after dropping local game ticks. Initial positions varied slightly. Both summoned three skeletons, whereas historical 202952 summoned four and shared just 22 turn keys with 225726.

| Observation | Cleanup enabled 225726 | Cleanup disabled 230550 |
|---|---|---|
| 2D2190 engaged UN_-564750323_1 | H2618/C2421 at 1.532079 m | H2616/C2416 at 1.536938 m |
| Retired edge removal | H2713/C2516 after kill notifications | None |
| Native IsAttackOfOpportunityReach stack counts across each run | 0 host, 0 client | 14,458 host, 664 client |
| Loss reports for 2D2190 targeting 2CC0E8 | One per peer, H3396/C3199 | 5,501 host and eight client |
| Native opportunity action on that departure | H3399/C3202, one each | C3264 only, followed by C3265 hit roll |
| Run outcome | Both Game Over after 122 paired turns | 46 paired turns at limit |

This supports cleanup of disposed or destroyed viewless targets before native scanning. The unprotected stack alone cannot identify its target. The same extra 35 attacks did not recur in either replay. The disabled run still preserved disengage history. Do not claim cleanup alone fixed the historical repeated attacks.

225726 matched 127 damage events including before and after state, 123 attack hit identifiers, six opportunity action entries, 98 Clemency checks and 11 spider contexts. Repeated 2CE969 against 2D2149 survived at H1753 and H2496. Two rejected opportunities changed order H3248/3253 vs C3046/3049. Nine client reconciliation reports concealed 23 differences including a 12-second opening buff discrepancy at C945. The shared loss and matching action sequence do not establish equivalent native play.

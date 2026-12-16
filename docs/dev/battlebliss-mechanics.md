# Battlebliss mechanical comparison

## Vavakia breath

210004, matched daf21f2eb89b. First aligned turn of 2D2149, seed 1062960478. AI decision H1325/C1220 targeted 55FD. Initial action snapshots matched the three relevant positions. H1327-1381 and C1222-1278 show the same 11 Reflex save targets and values, four subsequent Fortitude saves and four healing draws. The supernatural resistance checks do not establish that spell resistance applied. No evidence of a missing cone target or an intervening state correction during the breath. The serialized ability 55d4e184b76c111429c4a4493e60a97c uses two distinct area damage actions. The 20d6 branch first rolled 80 against 2D2190 on both. The 10d6 branch first rolled for different recipients.

| Recipient | Host | Client |
|---|---|---|
| 55FD | H1335-38 Reflex 20, first roll 40, damage 20, 2 temporary HP left | C1239-41 Reflex 20, damage 17, 5 temporary HP left |
| 388F1 | H1341-43 Reflex 2, damage 40, 160 HP left | C1230-33 Reflex 2, first roll 34, damage 34, 166 HP left |
| 2197F | H1349-51 damage 40 | C1244-46 damage 34 |

This is a swap in delivery order. The logs do not distinguish projectile frame batching from runtime unit order. Native caching makes that swap change the mod's first target key. ReversedRecipientsKeepTheSameAreaDamageStream reproduces the original 40 vs 34 by changing only that target under the exact archived seed. It checks successive casts and branch isolation. The optional WOTR_EXPERIMENT_SHARED_DAMAGE associates the specific damage rule with the serialized damage action. It retains native caching, caster, ability, dice and existing stream advancement. Explicit pre-roll, critical, empowered, maximized and multi-component paths are excluded. Missing or overlapping casts can still disturb a stream.

## Follow-up

212334, f1b0181f3e48, exercised both action keys in Unity. First targets A8A63 and 388F1 matched in this session. The next spell was a separate failure. The client force-finished an ability C1049 before Quickened Enervation arrived at C1050. It received a subsequent attack decision and ended locally C1052-53. Host ranged touch H1062 and energy drain H1068 were absent on client. Do not treat later corrected health as evidence of the missing action.

Regill 388F1 ended with hands busy on host for all 98 samples in round one and 99 in round two, false on client. No running command, projectile, AI command or movement. Command queue empty. Both waited about 20 seconds each time. WOTR_EXPERIMENT_END_HANDS tests only an already Ending non-AI turn with the same unmounted, directly controllable rider, empty queue and no other activity. It leaves remote death checks and lock counters in place. This is distinct from Regill's historical interrupted attacks.

See [engagement](battlebliss-engagement.md) and [area rotation](area-rotation.md). The retired-edge probe touches only destroyed or disposed targets with no view. Offline case 212913-342045 confirmed temporary view loss alone did not unlink an edge, disposal removed both directions, and a second live edge and attack history survived. Reconciliation diagnostics distinguish fields corrected to equality from residual differences. Timing, membership and effects still require direct comparison.

## Controlled breath replays

222558 (control) and 222830 (shared action seed) used f1e46984e712, the same save and starting seeds from 210004, identical submissions and 23 matching host turn keys through the 65-second observation limit. Both retained pet placement, opening health and Common replay. The control saw the same recipient order and 80/40 on both sides, so the original failure was unexercised there.

The candidate saw the original order swap. H1368 and C1244 used the 20d6 action with 2D2190 first, both 63. H1377 and C1254 used the 10d6 action with 55FD and 388F1 first respectively, both 33. The eight post-damage states matched by target including 55FD with six temporary HP left and 388F1 at 167 HP. All 15 save identifier and result pairs matched. Action keys intentionally change the realized number for a fixed historical seed. The per-target event sequence still differs. This demonstrates shared-roll consistency on the affected path, without establishing order independence of other triggers.

## First combat completed, 220458

Both disposable peers running b7e7fb981236 reported Combat ended (H8441 and C8323) in round 13. They immediately entered another combat (H8463 and C8365). The 540-second limit ended the second fight in progress. Count only through the first Combat ended marker on each side. A complete scenario pass still requires the follow-up fight and the strict comparison.

* Identical 127 turn actor and seed pairs. All 56 ability stages and 258 before/after damage stages matched in order including recipient HP, temporary HP, damage and life state. The 100 tracked Clemency recipient thresholds, ten opportunity actions and 110 attack hit identifiers matched. No late full attack rejections. Host made two failed scans on dead spiders, H3613 and H8136. Client did not. Both had 100 attack rule entries.
* Nine spider spawns with matching observed damage brackets and lifetime IDs, seven distinct deaths, nine removals and deactivations and eight disposals through the end marker. A ninth disposal occurred during teardown. H3560 and C3330 show different raw native directions for spider 4, equal selected directions, and equal spawn point (-2.6261, 0.9979, -14.4568). Multi-unit BrokenPhylacteryBodyRingFeature summon H2709-2716 and C2458-2465 still had two different native points. No conclusion about approvals in another fight.
* Strict comparison failed. Sixteen nonempty client reconciliation reports. C1454 includes a rounded buff deadline difference, C1829 a position and C5293 an extra area member. H6504-6509 and C6349-6355 both show native entry on spider 8 at 113 HP and departure from the hit at 77. Only C6352 logged a 36-point deterministic draw. A matching outcome cannot prove identical RNG consumption. Check explicit pre-roll, native shared damage caching and trace loss separately.

Opening used the four recorded seeds from 213206. The matching host turn prefix was 22. The final submitted actions differed. Replay has a finite turn list. Beyond the common actor and seed prefix compare peers within this run only. The recorded 213206 trial did not include combat two.

## Opening area and companion placement

214753 had the same four starting seeds as 213206 but only 22 matching seeded host turns. Submissions diverged. The 420-second cap stopped 214753 at 119 host turn starts. All ten spider IDs, lifetimes and observed spawn brackets agreed, yet opportunity actions were 11/13, attack hit identifiers 104/101, and damage callback counts 264/264 included 12 unmatched stages on each peer when keyed by turn and source. Neither is a complete encounter.

215630 and 215813 used the same frozen a39d93c29a20, 18-second observation windows, six matching seeded host turns and different final submissions. Compare only the opening before the first command. Both ran AddPet with the same owner, blueprint and origin. Control 215630 saw different Unity directions but both pets missed the opening area. With --pet-placement the two raw vectors differed again. Both chose (0.30572, 0.49928) instead. Same actual skeleton position (-0.1647, 3.5282, -9.4075) in the fourth damage callback, H881-884 and C880-883. Host 94 to 88. Client **88 to 82**. All three preceding targets lost only temporary HP, which UpdateUnitHealth does not write. Position agreement exposed damage order. It does not prove that every mismatch is placement.

The opt-in --opening-health experiment keeps full initialization of positions, engagements, turn data and area membership before the native Common batch. Only differing accumulated damage waits. Check the raw pre/post hit and the deferred comparison before claiming a benefit. Other conditions, delayed actions, unmatched inputs and mixed batches remain open.

With the gate enabled, 220122 (b7e7fb981236) H589 and C575 recorded the same native spawn point. C860 deferred the expected six damage at local zero. H882-885 and C882-885 show 94 to 88. C902 measured six before any corrective assignment. All eight before/after states in the opening agreed. Both 215813 and 220122 stopped at 18 seconds with six matching host turn seeds but different command submissions. Compare the pre-command opening only.

The stronger control 220311 used the exact same b7e7fb981236 build as 220122 and disabled only --opening-health. Same save, initial seeds, submissions, six seeded host turns, native spawn position and damage callback. H878-881 94 to 88, C882-885 88 to 82. Enabling deferral eliminated the extra six damage in this scoped comparison. Both windows were capped at 18 seconds. These are same-PC headless results, without evidence for arbitrary delayed rounds or full encounter equivalence.

Review narrowed the next candidate f1e46984e712 to increased damage for a member of a triggered Common area present in the host snapshot and resolvable with a local view. 221527 H881-884 and C860-902 reproduced 94 to 88 with this narrower guard. The 18-second observation did not exercise a full fight. Healing and unrelated units retain immediate reconciliation. The area can still be unrelated to the higher damage. No per-hit acknowledgement exists here.

## Group placement

224117 and 224712 used f98a5ccf7136, the same initial seeds and matching first 31 host turn keys up to the four-unit Broken Phylactery summon. Both peers in each run had identical native origin, ordered obstacle IDs, positions and radii. Across runs the positions of two enemies differed by less than 0.01 per coordinate. The comparison concerns placement at that event. The control was limited to 155 seconds and the candidate allowed to continue.

| Observation | Control H2709/C2461 | Group stream H2709/C2456 |
|---|---|---|
| Native obstacle count | 11 each | 11 each |
| Host/client raw directions | (-0.14614,-0.76285) and (0.04447,0.24070) | (0.41128,0.53659) and (-0.10358,-0.52624) |
| Direction used by relaxation | Raw | Both (-0.50077,0.49677) |
| Native positions in slot order | Slots 1 and 4 differed | All four matched |

The opt-in group stream keeps the native Unity draw, then selects a circle point keyed by caster, blueprint, action, count and seeded context only for coincident obstacles during PlaceSpawnPlaces. The native solver, navigation and spawn calls still run. It cannot resolve a difference in actual obstacles. No post-spawn teleport.

In 224712 H2733-34/C2478-79 and H2752-53/C2497-98 recorded paired zone activations outside combat membership. Both peers rolled 21 for skeleton 1 at 13 HP and 39 for spider 2 at 113 HP. The spider joined later at H2775/C2516. This exercises the pre-admission path for two distinct summons. No assumption that every missing buff is caused by placement.

## Zone activation before combat admission

The original area key only applied after MultiplayerRollProcessor.IsMeaningfulRoll accepted the damage. IsControlledCharacterTargeted requires an involved combat unit or a controlled character. A new autonomous summon can enter a zone before joining combat. With no accepted roll, RuleCalculateDamagePatches falls back to native dice.

In 214753 spider 4 took 32 vs 43 on lava entry H3066 and C2822 before admission H3098 and C2847. In 220458 spider 8 entered before joining on host H6504 vs H6539 and after joining on client C6349 vs C6336. Across these runs all nine post-join summoned entries had a deterministic draw and zero of four pre-join entries did. The observed 36 on both sides for spider 8 is weak evidence by itself.

The zone flag now includes the active self-buff's exact synchronous non-fake damage with the same initiator and target and no nested rule source. It leaves the helper, dialog, cutscene and tactical filters in place. Offline 222920-205300 observed a native LavaBuff on an unjoined enemy via a test-only injected zone activation scope. The actual RuleCalculateDamage qualified inside the activation and failed the same predicate after unwinding. The fixture does not emulate a lobby or assert network outcomes.

223103 exercised admission on the client C5737-5738 before joining C5759. The roll was deterministic, but only the client entered. H6155 and C5700 had the same cast origin for spider 7, no recorded separation draw and different native spawn points (-1.2750,1.6187,-13.9896) vs (3.1554,0.9664,-11.0368). Both lost 58 HP to the breath. Only the client recorded the incoming Clemency trigger there and an extra 30 damage from lava. C5791 records correction. The earlier four-unit Broken Phylactery summon H2709-2717 and C2460-2468 also placed the first two units differently. Do not attribute the later difference to that event without matching obstacles.

223103 finished combat one and reached Game Over in the second combat on both sides. Across both, 146 turn actor/seed pairs agreed. All 14 spider spawn contexts, 125 attack hit identifiers and 17 opportunity actions agreed. Damage was 143 vs 144 events. Game Over does not establish a clean encounter completion. The first timer warning 2e64086e is WildGazeImmunity with a 24-hour lifetime and no periodic action. The separate f08a7239 warning in Grimwood is Frightened.

## Script zone damage

In 213206 the opening ability rolls agreed. A separate failure followed. H3015-18 shows the spider taking 34 self damage at 113 HP just before its host turn-start snapshot. The client was missing LavaBuff at C2635, had 0 damage and a different position. At C2643 reconciliation already hid the 34 damage and position differences but retained the missing permanent buff. C2649-52 shows the spider finally starting at 79 HP and taking 31 more from itself. Host used turn seed -1625059865 and client used 598966645. No Common area callback was attached to that correction.

Lava (eee9b8a9f5d98884ca9d0d6dce86fc6b) is a ScriptZone. Its AttachBuff applies LavaBuff (8ac5154eccfcc74438d6603ee3867dbb) to the entering unit. Activated deals 9d6 fire with a condition. NewRound is a separate 9d6. In 214753 the optional entry scope recorded the same first two units at 289 and 87 HP and both peers rolled 26 and 31 respectively. Matching rolls alone do not exercise the deferred correction branch.

The same trial exposes earlier host-only area damage before turn one. H586 assigned UN_-495232017_1 to the generated skeleton. H873-878 shows 94 to 88 HP from area 9596b5c0. Client C860 replayed the area batch with hits on the first three targets but no corresponding skeleton damage. Both rolled its initiative. Check placement and native membership independently.

214753 H2796-2800 and C2528-2534 exercised the deferral. The client expected 39 while damage was still zero. Both native activations on spider 2 began at 113 and ended at 74 with one 39-point roll. This is positive evidence for this entry. A missed activation can still time out and fall back to snapshot first.

In this session both peers spawned spider 5 with the same lifetime ID and 18 seconds remaining, H3747 and C3630. After a fatal hit on the previous target, H3761 retargeted it. C3645 received that decision but C3646 selected spider 3 locally. The mod correctly refused substitution. C3648 ended the seven-attack command at index one and C3657-3667 rejected indices 2-6. The interruption followed a matching spawn in this case. Check native range and position before altering the approval policy. No conclusion about the historical Regill run.

An entry cannot be inferred from a missing buff alone. Preserve native eligibility and do not duplicate that action or advance unrelated zones.

## Group placement and combat restart

Same-PC headless 224117 and 224712 used f98a5ccf7136 with recorded 213206 seeds. The matched prefix covers 31 host turns. The control stopped at 155 s. Only the candidate enabled group placement and had the extended time allowance. Compare the first four-skeleton summon within the common prefix. In the control the origin and 11 ordered obstacles matched across peers, yet native separation draws and slots one and four differed. With the flag, both selected (-0.50077, 0.49677) and all four points matched. Two enemy positions varied by under 0.01 between sessions. This establishes a placement improvement on the observed inputs.

* At H2733-34/C2478-79 the first skeleton took 21 damage before admission at 13 HP. Spider 2 took 39 at 113 HP H2752-53/C2497-98 before joining H2775/C2516. Both peers also recorded pre-admission activations for spiders 8 and 9.
* H2863/C2608 show the same skeleton 3 path from (-2.674518, -12.12269) to (-3.634, -10.96). It took 40 lava damage at 13 HP. Entry X/Z differed at H2865/C2610, (-3.1204, -11.5824) vs (-3.1095, -11.5956). That skeleton was the only differing obstacle at H2872/C2617. Spider 3 landed at (-2.5764, -13.8885) vs (-2.5760, -13.8952) despite equal separation. Which frame introduced the difference is unknown.
* Through H7866/C7736 both completed the first combat with 111 admitted turns, 137 matching before/after damage pairs, 101 attack roll identifiers, ten spider spawn contexts and 11 opportunity action entries. All 15 opportunity decisions matched as a multiset. Three acceptances came in a different order at H2982-86/C2742-46. Eleven nonempty client reconciliation reports remain. Spider 8 took the same 36 at 113 HP on both peers H5687-91/C5344-51. Only the client observed a Clemency threshold callback there, crossing false. Both observed the later 73 and 45 hits. A matching damage trace conceals a recipient difference.
* After exit H7896-97 rejected 2D2149 attacking 3080312c with motion true at 4.673336 m. C7766-67 accepted with motion false at 4.506994 m. C7873 executed at 4.673336 m before the first admitted turn. C7875-80 used an area roll and triggered BrokenPhylacteryBodyRingFeature for 3 plus 2 skeletons. On host 2D2190 instead struck the same 15 HP target in its turn H8035-42 and the ring rolled 2 plus 2. The different count precedes placement. In 220458 H8471/C8351 and 223103 H7875/C7260 both rejected for motion. The request origin during the gap and cause of differing motion are unresolved. OpportunityTrace filters calls outside active combat. Do not suppress all re-entry reactions.
* Client entered Game Over alone C9835. H9583 is a received notification. The runner failed and restored both players. Neither combat establishes full mechanical equivalence. No reach exception stacks were present in either native game log.

## Opening buff duration

In 225726 H884-896 and C882-894 the nine Will rolls used the same results in the same target order. The four Vavakia_Buff_FrightfulPresence 5d6 results were 16/15/12/16 vs 14/18/14/14. Both peers used the Area lifetime. The full identifiers differed in CombatSeed alone. H892 preceded H907 sending initialization. C859 had already configured 1865743493 by C890. MultiplayerHost assigns the combat seed on leaving Resyncing. MultiplayerClient.OnNotifyCombatInitializationRequired sets it before UpdateCombatStateAsync. MultiplayerActorBase.GetSeededContext chooses lifetime from the turn seed but includes all seeds by default.

A8A63 rolled 7 on both sides. The third duration draw corresponds to its 25ec6cb6 buff. The initial timer files record 72 vs 84 seconds for FA_1246458979_1 in 202952, 225726 and 230550. C942-945 in 225726 shows the first correction hiding the discrepancy. Another seed family, 223103 and 224712, gave 126 vs 96 seconds. Millisecond load differences cannot account for these gaps.

The first implementation of --opening-effects tested excluding just the combat seed for ContextValueHelper rolls during multiplayer combat with Area lifetime and no source ability or item. The gate uses lifetime, not a named encounter, and could also affect off-turn rolls satisfying those conditions. It does not change the global seed, turn streams, area identity, dice formula or normal exploration. The new deterministic sequence can differ from both old sequences. Verify in other fights before promotion. Different target orders can still assign the same stream to different recipients.

Frozen def1ad70f569e3, seed source 202952. Same 14 turns and 13 accepted commands in each 48-second trial. Both stopped at the planned cap and restored. Enabled 231001 H/C883,888,890,892 selected 15/19/18/18. Both initial A8A63 timers were 108 seconds before correction. These were the only four observed excluded combat seed context draws per peer. Disabled 231218 reproduced the old results and 72/84 split at C942. EffectRollTests replays all three captured sequences.

The enabled window still had a different breath delivery order H990/C972. All 28 damage events matched as a multiset. The spider at H1736/C1587 entered lava at 41 HP and took 29 on both peers. Only the host registered a non-crossing Clemency threshold on that hit. Control threshold counts were 23/23. The opposite peer missed a similar check in 224712 before this change. Test native aura service order relative to the first zone hit before attributing the callback difference to this flag.

## Movement inside an area

CombatInteractionService.UpdateAreaEffect rebuilt UnitInfo on every correction, losing partial MoveDistance for unchanged members. The opt-in --area-movement path retains only this accumulator on the same effect for the same live proxy and entity object. It keeps host membership order. New members start at zero. UnitReference.Value can resolve by ID again on disposal, so use the existing proxy directly. The wire does not contain a host accumulator and separate movement histories can still differ.

Acture 231920-557137 used the shipped UpdateUnit, a forced positive containment test and controlled PreviousPosition on a real offline actor. After one metre followed by 0.6 metres, the native control and preservation each dispatched HandleUnitMove once. Rebuilding in reversed host order without preservation missed the call. Removal and re-entry correctly reset progress. A further 0.1 metres caused no duplicate. The test intercepts dispatch before the detached blueprint runs. No Battlebliss attribution or live damage result.

## Same spawn ID from different victims

231518 used the initial --opening-effects implementation with seed source 213206. The four draws matched 15/21/14/21 and the initial timer matched at 84 seconds. The 165-second window nevertheless produced three vs four spiders. H2712-18/C2474-80 match all four skeleton positions. Both recorded 21 damage to skeleton 1 at 13 HP H2726-30/C2488-94. Only the client registered Clemency threshold crossing C2494. At the same 14.727 s relative game time, lifecycle.txt places lava FA_902880071_1 at H274 before Clemency FA_-56343428_1 H286. Client C288 attached Clemency before lava C295. Host lacks the threshold on this hit. At H2844/C2629 skeleton 3 crossed on both.

The second spider UN_-705636703_2 and lifetime FA_2044976889_1 therefore match while their triggers differ. Host H2852 followed skeleton 3. Client C2501 followed skeleton 1. Client took an additional 39-point spider lava hit. The next common trigger 55FD on attack 4 produced spider 3 on host and 4 on client. Compare spawn_context in addition to IDs. These are separate from the historical Regill investigation.

231001 also shows reversed attachment at equal relative game time. Host lifecycle.txt 130-131 places Clemency before lava and client 130/133 places it after. In 231218 both recorded Clemency first and in 225726 both recorded lava first. Relative order varies across sessions even with the same initial seeds.

## Scoped duration replay

The earlier exclusion affected unrelated rolls during combat without a turn. The current --opening-effects experiment instead uses OpeningAreaEffect.Current for the helper inside the authorized HandleRound callback, keeping the no-source-ability and no-item restrictions. The server and client already use that exact context for Will saves. Nested callbacks without an opening seed and calls after disposal fall back to normal local seeds. Independent effect IDs retain independent streams.

Trial 231937 with 10f45f35f64d shared all 14 host turn keys and accepted submissions with disabled 231218. The helper now identified OpeningAreaEffect:AE_-719214860_1 on both sides. All four results matched 14/17/17/7 and the initial timer was 102 seconds on both. The 48 s trial stopped at its limit. All 28 damage events agreed in sequence. One non-crossing threshold callback differed in the opposite direction to 231001.

The new passive attachments.txt identifies spider 1 by owner. Lifetime at H frame 656887, lava then Clemency at 656889. Client lifetime at 640115, Clemency at 640117 then lava at 640118. All six observations had identical relative game time of six seconds. The 29-point hit took 41 HP to 12 and only client observed the non-crossing predicate. No SourceAreaEffectId was recorded on those attachments. Do not assume their source controller solely from the buff name. Verify dispatch stacks and pool phase before attempting any change to native service order.

## Second seed with scoped duration

232149 combined the opening scope and --area-movement on d2f4bb982a90 using 213206. All four opening rolls 17/16/20/15 and the initial A8A63 timer of 120 seconds matched. Movement dispatch in this encounter remains unverified. The 165-second capture recorded 45 damage events per side and nine opportunity actions each, but different damage contexts. The peers spawned three and two spiders.

For skeleton 1 the host lifetime attached at frame 685107, Clemency at 685109, lava at 685110. Client lifetime attached at 670423, lava at 670424, and the subsequent Clemency batch at 670425 reached only skeletons 3, 4 and 2. All those events were at elapsed 14.727 seconds on both players. Spider 2 and lifetime FA_2044976889_1 followed skeleton 1 on host and skeleton 3 on client. This reverses the assignment in 231518. Missing attacks are unnecessary to explain these two witnesses. An intervention must preserve native entry eligibility, the full set of reactions and the behavior of pre-existing units.

## Three-event ordering

Same-PC 232604, d2f4bb982a90, 202952 seed source. The disposable bridge captured a stack once per relevant buff on a generated unit. Both roles show ScriptZoneController.Tick through ScriptZone.OnUnitEnter and AttachBuff.RunAction for lava. Both show AreaEffectsController.Tick through AreaEffectEntityData.UpdateUnit and AbilityAreaEffectBuff.OnUnitEnter / TryApplyBuff for Clemency. Neither attachment came from a snapshot. SourceAreaEffectId was empty on both. These paths establish separate native service schedules. Stack collection may itself affect timing. 231937 had reversed attachment order without stack capture.

| Relative frames from spider lifetime | Host 670189 | Client 666384 |
|---|---|---|
| +1 | Lava H1731-34, 113 to 84. Breath H1737-38, 84 to 12. | Breath C1581-82, 113 to 41. |
| +2 | | Clemency attachment |
| +3 | Clemency attachment | |
| +4 | | Lava C1586-90, 41 to 12. Non-crossing threshold observed. |

All attachments occurred at relative game time 6 s. Nine hit identifiers and two opportunity actions agreed. Both recorded 28 damage events. The damage inputs and ordering differed before any final-state comparison. Both reached the 60-second cap. No full encounter pass.

A candidate scheduling test must account for delivery already in progress as well as both controllers. Always advancing the aura first, waiting a fixed number of frames or injecting an extra enter could alter the native outcome. Compare relative service phase at creation with vanilla, including summons created outside an action and inside an active delivery. Keep native target, resistance and re-entry tests intact.

## Single-frame scan experiment

The disposable --summon-scan flag tests a scheduling hypothesis. After RuleSummonUnit.OnTrigger returns a new combat summon, the next frame runs each native controller once with MaxFramesForTick set to 1 for that call. The Harmony finalizer restores its prior budget. A group shares one request frame. There are no synthetic ticks, buff writes or movement changes. The experiment can advance unrelated effects and is unsuitable for normal play.

* 232604 vs 233117, 60 seconds. Frozen d2f4bb982a90 and 202952 inputs, same 19 turn keys and submissions. Both players ran the zone controller then the area controller with a 3 to 1 to 3 budget transition. Lifetime +1 applied lava and breath in that order on both peers. Each spider went from 113 to 84 to 12 HP. Clemency attached at +2. The 28 damage events, 22 thresholds, nine hit identifiers and two opportunity actions agreed. Per-role attachment multisets were unchanged across runs. Client watch captured two more WildGazeImmunity attachments than host, but the same facts were already present in both initial timer files. Capture boundaries matter.
* 232149 vs 233346, 165 seconds. Same build and 213206 inputs, 39 shared turn keys, first 17 accepted submissions matched by command and actor. Then commands differed. Each candidate peer recorded six summons and three scan frames with all six budgets restored. The first skeleton took lava at +1 on both peers. Clemency reached the other three at +2. Both peers therefore missed the first skeleton's threshold and both spawned spider 2 from skeleton 3. The control host had a legitimate earlier Clemency attachment and the extra spider. Two matching spawn contexts in the candidate do not prove preservation. The 52 damage events and 39 thresholds matched as multisets, with an earlier breath delivery permutation H1275/C1189 and different ordering. There were nine matching opportunity actions.
* Both trials ended at their planned limits. Keep this as a negative control for premature service. Do not deploy. A fixed first visit biases the order. The missing information is where the host was in the native zone rotation at the mechanical event.

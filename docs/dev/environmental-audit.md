# Environmental multiplayer audit

Audited against fork commit `c28bce70`, game 2.7.0x. This is a static review of the installed archive and selected shipped methods. No changes to game behavior. The [Enigma run](environmental-delays.md#enigma-test-results) remains the live control for comparison. No additional desync was reproduced in this audit.

## Reproduce the inventory

From the repository root with Python 3.10 or newer, run

```powershell
python tools/audit_environment.py bin/live/Host/blueprints.zip
```

Supply another installation's archive as the first argument if needed. Local reports default to `bin/environmental-audit`. Use `--output` to choose a different directory. The scanner reads the allowlist from the checkout. Game files and generated inventories stay local.

| Report | What to check |
| --- | --- |
| review.csv | 64 unlisted scenes with trap casts, random delays plus summons, or random branches containing casts, summons, attacks or buff attachment |
| scenes.csv | All scene IDs, distinct delay commands, repeat flags, observed command and nested types, unresolved links |
| steps.csv | Ordered commands by scene, gate, zero-based track and step. A gate ID equal to the scene ID identifies the entry tracks. Units and spells are resolved for explicit Summon and TrapCastSpell actions. |
| gates.csv | RandomTrack choices in authored order. Empty entries can represent empty tracks. Runtime eligibility can reduce the available choices. |
| effects.csv | Trap casts across all assets, trap definitions and settings, pit components |
| calls.csv | Explicit PlayCutscene callers. Does not cover every possible trigger. |
| unlinked.csv | Delay and random gate assets without a link from the scanned tracks |
| rain-search.csv | Iz text hits and possible RainOfBlood references. Names alone do not establish a connection. |

The scan follows serialized track command references, end gates and explicit command gate references. Each gate is visited once per scene to handle cycles. A repeat flag is a property of one track. Neither the flag nor a scene-level combination of actions proves execution order. Check steps and callers before selecting a test. The scan does not evaluate conditions, expand inherited defaults, follow every indirect script or inspect scene placement in Unity bundles. QA assets and unreachable branches can appear.

## Findings by mechanism

Of 236,661 blueprints, 5,048 are cutscenes. 3,639 have linked delays, 790 have randomized delays and 410 have repeating tracks. 189 scenes have 251 linked random gates, 244 of which declare multiple tracks. The current 16 scenes account for 80 delay commands and five random gates. There are 11 scenes with null or unresolved references. Of 16,800 delay assets, 1,241 were unlinked. Three additional random gates were unlinked. These are excluded from linked counts.

47 scenes reference TrapCastSpell. Eleven are on the list. Of the 36 others, 33 have a delay. Only two unlisted scenes contain a random gate with a direct TrapCastSpell branch. A gate selecting an animation, an empty track, or one eligible track does not by itself justify a patch.

### Highest priority live tests

1. **Blackwater boss, documented spawn differences.** LastBossFight and ForceFieldUp reference LastBossAddsSpawn1 through 4 in KohhDungeon. Each entry track draws a 2–10 second delay, switches a door and hides a map object, waits one second, then summons a fixed unit. The sequence of fixed types by scene number is incubus, Kalavakus, succubus, Kalavakus. None uses RandomTrack. A separate 30-second asset in the first folder is outside that linked path. Compare scene start counts and the first delay value per scene before comparing summon pool, unit, round and order. A different set of starts would need investigation at the caller. Test from before the boss fight with a force-field transition.
2. **DLC1, magic_scroll_activate.** The Chaleb dialogue in StorytellersTower references this scene. Six authored branches cast Scorching Ray, Magic Missile, Disintegrate, Wracking Ray, Hellfire Ray and Disintegrate. They also use RandomPartyUnit. Check branch index and target separately, since two branches share a spell. This most closely resembles the Enigma failure.
3. **Seelah wedding, LabyrinthTrapsController.** Six repeating tracks each wait 3–7 seconds before a Color Spray trap. Compare each track's first three cycles, then leave and return. This is separate from the reported camp poison DC issue.
4. **DrezenCitadel_Level2, ActivateCycleTrap1 and 2.** Each contains three random delays (0.5–1, 1–2 and 2–3 seconds) and Waves of Exhaustion. Compare cast times and targets. These are separate from the Level 1 giants. MinotaurAltarTrap and Gray Garrison's SuperTrapActivated also combine repeating tracks and fixed delays.
5. **DLC5, Sithhud.** SithhudSwordHand has seven authored random branches, three with explicit sword telegraphs. Check visible warnings against actual impacts. FreezingHellRain, FreezingRainControl and MiniFreezingRainControl contain 16, four and four random delays respectively. Compare the warning, cast and affected units independently.

Other random branches with direct summons include DLC2_Enemies_summon, DLC3_Omox_infinite_spawn, the two DLC5_BattleVs10Sithhud_M1 variants and DLC5_SithhudIchorLeakedWaves. Verify actual combat use before adding any scenes.

### Assembly checks and separate systems

Inspected Assembly-CSharp.dll via ILDasm. CommandDelay.OnRun calls UnityEngine.Random.Range for randomized durations. CutscenePlayerGateData.SelectTrackToStart calls the integer Range at IL_00a4. CutscenePatches limits our delay and gate behavior to the listed scenes. RandomActionPatches addresses a different method. For unlisted scenes use a debugger or add temporary tracing before testing. Existing environmental trace logs alone will miss those choices.

- **Pit effects.** Nine assets use AreaEffectPit, including Create Pit, Spiked Pit, Acid Pit, Hungry Pit, Rift of Ruin, three mythic effects and a DLC3 custom pit. The original multiplayer patch covered only the center fallback at IL_01ad. The patch also covers the edge line-of-sight retry at IL_01f1 and climb-out target at IL_053e. Each site has a separate stream keyed by session, loaded save, area, pit ID and unit ID. A local generator consumes retries within one invocation, so extra attempts cannot shift the next climb. Skipping a site entirely can still shift later visits to that same site. Matching draws cannot guarantee matching line of sight or positions.
  - UnitInPitController.TickOnUnit uses TurnBasedZeroGameDeltaTime, which suppresses elapsed game time during non-passing portions of turn-based combat. The 3.5-second multiplayer threshold remains local. The controller uses that timer for both every-round actions and climb checks. The cutscene delay and opening area-effect patches do not control this timer.
  - Before floor timer synchronization, the December 15 Blackwater test showed two client floor ticks on the same spider during the transition into round 7. The host logged one. Both first rolled 16 for damage. The client rolled another 19 and then reported the spider missing 0.46 seconds later. The damage rolls alone cannot establish death or summon expiry. Earlier fall damage already differed.
  - Combat snapshots include optional unit fields 10 through 12 for pit ID, floor tick count and elapsed seconds. The game thread publishes the floor timer per unit. A new pit part, changed pit ID or observed exit from the floor resets tracking. The counter is local to that floor stay and is not saved. A repeated stay in the same pit has no separate shared identity.
  - On receipt the client must still be on the floor with the same part locally, the same pit ID, equal observed tick counts and elapsed host time in [0, 3.5). Only elapsed time changes. Missing and incompatible snapshots leave native progression alone. Different rates can still produce extra ticks between snapshots. No damage, saves or climbs are replayed. Edge checks and fall actions are separate.
  - Pending live check with matching builds and WOTR_TRACE_DELAYS=1. Load Blackwater, 17 Sarenith 4716, 01:19:45. Summon spiders and use Hungry Pit and Spiked Pit, including overlapping effects. Advance through rounds 7 to 10 and expiration. Compare Pit floor sync, Pit timer, Pit direction and Pit unit disposal by pit and unit, then compare HP, saves, climbs and return to combat. Verify a missing unit no longer aborts engagement or area-effect updates. Repeat on separate PCs.
  - **Clemency of Shadows**. With the test launcher or `WOTR_TRACE_DELAYS=1` on both peers, search for `Clemency spider` and compare each spider by unit ID. In the December 15 Blackwater run the skeletal archer, Lann and Ember triggered matching spawns in rounds 2, 4 and 8. The first spider went missing on the client after climbing out in round 6. The previous disposal trace only covered units still on a pit floor.
  - Compare `spawn` (rule initiator, game time and lifetime deadline), the host's `snapshot` (mapped lifetime), then client `sync-before` and `sync-after` (local deadline, time remaining and host value). The rule initiator may differ from the ally who fell. Check the preceding `PortalStoneSpiderRingEffectBuff` rolls for that ally. Use game time and turn boundaries when comparing peers.
  - Check `remove-request`, `deactivate` and `remove` for both lifetime and exclusion buffs. Explicit removal can replace the original deadline. Compare the method path with `death` and `dispose`, including after climbing out. A cleanup callback alone does not establish the cause of death. Repeat with a spider outside all pits and one caught in a pit. The new trace still needs live verification.
- **Ordinary traps.** SimpleTrapCastSpell.SelectTargets can use a point, triggering unit or party and pets with line-of-sight checks. TrapObjectDataPatches covers caster modifiers and checks. It does not transmit this selected list. A matching point can still produce different downstream area hits. Compare activation, point or selected IDs, positions, line of sight, final hit list, DC and roll in that order. No pressure-plate-specific failure established.
- **Iz Blood Rain.** None of the 54 Iz cutscenes has a linked TrapCastSpell. Their three random gates select animations in CommonDialog1 and SoldiersHurrahParam(Unit), or camera shake in Earthquake_light. No clear link from the RainOfBlood search to that encounter emerged. Capture caster, ability ID, area effect and active scene during a live occurrence before deciding whether the cutscene synchronization applies.

## Verification

Checked that all 16 listed IDs resolve, all 251 linked random gate IDs are distinct, and unique linked plus unlinked delay assets reconcile to 16,800. Verified all four boss entry sequences from steps.csv. These checks establish the serialized structure only. For each live comparison use matched builds and saves, log host and client separately, then compare by area instance and activation. Record the first disagreement before comparing damage or HP.

SHA-256 fingerprints for this run

- blueprints.zip `BE61C9B723EF06558DA8D7CFC7F0C7EA869F60BA9952EBBBBD116CF681863EA5`
- Assembly-CSharp.dll `2CB7160B7154D4FFACC77B9C51B1EB26199E1294300F04FDFC073367B2EF8953`

## Turn transitions and effect rolls

The Blackwater spider first rolled a Spiked Pit save on the host during Lann's outgoing turn and on the client after receiving the next turn seed during the AI start delay. The first rolls were 2 and 12. The client later made a second check for 17. The host recorded the spider on the floor while the client subsequently rolled Domain of the Hungry Flesh damage. The traces do not establish a summon expiration bug.

EffectRollScope covers synchronous saves, spell resistance and ability damage with a matching mechanics context. It uses the session, loaded save and area seeds, the shared effect ID, callback phase and existing per-roll identifier. Covered callbacks include area entry, movement, exit, rounds, the earlier resistance check, pit processing and area-linked buff ticks. The native pit Reflex check separates edge and entry. Only the matching unit's skill rolls during TryClimbOut use the climb stream. Environmental casts and opening rounds retain precedence. Other rolls retain the original selection.

Streams advance separately for repeated checks and survive turn resets. An extra check within one stream can still shift later draws. Different area IDs, target sets, modifiers or callback counts can still produce different results. Standalone buffs without a shared area ID and unrelated weapon or direct spell rolls retain their existing behavior. See the [offline comparison](../../tools/regression/README.md).

## Turn speed

Use matching builds. Both peers can request speed through the native DoSpeedUp command. The host accepts a synchronized player's request only for its playing unit, turn seed and current speed window. StopSpeedup closes that window. Approval received during the client's AI start delay takes effect when the turn plays. Native time-scale getters consult the current turn without changing persistent player settings. End-turn input stays local. A missing or late request leaves normal speed in effect. The native speed setting affects simulation timing, and different network delay or visibility can still change the time spent accelerated.

Pending paired test in Blackwater, 17 Sarenith 4716, 01:19:45. Compare an unaccelerated control against host, client and simultaneous Space presses during long attacks and enemy movement. Check the speed request and approval logs, command completion and normal speed on the next turn. Check Space on an idle controlled character. Repeat with multiple pits, Sirocco and Clemency spiders, including a turn transition during a new summon. Compare paired effect logs, pit occupancy and HP.

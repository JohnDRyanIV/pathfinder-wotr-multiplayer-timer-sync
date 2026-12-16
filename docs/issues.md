## Most impactful desync issues (as of now)
- **Opportunity attacks** - sometimes they don't trigger for everyone in the lobby.
- **The Last Sarkorians (Ulbrig DLC)** - undead swamp encounter can enter infinite combat.
- **Blackwater turn stall** - In a paired run on December 15, both games selected a summoned spider. The host then rolled initiative again for the Augmented Incubus and corrected the client to that unit. The client reported the Incubus outside combat, missed the stealth roll and stalled until a manual combat reset. The reason the unit first left combat is still unknown.
  - Each confirmed reinforcement now gets one scheduled join per combat. Later native joins remain authorized. When the host corrects the client to a confirmed reinforcement, the client checks membership and attempts a normal join before starting the turn. A refused join is logged and can still stall.
  - In the follow-up run, the first 105 turn starts matched by unit and seed. The Incubus rolled initiative once on each peer and both rolled 11 for stealth. Four turn corrections completed. The membership repair itself did not fire.
- **Missing summoned units** - A summoned spider disappeared on the client during round 7 while the host still reported it on a pit floor. Seven combat snapshots failed during engagement updates. Both update paths now skip missing units safely and area effects omit unavailable references. The cause of the disappearance is unresolved. This change does not recreate a missing summon.
- **Blackwater boss** - reinforcement spawns have differed between peers. The four reinforcement scenes now use host-controlled delays. In one two-instance test, four reinforcements matched by blueprint, unit ID, spawn order and number of turns started. Replacement waves and separate PCs still need verification.
- **Environmental effects** - the host now signals when selected cutscene delays finish. All players need the same build. Before the area handshake changes, two local clients running 2.7.0x matched timer events across all five Enigma trap scenes and the left giant in Drezen. Matching timers alone does not guarantee identical targets or damage.
  - Act 2, Siege of Drezen — both giant attack timers are included. Bombardment damage remains disabled because target selection and hits can still differ.
  - Blackwater — covers the four Tesla traps and chemical lab fire. In a two-client test, both entrance traps matched through cooldown and a second firing cycle. To reproduce, load a save from before the first arena door closes, enter the room and advance combat turns. Walking back to the turrets after clearing the fight does not replay the entrance sequence. The boss reinforcement test is separate from this entrance test.
  - Act 5, Iz — Blood Rain remains unresolved.
  - Act 5, The Enigma — covers five trap scenes and the infinite mummy summoning sequences.
  - Every player must update together. The area loading pause waits for acknowledgments of the host's current load. An older build cannot acknowledge it.
  - The Enigma serpent trap selected different spells in the upstream build. Environmental random gates now use identical per-gate streams derived from the host area state. Two local instances matched all 46 gate selections and 81 saving throws in the [Enigma test](dev/environmental-delays.md#enigma-test-results).
  - If a signal is missing, a locally finished delay can proceed five seconds of game time past its configured maximum. A late signal cannot release another run. Missing or differently ordered starts can still cause recurring timeouts or mismatched effects.
  - To trace timers, set `WOTR_TRACE_DELAYS=1` before launching each game. Match each host `Delay sent` with a client `Delay received` and `Delay released` by area seed, delay ID and sequence. Check for `Delay timeout` after a reload or a repeated cycle. See [timer synchronization and live checks](dev/environmental-delays.md).
- **Additional environmental scenes** - [ten scenes under test](dev/environmental-delays.md#additional-environmental-scenes-under-test) cover the wedding maze, Citadel Drezen, Gray Garrison, the DLC1 scroll and DLC5 Sithhud hazards. Live validation is pending.
- **Triggered traps** - AoE spells may affect different characters.
- **Working in Tandem (and similar effects)** - the attack roll bonus depends on who attacks first (mount or rider), but since this is frame-dependent, the attack order may vary.
- **Spell DC inconsistencies** (e.g., dispel checks or saving throws) - DC occasionally differs for unclear reasons (maybe difficulty DC bonus is not applied sometimes).
  - **Act 4 - Chivarro buffs** (final encounter)
  - **Act 2 – Seelah camp** - quasit poison
- **Pit spells** - The Blackwater run recorded 97 host and 109 client pit saves by early round 10. Combat snapshots now carry the host floor timer. The client only adjusts elapsed time for the same pit and floor tick count. Different tick counts, edge saves, fall damage and final positions remain open. Use matching builds and repeat the [pit checks](dev/environmental-audit.md#assembly-checks-and-separate-systems).

Most of the issues above are mitigated by syncing HP / state / auto-killing units in combat, but some would require a few save game loads

## Opportunity attacks and Hide in Plain Sight

In the paired Blackwater logs the host rolled an opportunity attack against the Cyborg Incubus Assassin on turn seed -1933053229. The client completed that turn without a corresponding roll. Both peers processed two stealth rolls (1 and 14) around the host attack. A later opportunity attack on turn seed -1386574353 matched. The trace does not establish why the earlier attack was missing.

During multiplayer combat, Hide in Plain Sight now relies on the native action running on both peers. The action sets the stealth flags and ticks the stealth controller itself. Broadcasting another forced stealth request also ticked the controller on receipt. The existing out-of-combat message and manual stealth buttons are unchanged. This change assumes both peers execute the ability. Check that assumption during live testing, including for a client-controlled character.

### Tracing a paired test

1. After finishing any live session, install the same updated build in both isolated test copies. From the repo root run `& ".\Launch WOTR Tests.bat" --aoo` in PowerShell with both test games closed. The flag only affects newly launched processes. Alternatively set `WOTR_TRACE_AOO=1` before starting each test process. Ordinary launches leave the extra hooks off.
2. Load the Blackwater Hundred-Face save from 17 Sarenith at 01:19:45. Compare Hide in Plain Sight casts, forced stealth messages and RuleEnterStealth rolls for each Incubus. Check for one native execution per peer per activation. Try moving out of reach on host and client turns, provoking multiple enemies, then let an enemy move away from the party. Include a mounted case and a failed defensive cast if available.
3. Match logs by combat and turn seeds, attacker, target and sequence. Frame numbers are local. Compare engagement transitions, movement, position correction suppression, remaining opportunities, rejection branches, command start, command action and RuleAttackRoll. Distance is center-to-center. ThreatRange is the engine input on engagement checks. A missing range or concealment observation does not imply zero range or no concealment.
4. The trace ignores simulated attack attempts. Rejection labels describe branches, some of which combine conditions. A changed method layout can disable detailed labels with an AoO trace warning. An accepted command can still fail to produce a roll. Tracing does not authorize or replay attacks.

Live validation remains pending. The offline tests check the combat message gate, native stealth tick, rejection sites and optional Harmony installation.

## Random encounters and opening area effects

- [Different enemies, #68](https://github.com/fl01/pathfinder-wotr-multiplayer/issues/68). The October trace shows identical encounter seeds and different enemy rosters. It predates upstream commit 44807553, which sends the host zone. The trace does not establish a zone mismatch. Verify seed, zone, selected army, unit choices and generated IDs before changing generation.
- [Nabasu Death-Stealing Gaze, #71](https://github.com/fl01/pathfinder-wotr-multiplayer/issues/71). The November trace shows identical armies and unit IDs. Both peers made nine random choices. The host used combat seed 0 and the client used 43607484. Four versus six choices selected Fortitude, with three versus six actual save rolls. Selection alone does not guarantee a roll.
- During combat startup the host now includes the original seed identifier in each recorded area-effect trigger. The matching client consumes it once. While HandleRound runs synchronously, random actions use the effect ID and current mechanics target, and dice use the effect context unless a more specific environmental cast applies. The live actor seed stays unchanged. Later turns retain normal behavior. Update all peers together. Older versions ignore or omit the optional field.
- Offline checks reproduce all 18 historical choices and a shared target's two rolls, then compare choices and saves with reversed target iteration. Live verification is pending. Enter a Nabasu encounter with the same build on each PC. Compare the OpeningAreaEffect identifiers, target IDs, choices, actual saves, and energy drain separately. Check that subsequent ordinary turns have no opening prefix. The change does not force matching unit positions or membership, cover deferred actions after HandleRound, or change encounter generation.

## How to deal with desync
**Option #1** - There is a hotkey to reset combat state. Basically it restarts combat with a fresh state, sometimes this comes handy

**Option #2** - kill all enemies via Toybox

**Option #3** - quick save / quick load - everyone in the lobby will load the same save

**Option #4** - complete broken segment in single player and rehost game

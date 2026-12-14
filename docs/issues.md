## Most impactful desync issues (as of now)
- **Opportunity attacks** - sometimes they don't trigger for everyone in the lobby.
- **The Last Sarkorians (Ulbrig DLC)** - undead swamp encounter can enter infinite combat.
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
- **Triggered traps** - AoE spells may affect different characters.
- **Working in Tandem (and similar effects)** - the attack roll bonus depends on who attacks first (mount or rider), but since this is frame-dependent, the attack order may vary.
- **Spell DC inconsistencies** (e.g., dispel checks or saving throws) - DC occasionally differs for unclear reasons (maybe difficulty DC bonus is not applied sometimes).
  - **Act 4 - Chivarro buffs** (final encounter)
  - **Act 2 – Seelah camp** - quasit poison
- **Pit spells** - uses a separate unsynced trigger timer

Most of the issues above are mitigated by syncing HP / state / auto-killing units in combat, but some would require a few save game loads

## How to deal with desync
**Option #1** - There is a hotkey to reset combat state. Basically it restarts combat with a fresh state, sometimes this comes handy

**Option #2** - kill all enemies via Toybox

**Option #3** - quick save / quick load - everyone in the lobby will load the same save

**Option #4** - complete broken segment in single player and rehost game

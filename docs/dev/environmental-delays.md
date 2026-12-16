# Environmental delay synchronization

All peers need the same build. The host decides when selected environmental delays finish. The allowlist in `CutscenePatches` still limits this to selected tracks in the base campaign and DLC. Target selection, hits, summons and damage require separate verification.

## Area loading

`MultiplayerSubscriber.OnAreaLoadingComplete` installs a fresh area and loading pause. The `Game.LoadArea` patch schedules `OnAreaLoaded` through the game's loading process. Meanwhile `MessageConsumer` invokes handlers on a worker task. The old host added itself to the ready set before assigning the seed. A remote ready handler could lift the pause during that interval. A delayed continuation also used to check only whether a pause existed.

The actor now uses `ActionLock` to serialize seed publication, readiness, timer access and pause replacement. The host announces `NotifyAreaLoadingCompleted` while still paused. The high 32 bits of `AreaInstance` carry the session seed and the low 32 bits count host area loads. A joining client learns the current instance in the connection response. The client can buffer an announcement until its own load completes. It checks session, save seed, instance progression and area blueprint, installs the timer state once and echoes the instance in `ClientAreaLoaded`. Only area acknowledgments count toward the loading barrier. The lifter checks the original pause by reference. The client checks the instance again on unpause and on timer releases, including reloads that reuse an area seed.

The five-second fallback applies only to running delay commands. An incompatible peer or a lost area handshake can still leave the loading barrier waiting. Check the peer versions and area logs first.

## Command lifecycle and identity

The local Host and Client copies of `Wrath_Data/Managed/Assembly-CSharp.dll` matched (SHA-256 `2CB7160B7154D4FFACC77B9C51B1EB26199E1294300F04FDFC073367B2EF8953`). IL inspection showed the following behavior.

- `PlayCutscene.RunAction` assigns the serialized action element name to `PlayActionId`. Its queue replacement check depends on both queue and existence flags. Direct plays may lack an action ID. The two asset GUIDs identify blueprints. Matching assets and actions should agree, but this tuple can recur. `CutscenePlayerView.Play` generates a new GUID locally, which cannot identify a shared run.
- `CutscenePlayerTrackData.StartCommand` clears the player's data for the command before running it. `CommandDelay.OnRun` sets the duration, using a short sentinel when skipping. `SetTime` overwrites the finished flag. The ordinary track tick checks completion and stops a finished noncontinuous command immediately. Repeated successful ticks are not the normal path. Interrupt explicitly finishes the command.
- For eligible delays the sequence is reserved at start, or at first observed tick for restored commands. The per-run data object is only a local weak key. Repeated ticks return the already consumed result. Skips and sentinel delays bypass synchronization. A stopped run cannot release a restart with different command data.
- Releases match one exact sequence. A later completion cannot imply that every previous start finished. Early packets wait for the corresponding start. After local completion and five game seconds beyond the maximum, the client retires just that occurrence. Delayed packets cannot replay it. A matching later run can resume normally.

Peers must still observe equivalent starts for each tuple in the same order. Opposite completion order is supported. Differently ordered indistinguishable starts or one-sided skips can misalign the peers. A completion alone cannot distinguish a missing start from a slow peer. Renumbering based on it could release the wrong event. A fresh area resets the streams.

## Environmental gate selection

The original Enigma test produced acid on one peer and death on the other for the same serpent trap. Synchronizing the preceding delay alone left Unity's random track selection independent. The ability name and difficulty feed the existing saving throw identifier, so differing spells can also change the rolls.

The gate transpiler replaces the integer Random.Range and following list lookup inside CutscenePlayerGateData.SelectTrackToStart. It keeps the game's filtering and pool cleanup. Only RandomTrack gates from the delay allowlist use the shared selection. Single player, skips, uninitialized areas and unrelated scenes keep the Unity draw. This covers the four random gates in the two FlavorTrap3 scenes and the random gate in InfMummyBoss_summonMechnics in the inspected game data.

Each area instance, host seed, scene, play action and gate identifies a distinct deterministic stream. Its next draw supplies the index for that activation. The activation count is logged separately. Different gates can execute in different orders. Participants still need the same activation count and ordered eligible list for any individual gate. No network wait is added to the synchronous selector. This does not synchronize projectile hits, positions, damage or targets independently.

## Verification

From the repository root with the local reference copy available, run the following in PowerShell. The installed SDK needs preview language mode for existing generic nameof expressions.

```powershell
$env:WOTR_PATH = (Resolve-Path 'bin/live/Host').Path
dotnet build src/WOTRMultiplayer.sln -c Release -p:LangVersion=preview
dotnet test src/WOTRMultiplayer.sln -c Release --no-build --no-restore
```

The actor tests use fake connections and game services. Verify the following in live play before release.

1. Set `WOTR_TRACE_DELAYS=1` on the host and two clients. Vary which peer loads first. Check one seed and instance per load and ensure everyone stays paused until ready.
2. Trigger repeated Blackwater trap cycles, overlapping Enigma tracks and a Drezen giant. Compare `Delay started`, `sent`, `received` and `released` by instance, seed, ID and sequence. Compare actual effects separately.
3. Interrupt, restart and skip. Delay delivery across several cycles. Pausing must not exhaust the grace period. Check warnings for consecutive timeouts and the recovery log when an exact release resumes. Debug-level logging includes stale and duplicate rejections.
4. Reload the same area during the unpause delay and reconnect a client. Check that stale packets cannot lift the replacement pause or advance the new timers. Confirm ordinary dialogue, camera tracks and manual pauses still work.


## Local two-window test

Double-click **Launch WOTR Tests.bat** at the repository root. It expects the existing isolated game installations under bin/live/Host and bin/live/Client. It verifies the four multiplayer DLLs match, reports the installed feature set and skips running copies. It never builds, copies DLLs or changes saves. Run it with --check to verify the installations without opening either game. Both launched processes inherit WOTR_TRACE_DELAYS=1.

For the serpent trap, load a save in The Enigma with the trap still active after visiting another area. Trigger the cones several times. Compare Gate selected entries in each test copy's Mods/00_WOTRMultiplayer/logs by area instance, gate ID and activation. Check command and spell names, then compare RuleSavingThrow entries for the same caster, target, DC and occurrence. A difference in target lists needs separate investigation.

## Blackwater boss test

Load a save just before confronting Hundred-Face. Start the fight and leave the force field up long enough for the first wave. Defeat a reinforcement and observe a replacement before disabling the field. Compare the four LastBossAddsSpawn scenes independently by area instance, delay ID and sequence. Each starts with a random 2-10 second delay, a door action and a one-second delay before a fixed summon. Another one-second delay follows in a later track.

Check for missing starts and timeouts, then independently compare unit IDs, spawn order and combat rounds on both peers. Two scenes summon the same Kalavakus blueprint. Repeat after reloading and check that disabling the field stops the scenes on both peers.

## Enigma test results

On December 14, 2026, two local game instances loaded The Enigma, Blackwater and The Enigma again. The upstream build at `640a7a49` had previously selected acid on the host and death on the client for the same serpent trap.

With this patch, the client received and released all 92 host timer completions without duplicates or timeouts. All 46 gate choices matched in order. The serpent trap produced 18 fire, 12 acid, 8 death and 8 cold selections. All 81 saving throws matched by cast, target, identifier and value. The 89 resistance checks matched when compared without regard to order. All 10 logged damage rolls matched in order.

Character processing order sometimes differed within a cast. These checks do not establish identical final HP or effects. Separate PCs, network latency and reconnects still need live testing.

## Blackwater Tesla targeting

Before the targeting change, both test peers processed four Lightning Bolt casts from Tesla traps 3 and 4. Only five of 17 spell resistance checks matched by trap, activation and unit. The original logs did not include the aim point.

TeslaTrapPatches replaces the final party draw in RandomPartyUnit.GetValueInternal only for the four serialized Tesla TargetPoint.Unit evaluator names during multiplayer play. The game still filters candidates. Each trap uses an independent area stream keyed by its evaluator name and selects from candidates sorted by ordinal unit ID. This requires matching eligible IDs and evaluation counts. Empty lists follow the original fallback.

With WOTR_TRACE_DELAYS=1 compare Trap aim records by evaluator and activation within each area instance. Check candidate IDs, chosen unit and position before comparing the nearest Lightning Bolt resistance checks, saves and damage for that trap actor. The spell travels along a line, so even matching aim units can produce different hits if positions differ. Verify live after a fresh area load.

## Blackwater Tesla rolls across turn changes

The first targeting test matched the aim coordinates for six casts and all 23 resistance targets. One cast reached a character before the turn seed changed on the host and after it changed on the client. Swapping only the turn seed reproduced all three differences offline (resistance, Reflex and damage).

For the four Tesla evaluators, capture RuleCastSpell.Context before the game triggers the rule. Each area holds a weak lookup from the local execution context to an area-lifetime identifier built from the area instance, area seed, evaluator, spell and cast count for that evaluator. Roll identifiers still include the affected unit and roll type. The local object reference never contributes to the seed. Other casts use the existing seed selection.

With WOTR_TRACE_DELAYS=1, compare Environmental cast registered entries by evaluator and sequence. For each bolt check that its resistance, save and ability damage identifiers contain the same EnvironmentalCast suffix and use Area lifetime, including when the next turn begins mid-flight. Compare results per unit. A CombatTurn roll from the Tesla actor indicates a missing association. Confirm ordinary combat rolls still use the turn seed. Matching rolls alone do not prove matching final HP.

### Local Blackwater regression results

Two instances on one PC agreed on all 25 observed turn starts, all 19 timer completions and the order and IDs of four reinforcements. No timer timed out. Both peers logged the same candidates, aims and positions for four casts by traps 3 and 4. All 13 resistance checks, 13 saves and four damage rolls matched by full identifier and value when compared without regard to within-cast order. All used the cast-specific area context.

For the first shot from trap 4, the host rolled 40 for damage 16 ms before sending the next turn start. The client received that turn start and rolled 40 for the same character 23 ms later. This exercises the previously failing turn boundary. Final HP, traps 1 and 2 with this build, replacement waves and separate PCs still need live checks.

## Additional environmental scenes under test

These ten scenes add 65 delay commands and two RandomTrack gates. The game supplies CommandAction.PlayerData while executing the actions. Combine the scene, play action, owning command and element name to keep copied elements on parallel tracks separate. Cast registration uses the same per-area lookup as Blackwater. This branch logs Trap aim, Environmental cast registered and EnvironmentalCast for the generalized paths. Both players need the same build.

| Encounter | Live comparison still needed |
| --- | --- |
| Citadel Drezen | Take the false banner without disabling the rune plates. Compare both Waves of Exhaustion sequences. Check MinotaurAltarTrap healing separately. |
| Seelah's wedding | Compare each of the six repeating Color Spray tracks over several cycles, including a reload. |
| Gray Garrison | Check the three Fireball actions in SuperTrapActivated. The game still supplies the triggering unit. |
| DLC1 Storyteller's Tower | Trigger the magic scroll via Chaleb. Compare the chosen track, party target and spell. Two tracks share a spell. |
| DLC5 Sithhud | Compare the three freezing rain sequences, including Trap action weights, bomb locations, and the sword warning and damage tracks. Some sword branches have no commands. |

The two weighted rain controllers use independent area streams for their RandomAction draws. Other RandomAction callers keep the existing code path. No effect is synchronized if one peer never starts the corresponding scene. Verify target lists and HP separately.

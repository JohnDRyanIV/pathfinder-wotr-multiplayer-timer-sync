# WotR multiplayer session synopsis

Updated 2026-12-15. Read [handoff](handoff.md) for the next task. This is the history and evidence for a fresh chat. All paths are relative to the WotR repository. H and C are one-based host and client log lines. DLL identifiers below are SHA-256 prefixes.

## Scope and working state

- The goal is reliable turn-based multiplayer. Focus on one demonstrated divergence at a time. The player prefers running two visible game copies and can choose from many saves. Offline and headless tools should serve specific regressions. Autonomous encounter completion and general gameplay agents are on hold.
- Work in the existing local checkout of `pathfinder-wotr-multiplayer`. Read `AGENTS.md`, check `git status -sb`, and use `.agents/skills/wotr-desync` for paired traces. Preserve modified and untracked files, archives, saves and installations. Only the current working tree contains the later experimental changes. A new clone or a checkout of main will omit them.
- Local branch `environmental-trap-coverage` is based on `f8ffd080`. Local main and the last observed tracking ref `timer-sync/main` point there. No remote refresh performed for this handoff. Work belongs on our fork. Avoid upstream writes. Earlier work covered Git author privacy, GitHub noreply, friend installation, UMM and Doorstop, Steam and testing on another PC. Existing friend ZIPs in `bin/share` predate the current candidate.
- Build Release only. Debug deploys automatically. The installed game is WotR 2.7.0x, Unity 2020.3.48f1, UMM 0.32.4.0. See the [engine fingerprint](engine-index.md) before trusting IL offsets. Use targeted reads, localized logs and selective independent reviewers. One coordinator owns integration, builds and game processes.

## What changed

| Workstream | Evidence and remaining scope |
|---|---|
| Environmental timers and gates | Commits `867547a4` and `c28bce70` added host completion decisions, area lifecycle and sequence hardening, late-message handling, repeated-cycle checks and targeted random gate selection. Five-second game-time fallback remains. In Enigma, 92 completions and 46 choices matched locally. Downstream spell effects, saves, damage and ordinary traps remain separate. See [timer design](environmental-delays.md). |
| Blackwater | `f8ffd080` covers reinforcements and Tesla casts across turn seeds. One paired run matched 25 turn starts, 19 completions, four reinforcements, 13 saves, 13 resistance rolls and four damage rolls. Broader environmental coverage is experimental. See [audit](environmental-audit.md). |
| Encounters and opening turns | Reviewed upstream #68 and #71. An older different-roster report predates host zone transmission. No confirmed current generation fix. Nabasu opening effects used different combat seed contexts. Added opening trigger seed identity and scoped random actions. Live Nabasu retest pending. See [issues](../issues.md). |
| Combat timing and effects | Added scoped effect RNG, pit floor clock checks, mechanical stamps and comparison diagnostics, ordered repeated event storage and a Sirocco round pilot. Earlier Blackwater traces showed extra client save/damage and pit discrepancies. Order, target membership, actual branch execution, buff lifetime and final HP need separate checks. [Design](synchronization.md). |
| Turn speed and reactions | Space requests use host approval scoped to the turn and speed window. Native input stays local. Added opportunity, stealth and spider tracing and suppressed a redundant combat stealth request. Persistent stealth warning, missed opportunity attacks and independent weapon damage differences remain open. Matching reactions in one fight do not close them. |
| Stacked buffs | An offline probe on `4597CED22779` exchanged 12s and 48s durations and removed the wrong instance. Corrected instance matching passed four Arcane Weapon probes. Build `5FFB4738D2A3` matched both stack IDs and post-update times through 37 live turns. Both were still active at the end. No live expiry proof. |
| Full attacks | Added exact-distance ID ordering, game-thread tracing and a paired target comparator. Later added a negotiated host decision for each follow-up, keyed by turn, command, initial and previous target, count and attack index. Client waits between ticks, prefers the host target through native legality checks and accepts early stops. Timeouts/conflicts disable the remaining turn's decisions. Grouped native swings and interrupted attacks are still risks. See [protocol](synchronization.md#full-attack-decisions). |

## Place of Execution, in order

Use the manual save **Place of Execution, 1 Gozran 4717 at 14:56:57**. Wintersun, 22 Sarenith 4716 at 16:21:27 is an alternate stack test. The Blackwater regression save is 17 Sarenith 4716 at 01:19:45. Match turns by area, unit and seed, then compare local event order within each process. Never infer causal ordering from opposite machines' clocks.

1. **Arueshalae, before authority.** Seed 1007908091. H623-641 and C621-641. Both first rolls were 10. The second shot came 727 ms after first damage on host and 218 ms before first damage on client. Targets differed and the client rolled two extra damage dice.
2. **Balor, before authority.** Build `F66848481C2A`, seed -97524826. H3711-3715 and C3395-3408. Both original targets died. Balor 373C9E chose Barglotto 2CC0E8 on host and spider UN_-881944178_1 on client for swings six and seven. The player saw the spider die only on client. C3448 failed to start its turn and H3773 waited. Local capture `bin/regression-logs/spider-stall-20261215-062829`.
3. **First fight after authority.** Same-PC Stack Check, main `46376B30B916`, networking `8269791E2E59`. Both installed 466 Harmony methods. In the preserved logs from H3774 through H8669 and C3452 through C7714, all 96 turn start seeds, 51 follow-up decisions including stops, 70 rule traces, six switches, 71 ordinary attack rolls, 21 opportunity rolls, seven critical confirmations and 81 weapon damage rolls matched in sequence. The earlier in-progress count was 85 turns. Two host-only Lore Religion checks were outside those categories. A critical followed by three reactions rolling 10, 10, 18 is consistent with Outflank. Its source was not logged. The Balor used all seven swings on one target. Arueshalae switched after a kill, but her original second-shot timing case was not repeated exactly.
4. **Regill, second fight after authority.** The same build switched targets correctly. It still lost two attacks on client. The later stall concerned an entirely new spider. See the [exact timeline](#regill-and-the-missing-spider). The older Balor incident involved a spider that existed on both peers before it died.

## Regill and the missing spider

Preserved local evidence is in `bin/regression-logs/regill-stall-20261215-065826/{Host,Client}.log` and `Player-{Host,Client}.log`. These files include earlier sessions. Start at H8670 and C7715. The player observed the Balor enthrall Regill.

| Host | Client | Observation |
|---|---|---|
| 9625-9711 | 8494-8587 | Regill 388F1 rolled 13, 8, 6, 7 against Barglotto, then 9, 13, 18 against 2CE969. Both generated spider UN_62540932_2 and switched at zero-based index 4. |
| 9712-9720 | 8581-8589 | Host executed indices 7 and 8, rolled 13 and 19, then two damage rolls and PortalStoneSpiderRingEffectBuff on 2CE969. Client received both decisions and approved index 7. Neither attack rule ran there. |
| 9741-9760 | 8590-8606 | AI selection, move and turn end followed. Client started movement before any eighth swing. Both peers ended Regill's turn at 06:56:22. |
| Following turns | 8616-8617 through 8843-8844 | Eight snapshots could not match PortalStoneSpiderRingOnSpawnBuff (56f52d137c164c65a40afd0c02e0b782) and PortalStoneSpiderRingLastStandBuff (13e02bd5d2514687bf9a27eeb11b9914) on 2CE969. Advertised LastStand time went from 5.7s to zero. |
| 10076-10079 | 8857-8858 | At 2CE969's turn start, seed 1994324748, only host logged LastStand rolls and generated UN_62540932_3. No matching client generation in this fight. |
| 10096-10112 | 8866-8873 | Both completed eight turns after Regill, including 2CE969. At 06:56:39 host selected spider _3. Client chose UN_1608461528_1 and then failed the host turn correction because _3 was missing. The hang occurred here. |

**Working hypothesis.** The next movement may overtake the slower client's attack. The missing ninth attack may have prevented the ring activation. Neither causal link was directly traced. The new waiting logic can delay animation startup. Do not assume all missing spiders share one cause.

**Where to investigate.** MultiplayerActorBase.OnNotifyUnitMovedTo calls CombatInteractionService.MoveUnit, which posts RunUnitMoveToCommand and calls executorUnit.Commands.Run. Native interruption is possible. Verify the actual active command and reason at cancellation. BuffInteractionService.UpdateUnitBuffs warns when no syncable match exists, then CreateUnitBuffs only recreates allowlisted blueprints. Neither ring buff is on that list. Investigate the native application and removal callbacks before considering any recreation. Duplicating spawn effects or skipping an absent unit can make divergence worse.

## Infrastructure and regression evidence

- [Regression guide](../../tools/regression/README.md) covers Release checks, archived code, log comparison and failure reports. Latest complete run `bin/regression-logs/20261215-064154-234` passed 261 NUnit and 20 Python tests plus engine checks. The 49 replay tests overlap the solution suite. The Balor and archer tests use scripted inputs. No automated Regill interruption regression yet.
- [Acture audit](acture-audit.md) and [connected runner](../../tools/regression/connected.md) cover original assembly loading in isolated Mono workers, actual multiplayer TCP roles and dispatch, independent clocks, ordered latency/jitter relay, timers and faults. Captured pit inputs gave archived 2 vs 12 and scoped 8 vs 8. Disabling scope restored the difference. An injected timer fault was detected. Offline pits lack native scene behavior.
- Later local runs under `bin/acture-audit/runs` include offline combat seed 17 and a connected Unity save load. See the audit for exact limits. Acture is external AGPL development tooling. Keep it, game assets, personal logs and saves out of player packages. Existing two-window results are from one PC. No separate-PC sign-off.
- Reuse log tools and the engine index. Read only relevant windows. Compare requested actions, actual execution, targets, rolls and resulting state separately. A received decision never proves the attack ran. Inspect the raw tail on stalls because the comparator excludes unclosed turns.

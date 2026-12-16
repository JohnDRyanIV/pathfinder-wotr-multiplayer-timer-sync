# Acture compatibility audit, 2026-12-15

**Decision** Reuse the offline battle worker for supported mechanics. Use a separate Unity player for native-only probes. Keep the existing regression suite as the fast first check. No replacement engine or runtime dependency is needed.

[Acture source](https://github.com/Acture/wotr-testing/tree/6f781aad7fac9b5619465f01e155a9a8596555a5) 0.1.0-preview.4, WotR 2.7.0x, Assembly-CSharp SHA-256 `2CB7160B7154D4FFACC77B9C51B1EB26199E1294300F04FDFC073367B2EF8953`, Unity 2020.3.48f1, Unity Mono 5.11.0, UMM 0.32.4.0. SDK 9.0.300. Local multiplayer working tree based on f8ffd080, Release DLL prefix 4597CED22779. Revalidate after changing any of these.

## Observed results

Evidence paths below are relative to the ignored local `bin/acture-audit/`. The nested checkout in `source/` contains experimental changes. A clean clone of this mod does not include it.

| Probe | Result | Evidence |
| --- | --- | --- |
| Stock Mono BattleTests with RuleMod | 3/3 area tests passed, including cloud membership and expiry, wall and Web cleanup | area3.log |
| Fuzzing library | 93/93 tests passed. No multiplayer fuzz campaign ran | fuzz.log |
| Actual Release and Harmony | 463 methods reported patched. Verified multiplayer owner on AbilityAreaEffectLogic.HandleRound and AbilityAreaEffectRunAction.OnRound and initialized Multiplayer, Mapper and Rolls | mod4.log, tests/fixtures/ModProbe in checkout |
| Concurrent actual-mod workers | Five checks per worker passed twice. Patch ownership, real-time Sirocco, turn-based self-play, queued pathfinding and movement provoking an opportunity attack | PeerAmod.log, PeerBmod.log, runs/20261215-051155-909666 |
| Spiked Pit | Expected failure on step 1 at ContextActionSpawnAreaEffect. UNITY_NATIVE_UNAVAILABLE for SpikedPitArea. The outer rule settlement error hides the cause | pit.log, BattleAreaEffects.cs lines 36-38 and 65-66 |
| Unity player | Headless startup and patching worked. Stock attach timed out awaiting update. Modified pump passed 4/4 player tests | game/audit-batch.log, attached.log, game/audit-frame.log, frame.log |

From the multiplayer root run `python -B bin/acture-audit/recheck.py` with games closed and the local audit tree intact. It builds two fixture projects sequentially without restore, then runs their CombinedProbe tests concurrently. It uses **staged** binaries in `adapted/`, independent of subsequent Release builds. Check printed hashes. Inspect both logs, traces and linked environment.json files on failure. An early cold parallel RuleMod run failed resolving Assembly-CSharp on one worker. Cause unknown. Check Bundles/blueprints-pack.bbp first as missing inputs also produced misleading resolution errors in early setup.

The repeat used overlapping processes 39844 and 30728, separate artifacts and a shared read-only input set. Both reported clean teardown. In burning Kenabres, seed 3, a fighter given Sirocco targeted cultist a among three cultists. Decision intervals were 1 and 2 game seconds (44 and 30 total environment steps). Frames remained fixed at 30 Hz. Both OnRound prefix traces showed mage/a/b twice and mage alone four times between 12:00:01.023 and 12:00:30.888, followed by zero active effects. This measures pre-action membership. It establishes neither per-target execution nor equal saves, damage or buffs. Multiplayer was inactive. Local entity IDs matching in one scenario do not establish network identity.

## Why the adaptations matter

Paths in this section refer to the upstream checkout under src/WotR.Testing.Offline unless specified.

- OfflineRuntime.cs and RuntimeAssemblyRewriter.cs host game assemblies under Mono with rewritten Unity dependencies. The report showed unmodified Assembly-CSharp and mod, 6,659 throwing internal calls and 1,455 detached no-op writes. GameSession.cs loads assets, locale, UMM and blueprint cache. The stock BattleTests target builds RuleMod, so use separate fixtures and verify the loaded mod ID in the report.
- OfflineRuntime.LoadOrder expects Id. The shipped lowercase key failed with a null dictionary key (prep.log). Normalize metadata casing in a staging copy only. Use UMM Harmony 2.3.6.0. The game's 2.0.4 lacks CodeMatcher. The net48 fixture loads the net481 mod by reflection despite framework and assembly conflict warnings. This is a version-specific result.
- After that change BlueprintsCache_Init_Postfix reached Main.InitializePortraits and failed in ResourceBundleProvider.LoadBundle (mod3.log). With WOTR_PROBE_NO_UI=1 the audit GameSession adds prefixes before blueprint initialization to skip only Main.InitializePortraits and BlueprintsCachePatches.SavePrefabsFromMainMenu and SavePrefabsFromCommonPcView. Settings and blueprint initialization remain enabled. Offline runs cannot validate those UI paths.
- BattleWorker.cs allows one active battle. Game.Instance and the mod's MultiplayerActorAccessor are process-wide. BattleLoop.cs drives selected controllers without the complete player input, animation or pause loop. BattleViews.cs uses fixed steps. BattleNavigation.cs uses A* with simplified timing and geometry. BattleAreaEffects.cs proxies volumes. UnitInPitController needs native curve evaluation and model data. Treat unsupported calls as coverage gaps.

## Unity path

Used a disposable game copy with separate product identity and LocalLow profile, its own Mods, shared asset sources and an explicit log file. Avoid tests/headless_launch.py on live installs because it can move mods. Never target an unspecified PID. A copy is not an OS sandbox.

`Wrath.exe -batchmode -nographics -logFile <absolute-log>` selected NullGfxDevice, left audio audible and reached controller selection. Shader and SimulateGrass errors occurred. The final run also muted the audit profile and supplied -noaudio, so the effect of that flag alone is unknown. [Unity player arguments](https://docs.unity3d.com/2020.3/Documentation/Manual/PlayerCommandLineArguments.html).

With the test host installed only in that copy, the loopback handshake worked but UMM entry.OnUpdate did not pump the dispatcher during the observation window. In src/WotR.Testing.InGame.Host/HostService.cs the audit instead assigned the same pump to a persistent MonoBehaviour.Update and enabled runInBackground. These changes were tested together. Use a single pump and implement disposal before supporting reloads. From the configured checkout attach using

```powershell
dotnet test tests/fixtures/InGameTests --no-restore --filter FullyQualifiedName~PlayerTests -p:WotrTestMode=ingame -p:WotrTestKind=tests -p:WotrInGameConnection=attach -p:WotrInGamePid=$auditPid -p:WotrInGameStartupTimeoutSeconds=35
```

PlayerTests checked frame continuation, main-thread execution and object cleanup after success and failure. HostEnvironment.RefreshReadiness can signal readiness without a loaded area. No save, playable combat, pit physics or connected player pair was verified in batch mode. Next require an explicit area and actor assertion after loading a disposable save before testing native pits.

## Connected follow-up

**Later evidence superseding the initial limitations below.** In local `bin/acture-audit/runs/20261215-055103-182860`, the connected offline combat scenario with seed 17, latency 10 ms and jitter 3 ms exited with no reported comparison difference. Host.combat reached step 16 and exited. The comparison covers recorded observations only. In `unity-261215055038/load.json` both Unity players had two participants, distinct roles, the same save, native area, seed and instance, stage Playing and pause cleared. Later actions.jsonl entries reached combat, round 1, turn 5717. This establishes connected loading and combat entry. It leaves native pit behavior, encounter completion and broad action coverage open. These runs predate the attack candidate.

The [connected runner](../../tools/regression/connected.md) now uses the original TCP stack. The disconnected results above remain useful as controls. Host/client lobby, area readiness, timer delivery and the captured-input archive comparison are verified. Native combat, mechanical batch replay and connected fuzzing remain open.

The earlier separate native probe in menu.log and game/audit-menu.log selected keyboard mode through the bound view, reached MainMenuVM and observed the mod's main-thread dispatcher in a muted player. No existing game was attached. Next provision a second independent product profile, pin both PIDs, and use a disposable save. Follow HostMenuItemController.CreateGameStartUp, MultiplayerHost.Create, MultiplayerClient.Connect, client ready and MultiplayerHost.Start. Verify TryStartSavedGame, actual area callbacks, matching GUIDs, actor IDs, lobby status and lifted pause before testing a pit. Never synthesize save success in the native player.

## Distribution boundary

[AGPL-3.0-only](https://spdx.org/licenses/AGPL-3.0-only.html) sections 4-7 and 13 apply to covered work. Preserve license and notices, identify modifications and dates, and meet corresponding source requirements when conveying covered binaries. For modified versions supporting remote interaction, offer corresponding source to remote users as required by section 13. The [additional permission](https://github.com/Acture/wotr-testing/blob/6f781aad7fac9b5619465f01e155a9a8596555a5/LICENSE-EXCEPTION.md) covers combining with WotR and Unity and excludes their proprietary source from that obligation. It grants no game redistribution rights or general exemption for this mod. Keep the runner development-only and out of player ZIPs. Review combined-work licensing before distribution or hosting.

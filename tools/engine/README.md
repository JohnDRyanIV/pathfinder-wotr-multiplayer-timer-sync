# Game assembly search

Run from the repository root using .NET SDK 8 or later. The tool targets the installed SDK and needs no package downloads. The default game is `bin/live/Host`. Set `WOTR_PATH` to a different game directory to inspect it. For Rogue Trader set `RT_PATH` to the installation directory containing `WH40KRT_Data`. Both variables can coexist. The default modules are WotR `Assembly-CSharp` and RT `Code`. Use a managed DLL base name without its extension for an additional module.

```powershell
dotnet build tools/engine -c Release
$tool = "bin/engine/Release/net$((dotnet --version).Split('.')[0]).0/Engine.dll"
dotnet $tool types AreaEffectEntityData 5
dotnet $tool shape Components.AddIncomingDamageTrigger 12
dotnet $tool --game rt shape Components.AddIncomingDamageTrigger 12
dotnet $tool --game rt shape Kingmaker.Networking.UnitCommandMessage 8
dotnet $tool methods AbilityAreaEffectRunAction::OnRound
dotnet $tool callers AreaEffectEntityData::HandleTimeChanged
dotnet $tool callees AbilityAreaEffectRunAction::OnRound 8
dotnet $tool patches AbilityAreaEffectLogic::HandleRound
dotnet $tool --game rt callers CommandNetManager::SendAllCommands
dotnet $tool --game rt --assembly Kingmaker.Utility.Random methods PFStatefulRandom 8
dotnet $tool --game wotr callees RulebookEvent+Dice::D 2
```

Use tokens from the current module only. Call edges stay within one index. To follow an external reference search for the member name in its defining assembly. Text matches case-insensitive substrings. The optional final limit defaults to 20 and ranges from 1 to 200. Source patch queries apply only to WotR.

The shape query reads the selected module directly. It reports base type, declared interfaces and fields including static members and constructed generic arguments. The limit counts output lines. It omits inherited members, custom modifiers and function pointer signatures. These are declarations, not proof of wire format, hash coverage or equivalent behavior.

The first indexed assembly query reads metadata and walks method operands without loading the game or writing its code to disk. Each game and module gets a separate ignored index in `bin/engine` containing names, metadata tokens, IL offsets and call edges. A changed DLL SHA-256 or StreamingAssets/Version.info triggers a rebuild. Keep the cache local. This standalone project does not build or deploy the mod.

- Methods lists definitions. Tokens distinguish overloads. Call results include references, constructors and delegate creation. Generic owner names omit type arguments, so a reference token may differ from a definition token. Search by name for broader coverage.
- A callvirt edge identifies the declared method. Search the base declaration for virtual dispatch. Reflection, indirect calls, runtime subscribers and actual execution order require independent verification.
- Patches scans the current HarmonyPatches sources for single-line HarmonyPatch attributes with typeof and a quoted method or nameof. It can miss dynamic targets, aliases and multiline attributes. Check source and installed Harmony hooks before drawing conclusions.

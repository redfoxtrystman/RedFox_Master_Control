# RedFox Research Hold v0.1 — source prototype

A separate offline story-mode Kerosene add-on for GTA VI PC research. It does **not** edit game saves, install automatically, or provide a true ROM-style save state. It targets the published Xbox Series 1.0.2.1 / PE stamp 1794606036 and Kerosene add-on ABI 1.3. No proprietary game code or game assets included.

## Build and install
Requires existing compatible Kerosene + ViceHook and Visual Studio x64 C++ Build Tools. Close the game and launcher. Extract ZIP; run Build-RedFox.cmd or run it in an x64 Native Tools Command Prompt. If successful, copy only out/RedFoxResearchHold.asi alongside your existing Kerosene.asi. Do not replace Kerosene or ViceHook. The new add-on starts without effects. This package is source, not a prebuilt Windows DLL. Linux compilation and mocked tests pass; Windows DLL build and in-game behavior remain untested.

## Controls
Find RedFox Research Hold in Kerosene's add-ons.
- Ctrl+Shift+H — hold nearby scene once (up to 48 eligible peds/vehicles discovered from the player's current lists within 60 game units). These lists may contain fewer subjects; no global entity enumeration.
- Ctrl+Shift+J — aim normally at a ped or vehicle, hold that subject (does not require entering vehicle).
- Ctrl+Shift+R — release; also available from the menu. This hotkey is enabled while the Kerosene menu is open. Kerosene's Settings > Hotkeys allows remapping in case of conflicts.
- Quiet population (experimental, off): requests zero ambient ped/vehicle density while holding. These natives cover only the frames the add-on reaches, and may not affect birds, scripted spawns, existing actors or all game areas. No entities are swept, deleted or continually frozen.
- Include scripted subjects (experimental, off): permits population-type-7 subjects. Not a reliable mission detector. Leave off until free-roam testing is successful.

The first scan is bounded. It never accumulates newly arriving birds/cars. It does not set global time scale, pause scripts, change player control, alter velocity explicitly, or persist engine handles. It excludes the current player/vehicle, other player peds, peds riding in vehicles, vehicles carrying a player, already position-frozen subjects and population-type-7 subjects by default. It releases subjects when you enter their vehicle; releases held subjects on explicit release, reset, death, character changes, Kerosene teleport, detected loading/switch, autosave-start event if supplied, unload or 120 seconds. It checks handle/model/type before releasing, but exact handle reuse, streaming, other mods or game crashes can still defeat cleanup. It does not undo changes made by other trainers. Do not combine with Kerosene Freeze Traffic & Peds, traffic/ped density settings, or other mods freezing the same subjects. In case of stuck subjects restart the game from a backup.

Each successful hold writes a small local CSV under the add-on's data directory/scenes with player position plus held model hashes and coordinates. This is a research record, NOT a full entity configuration save or restorable game checkpoint. No networking, account data, or save replacement. Existing RedFox vehicle capture can be tested separately to capture fitted parts.

## Test procedure
1. Back up saves outside containment. Offline only. Use a disposable free-roam save.
2. Turn off other trainers' entity freezes or density controls. Start RedFox Research Hold.
3. Hold one aimed pedestrian or parked vehicle. Walk around, scan, and release. Verify normal motion returns.
4. Hold a nearby scene, wait 20 seconds, check newly arrived peds/birds are not continually caught. Try release, vehicle entry and game reload. Test timeout separately. Compare the CSV.
5. Only after this works, test disposable mission/chase situations. Mission scripts can continue, timers can expire, entities can move via scripts, cutscene control may be locked. Do not rely on hold to preserve a mission. Do not save affected mission progress over your main save.

## Future architecture
- Real pause + independent inspection: investigate SET_GAME_PAUSED and whether add-on callbacks, input and free-camera rendering remain available during a hard pause. Do not ship a hard pause until an independent guaranteed resume mechanism exists. A player walking at normal speed while the whole simulation stops requires selective update/physics/script scheduling or a real-time inspection proxy/free camera, not simply freezing the game process.
- Save-state research: full machine-style rewind would require deterministic runtime state serialization/restoration, including thread/script stacks, mission locals, world physics, streaming, input/audio, and graphics/OS resources. The standard story save format only serializes supported game state. Current CSV is deliberately not a save state. First investigate launcher/runtime checkpoint support and explicit mission checkpoint APIs; don't dump/restore process RAM blindly.
- Mission skip: log active mission identifiers and checkpoint transitions read-only; confirm native/script paths per mission and test game-managed retry/skip behavior. Never mass-set completion flags: payouts, objectives, prerequisites and script cleanup may be missed. No verified universal pass or checkpoint native yet.
- Capture catalog: combine the read-only scene CSV with vehicle part capture, clothing hashes, notes/screenshots and Save Garage-compatible share codes. Transfer assets rather than entire story collections when possible.

## Public references
- Kerosene add-ons documentation: https://kerosene.gg/docs/addons/
- Kerosene source (MIT): https://github.com/ACDevkit/Kerosene/blob/main/src/world.cpp and src/game.cpp (nearby-list layout; existing freeze behavior; mission limitations).
- Kerosene/ViceHook published native SDK: https://github.com/ACDevkit/Kerosene/blob/main/sdk/vicehook/inc/natives.h
- ViceHook: https://github.com/0x000NULL/vicehook
Kerosene SDK header and its MIT license are included. Own add-on code is distinct from Kerosene. Native numeric identifiers/signatures are build-specific; existence checking does not guarantee semantics.

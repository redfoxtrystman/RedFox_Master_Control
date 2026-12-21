# RedFox Entity Tracker — engineering notes and test protocol
Version 0.1.0 | December 20, 2026 | offline story mode only

## Scope
A reversible, separate Kerosene addon that marks individual currently loaded
NPCs (including animals that the engine exposes as peds), moves native map
markers as those entities move, leaves a last-known point if a reference can
no longer be resolved, and lets the user manually delete any slot. This is a
first research build, not a claim that the full world runs continuously.

### How GTA VI mod loading works (documented target)
- Kerosene publishes a Windows native plugin interface on ViceHook, not a
  GTA V ScriptHookV/ScriptHookVDotNet interface. The Kerosene 0.14.1-alpha
  release documentation identifies GTA VI 1.0.2.1 and the LARP/CNF family.
- ViceHook is the existing ASI loader/native-call bridge. It discovers
  native handlers by their 64-bit IDs and runs code on a game-script fiber.
  The tracker is not its own hook and never scans or patches game memory.
- Kerosene exposes the addon API through a function table and calls our
  exported info, init, and shutdown functions. It discovers the separate
  Windows .asi beside its own .asi. It supplies menu items, callbacks,
  per-frame ticks, local data directory and rebindable hotkeys.
- Use ABI 1.3 (Kerosene 0.13.5+) for register_hotkey; the actual game build
  is checked before enabling, as are all essential native IDs (except the
  optional lock-on fallback). Do not substitute GTA V IDs or 32-bit entity
  handles! No loader binaries or game files are shipped here.
- kerosene_addon_info advertises version, ABI and stable addon ID;
  kerosene_addon_init creates the page, registers a tick and subscribes to
  Effects Off; kerosene_addon_shutdown removes our map blips and saves notes.
  The hotkey only operates in free play with Kerosene's menu closed.
- A separate .asi means Kerosene's code, data and game saves remain untouched
  by the install. Native plugins run inside the game process; defects can
  crash it. The UI fiber must not wait. Prototype does at most 8 slot
  updates per 250 ms and small, synchronous local writes; disk I/O could
  still hitch. Move all disk I/O into a bounded worker in a later release if
  meaningful hitches occur.

## Native reference (GTA VI 1.0.2.1 only)
The ViceHook exports we use: nativeInit, nativePush64, nativeCall, nativeExists.
VM cells are eight bytes; opaque entity references and positions use two
cells. Coordinates are floats x/y/z and a fourth unused lane; model keys are
64-bit. The 32-bit style/sprite hashes are lower-case JOAAT.

| Role | Native | Checked ID | Call shape |
|---|---|---|---|
| Player reference | PLAYER_PED_ID | 6471F11FF69D8A77 | () -> 16-byte entity |
| Player index | GET_PLAYER_INDEX | 26A8372BB81C7A4F | () -> int |
| Free aim | GET_ENTITY_PLAYER_IS_FREE_AIMING_AT | F47CF152597E83EE | player index, pointer to aligned Ref |
| Lock-on fallback | GET_PLAYER_TARGET_ENTITY | 6637598F5199C222 | player index, pointer to aligned Ref |
| Exists | DOES_ENTITY_EXIST | D1F0E9882BD42914 | entity -> bool |
| Ped type | IS_ENTITY_A_PED | D225B15A307E896E | entity -> bool |
| Model | GET_ENTITY_MODEL | 6DEF2C9A2589560C | entity -> full uint64 (not Hash wrapper) |
| Position | GET_ENTITY_COORDS | 6C660BB25792A0F9 | entity, false -> position |
| Create point | BLIP_ADD_FOR_COORDS | 09692FFDAAB262AC | style, position -> blip id |
| Show icon | SET_BLIP_SPRITE | F812ADA38B08B2CD | id, icon, false |
| Move point | SET_BLIP_COORDS | 1DC2B631B0098B0A | id, position -> bool |
| Validate point | DOES_BLIP_EXIST | BF7F4C4E327D05E8 | id -> bool |
| Remove point | REMOVE_BLIP | B8555AB50D3C3625 | pointer to aligned [id,0] |

"Checked ID" means the ID and argument shape were checked against the
Kerosene source/native wrappers/research, not called in a real game by us.
All four ViceHook exports are resolved by a standard import library made
from a minimal .def, not from invented memory addresses.

### Why independent map points
Kerosene's research reports that directly adding an entity blip returned
zero; it can instead create a point, supply a sprite, and attach the point
to the entity using an internal attachment native. Attached blips disappear
when that entity is removed by the game. This prototype intentionally DOES
NOT attach the point: it reads coordinates and moves its own independent
point. This permits distinguishing an active entity from a last-observed
coordinate without trying to keep the entity loaded. The point creation /
sprite / coordinate update / removal functions have been tried in Kerosene's
research. The combined tracker behavior and exact rendering remain untested
in the user's installation.

Friendly + blip_npc is the live style; objective + blip_objective is the
last-known style. Actual style visibility at distance and on the pause map
must be checked. The code retries rejected/missing pins no more than once
every three seconds for each slot. It does not claim a free color override
or custom map text, because these were not confirmed by the research.

### Lifecycle of a slot
1. EMPTY -> LIVE: explicit tag while aiming, or recent aim menu action;
   reject self, invalid refs, non-peds, zero model and invalid coordinates.
2. LIVE: check opaque reference, ped type and 64-bit model; update
   last-observed position at 4 Hz. A CSV sample every five seconds records
   local session, wall-clock time, elapsed time, model and handle (hex),
   game XYZ and player distance in game units. No computer or account scan.
3. LIVE -> LAST: no valid observation (handle unavailable, unexpected model,
   invalid coordinates, player context change, or intentional stop). Remove
   live icon, create last-known icon only while armed. Loss of a handle is
   not proof of NPC death or engine despawn; it might reflect unloading,
   a transient query failure or a scene change. A position of all zeros is
   conservatively treated as invalid (this could discard a true origin).
4. LAST stays at the observed point. No guessed new movement. No automatic
   rebind by appearance or model: a model can represent many different NPCs.
   A later explicit tag can be a new slot. Old references are never saved
   for reuse on a new process. A handle reused by a different NPC of the
   exact same model without an observable gap can still fool this prototype.
5. PERSISTENCE: snapshot writes only slot, model, XYZ, last observed Unix time.
   Never writes a game save, never persists blip IDs. On a restart all
   non-empty slots are LAST. Explicit user enabling restores their pins.
   A same-process save load not observable as a player handle change/gap
   is still a potential identity ambiguity. Use a full game restart before
   switching saves during the first tests.
6. REMOVE: explicit hotkey on an already tracked LIVE NPC or select slot and
   remove. The point and saved entry are removed; journal records are kept.
   Turn Everything Off / addon shutdown removes map pins, archives live
   points, and saves them; no story entities are deleted or changed.

## Persistence research plan (do NOT force persistence yet)
Prerequisite: backup save, offline free roam, no other minimap blip features
enabled (to avoid confusion), test stage A before proceeding.
A. One ordinary pedestrian. Record baseline model and 16-byte handle from
   MARK, walk with them for 30 seconds, compare SAMPLE coordinates with HUD
   map marker and visually follow their movement. Confirm manual unmark.
B. Start a new tag; walk/drive away, pausing to observe tracker at rough
   distances 100, 400, 1000 and 2000 game units from last observation.
   These are testing points, not documented streaming boundaries. Do not
   assume distance alone causes an unload. Note player distance in SAMPLE.
   If status is LAST, record HANDLE_UNAVAILABLE/etc. as observed, not as
   proof of permanent deletion. Return and use NPC Inspector to compare
   actual appearance and handle/model; explicitly re-tag to compare logs.
C. Repeat for a wild animal and then a non-critical unique encounter NPC.
   Avoid altering a story mission; the observation itself shouldn't issue
   any NPC tasks. If no safe unique encounter is available, postpone C.
D. Compare two simultaneously tracked moving NPCs; then try eight independent
   markers. Check CPU/frame-time symptoms and removal of individual slots.
E. Disable/re-enable, then exit/restart; old positions must be last-known
   and any remaining live HUD pins removed. Read markers.txt and journal.
F. Repeat stages A-C at least three times per type. Record game build,
   Kerosene version, location, character, game time, distance and weather.

Record for each experiment: run ID; NPC type; original model/handle; initial
coordinate; observed movement; distance at last SAMPLE / loss; last return
time; appearance and current model/handle if found; live/last status;
whether map icon rendered; any hitch, crash or unexpected behavior.

### What we will learn and what we won't
Continuous changing coordinates beyond normal streaming range would be
evidence the entity remains observable, not yet proof of permanent life.
A missing reference does not exclude a separate offscreen identity/schedule.
The next research phase would look for an independently supported stable
story identity and safe opt-in persistence behavior, including the documented
mission-entity mechanism. Do not change ownership of Rockstar-scripted NPCs
in this prototype: that could interfere with story logic. No attempt to
simulate guessed movement or to manufacture a replacement NPC.

## Source and evidence (accessed December 20, 2026)
- https://kerosene.gg/research/modding/addons/ — ABI, loading, callbacks,
  local data folder, guard, effects-off, examples.
- https://kerosene.gg/addons/ — install and making a separate plugin.
- https://kerosene.gg/research/modding/vicehook/ — script fiber and SDK exports.
- https://kerosene.gg/research/modding/calling-natives/ — native ABI and tests.
- https://kerosene.gg/research/peds/npc-tasks/ — selected/aimed NPC mechanism.
- https://kerosene.gg/research/peds/ped-models-and-spawning/ — model keys,
  ownership and spawned-ped persistence.
- https://kerosene.gg/research/world/minimap-blips/ — coordinate/attached
  blips, tested style and sprite combinations, remove pointer.
- https://github.com/ACDevkit/Kerosene/blob/main/src/game.cpp — exact aim,
  player index, existence, model and coordinate calls.
- https://github.com/ACDevkit/Kerosene/blob/main/src/engine_vicehook.cpp —
  actual map blip operations.
- https://github.com/ACDevkit/Kerosene/blob/main/src/builds/b1794606036.h —
  targeted build table.
- https://github.com/ACDevkit/Kerosene/blob/main/include/kerosene_addon.h —
  vendored MIT-licensed public header; corresponding license included.
- https://github.com/ACDevkit/Kerosene/tree/main/sdk/vicehook —
  exact native wrappers and public SDK export declarations.
- https://www.playstation.com/en-us/legal/ps5-ssla/ — PS5 restrictions.
  Windows runtime plugin cannot be ported by renaming the file.
  PS5 support remains future research only, requiring a supported
  console-side runtime approach; no PS5 deployment attempted.

## Validation and known limits
Portable C++17 tests compiled with GCC; no Windows x64 toolchain or running
GTA VI was available in the authoring environment. The package therefore
contains a buildable source prototype and build script, not an ASI.
Tests mock native returns and exercise production callback code including
VM cell sizes, model mismatch, invalid data, lost pins, manual removal and
restoring saved slots. They don't validate Windows loader ABI at runtime,
graphics behavior, game performance, distance-based NPC lifecycle, Steam/
console behavior, or compatibility beyond the build specified.

Use the extracted kit's Build-RedFox.cmd to produce the ASI on Windows.
A real game smoke test is required before any claim of in-game usability.

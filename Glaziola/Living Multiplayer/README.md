# Living Multiplayer — concept and development handoff

**Owner:** Glaziola (independent project, not a RedFox module)
**Recorded:** 2026-12-08
**Status:** Deferred for future development; concept only. No implementation, build, compatibility test or benchmark has been completed.
**Target:** Minecraft Java 1.21.1 / NeoForge
**Primary test environment:** All the Mons modpack (record exact installed version and mod list before development).
**Candidate foundation:** Smart NPC (https://modrinth.com/mod/smart-npc; https://github.com/PlaIsMe/SmartNpc). Audit the actual source, architecture, dependencies and licensing before forking or distributing.

## Vision and non-negotiable rules

Make single-player feel like a living SMP shared with autonomous simulated players who have lives of their own. They are not servants, stationary NPCs or merely chatbots. They can befriend or compete with the player, develop their own relationships and pursue their own objectives.

- Keep the existing lightweight local llama.cpp conversation approach. No voice chat, no larger model requirement, no mandatory external AI service.
- Every gameplay accomplishment must correspond to actual game events. No fabricated discoveries, shiny spawns, inventories, resources, progression, or simulated loot. Do not silently award progress based on the human's progress.
- Ordinary survival actions must involve actual movement, interactions, time, tools and consumption of resources; no shortcuts via teleportation or offscreen rewards. Administrative teleportation and legitimate player teleport features remain supported.
- Activities must be physically observable when a real player visits. NPCs can make mistakes, fail, die and recover legitimately.
- Performance is foundational, not a cleanup task. The user's experience in All the Mons takes priority over high NPC counts.

## Six core features

1. **Persistent memory:** Remember conversations, shared adventures, gifts, conflicts, friendships, rivalries, promises, unfinished projects, locations, possessions and other players across sessions. Retrieve relevant memories rather than feeding all history to the model.
2. **Independent survival progression:** Gather, mine, farm, fish, hunt, craft, trade, equip armor, explore structures and dimensions, fight, sleep, heal, respawn and retrieve dropped items. Progress through equipment and modded technology independently and legitimately.
3. **Persistent personality:** Unique identity, skin, name, preferences, skills, interests, conversation style, risk tolerance and ambitions. Builders, miners, explorers, farmers, engineers, collectors and competitive players are examples, not hardcoded roles. Curious, clumsy, forgetful, cautious, protective, reckless and prankster traits can lead to organic imperfect behavior.
4. **Autonomous bases:** Select locations, build block by block using real inventory, expand and repair structures, organize storage, maintain crops and livestock, construct roads and shared projects. Respect ownership/claims and configurable griefing safeguards.
5. **Natural multiplayer behavior:** Spontaneous messages, invitations to mine/explore/battle, visits, sharing discoveries, trades, requests for help, celebrations, rescues, friendly rivalries, jokes and group adventures. NPCs interact with each other, not just the human. Chat announcements and responses should be grounded in actual events. Simulated logins/logouts, community economy, shops and persistent online/offline identities.
6. **Mod awareness:** Discover registry entries, tags, recipes, equipment, mobs, biomes and dimensions dynamically, respecting custom datapack and modpack recipes. Provide an optional modular integration API for complex mechanics. Generic recipe awareness does not imply automatic support for every machine. Potential future modules include Create, Mekanism, AE2, magic and quest mods present in the actual pack; verify the exact mod list first.

## Player compatibility and chunk simulation

Investigate whether Smart NPC uses ordinary entities or actual ServerPlayer-compatible objects; choose a robust architecture after auditing. Requirements: persistent distinct UUIDs and inventories, Ender Chest, player list/TAB, names and skins, death messages, advancements and statistics where feasible, scoreboard/team integration, dimension travel and administrative /tp and /teleport targeting. Support optional /tpa and /tpaccept adapters and map/waypoint integrations where compatible. NPCs can choose whether to accept invitations.

Online simulated players should load and tick configurable chunks around their positions even far away from real players, and participate in the relevant player-based spawning systems. Logout releases personal chunk tickets and persists state; no hidden fake gains while offline. If background simulation is considered, it must not violate the physical gameplay requirement. Prevent ticket leaks, uncontrolled exploration and excessive chunk generation. Ensure teleporting to an active NPC reveals its actual current activity.

## First dedicated integration: Cobblemon

Automatically enable optional Cobblemon support when present, without requiring it in vanilla worlds. Prefer native APIs, use adapters or additional libraries only if justified.

### Trainer lifecycle and progression
- Each NPC chooses a starter legitimately from the configured starter pool based on its own preferences; respect custom starters, prevent duplicate starter grants, preserve ownership, party and PC across deaths, logouts and restarts.
- Gather and farm apricorns, obtain materials, craft balls using actual pack recipes, trade with villagers or shops where available, and consume actual items.
- Locate wild Pokémon, catch using actual thrown Poké Ball entities outside battle where permitted, or battle and capture using native mechanics. No direct insertion of randomly generated Pokémon as a substitute for catching.
- Heal, train, evolve, nickname, use held items, manage party and PC storage, track Pokédex, experience, IVs/EVs and other authentic data. Construct functional Pokémon Centers where supported.
- NPC vs wild, NPC vs NPC and NPC vs real player battles; support normal singles and doubles where feasible, switching, status moves, type effectiveness, held items and battle invitations. Skill should vary with personality.
- Trade Pokémon, including trade evolutions, negotiate based on preferences, organize tournaments and battle arenas, spectate, run shops, cooperate on shiny hunts; breeding, gym and legendary addon features only where actually supported.

### Natural spawning and shiny encounter acceptance test
- NPC presence must participate in the real Cobblemon spawning ecosystem, using configured chances and restrictions (biome, weather, time, dimension, rarity, caps, shiny odds, legitimate modifiers). No special guaranteed shiny spawning or fake legendary announcements.
- Investigate Cobblemon PlayerSpawner and its ServerPlayer integration; validate player-specific spawn eligibility and storage/battle APIs on the exact installed version.
- An NPC can independently explore for Eevee. If a real shiny Eevee naturally spawns and the NPC discovers it, it may announce it and invite Glaziola to visit.
- When Glaziola teleports to that NPC, the same actual shiny Eevee must be visible if still present, and the NPC must be physically trying to catch it or battling it. The encounter can fail, the Pokémon can flee/despawn or be knocked out, or capture can succeed.
- Successful capture consumes real supplies and stores that exact Pokémon with its authentic shiny flag, stats, moves and ownership. The NPC can then send out the same Pokémon to show it. Chat must distinguish discovery, capture, and failure.
- Test actual projectile throws, battle captures, natural spawn and shiny eligibility, player/NPC battles, ownership persistence, custom recipes and trades, including multiplayer/dimension edge cases.

Potential references to audit: native Cobblemon source/API, Radical Cobblemon Trainers API (https://www.curseforge.com/minecraft/mc-mods/radical-cobblemon-trainers-api), OS Cobblemon Library (https://github.com/LevelsFR/OS-Cobblemon-Library). These are candidates, not established dependencies.

## Organic comedy and event-driven chat

Example (illustrative, never a scripted cutscene):
> <Lunar> hey glaziola, i found some tnt, i wonder what happens if i just
>
> Lunar blew up
>
> <Alex> LMAOOOO
>
> <Lunar> we dont talk about that
>
> <Lunar> can someone help me get my stuff back

Lunar must have actually obtained, placed and ignited TNT and died from the real explosion. Other NPCs react to the actual death event; later conversations can recall it. Traits should permit curiosity, imperfect play and mistakes, rather than making every NPC optimally efficient. Provide configurable safeguards for destructive actions and protected bases. No manufactured deaths or fake announcements.

## Proposed technical architecture and performance

- Use one shared lightweight llama.cpp model/inference service with queued, rate-limited social conversations. Do not run a language model per NPC or per tick. Keep world state authoritative and use structured validated events for chat.
- Use conventional hierarchical or utility-based goal planning, task state machines and event-driven decision making. Stagger decisions and cap pathfinding/search work; cache routes and shared recipe indexes with invalidation.
- Compute expensive planning/inference asynchronously from safe snapshots; validate and perform Minecraft world mutations on the server thread. Bound queues and discard stale decisions.
- Limit NPC chunk radii, ticket counts, chunk generation, scan frequency, online population and concurrent tasks. Prefer legitimate logout or deferring nonessential goals over fictitious background progression.
- Use native Cobblemon spawning and battle callbacks, not constant polling. Respect existing spawn caps and measure combined entity/chunk load.
- Maintain persistent identity, memory and task state with crash-safe saves; retrieve only relevant memories.
- Measure baseline and added MSPT/TPS, CPU, RAM, entity counts, chunks, pathfinding, inference queue and generation costs using spark (https://spark.lucko.me/) and built-in metrics. Minecraft's 20 TPS target corresponds to 50 ms/tick.
- Proposed adaptive policy (tunable, not measured): below 30 ms normal; 30–40 ms reduce nonessential background planning; 40–50 ms defer expensive scans and chat; above 50 ms prioritize survival-critical actions and pause new logins. Use rolling measurements and hysteresis to avoid oscillation.
- Initial targets, NOT performance promises: prototype 1–3 active NPCs; evaluate 5–10 for ordinary play, then 10–20 if measured headroom permits. 20–40 and 50+ are experimental stretch targets, potentially dedicated-server-only. Persistent roster can exceed concurrent population via genuine login/logout.
- Test with no NPCs, 1, 3 and progressively more; compare idle, exploration/chunk generation, base construction, battles and distant simultaneous activity. Do not declare the mod performant until measured in All the Mons.

## Proposed implementation sequence (deferred)

1. Audit upstream source, license, entity model and save architecture; pin dependency versions; record exact modpack manifest; establish baseline profiling.
2. Build core identity, persistent memory/personality, player-compatible lifecycle, chunk loading, teleportation, event bus and performance budget.
3. Implement reliable independent survival/inventory/progression and observable interactions.
4. Add autonomous bases and natural social behavior, group activities and relationships.
5. Add generic registry/recipe awareness and modular compatibility adapters.
6. Implement Cobblemon trainer lifecycle, real spawning, capture and battle integration; validate the shiny encounter scenario end-to-end.
7. Add Pokémon trades, competitions, advanced addon and technology integrations in measured increments.
8. Continue profiling and regression tests at every phase; optimize before increasing populations.

## Open issues / not yet verified

- Upstream Smart NPC source and its exact entity type, local model interface, license obligations and compatibility have not been fully audited for this project.
- Actual All the Mons installed version, configs, recipes, addons and spawn rules need inspection.
- A ServerPlayer-compatible implementation may require substantial redesign; networking, storage, disconnect, spawning and other mods can make fake players behave differently from normal clients.
- No benchmark, source patch, compiled mod, or working compatibility claim exists yet. This document preserves the agreed concept and proposed engineering approach for later, not a release or an active development commitment.

# Game Design Document (GDD) – Design Template
<span style="color:#c62828;">*Color Legend: **Black text** = Original GDD document | **Red text** = Additions and updates implemented/proposed by AI (previous & current milestones).*</span>

## 1. Game Summary (High Concept)
- **Working Title:** Kuro and Shiro Strike Back Deluxe Definitive Diamont Edition!
- **Genre:** 2D cooperative platformer with logic puzzles and Metroidvania elements.
- **Game Mode:** Local co-op for two players (shared keyboard option – WASD + Arrow keys – or controller support<span style="color:#c62828;">: 1 keyboard + 1 pad, or 2 pads, with an architecture hook prepared for future LAN co-op via `ICoopNetworkTransport`</span>).
- **Main Inspirations:**
  - *Fireboy and Watergirl* – asymmetrical cooperation on environmental puzzles.
  - *Twin Shot* – bow mechanics, using arrows as temporary platforms, and co-op combat.
  - *Celeste* – responsive movement model (game feel) and precision platforming challenges.
  - *Hollow Knight* – Metroidvania-style world structure, exploration, and boss fights with unique behavior patterns.
  - <span style="color:#c62828;">*Noita* – diegetic in-world shop pedestals where players physically walk up and buy items via direct interaction (`IInteractable`) instead of a menu screen.</span>
- **Short Description:** Two players traverse an interconnected world full of logic puzzles, traps, and enemies. The key to progression is close cooperation, using shooting mechanics to manipulate the environment and create paths, and acquiring new abilities that unlock previously inaccessible areas.

## 2. Design Pillars
1. **Cooperation Over Individualism:** Most logic puzzles require coordinated actions from both players (e.g., one player creates an arrow platform or blocks a ricochet while the other activates a distant mechanism). Solo puzzles serve solely as pacing variations or tutorial elements.
2. **Instrumental Use of Combat (Arrows as Environment):** Projectiles are not solely for eliminating enemies—they are a core element of level design (sticking into walls as platforms, bouncing off designated surfaces, and activating switches).
3. **Rewarding Exploration (Metroidvania):** The world rewards curiosity. Straying from the main path leads to secrets, coins, or optional challenges. Acquiring new abilities opens shortcuts and new zones.
4. **Challenge and Precision:** Responsive controls allow for smooth traversal of platforming sections, while boss encounters test both reflexes and the players' ability to divide roles.

## 3. Core Gameplay
- **Main Gameplay Loop:**
  Exploring interconnected locations → Solving environmental puzzles → Defeating enemies → Acquiring resources or new abilities → Unlocking access to the next zone → Fighting a boss.
- **Game Objectives:**
  - **Primary Objective:** Traverse the game world, acquire all key abilities, and defeat the final boss.
  - **Secondary Objectives:** Collect coins, discover hidden rooms and secrets within the level geometry.
- **Unique Selling Points (USP):**
  - A combination of *Fireboy and Watergirl*-style cooperative puzzles with the progression structure of Metroidvania games.
  - Multifunctional shooting mechanics (creating platforms from arrows, ricochet physics, trigger activation).
  - Full playability in couch co-op mode on a single keyboard without sacrificing control comfort.
- **Target Audience and Platform:**
  - **Platform:** PC (Steam / Itch.io).
  - **Audience:** Fans of platformers, cooperative puzzle games, and Metroidvanias looking for a local multiplayer title.

## 4. Mechanics and Systems

### 4.1. Existing Mechanics (Implemented in Prototype)
- **Movement:** Basic movement and jumping for two independent characters.
  - <span style="color:#c62828;">**Celeste-style Game Feel (`PlayerController`):** Coyote Time (`0.1s`), Jump Buffering (`0.1s`), Variable Jump Height (`jumpCutMultiplier` + `lowJumpGravityMultiplier`), snappy Celeste-tuned jump arc (`jumpHeight = 3.2`, `jumpSpeed = 14.5`, `fallGravityMultiplier = 1.65`), Double Jump (`2.6u`), Directional Dash (with stamina cost & air-dash limit), Wall Slide, and Wall Jump (`(9.5, 13.5)`) with normal-aware `BoxCast` ground/wall detection and anti-same-wall-climb protection.</span>
  - <span style="color:#c62828;">**Visual Juice (`PlayerJuiceVisuals`, `GameParticlesUtility`, `HitstopManager`):** Foot-anchored Squash & Stretch via visual proxy (no collider distortion), procedural pixel particles (jump/land/wall-slide dust, dash bursts, hit/shield sparks, wall debris, jump pad burst, revive sparkles), Hitstop freeze-frames on damage/hits/wall breaks, and micro Camera Shake.</span>
- **Arrow Shooting:**
  - Arrows stick into specific surfaces and remain embedded, allowing players to jump onto them. <span style="color:#c62828;">(`ArrowStickySurface` allowlist: arrows only embed into designated sticky surfaces—and Heavy Arrows on `PressurePlate`—while deflecting off and vanishing on all other surfaces. Stuck arrows ride moving sticky platforms cleanly.)</span>
  - Arrows bounce (ricochet) off dedicated surfaces<span style="color:#c62828;">, including both static `ArrowReflectiveSurface` and player/trigger-rotatable `RotatableMirror` objects (reflected live in aim trajectory dots).</span>
  - Arrows can activate triggers (switches) requiring a hit from a single player or simultaneous/sequential hits from both players.
  - <span style="color:#c62828;">**5 Arrow Types (`PlayerArrowShooter`, `ArrowProjectile`):** Standard, Heavy (depresses `PressurePlate`, resists wind), Grapple (pulls shooter with rope visual), Armor-Piercing (faster, pierces walls/enemies), and Fire (ignites `FlammableObject` barriers). Includes 360° analog aiming on controllers, live wind-curved trajectory dots, and optional bow-draw stamina.</span>
- **Environmental Interactions:** Functional sliding doors and moving platforms.
  - <span style="color:#c62828;">**Breakable Walls (`BreakableWall`):** Solid walls shattered by a dashing player (optional Inspector toggle for Heavy/Armor-Piercing arrows) for Metroidvania shortcuts and hidden rooms.</span>
  - <span style="color:#c62828;">**Rotatable Mirrors (`RotatableMirror`):** Rotate smoothly by `45°` (or custom snap angles) via `IInteractable` or `ITriggerable`.</span>
  - <span style="color:#c62828;">**Modular Wind Zones & Generators (`WindZone2D`, `WindGenerator`):** Directional airflow pushing players (Dash cuts through) and curving flying arrows + trajectory dots. Generators support `AlwaysOn`, `TriggerOnly`, and `Pulsed` (Idle → Telegraph → Blow) cycles with reusable `TriggerSingleGust()` API for future wind-using enemies.</span>
  - <span style="color:#c62828;">**Character-Specific Phase Blocks & Barriers (`PlayerPhaseBlock`):** Kuro-only / Shiro-only walkable platforms (`PlatformForTarget`) and one-player collision barriers (`PassThroughForTarget` / `BlockTargetOnly`), swappable via `ITriggerable`.</span>
  - <span style="color:#c62828;">**Jump Boost / Jump Pads (`JumpPad`):** Spring launchpads (vertical or angled) that launch players high, reset air abilities/wall-jump lock, and support `ITriggerable`.</span>
  - <span style="color:#c62828;">**One-Way Platforms (`OneWayPlatform`):** Auto-configured `PlatformEffector2D` platforms letting players jump cleanly through from underneath without head-bonking, optionally drop down (`S` / `Down Arrow` / Stick Down), and shoot arrows upward through the underside.</span>
  - <span style="color:#c62828;">**Interactive Levers (`InteractableSwitch`), Pressure Plates (`PressurePlate`), Flammable Barriers (`FlammableObject`), Trajectory/Ricochet-Locked Arrow Targets (`ArrowToggleTrigger` with `requireTrajectoryAim` + `requireRicochetBounce` to prevent blind or direct-shot cheesing), and Co-op Safe Ability Shrines (`AbilityShrine` with `requireBothPlayersNearby` detection range so neither cat can be trapped behind closing shrine doors).**</span>
- **Economy / Collectibles:** Coin collection system <span style="color:#c62828;">(`CoinPickup` / `WispCoin` with optional P1/P2 player filter, trigger activation, and timed `workingTime`).</span>
- <span style="color:#c62828;">**Cooperative Revive & Checkpoint System (`PlayerVitals`, `Checkpoint`, `HazardZone`):** Losing all HP while the partner is alive puts the player into a 10s **Downed** state (world countdown bar + HUD status); the partner revives them with 50% HP via Interact (`E`/`Enter`/`Y`). Timeout, both players downed, or an `instantKill` hazard resets **both players** to the active checkpoint with clean state reset.</span>
- <span style="color:#c62828;">**Dynamic Co-op Camera (`CoopSplitScreenCamera`, `DynamicSplitScreen.shader`, `CameraLockZone`):** Tuned between *Celeste* and *Hollow Knight* (`minOrthoSize = 6.8`, `maxOrthoSize = 9.5`, `splitOrthoSize = 6.8`, `zoomPadding = 3.5`) for clear room framing and bow-aiming sightlines, with Aim & Movement Look-Ahead (`aimLookAheadDistance = 1.6`, `moveLookAheadX = 0.75`), frame-rate-independent exponential smoothing, **zero-jump seamless `_splitBlend` split-screen transitions** (sub-cameras start from the exact shared camera frame and glide smoothly apart/together while fading the divider line), boss/puzzle room lock zones, and screen shake.</span>
- <span style="color:#c62828;">**Enemies Implemented (`IDamageable` + Hollow Knight Checkpoint Respawn):** `PatrolEnemy` (standard ground patroller with A/B points and ledge turn-around), `FlyingEnemy` (2D aerial patroller ignoring platforms with hover bobbing), and `ShieldedEnemy` (Patrol → Prepare `!` → Charge → Return AI with frontal directional shield blocking `0 dmg` from front). All three subscribe to `Checkpoint.OnAllPlayersRespawnedAtCheckpoint` so defeated regular enemies respawn cleanly on team reset while permanent world progression (shrines, coins, opened doors, defeated boss) is preserved.</span>
- <span style="color:#c62828;">**Cooperative Boss Implemented — *Twin-Phase Chimera* (`TwinPhaseBoss`, `GroundSpikeHazard`, `BossProjectile`, `BossHealthBarUI`):** Located inside the expanded `18.7 × 8.3` Boss Arena (`BossArena_CameraLockZone` positioned cleanly past the doorway + full-height solid `BossArena_EntranceGate` with `workingTime = 0` that seals the arena on fight start + outside `BossArena_Checkpoint` + 4 Kuro/Shiro phase platforms + 2 side `StickySurface` strips). Strictly triggers **only when both players enter the arena** (arrows fired from outside are blocked). Uses a player-colored Polarity Shield (Kuro P1 blue vs. Shiro P2 gold — no separate weak point required): only the matching cat deals damage while the other cat dodges attacks. Spawns erupting `GroundSpikeHazard` pillars targeting the non-attacking player (and full-floor waves in Phase 2 below 50% HP) with non-invasive diegetic telegraphing (glowing floor crack + rising dust/spark particles + trembling spike tip for `0.95s` before eruption), plus slow `BossProjectile` energy orbs to keep upper-platform players moving. Automatically resets cleanly on team wipe/checkpoint respawn (`Checkpoint.OnAllPlayersRespawnedAtCheckpoint`), switches music via `AudioManager.PlayBossMusic()`, and displays a bottom-screen `BossHealthBarUI` with live polarity badge.</span>
- <span style="color:#c62828;">**Solo Developer Testing Toolkit (`SoloDevTester`):** Toggleable via `F1` (or Pause Menu; auto-disabled in Release builds unless enabled). Lets a solo developer test all co-op mechanics comfortably: `Tab` switches active control between Kuro and Shiro on a single WASD/Pad setup, `F2` toggles AI Partner Auto-Follow (with smart ledge hops & catch-up warp), `F3` teleports the inactive partner beside you, `F4` syncs both cats together, `F5` warps both to the Boss Arena entrance, `F6` toggles God Mode, `F7` triggers a Downed Revive test, and `F8` unlocks all abilities/arrows.</span>
- <span style="color:#c62828;">**Audio System (`AudioManager`):** Centralized SFX pool (12 channels, pitch jitter), exploration/boss music crossfade, persistent Master/SFX/Music volumes, custom `AudioClip` Inspector slots, and procedural retro fallback synthesis so all 25 gameplay events have immediate sound.</span>
- <span style="color:#c62828;">**Main Menu, Control Selection & LAN Hook (`MainMenuController`, `CoopSessionConfig`):** Start menu supporting Shared Keyboard, Keyboard + Gamepad (with P1/P2 role swap), Two Gamepads (live controller counter), audio controls, and a LAN Co-op Host/Join panel backed by the `ICoopNetworkTransport` interface for future online/LAN networking.</span>
- <span style="color:#c62828;">**Metroidvania World Map with Fog of War (`WorldMapUI`, `MapRoomZone`):** Toggled anytime via `M`, Gamepad `Select/Back`, or the Pause Menu (`World Map (M)`). Uses strictly **no room-name text labels** — instead distinguishes zones purely by color-coded borders/fills (distinct crimson border for Boss Arenas, teal for Hub, gold for Secret Rooms, green for Biome 1 Courtyard, emerald for Biome 2 Gate) and crisp symbols (Checkpoint, Shrine, Future Shop Alcove, Boss), plus live Kuro/Shiro position dots. Undiscovered rooms stay hidden behind Fog of War until entered by either player. Includes a `customMapBackground` texture slot so the vector overlay can be swapped cleanly for hand-painted map art later.</span>

### 4.2. Planned Systems (Requiring Implementation)

**Camera System (Dynamic Co-op Camera / Split-Screen)** <span style="color:#c62828;">*(Status: Implemented in Section 4.1)*</span>
- **Goal:** Ensure constant visibility of both players and key puzzle elements without restricting exploration freedom.
- **Design Assumptions:**
  - **Default Mode (Shared Screen):** The camera smoothly tracks the midpoint between the two players, dynamically adjusting the zoom level based on the distance separating the characters.
  - **Split Mode (Dynamic Split-Screen):** When players move apart beyond a set threshold (maximum camera zoom-out), the screen smoothly splits into two independent views (e.g., a dividing line adapting to the angle between players, or a classic vertical/horizontal split).
  - **Exceptions:** During boss fights and inside enclosed puzzle rooms, the camera may lock onto a fixed frame encompassing the entire arena.

**Enemies and Bosses**
- **Regular Enemies:** <span style="color:#c62828;">*(Basic & Enhanced archetypes implemented in 4.1)*</span>
  - **Basic Archetypes:**
    - Standard enemy patrolling between designated points. <span style="color:#c62828;">*(Implemented: `PatrolEnemy`)*</span>
    - Flying enemy patrolling between designated points while ignoring platforms. <span style="color:#c62828;">*(Implemented: `FlyingEnemy`)*</span>
  - **Enhanced Enemies:**
    - Enemy armored on one side; can be attacked from behind. Aggros onto the first player spotted and moves toward them. Patrols idly between designated points. <span style="color:#c62828;">*(Implemented: `ShieldedEnemy`)*</span>
    - <span style="color:#c62828;">*Proposed New Enemy — Wind Spirit / Gale Imp:* Reuses `WindGenerator` + `WindZone2D` to telegraph and fire directional gusts that disrupt jumps and curve arrows.</span>
- **Bosses:**
  - Unique encounters crowning key sections of the map.
  - Each boss features an individual set of attacks (patterns) and a mechanic requiring cooperation (e.g., stunning the boss requires simultaneously hitting two weak points or using arrows as platforms to reach a weak spot at the top of the arena).
  - <span style="color:#c62828;">**First Boss Implemented:** *Twin-Phase Chimera* (Polarity Shield Boss with diegetic-telegraph ground spikes, Kuro/Shiro role-switching, Phase 2 spike waves & energy orbs, `BossHealthBarUI`, and auto-resetting arena — see Section 4.1).</span>
  - <span style="color:#c62828;">**Future Boss Concepts (for later biomes):** (1) *The Mirror Aegis Sentinel* (rotatable mirror ricochet boss), (2) *Tempest Owl Matriarch* (flying `WindGenerator` gust + dual-totem boss), (3) *The Furnace Warden* (Heavy Arrow pressure-plate + Dash-breakable shield boss).</span>

**Progression and Ability Unlock System (Metroidvania)** <span style="color:#c62828;">*(Core Shrines, Abilities & Fog-of-War World Map implemented; JSON Save/Load & Noita-style Shop planned)*</span>
- **Goal:** Grant access to previously blocked areas (gatekeeping) and deepen puzzle-solving and combat capabilities.
- **Unlock Method:** Defeating a boss or discovering a special shrine/artifact in the game world.
- **Abilities:**
  - **Dash:** Allows players to cross wide chasms or dodge boss attacks <span style="color:#c62828;">and shatter `BreakableWall` shortcuts</span>.
  - **Double Jump and Wall Jump:** Increases vertical exploration potential when combined with arrows.
  - **Arrow Modifications:** E.g., heavy arrow (depresses pressure plates), grappling/rope arrow, armor-piercing arrow, fire arrow.
- <span style="color:#c62828;">**In-World Diegetic Shop (Noita-style — Planned, not yet implemented):** Rather than opening a UI shop menu, upgrades and items sit physically on world pedestals (e.g., inside safe rooms near Checkpoints). Approaching a pedestal shows its price and description via `InteractionPromptUI` (e.g., `[E] Buy +1 Max Arrows (15 Coins)`), and pressing Interact immediately purchases and equips the upgrade if the team has enough shared `WispCoins`.</span>
- <span style="color:#c62828;">**Online / LAN Co-op (Planned):** Wire a networking library (Unity Netcode for GameObjects / Mirror / FishNet) into `CoopSessionConfig.RegisteredNetworkTransport` using the existing Main Menu Host/Join LAN panel.</span>
- <span style="color:#c62828;">**Save/Load Persistence (Planned):** JSON persistence across game restarts for unlocked abilities, broken walls, coins, defeated bosses, and discovered `MapRoomZone` Fog-of-War states.</span>

## 5. Controls (Control Scheme Table)
The project assumes full support for two players playing simultaneously on a single keyboard (shared keyboard) as well as alternative controller support<span style="color:#c62828;"> (selectable in the Main Menu: Shared Keyboard, Keyboard + 1 Controller with P1/P2 swap, or 2 Controllers)</span>.

| Action | Player 1 (Keyboard – Left Side) | Player 2 (Keyboard – Right Side) | <span style="color:#c62828;">Controller (Xbox / PlayStation)</span> |
|---|---|---|---|
| **Movement (Left / Right)** | A / D | Left Arrow / Right Arrow | <span style="color:#c62828;">Left Stick / D-Pad</span> |
| **Jump** | W | Up Arrow | <span style="color:#c62828;">A / Cross</span> |
| **Aiming** | W / S / A / D (while aiming) | Up Arrow / Down Arrow / Left Arrow / Right Arrow | <span style="color:#c62828;">Right Stick (360° priority) or Left Stick / D-Pad</span> |
| **Bow Shot** | Space | Right Shift | <span style="color:#c62828;">RT (R2) or X / Square</span> |
| **Special Ability** | Shift | Right Ctrl | <span style="color:#c62828;">B / Circle or LT (L2)</span> |
| **Pause** | ESC (Pause) | ESC (Pause) | <span style="color:#c62828;">Start / Options (B / Circle to resume)</span> |
| **Interact** | E | Enter | <span style="color:#c62828;">Y / Triangle (also Revive & Cycle Arrow)</span> |
| <span style="color:#c62828;">**Quick-Switch Arrow**</span> | <span style="color:#c62828;">E (when away from interactables)</span> | <span style="color:#c62828;">Enter (when away from interactables)</span> | <span style="color:#c62828;">LB (L1) / RB (R1)</span> |
| <span style="color:#c62828;">**World Map**</span> | <span style="color:#c62828;">M</span> | <span style="color:#c62828;">M</span> | <span style="color:#c62828;">Select / Back (View)</span> |

## 6. Game World and Level Design
- **World Structure:** An interconnected Metroidvania-style map divided into thematic biomes/zones. No traditional split into separate, disconnected levels—players transition seamlessly between areas while unlocking shortcuts.
- **Level Design Philosophy:**
  - **Logic Puzzles:** Designed around role symmetry and asymmetry. Arrow-activated triggers, platforms requiring a boost off a partner's arrow, and ricochet walls to bypass obstacles<span style="color:#c62828;">, expanded with Kuro/Shiro phase blocks, rotatable mirrors, wind generators, jump pads, interactive levers, and Dash-breakable walls</span>.
  - **Rewarding Exploration:** Hidden passages and optional platforming sections containing coins or shortcuts.
  - **Visual Readability:** Walls where arrows can stick, reflective (ricochet) surfaces, and neutral surfaces must be clearly distinguishable visually (by color, texture, or outline).
    - <span style="color:#c62828;">*Color Key in Prototype:* Sticky Surface = warm wood/cork brown; Neutral Surface = dark cool slate; Reflective / Rotatable Mirror = bright cyan; Flammable Barrier = burnt orange; Breakable Wall = cracked stone brown; Kuro Phase Platform/Barrier = charcoal / translucent blue; Shiro Phase Platform/Barrier = ivory / translucent gold; Jump Pad = spring lime green; Wind Zone = translucent sky blue + streak particles (amber telegraph).</span>
- *[To be completed: division into zones/biomes, visual description of the environment, placement of save points (checkpoints)].*
  - <span style="color:#c62828;">**Implemented Biome 1 Vertical Slice — *Sunlit Courtyard* (`Assets/Scenes/WorldMap.unity`):** Single continuous Metroidvania scene designed to host all future biomes seamlessly (`SampleScene.unity` remains preserved as a test playground). Built on Unity `Grid` + `Tilemap` + `CompositeCollider2D` using a crisp `32×32` sliced green grass/stone tileset (`Assets/Tiles/Biome1/`) and `Normal BG` sky/tree layers.</span>
    - <span style="color:#c62828;">**10-Room Hollow Knight Loop & Progression (No Dash in Biome 1):** Both Kuro & Shiro start completely bare (**Jump + Standard Arrow only**). (1) **Courtyard Hub** (`Checkpoint_Hub`, `OneWayPlatform` + `StickySurface` intro, reserved empty alcove for the future *Noita*-style shop, and a high Double-Jump ceiling shaft teasing Biome 2) → (2) **Mirror & Arrow Gallery** (`RotatableMirror`, `ArrowToggleTrigger`, `PatrolEnemy`, `DualPlayerArrowTrigger`) → (2B) **Courtyard Crossing** (spikes + `StickySurface` bonus coins + `PatrolEnemy`) → (3) **Wall Jump Shrine Chamber** (approaching `WallJumpShrine` activates anti-softlock `Checkpoint_Shrine`; claiming **Wall Jump** closes `ShrineDoor_Back` behind the players and opens `ShrineDoor_Forward` ahead so the **only open path leads forward to the Boss**) → (4) **Climbing Shaft** (alternating 5-tile Wall Jump chimney + `StickySurface` perches) + hidden (4B) **Secret Coin Cavern** (shared & Kuro/Shiro-only `WispCoins`) → (5) **Twilight Split Chamber** (`Checkpoint_Split`, `JumpPad`, `KuroPlatform`/`ShiroPlatform`, `KuroBarrier`/`ShiroBarrier`, `InteractiveLever`, `FlyingEnemy`) → (6) **Guarded Antechamber** (`ShieldedEnemy`, updraft `WindGenerator` over `KillZone`, `BossArena_Checkpoint`) → (7) **Boss Arena (*Twin-Phase Chimera*)** (`BossArena_EntranceGate` + `BossArena_CameraLockZone`; defeating the boss spawns the **Double Jump Shrine**, opens `BossReturnShortcutDoor` straight back into the Hub, and re-opens `ShrineDoor_Back`) → (9) **Upper Courtyard Ascent** (climbed above the Hub using **Double Jump + Wall Jump** to reach the sealed `Biome2_Gate` monument).</span>
  - <span style="color:#c62828;">*Planned Future Biomes (expanding directly inside `WorldMap.unity`):* (2) Whispering Windmill Spires (Dash unlock, `BreakableWall` shortcuts, wind generators, rotatable mirrors, flying enemies), (3) Twilight Catacombs (special arrow shrines, deep Kuro/Shiro phase splits, shielded enemies, Noita-style safe room shop), (4) Ember Foundry (flammable barriers, combined puzzle gauntlets, final co-op boss arena).</span>

## 7. User Interface (UI) and UX
- **UI Design Goals:** Minimalism and maximum readability during dynamic co-op gameplay. The interface must not obscure on-screen action, especially when the camera is zoomed out or in split-screen mode.
- **HUD Elements:**
  - Health and stamina bars for both players (placed in opposite top corners of the screen: top-left for Player 1, top-right for Player 2)<span style="color:#c62828;">, plus live `DOWNED` countdown status and `[PAD]` badge when using a controller</span>.
  - Shared coin counter.
  - Icons <span style="color:#c62828;">/ tags</span> for unlocked active abilities <span style="color:#c62828;">and active arrow type</span>.
  - **Diegetic Indicators (in-world):** Bow draw visualization, trigger activation feedback (e.g., a crystal/switch changing color when hit by an arrow), <span style="color:#c62828;">floating `[E]`/`[Enter]`/`[Y]` `InteractionPromptUI` above nearby interactables, prototype `WorldObjectLabel` badges above all 29 interactive prefabs & landmarks (auto-detecting component type, split-screen safe, cluster-deduplicated, toggleable globally via `F9` or Pause Menu), downed revive countdown bar, animated lever handles, enemy `!` prepare indicators, rotating boss polarity aura ring, floor crack + rising dust/spark telegraph for erupting ground spikes,</span> and a boss health bar at the bottom of the screen during encounters <span style="color:#c62828;">(`BossHealthBarUI`, implemented with live Kuro/Shiro shield badge and delayed damage trail)</span>.
- **User Flow:** Main Menu (control configuration selection: shared keyboard / <span style="color:#c62828;">keyboard+pad / two</span> controllers <span style="color:#c62828;">/ LAN Co-op panel & audio volume</span>) → Gameplay → Pause Menu (settings, <span style="color:#c62828;">SFX volume, Main Menu return,</span> Metroidvania world map, return to checkpoint).

## 8. Player Experience (UX)
- **Learning and Difficulty Curve:** The game introduces mechanics gradually—from simple single-player puzzles (learning arrow sticking and ricochets), through demanding cooperative brainteasers, to complex platforming sections and boss fights.
- **Player-to-Player Communication:** Puzzle design is intended to naturally encourage players sitting side by side to talk, plan move sequences, and experiment together with arrow physics.
- **Frustration vs. Satisfaction Balance:** Frequent checkpoints before difficult platforming sections<span style="color:#c62828;">, a 10-second cooperative Revive window,</span> and no excessive penalties for failed puzzle attempts.

## 9. Audiovisual Direction (Art & Audio Direction)
- **Art Style:** 64x64 Pixel Art
- **Key Visual Guidelines:** High contrast between the background, interactive elements (triggers, platforms, ricochet walls), and player characters. Each of the two heroes must have a distinctly recognizable silhouette and color palette to prevent losing track of them during fast-paced action. <span style="color:#c62828;">Enhanced with foot-anchored Squash & Stretch, procedural pixel particles, Hitstop freeze-frames, and micro Camera Shake.</span>
- **Audio Direction:**
  - Clear sound effects (SFX) communicating gameplay states: the thud of an arrow embedding into a wall, the metallic clang of a ricochet, the click of an activated trigger, and audio cues for boss attacks. <span style="color:#c62828;">*(Implemented via `AudioManager` with 25 SFX slots + procedural retro fallbacks ready for custom `.wav`/`.ogg` replacement.)*</span>
  - Pacing-matched soundtrack—calmer and mysterious during puzzle-solving and exploration, dynamic during boss battles <span style="color:#c62828;">*(implemented via dual-source smooth crossfade in `AudioManager.PlayExplorationMusic()` / `PlayBossMusic()`)*.</span>

## <span style="color:#c62828;">10. Technical Documentation – Prefab Catalog (`Assets/Prefabs/`)</span>
<span style="color:#c62828;">All reusable gameplay, level-design, enemy, and core system objects are packaged as prefabs and organized into 8 semantic folders under `Assets/Prefabs/` to streamline future level building. All 29 interactive, surface, mechanism, enemy, hazard, and progression prefabs include `WorldObjectLabel` for instant prototype readability (toggleable via `F9` or Pause Menu).</span>

### <span style="color:#c62828;">10.1. `Core/` (Scene Foundations & Player Characters)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Key Script(s)</span> | <span style="color:#c62828;">Usage & Level Design Role</span> |
|---|---|---|
| <span style="color:#c62828;">`Player1_Kuro.prefab`</span> | <span style="color:#c62828;">`PlayerController`, `PlayerArrowShooter`, `PlayerVitals`, `PlayerJuiceVisuals`, `InteractionPromptUI`</span> | <span style="color:#c62828;">Playable Player 1 (Black Cat – Kuro). Drop into any new scene; defaults to WASD / Gamepad #1 and `playerNumber = 1`.</span> |
| <span style="color:#c62828;">`Player2_Shiro.prefab`</span> | <span style="color:#c62828;">`PlayerController`, `PlayerArrowShooter`, `PlayerVitals`, `PlayerJuiceVisuals`, `InteractionPromptUI`</span> | <span style="color:#c62828;">Playable Player 2 (White Cat – Shiro). Defaults to Arrow Keys / Gamepad #2 and `playerNumber = 2`.</span> |
| <span style="color:#c62828;">`CoopCamera.prefab`</span> | <span style="color:#c62828;">`CoopSplitScreenCamera`</span> | <span style="color:#c62828;">Main 2D URP camera with dynamic midpoint zoom, angled split-screen shader, `CameraLockZone` support, and screen shake.</span> |
| <span style="color:#c62828;">`GameSystemsUI.prefab`</span> | <span style="color:#c62828;">`CoopHUD`, `PauseMenuController`, `MainMenuController`, `WorldMapUI`, `AudioManager`, `HitstopManager`, `BossHealthBarUI`, `SoloDevTester`</span> | <span style="color:#c62828;">All-in-one HUD, Menu, Fog-of-War World Map, Audio, Hitstop, Boss Bar, and Solo Dev Test toolkit object — drop once per playable scene.</span> |
| <span style="color:#c62828;">`CameraLockZone.prefab`</span> | <span style="color:#c62828;">`CameraLockZone`</span> | <span style="color:#c62828;">Trigger box that locks camera framing for enclosed puzzle rooms or boss arenas (configurable `lockedOrthoSize` & `requireBothPlayers`).</span> |
| <span style="color:#c62828;">`MapRoomZone.prefab`</span> | <span style="color:#c62828;">`MapRoomZone`</span> | <span style="color:#c62828;">Trigger box defining one Metroidvania room on `WorldMapUI` (Fog of War reveal on entry, color-coded `RoomType`, icons for Checkpoint/Shrine/Shop/Boss, no room text names).</span> |

### <span style="color:#c62828;">10.2. `Enemies/` (Combat & Boss Encounters)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Key Script(s)</span> | <span style="color:#c62828;">Usage & Level Design Role</span> |
|---|---|---|
| <span style="color:#c62828;">`PatrolEnemy.prefab`</span> | <span style="color:#c62828;">`PatrolEnemy`</span> | <span style="color:#c62828;">Standard ground enemy patrolling A ↔ B, turning at walls/ledges, vulnerable from all sides (`IDamageable`).</span> |
| <span style="color:#c62828;">`FlyingEnemy.prefab`</span> | <span style="color:#c62828;">`FlyingEnemy`</span> | <span style="color:#c62828;">Aerial patroller moving in 2D between points A ↔ B while ignoring platforms/gravity, with hover bobbing.</span> |
| <span style="color:#c62828;">`ShieldedEnemy.prefab`</span> | <span style="color:#c62828;">`ShieldedEnemy`</span> | <span style="color:#c62828;">Armored enemy with directional front shield (`0 dmg` front, full dmg back), Patrol → Prepare `!` → Charge → Return AI.</span> |
| <span style="color:#c62828;">`TwinPhaseBoss.prefab`</span> | <span style="color:#c62828;">`TwinPhaseBoss`</span> | <span style="color:#c62828;">Kuro/Shiro Polarity Shield Boss with diegetic-telegraph ground spikes, Phase 2 spike waves & orbs, entrance gate lock, and auto-reset.</span> |

### <span style="color:#c62828;">10.3. `Surfaces/` (Arrow & Movement Environment Walls)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Key Script(s)</span> | <span style="color:#c62828;">Usage & Level Design Role</span> |
|---|---|---|
| <span style="color:#c62828;">`StickySurface.prefab`</span> | <span style="color:#c62828;">`ArrowStickySurface`</span> | <span style="color:#c62828;">Warm wood/cork wall where arrows CAN embed and remain as one-way stepping platforms.</span> |
| <span style="color:#c62828;">`NeutralWall.prefab`</span> | <span style="color:#c62828;">`NeutralSurface`</span> | <span style="color:#c62828;">Dark slate non-stick wall; arrows deflect off, with optional `canBePierced` rule for Armor-Piercing arrows.</span> |
| <span style="color:#c62828;">`BreakableWall.prefab`</span> | <span style="color:#c62828;">`BreakableWall`</span> | <span style="color:#c62828;">Cracked wall shattered by a player's Dash (optional Heavy/AP arrow toggles) to hide Metroidvania secrets and shortcuts.</span> |
| <span style="color:#c62828;">`FlammableBarrier.prefab`</span> | <span style="color:#c62828;">`FlammableObject`</span> | <span style="color:#c62828;">Wooden/vine barricade that ignites and burns away when struck by a Fire Arrow.</span> |
| <span style="color:#c62828;">`ReflectiveSurface.prefab`</span> | <span style="color:#c62828;">`ArrowReflectiveSurface`</span> | <span style="color:#c62828;">Static cyan mirror bouncing flying arrows and reflecting aim trajectory dots.</span> |
| <span style="color:#c62828;">`RotatableMirror.prefab`</span> | <span style="color:#c62828;">`ArrowReflectiveSurface`, `RotatableMirror`</span> | <span style="color:#c62828;">Interactive cyan mirror players rotate by `45°` (or custom angles) via Interact or remote trigger for co-op ricochet puzzles.</span> |

### <span style="color:#c62828;">10.4. `PhaseBlocks/` (Asymmetrical Kuro & Shiro Blocks)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Key Script(s)</span> | <span style="color:#c62828;">Usage & Level Design Role</span> |
|---|---|---|
| <span style="color:#c62828;">`KuroPlatform.prefab`</span> | <span style="color:#c62828;">`PlayerPhaseBlock`</span> | <span style="color:#c62828;">Walkable solid platform ONLY for Player 1 (Kuro); Shiro falls right through. Swappable via `ITriggerable`.</span> |
| <span style="color:#c62828;">`ShiroPlatform.prefab`</span> | <span style="color:#c62828;">`PlayerPhaseBlock`</span> | <span style="color:#c62828;">Walkable solid platform ONLY for Player 2 (Shiro); Kuro falls right through. Swappable via `ITriggerable`.</span> |
| <span style="color:#c62828;">`KuroBarrier.prefab`</span> | <span style="color:#c62828;">`PlayerPhaseBlock`</span> | <span style="color:#c62828;">Translucent blue collision barrier that lets Kuro pass freely while blocking Shiro's path.</span> |
| <span style="color:#c62828;">`ShiroBarrier.prefab`</span> | <span style="color:#c62828;">`PlayerPhaseBlock`</span> | <span style="color:#c62828;">Translucent gold collision barrier that lets Shiro pass freely while blocking Kuro's path.</span> |

### <span style="color:#c62828;">10.5. `Triggers/` (Switches, Plates & Arrow Targets)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Key Script(s)</span> | <span style="color:#c62828;">Usage & Level Design Role</span> |
|---|---|---|
| <span style="color:#c62828;">`InteractiveLever.prefab`</span> | <span style="color:#c62828;">`InteractableSwitch`</span> | <span style="color:#c62828;">Physical animated lever toggled via Interact (`E`/`Enter`/`Y`); supports one-shot and timed auto-reset; drives any `ITriggerable`.</span> |
| <span style="color:#c62828;">`PressurePlate.prefab`</span> | <span style="color:#c62828;">`PressurePlate`</span> | <span style="color:#c62828;">Weight-sensitive floor plate (`requiredWeight = 1.2` default: needs both players or 1 Heavy Arrow).</span> |
| <span style="color:#c62828;">`ArrowToggleTrigger.prefab`</span> | <span style="color:#c62828;">`ArrowToggleTrigger`</span> | <span style="color:#c62828;">Shootable target toggling linked doors/platforms; enforces `requireTrajectoryAim` (prevents blind tap-shots without trajectory) and optional `requireRicochetBounce` (mirror puzzle lock).</span> |
| <span style="color:#c62828;">`DualPlayerArrowTrigger.prefab`</span> | <span style="color:#c62828;">`DualPlayerArrowTrigger`</span> | <span style="color:#c62828;">Co-op target requiring hits from BOTH Kuro and Shiro (optionally within a simultaneous time window).</span> |

### <span style="color:#c62828;">10.6. `Mechanisms/` (Doors, Platforms, Springs & Wind)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Key Script(s)</span> | <span style="color:#c62828;">Usage & Level Design Role</span> |
|---|---|---|
| <span style="color:#c62828;">`MovingPlatform.prefab`</span> | <span style="color:#c62828;">`MovingPlatform`</span> | <span style="color:#c62828;">Kinematic ping-pong platform carrying players (and stuck arrows if `ArrowStickySurface` is added); supports `workingTime` & triggers.</span> |
| <span style="color:#c62828;">`OneWayPlatform.prefab`</span> | <span style="color:#c62828;">`OneWayPlatform`, `PlatformEffector2D`</span> | <span style="color:#c62828;">Jump-through-from-below platform (no head-bonk) with optional Down drop-through and upward arrow pass-through; composable with `PlayerPhaseBlock` and `MovingPlatform`.</span> |
| <span style="color:#c62828;">`VerticalDoor.prefab`</span> | <span style="color:#c62828;">`VerticalDoor`</span> | <span style="color:#c62828;">Sliding gate controlled by triggers, proximity, or loops; supports `startOpen` (for Boss Arena entrance gates & Shrine lock-behind doors) and `workingTime = 0` permanent seals.</span> |
| <span style="color:#c62828;">`JumpPad.prefab`</span> | <span style="color:#c62828;">`JumpPad`</span> | <span style="color:#c62828;">Spring jump-boost pad launching players along `transform.up`, resetting air abilities/wall-jump lock; toggleable via `ITriggerable`.</span> |
| <span style="color:#c62828;">`WindGenerator.prefab`</span> | <span style="color:#c62828;">`WindGenerator` + child `WindZone2D`</span> | <span style="color:#c62828;">Modular wind blower with `AlwaysOn`, `TriggerOnly`, and `Pulsed` (Telegraph → Blow) modes; reusable for future wind enemies.</span> |
| <span style="color:#c62828;">`WindZone.prefab`</span> | <span style="color:#c62828;">`WindZone2D`</span> | <span style="color:#c62828;">Standalone directional airflow volume pushing players (Dash bypasses) and curving flying arrows + aim trajectory dots.</span> |

### <span style="color:#c62828;">10.7. `Hazards/` (Traps & Kill Zones)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Key Script(s)</span> | <span style="color:#c62828;">Usage & Level Design Role</span> |
|---|---|---|
| <span style="color:#c62828;">`HazardSpikes.prefab`</span> | <span style="color:#c62828;">`HazardZone`</span> | <span style="color:#c62828;">Static environmental spikes dealing contact damage and knockback (can also be configured to respawn on hit).</span> |
| <span style="color:#c62828;">`GroundSpikeTrap.prefab`</span> | <span style="color:#c62828;">`GroundSpikeHazard`</span> | <span style="color:#c62828;">Erupting floor spike trap with non-invasive diegetic telegraph (floor crack glow + rising dust/sparks + trembling tip).</span> |
| <span style="color:#c62828;">`KillZone.prefab`</span> | <span style="color:#c62828;">`HazardZone` (`instantKill = true`)</span> | <span style="color:#c62828;">Bottomless pit / lava volume placed below levels to instantly reset both players to the active Checkpoint.</span> |

### <span style="color:#c62828;">10.8. `Progression/` (Checkpoints, Unlocks & Collectibles)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Key Script(s)</span> | <span style="color:#c62828;">Usage & Level Design Role</span> |
|---|---|---|
| <span style="color:#c62828;">`Checkpoint.prefab`</span> | <span style="color:#c62828;">`Checkpoint`</span> | <span style="color:#c62828;">Campfire save point updating shared co-op respawn position (with side spacing), healing players, and broadcasting arena resets.</span> |
| <span style="color:#c62828;">`AbilityShrine.prefab`</span> | <span style="color:#c62828;">`AbilityShrine`</span> | <span style="color:#c62828;">Metroidvania artifact unlocking movement abilities (Dash, Double Jump, Wall Jump) or special arrows; supports `requireBothPlayersNearby` (`bothPlayersRange`) to prevent locking a partner behind closed doors.</span> |
| <span style="color:#c62828;">`WispCoin.prefab`</span> | <span style="color:#c62828;">`CoinPickup`</span> | <span style="color:#c62828;">Animated collectible currency supporting shared or P1/P2-only collection, timed `workingTime`, and trigger spawning.</span> |

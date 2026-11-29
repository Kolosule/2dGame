# Fog of War (line of sight)

Client-side fog of war for the local player. Walls and floors block sight. Areas you cannot see
are darkened, and enemies you cannot see are hidden. Presentation only: replication, Area of
Interest, AI and gameplay are unchanged. The dedicated server never runs it.

## Behavior

- **Who sees:** only the local player (no shared team vision). Sight is a 360° radius
  (default **20** units) from the center of the player's body collider. While dead, sight follows
  the camera as it glides to the respawn point.
- **What blocks sight:** colliders on the `Ground` layer (all `Floor (n)` walls and platforms in
  `Gameplay.unity`). Triggers and other layers never block.
- **Fog look:** everything outside the visibility polygon is covered by a dark overlay
  (`#050814`, alpha 0.85). Terrain stays faintly visible. The edge is soft: 0.6 units just past a
  wall surface, and 3 units at the end of the vision radius. The facing 0.35 units of a wall stays
  lit so platforms are not cut off at their edge.
- **Hidden when out of sight:** enemy-team players, AI enemies not on your team, enemy
  projectiles, and coins on the ground. A target counts as seen when its center, upper or lower
  body is within range and in line of sight. Once seen, it lingers for 0.15 s to avoid flicker at
  corners.
- **Never hidden:** you, your projectiles, teammates and their projectiles, and allied AI.
  Teammates outside your sight are drawn under the fog (dimmed), not removed. Flags and home bases
  are never hidden.
- **Always revealed:** enemy flag carriers, wherever they are.
- **Not hidden:** sounds. Positional audio from hidden enemies is still audible. Effects spawned as
  separate objects (impact bursts, damage numbers) are also not hidden.

## Implementation

| Piece | Location | Role |
| --- | --- | --- |
| `FogOfWarSystem` | `Assets/Scripts/FogOfWar/FogOfWarSystem.cs` | Scene component; per-frame vision, fog mesh, target hiding |
| `FogOfWarTarget` | `Assets/Scripts/FogOfWar/FogOfWarTarget.cs` | On player, enemy, projectile and coin prefabs; auto-detects its kind |
| `Game.FogOfWar.Vision` | `Assets/Scripts/FogOfWar/Vision/` | Physics2D line of sight (`LineOfSightCaster`) and the fog mesh (`FogMeshBuilder`) |
| `Game.FogOfWar.Core` | `Assets/Scripts/FogOfWar/Core/` | Engine-free rules: ray angles, fog ring, who may be hidden, linger, mesh topology |
| Installer | `Assets/Scripts/Editor/FogOfWarInstaller.cs` | **Tools > Fog of War > Install Into Gameplay** |
| Material | `Assets/Art/FogOfWar/FogOfWar.mat` | `Sprites/Default`, so the fog draws with vertex colors |

Each frame (`LateUpdate`, after the camera), the system casts 240 evenly spaced rays plus three
rays at every `Ground` corner within range. The visibility polygon is star-shaped around the
viewer, so the fog is drawn as one mesh of wedges from each ray's hit point out past the screen
corners. The fog renders on sorting layer `Default`, order **500**. That is above every world sprite
and marker (orders up to ~100) and below the screen-space HUD.

Targets are hidden with `Renderer.forceRenderingOff` on every child renderer. That flag is
separate from the `enabled`/color writes made by stealth fade, death dim, hit flash and the coin
aura, so those effects keep working while hidden and are correct when the target is revealed.
Child renderers are re-collected every frame while hidden, so ones created later (the coin
carrier's lazily built `CoinTrail` particles) are hidden too. Pooled objects un-hide themselves
when they are disabled.

## Setup

Already installed. To re-apply after adding a new player, enemy, projectile or coin prefab, or if
the scene object is deleted, run **Tools > Fog of War > Install Into Gameplay**. It is idempotent:
it creates the material if it is missing, adds `FogOfWarTarget` to every prefab whose root has
`PlayerTeamData`, `Enemy`, `Projectile` or `NetworkedCoinPickup`, and adds or refreshes one
`FogOfWarSystem` in `Gameplay.unity` with the `Ground` occluder layer. Batch:

```
Unity -batchmode -projectPath <project> -executeMethod FogOfWarInstaller.InstallBatch -quit
```

## Tuning (on the `FogOfWarSystem` object in `Gameplay.unity`)

| Field | Default | Notes |
| --- | --- | --- |
| `occluderMask` | Ground | Layers that block sight |
| `visionRadius` | 20 | Keep below `PlayerController.areaOfInterestRadius` (25) so targets you can see are replicated |
| `uniformRayCount` | 240 | Evenly spaced rays. Corner rays are added on top |
| `wallPenetration` | 0.35 | How much of a wall's facing side stays lit |
| `fogColor` | (0.02, 0.03, 0.08, 0.85) | Alpha controls how dark the fog is |
| `edgeFeather` / `rangeFeather` | 0.6 / 3 | Softness behind walls / at the vision radius |
| `sortingLayerName` / `sortingOrder` | Default / 500 | Must stay above world sprites |
| `revealLingerSeconds` | 0.15 | Anti-flicker after a target leaves sight |

## Verification

EditMode assembly `Game.FogOfWar.Tests`:

- `FogOfWarCoreTests`: ray angles, fog ring, hide rules, linger, mesh topology.
- `LineOfSightCasterTests`: Physics2D walls, layers, triggers, vision radius, corner rays and mesh
  vertices.
- `FogOfWarConfigurationTests`: every target prefab is wired, and `Gameplay.unity` has one
  configured system.
- `FogOfWarSimulationTests`: an offline Fusion runner with real prefabs behind and in front of a
  wall, plus headless suppression.

Manual two-peer check: one player on each team on different floors. Each should see the other only
when a straight line between them is clear of floors and walls. Teammates should stay visible
(dimmed) through walls. An enemy carrying your flag should stay visible everywhere. Coins and AI
should appear when you round a corner. Stealth fade, hit flash, the coin aura and death dim should
look normal when a hidden enemy comes back into view. The dedicated server log should show no fog
activity.

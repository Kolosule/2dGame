# Coin Carrier Aura

`Assets/Scripts/Player/PlayerPrefab.prefab` is already wired; no manual setup is required.
The root's `CoinCarrierAura` component drives the separate `CoinAura` child renderer.
It uses the existing soft radial `Assets/Sky/Textures/node_glow.png` sprite and
`SkyAlpha` sprite material, colored warm gold (`#FFC64B`), behind the body.
The child is centered on the body at `(0, -0.2, 0)`, with authored scale `(1.7, 1.7, 1)`.
Do not include this renderer in body tint, hit-flash, or stealth-fade targets.

## Growth and visibility

The effect uses replicated **TotalCoinValue**, including team value multipliers, not coin count.
Zero value is off; every positive value produces a faint halo. Normalize value against
the serialized cap (default **50**), clamp to 0-1, then blend the normalized value equally
with its square. This gently accelerating curve replaces the old 5/15/30 tiers.
At and above 50, the effect stays at maximum.

Intensity continuously interpolates alpha **0.25-0.7**, scale multiplier **1.2-1.9**
(relative to the child's authored size), and pulse frequency **0.8-2 Hz**.
Pulse depth is **20%**; accumulated phase prevents value changes from jumping the pulse.
Tune these fields on the prefab, not on spawned instances.

Every viewer sees the halo, except **stealth hides it for everyone**.
Deposit and death clear it when replicated carried value becomes zero.
The renderer stays hidden before Fusion spawning, after despawning, when the component
is disabled, and on dedicated servers. Per-frame reads of valid replicated state also
handle joining while another player already carries coins.

## High-value sparkle trail

At **50 or more carried value**, moving players leave sparse gold sparkles behind them
on every viewer. This is separate from the continuous halo: it adds no crown, burst,
sound, or gameplay effect.

The root component creates a client-only `CoinTrail` ParticleSystem once it first needs
to emit. It reuses the existing `star_dot.png` sparkle texture and a private copy of the
halo's sprite material, leaving shared sky/halo assets untouched. Particles stay in
world space, behind the body, with no collision or inherited velocity.

Prefab defaults are **6 particles per second**, **0.6-second lifetime**, and **0.2-unit
size**, with a hard cap of **12 live particles**. Alpha fades to zero over the lifetime.
Movement is measured from rendered position changes, not local input, so remote carriers
also leave trails. The emission clock spans unchanged render frames between physics/network
ticks, retaining at most one ready sparkle and emitting only when movement is observed.
Standing still emits nothing; resuming may emit one ready sparkle, never a catch-up burst.
Pauses or slow frames do not accumulate a catch-up burst; teleport-sized
jumps reset the trail rather than marking a path across the map.
Movement below 0.05 units/second is ignored; jumps over 2 units between samples clear
the trail and reset its movement baseline.

Stopping prevents new emission while existing sparkles fade naturally. Stealth, carried
value below 50, death, despawn, disabling the component, or headless presentation
**immediately clears all existing sparkles**. Hidden players must not leave a revealing trail.
The child and its owned material are cleaned up with the player.

## Verification

Run EditMode `AuraIntensityTests` and `CoinCarrierAuraConfigurationTests`.
The offline Fusion integration case
`DirectionalMeleeSimulationTests.CoinAuraUsesContinuousValueForLocalAndRemotePlayersAndRespectsStealth`
also covers spawned local/remote-player presentation, re-enabling with existing carried value,
and headless suppression without requiring a Photon connection.
In a two-peer session, compare values 0, 1, 10, 25, 50, and above 50; both peers should
see increasing brightness, size, and pulse speed, capped at 50. Crossing the former
5/15/30 boundaries must not jump. Check stealth on/off, deposit, death/respawn,
late joining with an existing carrier, and dedicated-server presentation suppression.
For the trail, check moving versus stationary at values 49, 50, and above. Existing particles
must remain in world space and fade after stopping, but disappear immediately on stealth,
death, or value loss. Check re-enable, teleport/respawn, and that headless players never
create a `CoinTrail` child.

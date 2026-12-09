# Respawn timer

Respawn delays grow as the match goes on. Points earned during the life that just ended shorten
the delay. The server computes the delay once, when the player dies, and it doesn't change while
they wait.

## Formula

```
base  = lerp(Start, End, progress)
total = Floor + (base - Floor) × e^(-lifePoints / Falloff)
```

- **progress** goes from 0 to 1 linearly across the Live phase, using the match time limit. It
  is 1 throughout Sudden Death. If the match has no time limit, the ramp uses
  `untimedRampMinutes` instead.
- **lifePoints** is the overall score earned since the player last spawned (kills, coins
  deposited, flag carry seconds and flag returns, with the scoreboard weights on
  `MatchStatsManager`). The death penalty isn't counted.
- The bonus only reduces the time above **Floor**. More points move the delay closer to the
  floor, but it never drops below it.

Pure logic: `Game.Match.Core.RespawnFormula` (tests in `Assets/Tests/EditMode/Match/RespawnFormulaTests.cs`).

## Tuning

These fields are on `PlayerStatsHandler` in `PlayerPrefab`.

| Field | Default | Meaning |
|---|---|---|
| `respawnStartSeconds` | 3 | Base delay when Live begins |
| `respawnEndSeconds` | 12 | Base delay at the end of Live and throughout Sudden Death |
| `respawnFloorSeconds` | 2 | Minimum delay |
| `lifePointsFalloff` | 30 | Points that cut the time above the floor to about 37% |
| `untimedRampMinutes` | 10 | Ramp length when the match has no time limit |

## Examples at Sudden Death (base 12s)

| Points this life | Respawn |
|---|---|
| 0 | 12.0s |
| 10 (1 kill) | 9.2s |
| 20 | 7.1s |
| 30 | 5.7s |

## Death screen

`RespawnCountdownDisplay` (built by **Tools ▸ HUD ▸ Rebuild Simple HUD**) shows
`RESPAWNING IN n` with the breakdown, for example `12.0s base - 3.8s life bonus`. The breakdown
is read from `PlayerStatsHandler.RespawnBaseSeconds` and `RespawnBonusSeconds`.

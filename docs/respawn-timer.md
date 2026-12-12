# Respawn timer

Respawn delays grow as the match goes on and with each earlier death. Points earned during the life that just ended shorten
the delay. The server computes the delay once, when the player dies, and it doesn't change while
they wait.

## Formula

```
base  = min(MaxBase, lerp(Start, End, progress) + PerDeath ? priorDeaths)
total = Floor + (base - Floor) × e^(-lifePoints / Falloff)
```

- **progress** goes from 0 to 1 linearly across the Live phase, using the match time limit. It
  is 1 throughout Sudden Death. If the match has no time limit, the ramp uses
  `untimedRampMinutes` instead.
- **priorDeaths** is the player's deaths this match before this one, so the first death adds
  nothing. Deaths restored after a reconnect still count. The total base, including match time,
  is capped at **MaxBase**.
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
| `respawnSecondsPerDeath` | 1 | Seconds added to the base per earlier death |
| `respawnMaxBaseSeconds` | 20 | Cap on the base (match time + deaths); 0 = no cap |

## Examples at Sudden Death (time base 12s)

| Points this life | First death | 4th death (+3s) | 9th+ death (capped at 20s) |
|---|---|---|---|
| 0 | 12.0s | 15.0s | 20.0s |
| 10 (1 kill) | 9.2s | 11.3s | 14.9s |
| 20 | 7.1s | 8.7s | 11.2s |
| 30 | 5.7s | 6.8s | 8.6s |

## Death screen

`RespawnCountdownDisplay` (built by **Tools ▸ HUD ▸ Rebuild Simple HUD**) shows
`RESPAWNING IN n` with the breakdown, for example `12.0s base + 3.0s deaths - 3.8s life bonus`.
The breakdown is read from `PlayerStatsHandler.RespawnTimeSeconds`, `RespawnDeathSeconds` and
`RespawnBonusSeconds`.

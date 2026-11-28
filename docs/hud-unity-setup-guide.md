# In-match HUD — setup guide

The in-match HUD in `Assets/Scenes/Gameplay.unity` is built by one editor tool. It replaces the
old `Tools ▸ Economy ▸ Build Economy HUD` and `Tools ▸ Match ▸ Build Results Panel` builders.

## Rebuild it

1. Open `Assets/Scenes/Gameplay.unity`.
2. Run **`Tools ▸ HUD ▸ Rebuild Simple HUD`**.
3. Save the scene (**Ctrl+S**).

The tool can be re-run and undone. It deletes the previous HUD objects (`HUD`, `ResultsPanel`, and
anything `MatchPhaseHud`, `CTFGameManager`, `PlayerHud` or `HudToastFeed` pointed at). It then
builds a fresh layout and wires every reference. It keeps the flag edge arrows and the scoreboard
component, and finishes by re-running `Tools ▸ Match ▸ Build Scoreboard Panel`.

Batchmode (no editor open on this project):

```
Unity.exe -batchmode -nographics -quit -projectPath <project> -executeMethod SimpleHudBuilder.BuildGameplaySceneBatch
```

## Layout (1920×1080 reference)

| Where | What it shows | Component |
|---|---|---|
| Top bar | `BLUE 12 │ 9:53 │ 7 RED` (team coins deposited, match clock) | `TeamScoreDisplay`, `MatchPhaseHud` |
| Under top bar | `TEAM COINS · FIRST FLAG CAPTURE WINS` (static) | — |
| Flag line | `YOUR FLAG: SAFE / STOLEN! / DROPPED` and `ENEMY FLAG: AT ENEMY BASE / YOU HAVE IT! / TEAMMATE HAS IT / DROPPED`, colour-coded | `FlagStatusDisplay` |
| Vanguard line | `TEAM VANGUARD LV 1 · YOU TAKE +3% DAMAGE HERE` | `TeamScoreDisplay` |
| Banner | Sudden Death (only in that phase) | `MatchPhaseHud` |
| Message lines | Flag events (`CTFGameManager`) and unlock toasts (`HudToastFeed`) | — |
| Centre | `GET READY` / `MATCH STARTS IN 3` | `MatchPhaseHud` |
| Low centre | Carrier hint: `TAKE THE FLAG TO YOUR BASE TO WIN` or `YOUR FLAG MUST BE HOME BEFORE YOU CAN CAPTURE` | `FlagStatusDisplay` |
| Bottom left | Health segments + `70 / 100`, `COINS 3 · WORTH 12`, deposit hint | `HealthSegmentDisplay`, `CoinDisplay` |
| Bottom right | One card per ability (name, `LOCKED / LV n / MAX`, `READY / RECHARGING` + bar for dash/stealth), `NEXT UNLOCK: … · DEPOSIT n MORE` | `BuffIconDisplay` ×4, `NextUpgradeDisplay` |
| Results | Winner, final team coins, return countdown, host's Return-to-Lobby button; the live HUD fades out and the scoreboard shows below | `MatchPhaseHud`, `ScoreboardPanel` |

## Restyling

Colours, font sizes and ability names/accents are all in `Assets/Scripts/Hud/HudStyle.cs`.
Positions and sizes are in `Assets/Scripts/Editor/SimpleHudBuilder.cs`. Change them, re-run the
tool and save. Hand edits to the built objects are lost the next time the tool runs.

## Playtest checklist

- Health segments and `x / y` drop on damage and refill on respawn.
- `COINS` / `WORTH` change on pickup, and reset on deposit.
- After a deposit, the ability card tier text changes, a `… UNLOCKED` toast shows, and the
  `NEXT UNLOCK` line advances.
- Dash card switches between `READY` and `RECHARGING`. Stealth shows nothing until it is unlocked.
- Flag line: pick up the enemy flag (`YOU HAVE IT!` + carrier hint), drop it (`DROPPED - GRAB IT`).
  Have the enemy take yours (`STOLEN!`), then return it (`SAFE`).
- Warmup shows `GET READY`, then the countdown. The clock appears when the match goes live.
  The Sudden Death banner shows when that phase starts.
- Results: winner reads `BLUE WINS!` / `RED WINS!` / `DRAW`, the scoreboard is readable below it,
  and only the host sees the button.
- Hold Tab mid-match: rows are packed at the top of the board, not spread out.

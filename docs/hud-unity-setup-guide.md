# In-match HUD — setup guide

The in-match HUD in `Assets/Scenes/Gameplay.unity` is built by one editor tool. It replaces the
old `Tools ▸ Economy ▸ Build Economy HUD` and `Tools ▸ Match ▸ Build Results Panel` builders.

## Rebuild it

1. Open `Assets/Scenes/Gameplay.unity`.
2. Run **`Tools ▸ HUD ▸ Rebuild Simple HUD`**.
3. Save the scene (**Ctrl+S**).

The tool can be re-run and undone. It deletes the previous HUD objects (`HUD`, `ResultsPanel`, and
anything `MatchPhaseHud`, `CTFGameManager`, `PlayerHud` or `HudToastFeed` pointed at). It then
builds a fresh layout and wires every reference. It rebuilds the flag edge arrows, keeps the
scoreboard component, and finishes by re-running `Tools ▸ Match ▸ Build Scoreboard Panel`.

### Flag direction arrows

Run **Tools > HUD > Rebuild Flag Arrows** to rebuild only the two flag indicators, then save.
The arrows use sprite-independent outlined geometry; their fill comes from the flag owner's
`TeamData.teamColor`, not the carrier's team. They point at the carrier while carried and at
the flag while dropped, and hide when the target is on-screen or the flag returns home.
Both arrows stay inside the camera viewport and screen safe area, including their rotated size.
Their size, outline, and edge inset are defined in `HudStyle`.

The arrow-only batch entry point is `FlagArrowHudBuilder.BuildGameplaySceneBatch`.

Batchmode (no editor open on this project):

```
Unity.exe -batchmode -nographics -quit -projectPath <project> -executeMethod SimpleHudBuilder.BuildGameplaySceneBatch
```

## Layout (1920×1080 reference)

| Where | What it shows | Component |
|---|---|---|
| Top bar | `BLUE 12 │ 9:53 │ 7 RED` (team coins deposited, match clock) | `TeamScoreDisplay`, `MatchPhaseHud` |
| Flag line | `YOUR FLAG: SAFE / STOLEN! / DROPPED` and `ENEMY FLAG: AT BASE / YOU HAVE IT! / TAKEN / DROPPED`, colour-coded | `FlagStatusDisplay` |
| Vanguard line | `VANGUARD LV 1 · +3% DMG TAKEN` (penalty part only when above 0%) | `TeamScoreDisplay` |
| Banner | Sudden Death (only in that phase) | `MatchPhaseHud` |
| Message lines | Flag events (`CTFGameManager`) and unlock toasts (`HudToastFeed`) | — |
| Centre | `GET READY` / `MATCH STARTS IN 3` | `MatchPhaseHud` |
| Centre (while dead) | `RESPAWNING IN 8` and `12.0s base - 3.8s life bonus` (see [respawn-timer.md](respawn-timer.md)) | `RespawnCountdownDisplay` |
| Low centre | Carrier hint: `BRING IT HOME TO WIN` or `YOUR FLAG MUST BE HOME TO SCORE` | `FlagStatusDisplay` |
| Bottom left | `HP` segments + `70/100`, `COINS 3 (12)` (count and total value), deposit hint | `HealthSegmentDisplay`, `CoinDisplay` |
| Bottom right | One small card per ability (name, `LOCKED / LV n / MAX`, cooldown bar for dash/stealth: full = ready), `NEXT: DASH LV 1 · 8 MORE` | `BuffIconDisplay` ×4, `NextUpgradeDisplay` |
| Results | Winner, final team coins, return countdown, host's Return-to-Lobby button; the live HUD fades out and the scoreboard shows below | `MatchPhaseHud`, `ScoreboardPanel` |

## Restyling

Colours, font sizes (kept small to save screen space) and ability names/accents are all in
`Assets/Scripts/Hud/HudStyle.cs`.
Positions and sizes are in `Assets/Scripts/Editor/SimpleHudBuilder.cs`. Change them, re-run the
tool and save. Hand edits to the built objects are lost the next time the tool runs.

## Playtest checklist

- Health segments and `x/y` drop on damage and refill on respawn.
- On death the centre shows `RESPAWNING IN n` counting down, with the base/bonus breakdown below.
  It disappears on respawn.
- `COINS n (value)` changes on pickup and resets on deposit.
- After a deposit, the ability card tier text changes, a `… UNLOCKED` toast shows, and the
  `NEXT:` line advances.
- Dash card's bar empties on use and refills. Stealth's bar stays empty until it is unlocked.
- Flag line: pick up the enemy flag (`YOU HAVE IT!` + carrier hint), drop it (`DROPPED`).
  Have the enemy take yours (`STOLEN!`), then return it (`SAFE`).
- Warmup shows `GET READY`, then the countdown. The clock appears when the match goes live.
  The Sudden Death banner shows when that phase starts.
- Results: winner reads `BLUE WINS!` / `RED WINS!` / `DRAW`, the scoreboard is readable below it,
  and only the host sees the button.
- Hold Tab mid-match: rows are packed at the top of the board, not spread out.

# Settings Menu — Unity Setup Guide

The client-local settings window in `MainMenu.unity`, opened by a **Settings** button on the main
menu and on the lobby screen. One window serves both screens.

**Spec:** `docs/superpowers/specs/2026-07-29-options-settings-design.md`

The window is **generated**, not hand-built: `Tools ▸ Main Menu ▸ Rebuild Settings Menu`
(`Assets/Scripts/Editor/SettingsMenuBuilder.cs`) builds it and wires every reference. The built
result is committed in `MainMenu.unity`, so there is nothing to set up — rebuild only after changing
the builder, or if the scene objects get damaged. **Hand edits to built objects are overwritten on
the next rebuild**; change the builder instead.

---

## Rebuilding

- **Editor:** open `Assets/Scenes/MainMenu.unity`, run `Tools ▸ Main Menu ▸ Rebuild Settings Menu`,
  then save the scene (Ctrl+S). One undo step reverts the whole rebuild.
- **Command line** — opens the scene, rebuilds, saves:

  ```
  Unity.exe -batchmode -quit -projectPath <project> -executeMethod SettingsMenuBuilder.BuildMainMenuSceneBatch -logFile <log>
  ```

A rebuild first deletes what an earlier run built — `SettingsRoot` under the canvas, `SettingsButton`
under `MenuPanel` and `LobbyPanel`, and whatever the `settingsPanel` / `optionsButton` fields of
`MainMenuUI` and `LobbyScreenUI` point at — so it never stacks duplicates. Button placement follows
the existing layout: the main menu's goes under Host, with Host's size and the Join → Host spacing;
the lobby's mirrors Upgrade Path into the bottom-right corner.

Surfaces and text use `HudStyle` colours; button colours match the existing menu buttons (blue
primary, green confirm, grey secondary). Sizes and positions are constants at the top of the builder.

---

## The wiring constraint

`SettingsPanel` must sit on a GameObject that **stays active**, with `panelRoot` pointing at a
*child* window object: if the component sat on the object it deactivates, `Awake` — where every
listener is added — would never run. The same applies to `VideoSettingsSection`, whose 10-second
auto-revert countdown runs in `Update`. The builder puts both components on the always-active
`SettingsRoot` and only ever toggles its children. (Pending display changes are also cancelled on
tab switch and in `VideoSettingsSection.OnDisable`, so even a bad hand-wiring can't strand the
player mid-preview.)

---

## 1. Hierarchy (as built)

```
Canvas
├── MenuPanel
│   └── SettingsButton          (MainMenuUI.optionsButton)
├── LobbyPanel
│   └── SettingsButton          (LobbyScreenUI.optionsButton)
└── SettingsRoot                (ACTIVE — SettingsPanel + VideoSettingsSection; last sibling)
    └── SettingsWindow          (panelRoot; saved inactive)
        ├── Backdrop            (full-screen dim; swallows clicks)
        ├── Card
        │   ├── Title, AudioTabButton, VideoTabButton, GameplayTabButton, TabDivider
        │   ├── AudioTab        (Master / Music / Sfx / Ui sliders + value labels, AudioResetButton)
        │   ├── VideoTab        (Resolution / DisplayMode / FpsCap dropdowns, VSync toggle,
        │   │                    VideoResetButton)
        │   ├── GameplayTab     (CameraShake slider + value label, DamageNumbers toggle,
        │   │                    GameplayResetButton)
        │   └── CloseButton     ("Back")
        └── ConfirmPanel        (modal; saved inactive)
            └── ConfirmDialog   (ConfirmCountdownLabel, ConfirmKeepButton, ConfirmRevertButton)
```

---

## 2. What gets wired — `SettingsPanel`

| Fields | Wired to |
|---|---|
| `panelRoot` | `SettingsWindow` |
| `closeButton` | `Card/CloseButton` |
| `audioTabButton`, `videoTabButton`, `gameplayTabButton` | `Card/AudioTabButton`, `Card/VideoTabButton`, `Card/GameplayTabButton` |
| `audioTab`, `videoTab`, `gameplayTab` | `Card/AudioTab`, `Card/VideoTab`, `Card/GameplayTab` |
| `masterSlider`, `musicSlider`, `sfxSlider`, `uiSlider` | `AudioTab/MasterSlider`, `MusicSlider`, `SfxSlider`, `UiSlider` |
| `masterValueLabel`, `musicValueLabel`, `sfxValueLabel`, `uiValueLabel` | `AudioTab/MasterValue`, `MusicValue`, `SfxValue`, `UiValue` |
| `audioResetButton` | `AudioTab/AudioResetButton` |
| `cameraShakeSlider`, `cameraShakeValueLabel` | `GameplayTab/CameraShakeSlider`, `GameplayTab/CameraShakeValue` |
| `damageNumbersToggle` | `GameplayTab/DamageNumbersToggle` |
| `gameplayResetButton` | `GameplayTab/GameplayResetButton` |
| `video` | the `VideoSettingsSection` on `SettingsRoot` |
| `selectedTabColor`, `idleTabColor` | Colours, not references: the tint for the open tab's button and for the others |

In code only `panelRoot` and `video` are load-bearing; every other field is null-guarded, so an
unwired control is a silently missing feature rather than an error. The builder is strict instead:
it throws if a field it wires has been renamed.

## 3. What gets wired — `VideoSettingsSection`

| Fields | Wired to |
|---|---|
| `resolutionDropdown`, `displayModeDropdown`, `fpsCapDropdown` | `VideoTab/ResolutionDropdown`, `DisplayModeDropdown`, `FpsCapDropdown` |
| `vsyncToggle` | `VideoTab/VSyncToggle` |
| `videoResetButton` | `VideoTab/VideoResetButton` |
| `confirmPanel` | `ConfirmPanel` |
| `confirmCountdownLabel`, `confirmKeepButton`, `confirmRevertButton` | `ConfirmDialog/ConfirmCountdownLabel`, `ConfirmKeepButton`, `ConfirmRevertButton` |
| `confirmSeconds` | Not a reference: seconds before an unconfirmed display change reverts (default `10`) |

## 4. `MainMenuUI` and `LobbyScreenUI`

Each screen's `optionsButton` points at its own `SettingsButton`, and both `settingsPanel` fields
point at the **same** `SettingsPanel`. Opening the window hides the screen's panel (`menuPanel` /
`lobbyPanel`) and closing it restores that panel. Every `Show()` / `Hide()` on both screens closes
the shared window defensively, so it can't be left stacked over either screen — including when a
connection resolves while it is open, and across a reconnect, whose `MainMenu` scene reload rebuilds
the window and drops any stale close callback. The window never touches the runner, the roster, or
any networked state.

---

## 5. Using it

- **Tabs:** Audio / Video / Gameplay. The open tab's button is highlighted.
- **Apply on change.** Values persist to `PlayerPrefs` and are flushed when the window closes. Each
  tab has its own **Reset to Defaults**, which leaves the lobby nickname alone.
- **Resolution and display mode** apply immediately but persist only once confirmed: a modal prompt
  offers **Keep** / **Revert** and reverts by itself after 10 seconds.
- **VSync on** disables and dims the frame rate limit, which Unity ignores while VSync is on.
  Turning VSync off restores the stored limit.
- **Back** closes the window. **Esc** backs out one layer at a time: an open dropdown list, then a
  pending display change (reverted), then the window.

---

## 6. Manual verification checklist

- [ ] The Settings buttons on the main menu (under Host) and the lobby (bottom-right) both open the
      window; Back and Esc return to the screen it was opened from.
- [ ] Opening it from the lobby does not disturb the connection or the roster.
- [ ] The open tab's button is highlighted as you switch tabs.
- [ ] Settings survive quitting and relaunching the game.
- [ ] The game launches directly at the stored resolution with no visible flash of a different one.
- [ ] Changing resolution shows the confirm prompt; ignoring it for 10 s reverts, and the
      reverted-from value is **not** persisted (relaunch to confirm).
- [ ] Esc while the prompt is up reverts rather than keeps, and leaves the window open.
- [ ] Esc with a dropdown list open closes only the list.
- [ ] VSync on greys out the frame rate limit; turning VSync off restores the previously chosen limit.
- [ ] Camera shake at 0% produces no shake on taking damage; 200% is visibly stronger than 100%.
- [ ] Damage numbers off still shows the particle burst and the target hit-flash.
- [ ] The volume sliders change the mix (needs the audio config — see below).
- [ ] Reset to Defaults on each tab restores that tab only, and the lobby nickname survives it.
- [ ] A headless dedicated-server build starts cleanly with no display or audio calls attempted.
- [ ] `Window ▸ General ▸ Test Runner ▸ EditMode`: everything under `Assets/Tests/EditMode/Settings/`
      passes, including `SettingsMenuBuilderTests` and `SettingsPanelNavigationTests`.

---

## Known limitations (by design, not bugs)

- **Volume sliders need the audio config.** `AudioManager` hands `SettingsService` the mixer from
  `Assets/Resources/AudioConfig.asset`, which is not tracked in git. A checkout without it runs
  silent (`[Audio] Resources/AudioConfig.asset not found`); the sliders still persist.
- **No in-match settings overlay.** Settings are reachable from the main menu and the lobby only,
  because a Fusion match cannot be paused (spec decision 4).

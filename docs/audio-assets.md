# Audio asset handoff

The original handoff below covers a small sound-effects library, not its playback integration. Scene music was subsequently added as described in the next section.

## Scene music

`Assets/Resources/AudioConfig.asset` supplies the existing persistent `AudioManager` and `MusicDirector` with these recordings:

| Music ID | Recording | When |
|---|---|---|
| MenuLoop | `Assets/Sound/Music/There and Back Again.wav` | Main menu / no match outside Gameplay |
| LobbyLoop | `Assets/Sound/Music/Sacred Word.wav` | Warmup and intermission |
| GameplayLoop | `Assets/Sound/Music/Sacred Word.wav` | Gameplay scene before match spawn, countdown, and live play |
| SuddenDeathLoop | `Assets/Sound/Music/Sacred Word.wav` | Sudden death |

Music autoplays and loops on 2D sources, with the existing 1.5-second crossfade between recordings. Switching phase IDs that reference Sacred Word does not restart or crossfade the song against itself. Post-match fades the music out; returning to the menu restores There and Back Again. The old scene-local `MenuMusic` source is disabled to avoid duplicate playback.

Both original WAVs are preserved. Unity imports them as streamed Vorbis (quality 0.75), preserving stereo and sample rate, without normalization or preloading. Music is routed through MusicBed -> Music -> Master in `Assets/Sound/GameAudio.mixer`, so the existing Master and Music volume settings apply. Dedicated servers still do not initialize audio.

The supporting sound bank is empty: this change does not assign sound effects, result stingers, or an arena ambience clip. The existing all-cues/all-music integrity checks therefore still report those unrelated missing entries. The supplied music came without license information; see `Assets/Sound/LICENSES.md` before distributing it.

## Original sound-effects handoff

The repository already had an `Assets/Sound` convention and audio integrity test, so the effects use that location. That handoff did not change gameplay code, scenes, prefabs, mixer assets, or settings UI, and did not include music.

## Verified CC0 assets

The individual clip filenames are the titles supplied in the archives; the creators below are the creators named for each pack. Each included audio file is an unchanged copy of its named source file. Original bundled license notices are preserved under `Assets/Sound/Licenses/`.

All four Kenney asset pages identify their packs as **CC0 License** and link to **CC0 1.0 Universal**. The [official CC0 deed](https://creativecommons.org/publicdomain/zero/1.0/) permits copying, modification, distribution (including redistribution in a game), and commercial use; [Kenney's support page](https://kenney.nl/support) confirms commercial project use and says attribution is not required. The bundled notices agree and say credit is optional. No conflicting terms were found on the source pages or in the bundled notices. CC0 does not independently verify underlying ownership, and Creative Commons disclaims warranties; Kenney identifies the creator/distributor in the pack notices.

| Local file | Original clip title / creator | Intended use from active game/UI call sites |
|---|---|---|
| `Assets/Sound/Effects/Interface Sounds/back_001.ogg` | `back_001.ogg` / Kenney | `UiBack` |
| `Assets/Sound/Effects/Interface Sounds/click_001.ogg` | `click_001.ogg` / Kenney | `UiClick` |
| `Assets/Sound/Effects/Interface Sounds/close_001.ogg` | `close_001.ogg` / Kenney | `PanelClose` |
| `Assets/Sound/Effects/Interface Sounds/confirmation_001.ogg` | `confirmation_001.ogg` / Kenney | `ToastNotification`, `TeamBuffUnlocked`, or a match confirmation |
| `Assets/Sound/Effects/Interface Sounds/open_001.ogg` | `open_001.ogg` / Kenney | `PanelOpen` |
| `Assets/Sound/Effects/Interface Sounds/switch_001.ogg` | `switch_001.ogg` / Kenney | `UiToggle` |
| `Assets/Sound/Effects/Interface Sounds/tick_001.ogg` | `tick_001.ogg` / Kenney | `UiSliderTick` or `CountdownTick` |
| `Assets/Sound/Effects/RPG Audio/handleCoins.ogg` | `handleCoins.ogg` / Kenney Vleugels | Coin pickup and deposit events |
| `Assets/Sound/Effects/RPG Audio/knifeSlice.ogg` | `knifeSlice.ogg` / Kenney Vleugels | `MeleeSwing` / `MeleeSwingHeavy` |
| `Assets/Sound/Effects/Sci-Fi Sounds/explosionCrunch_000.ogg` | `explosionCrunch_000.ogg` / Kenney | Player/enemy death feedback |
| `Assets/Sound/Effects/Sci-Fi Sounds/forceField_000.ogg` | `forceField_000.ogg` / Kenney | `StealthEnter` / `StealthExit` |
| `Assets/Sound/Effects/Sci-Fi Sounds/impactMetal_000.ogg` | `impactMetal_000.ogg` / Kenney | Projectile impact or enemy hit feedback |
| `Assets/Sound/Effects/Sci-Fi Sounds/laserSmall_000.ogg` | `laserSmall_000.ogg` / Kenney | `ProjectileFire` |
| `Assets/Sound/Effects/Impact Sounds/impactGeneric_light_000.ogg` | `impactGeneric_light_000.ogg` / Kenney | `Land` or light impact feedback |
| `Assets/Sound/Effects/Impact Sounds/impactPunch_medium_000.ogg` | `impactPunch_medium_000.ogg` / Kenney | `HitConfirm` / `TookDamage` |

For every file in the table:

| Pack | Original asset page | Download source | Exact license | Attribution and changes |
|---|---|---|---|---|
| Interface Sounds | [Kenney Interface Sounds](https://kenney.nl/assets/interface-sounds) | Official no-donation download endpoint: `https://kenney.nl/download-link/6173736574732f696e746572666163652d736f756e6473` | Creative Commons CC0 1.0 Universal; [license](https://creativecommons.org/publicdomain/zero/1.0/) | Attribution not required; Kenney's notice says optional credit. Original notice: `Assets/Sound/Licenses/Interface Sounds/License.txt`. No audio edits. |
| RPG Audio | [Kenney RPG Audio](https://kenney.nl/assets/rpg-audio) | Official no-donation download endpoint: `https://kenney.nl/download-link/6173736574732f7270672d617564696f` | Creative Commons CC0 1.0 Universal; [license](https://creativecommons.org/publicdomain/zero/1.0/) | Attribution not required; Kenney's notice says credit would be nice but optional. Original notice: `Assets/Sound/Licenses/RPG Audio/License.txt`. No audio edits. |
| Sci-Fi Sounds | [Kenney Sci-Fi Sounds](https://kenney.nl/assets/sci-fi-sounds) | Official no-donation download endpoint: `https://kenney.nl/download-link/6173736574732f7363692d66692d736f756e6473` | Creative Commons CC0 1.0 Universal; [license](https://creativecommons.org/publicdomain/zero/1.0/) | Attribution not required; Kenney's notice says optional credit. Original notice: `Assets/Sound/Licenses/Sci-Fi Sounds/License.txt`. No audio edits. |
| Impact Sounds | [Kenney Impact Sounds](https://kenney.nl/assets/impact-sounds) | Official no-donation download endpoint: `https://kenney.nl/download-link/6173736574732f696d706163742d736f756e6473` | Creative Commons CC0 1.0 Universal; [license](https://creativecommons.org/publicdomain/zero/1.0/) | Attribution not required; Kenney's notice says optional credit. Original notice: `Assets/Sound/Licenses/Impact Sounds/License.txt`. No audio edits. |

The official download endpoints generate temporary archive URLs, so the stable asset pages and endpoints are recorded instead of expiring signed URLs. The audio files were copied from those archives without trimming, normalization, or format conversion; source hashes matched the project copies. Unity's mono import conversion is configured in `.meta` files and does not alter the source files.

## Candidates and gaps

- The existing `Assets/MetroidvaniaController/Sounds/{Attack,Dash,Hit,JumpLand,JumpUp,Run}.wav` clips are **not approved for this library**. Their Unity metadata identifies an Asset Store package (`Metroidvania Controller`, product ID `166731`, version `1.2`), but no original license or source-redistribution terms were found in the repository. They are left untouched and should not be treated as CC0.
- The 5-second `thrusterFire_000.ogg` from Kenney Sci-Fi Sounds was screened but not copied into the project or approved as a cue. Its duration is a poor match for the active one-shot dash event; no audition was possible.
- The selected set has no dedicated short effect for `Jump`, `Dash`, `PlayerRespawn`, enemy telegraph/attack, or distinct flag events. Those remain open rather than reusing uncertain legacy files or claiming an unreviewed fit. No walking/footstep sound was selected because the current player audio call sites do not trigger one.
- Suggested cue mappings above are an inventory aid only; no `SoundBank` entries or playback assignments were created. The audio was not auditioned, so its subjective fit still needs in-game listening before final cue assignment.

## Unity import settings

All included files are short Ogg Vorbis one-shots (23 ms–954 ms; 44.1 or 48 kHz). Their `.meta` files use:

| Setting | Short effects |
|---|---|
| Load Type | Compressed In Memory |
| Compression Format / Quality | Vorbis / 1.0 |
| Sample rate | Preserve source |
| Force To Mono | Enabled for the game's 2D/manual-panning audio path |
| Normalize | Disabled |
| Preload Audio Data / Load In Background | Enabled / Disabled |
| 3D | Disabled; the audio system manually pans and attenuates in 2D |

| Setting | Future long loops (none included here) |
|---|---|
| Load Type | Streaming for long or memory-heavy loops |
| Compression Format / Quality | Vorbis / about 0.7–0.8 |
| Sample rate | Preserve source |
| Force To Mono | Off when authored stereo carries useful content; otherwise match intended playback |
| Normalize | Disabled |
| Preload Audio Data | Disabled to reduce resident memory |
| Looping | Set `AudioSource.loop` when playback is implemented; this is not an importer edit |

Keep the original loop source unchanged. No looping asset or playback configuration is part of this handoff.

`Assets/Sound/LICENSES.md` is the concise per-filename license index used by the existing audio integrity test. CC0 does not require player-facing attribution, so no credits UI or credits file was added; the original license notices remain in the project.

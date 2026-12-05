# Audio asset handoff

The approved effects library is a small collection under `Assets/Sound/Effects`. Scene music was added separately on the base branch as described below.

## Scene music

`Assets/Resources/AudioConfig.asset` supplies the existing persistent `AudioManager` and `MusicDirector` with these recordings:

| Music ID | Recording | When |
|---|---|---|
| MenuLoop | `Assets/Sound/Music/There and Back Again.wav` | Main menu / no match outside Gameplay |
| LobbyLoop | `Assets/Sound/Music/Sacred Word.wav` | Warmup and intermission |
| GameplayLoop | `Assets/Sound/Music/Sacred Word.wav` | Gameplay scene before match spawn, countdown, and live play |
| SuddenDeathLoop | `Assets/Sound/Music/Sacred Word.wav` | Sudden death |

Music autoplays and loops on 2D sources, with the existing 1.5-second crossfade between recordings. Switching phase IDs that reference Sacred Word does not restart or crossfade the song against itself. Post-match fades the music out; returning to the menu restores There and Back Again. The old scene-local `MenuMusic` source is disabled to avoid duplicate playback.

Both original WAVs are preserved. Unity imports them as streamed Vorbis (quality 0.75), preserving stereo and sample rate, without normalization or preloading. Music is routed through MusicBed -> Music -> Master in `Assets/Resources/GameAudio.mixer`, so the existing Master and Music volume settings apply. Dedicated servers still do not initialize audio.

The supplied music came without license information and is not part of the approved effects handoff; see `Assets/Sound/LICENSES.md` and confirm distribution rights before publishing.

## Original sound-effects handoff

The original effects handoff did not include music.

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

- `Assets/Sound/Effects/wind_movement.wav` is an original six-second, crossfaded loop generated from seeded filtered noise for this project, without third-party samples. It is not a Kenney asset.
- The existing `Assets/MetroidvaniaController/Sounds/{Attack,Dash,Hit,JumpLand,JumpUp,Run}.wav` clips are **not approved for this library**. Their Unity metadata identifies an Asset Store package (`Metroidvania Controller`, product ID `166731`, version `1.2`), but no original license or source-redistribution terms were found in the repository. They are left untouched and should not be treated as CC0.
- The 5-second `thrusterFire_000.ogg` from Kenney Sci-Fi Sounds was screened but not copied into the project or approved as a cue. Its duration is a poor match for the active one-shot dash event; no audition was possible.
- The selected set has no dedicated short effect for `Jump`, `Dash`, `PlayerRespawn`, enemy telegraph/attack, or distinct flag events. Those remain open rather than reusing uncertain legacy files or claiming an unreviewed fit. No walking/footstep sound was selected because the current player audio call sites do not trigger one.
- The two user-supplied files in `Assets/Sound/Music` are assigned by the separate scene-music integration; their license status requires review.
- The audio was not auditioned; subjective fit and levels still need in-game listening.

## Playback setup and authority

`Assets/Resources/AudioConfig.asset` references the sound bank and `GameAudio.mixer`. The mixer exposes the existing Master, Music, SFX and UI settings; these preferences are stored locally and are never network state. The manager is created only on interactive clients, preallocates its voice pools, applies per-cue concurrency and deduplication, and uses camera-relative 2D attenuation and pan for world cues. Dedicated servers do not create the manager or its audio sources.

The bank maps the documented interface clips to click, back, toggle, slider tick, panel open/close, countdown, toast, team buff and match-start cues. The remaining approved mappings are knife for melee swings, punch for local hit feedback and damage, laser for projectile fire, metal impact for projectile impact and enemy hurt, explosion for death, light impact for landing, coins for pickup/deposit, and force field for stealth transitions. Small pitch variation applies only to gameplay cues. Unmapped cue IDs are intentionally silent.

Unassigned cues: `PlayerRespawn`, `Jump`, `LandHeavy`, `Dash`, `WallOrLedgeScuff`, `ScoreTick`, `FlagTaken`, `FlagDropped`, `FlagReturned`, `FlagPickupSelf`, `AlertOwnFlagTaken`, `BuffTierUp`, `EnemyTelegraph`, `EnemyAttack`, `EnemySpawn`, `CountdownGo`, `SuddenDeathAlert`, `MatchEnd`, `VictoryStinger`, `DefeatStinger`, `DrawStinger` and `UiHover`. The ambient loop is also unassigned.

Fusion state authority decides gameplay; clients render audio locally:

- UI, local hit/damage feedback and the owner's coin and stealth feedback play only for the affected local player. Existing replicated events or targeted hit feedback provide the gameplay result.
- Stealth transition audio also plays positionally for visible teammates, never for opponents; this includes the exit transition.
- Melee prediction plays once on the input-authority player during forward simulation; the authoritative event is heard only by other eligible peers. Projectile fire is emitted by state authority from the shooter object. Remote gameplay sounds require a currently resolved, visible fog target and do not play for opposing stealthed players; missing visibility or viewer information fails closed.
- The collector/depositor hears the local coin cue only. Nearby peers may hear a positional cue only when the acting player is visible; pickup also requires the coin still to be locally resolvable and visible. Events are never replayed for newly joining peers.
- Projectiles and coins can despawn before their event reaches a client, so their positional impact/pickup cue may be omitted rather than disclose an unseen source. Enemy death playback is best-effort only when its final state and visibility remain available at despawn; ordinary despawns do not play death sounds.
- `MusicDirector` derives the music bed from current replicated match phase and suppresses historical stingers on first observing a match. The ambient loop is unassigned.

Scene changes stop pooled one-shots and reset deduplication. Reused network objects re-prime their render state; missing or despawned sources are not inferred from position alone.

### Movement wind

The input-authority player alone drives a dedicated, centered World/SFX loop using the magnitude of the player's actual 2D velocity. The default intensity starts above 16 units/s and reaches its maximum at 40 units/s, including upward and downward movement. `AudioConfig` controls these thresholds and the fade times; the `MovementWind` sound-bank entry controls the maximum volume. The loop fades as speed changes, follows the existing SFX and Master settings, and stops when the player despawns, loses authority, stops rendering or changes scene. It is suppressed while paused and does not run on a dedicated server.

A future opt-in nearby-player variant could derive remote motion from rendered positions, apply the existing camera-relative attenuation and pan, and gate every update through `Audio.CanHearRemote` to avoid revealing hidden or stealthed players. It would also need a bounded remote-loop voice budget and immediate cleanup when visibility is lost. No remote wind is currently played.

### Manual checks

In an interactive build, audition levels, pitch, attenuation and overlap. With a host and remote client, test melee prediction, projectiles, pickups, deposits, death, stealth and fog boundaries, including late joins, area-of-interest entry, despawns and scene transitions. Repeat with a dedicated server and independently change each client's volume settings. Batch-mode Unity treats the process as a dedicated server and cannot replace these listening and multiplayer checks.

## Unity import settings

The Kenney effects are short Ogg Vorbis one-shots (23 ms–954 ms; 44.1 or 48 kHz). The generated wind loop is a six-second, 44.1 kHz mono WAV. Their `.meta` files use:

| Setting | Short effects |
|---|---|
| Load Type | Compressed In Memory |
| Compression Format / Quality | Vorbis / 1.0 |
| Sample rate | Preserve source |
| Force To Mono | Enabled for the game's 2D/manual-panning audio path |
| Normalize | Disabled |
| Preload Audio Data / Load In Background | Enabled / Disabled |
| 3D | Disabled; the audio system manually pans and attenuates in 2D |

| Setting | Long music loops |
|---|---|
| Load Type | Streaming for long or memory-heavy loops |
| Compression Format / Quality | Vorbis / about 0.7–0.8 |
| Sample rate | Preserve source |
| Force To Mono | Off when authored stereo carries useful content; otherwise match intended playback |
| Normalize | Disabled |
| Preload Audio Data | Disabled to reduce resident memory |
| Looping | Set `AudioSource.loop` in playback; this is not an importer edit |

Keep the original loop source unchanged.

`Assets/Sound/LICENSES.md` is the concise per-filename license index used by the existing audio integrity test. CC0 does not require player-facing attribution, so no credits UI or credits file was added; the original license notices remain in the project.

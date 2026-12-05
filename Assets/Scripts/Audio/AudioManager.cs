using System.Collections.Generic;
using Fusion;
using Game.Audio.Core;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

/// <summary>
/// The whole audio runtime. Creates itself before the first scene loads -- there is no scene
/// object to place and no inspector reference to forget, which is deliberate: unassigned scene
/// references are this project's dominant failure mode, and audio that silently does nothing is
/// exactly the kind of failure nobody notices until playtest.
///
/// CLIENT-ONLY BY CONSTRUCTION. On a build with no graphics device (the dedicated server) this
/// never instantiates, so every Audio.* call is a null-check and a return. Call sites must not
/// add their own server guards.
///
/// Positional cues are spatialized MANUALLY (spatialBlend stays 0; attenuation and pan are
/// computed from the orthographic camera). Unity's 3D panner would need a correctly placed
/// AudioListener at a correct z-depth, which this project has never configured -- and getting
/// that wrong produces silence, not an error.
///
/// See docs/superpowers/specs/2026-07-29-audio-system-design.md.
/// </summary>
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    private AudioConfig config;
    private SoundBank bank;

    private readonly Dictionary<AudioBus, AudioMixerGroup> groups = new Dictionary<AudioBus, AudioMixerGroup>();
    private readonly Dictionary<AudioCueId, int> variantCursor = new Dictionary<AudioCueId, int>();
    private readonly HashSet<AudioCueId> warnedMissing = new HashSet<AudioCueId>();

    private readonly SoundDedupe dedupe = new SoundDedupe();
    private readonly SoundDedupe uiClipDedupe = new SoundDedupe();

    private AudioSource[] sfxSources;
    private VoiceBudget sfxBudget;
    private AudioSource[] uiSources;
    private VoiceBudget uiBudget;

    private Camera listenerCamera;

    private MusicDirector music;
    private AudioSource windSource;
    private NetworkBehaviour windOwner;
    private SoundCue windCue;
    private float windTarget;
    private float windLevel;
    private int windUpdatedFrame = -1;

    public AudioConfig Config => config;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
#if UNITY_SERVER
        return;
#else
        // Same client-only gate SettingsService uses. A headless server allocates nothing.
        if (!SettingsService.HasDisplay) return;
        if (Instance != null) return;

        AudioConfig cfg = Resources.Load<AudioConfig>("AudioConfig");
        if (cfg == null)
        {
            Debug.LogError("[Audio] Resources/AudioConfig.asset not found — the game will run silently.");
            return;
        }

        var go = new GameObject("AudioManager");
        DontDestroyOnLoad(go);

        AudioManager manager = go.AddComponent<AudioManager>();
        Instance = manager;
        manager.Initialize(cfg);
#endif
    }

    private void Initialize(AudioConfig cfg)
    {
        config = cfg;
        bank = cfg.Bank;

        if (bank == null)
            Debug.LogError("[Audio] AudioConfig has no SoundBank assigned — no sound effect will play.");

        CacheMixerGroups();

        sfxSources = BuildPool("SfxVoice", cfg.SfxVoices);
        sfxBudget = new VoiceBudget(cfg.SfxVoices);
        uiSources = BuildPool("UiVoice", cfg.UiVoices);
        uiBudget = new VoiceBudget(cfg.UiVoices);

        windSource = BuildPool("MovementWind", 1)[0];
        windSource.loop = true;
        if (Resolve(AudioCueId.MovementWind, out windCue))
        {
            windSource.clip = windCue.variants[0];
            windSource.outputAudioMixerGroup = ResolveGroup(windCue.bus);
        }
        else
        {
            Debug.LogError("[Audio] MovementWind has no playable SoundBank entry.");
        }

        music = new MusicDirector();
        music.Initialize(this, config);
        SceneManager.activeSceneChanged += OnSceneChanged;
    }

    private void Start()
    {
        // AudioMixer.SetFloat is not safe during the before-scene-load bootstrap.
        SettingsService.Mixer = config.Mixer;
        SettingsService.ApplyAudio();
    }

    private void CacheMixerGroups()
    {
        groups.Clear();
        if (config.Mixer == null)
        {
            Debug.LogError("[Audio] AudioConfig has no AudioMixer assigned — volume sliders will do nothing.");
            return;
        }

        foreach (AudioBus bus in System.Enum.GetValues(typeof(AudioBus)))
        {
            AudioMixerGroup[] matches = config.Mixer.FindMatchingGroups(bus.ToString());
            AudioMixerGroup exact = null;
            if (matches != null)
                foreach (AudioMixerGroup match in matches)
                    if (match != null && match.name == bus.ToString()) { exact = match; break; }
            if (exact != null) groups[bus] = exact;
            else Debug.LogError($"[Audio] Mixer has no group named '{bus}'. Cues on that bus will be unrouted.");
        }
    }

    private AudioSource[] BuildPool(string namePrefix, int count)
    {
        var pool = new AudioSource[count];
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject($"{namePrefix}_{i}");
            go.transform.SetParent(transform, false);

            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;   // manual 2D spatialization; see the class doc comment
            src.loop = false;
            pool[i] = src;
        }
        return pool;
    }

    /// <summary>Returns finished voices to their budgets and advances music. One O(pool) sweep per
    /// frame, no allocation — cheaper and far simpler than a callback per voice.</summary>
    private void Update()
    {
        ReleaseFinished(sfxSources, sfxBudget);
        ReleaseFinished(uiSources, uiBudget);
        UpdateWind(Time.unscaledDeltaTime);
        music?.Tick(Time.unscaledDeltaTime);
    }

    public void SetMovementWind(NetworkBehaviour owner, float speed)
    {
        if (owner == null) return;
        if (windOwner != owner)
        {
            ResetWind();
            windOwner = owner;
        }
        windUpdatedFrame = Time.frameCount;
        windTarget = WindSpeed.Intensity(speed, config.WindStartSpeed, config.WindFullSpeed);
    }

    public void StopMovementWind(NetworkBehaviour owner)
    {
        if (windOwner == owner) ResetWind();
    }

    private void UpdateWind(float deltaTime)
    {
        if (windOwner == null || !windOwner.isActiveAndEnabled || windOwner.Object == null ||
            !windOwner.Object.IsValid || !windOwner.HasInputAuthority ||
            Time.frameCount - windUpdatedFrame > 1)
        {
            ResetWind();
            return;
        }

        float target = Time.timeScale > 0f ? windTarget : 0f;
        float fade = target > windLevel ? config.WindFadeInSeconds : config.WindFadeOutSeconds;
        windLevel = WindSpeed.Smooth(windLevel, target, deltaTime, fade);
        if (windLevel <= 0f)
        {
            windSource.Stop();
            return;
        }

        if (windCue == null) return;
        windSource.volume = windCue.volume * windLevel;
        if (!windSource.isPlaying) windSource.Play();
    }

    private void ResetWind()
    {
        windOwner = null;
        windTarget = 0f;
        windLevel = 0f;
        windUpdatedFrame = -1;
        if (windSource != null)
        {
            windSource.Stop();
            windSource.volume = 0f;
        }
    }

    private static void ReleaseFinished(AudioSource[] pool, VoiceBudget budget)
    {
        for (int i = 0; i < pool.Length; i++)
            if (budget.IsActive(i) && !pool[i].isPlaying) budget.Release(i);
    }

    // ---- Playback ----

    public void PlayAt(AudioCueId id, Vector3 worldPosition)
    {
        if (!Resolve(id, out SoundCue cue)) return;

        float attenuation = 1f;
        float pan = 0f;

        if (cue.positional && !ComputeSpatial(cue, worldPosition, out attenuation, out pan))
            return;   // gate 1: culled by distance, before any voice is acquired

        Play(id, cue, sfxSources, sfxBudget, attenuation, pan);
    }

    public void Play2D(AudioCueId id)
    {
        if (!Resolve(id, out SoundCue cue)) return;
        Play(id, cue, sfxSources, sfxBudget, attenuation: 1f, pan: 0f);
    }

    public void PlayUi(AudioCueId id)
    {
        if (!Resolve(id, out SoundCue cue)) return;
        Play(id, cue, uiSources, uiBudget, attenuation: 1f, pan: 0f);
    }

    private bool Resolve(AudioCueId id, out SoundCue cue)
    {
        cue = null;
        if (bank == null || id == AudioCueId.None) return false;

        if (!bank.TryGet(id, out cue))
            return false; // Cues without an approved sound are intentionally absent.

        if (!cue.HasClip)
        {
            // Warn once per cue per session: a missing cue in a scrum would otherwise spam the log
            // hard enough to be its own performance problem.
            if (warnedMissing.Add(id))
                Debug.LogWarning($"[Audio] No playable SoundBank entry for {id}.");
            return false;
        }
        return true;
    }

    /// <summary>Gate 1: linear distance attenuation and clamped pan against the local camera.
    /// Returns false when the cue is at or beyond silence, so the caller drops it without touching
    /// the voice pool — an off-screen hit costs one squared-distance compare.</summary>
    private bool ComputeSpatial(SoundCue cue, Vector3 worldPosition, out float attenuation, out float pan)
    {
        attenuation = 1f;
        pan = 0f;

        Camera cam = ResolveCamera();
        if (cam == null) return false;

        float max = cue.maxDistance > 0f ? cue.maxDistance : config.DefaultWorldMaxDistance;

        Vector3 camPos = cam.transform.position;
        float dx = worldPosition.x - camPos.x;
        float dy = worldPosition.y - camPos.y;
        if (dx * dx + dy * dy >= max * max) return false;

        attenuation = 1f - Mathf.Sqrt(dx * dx + dy * dy) / max;

        float halfWidth = cam.orthographic ? cam.orthographicSize * cam.aspect : max;
        if (halfWidth > 0.01f)
            pan = Mathf.Clamp(dx / halfWidth, -1f, 1f) * config.MaxPan;

        return true;
    }

    private Camera ResolveCamera()
    {
        if (listenerCamera == null) listenerCamera = Camera.main;
        return listenerCamera;
    }

    private void Play(AudioCueId id, SoundCue cue, AudioSource[] pool, VoiceBudget budget,
                      float attenuation, float pan)
    {
        // Unscaled time: hit-stop and pause must not stretch a dedupe window.
        float now = Time.unscaledTime;

        if (!dedupe.ShouldPlay((int)id, now, cue.dedupeWindow)) return;              // gate 2

        AudioClip clip = NextVariant(id, cue);
        if (pool == uiSources && !uiClipDedupe.ShouldPlay(clip.GetInstanceID(), now, cue.dedupeWindow))
            return;

        int slot = budget.TryAcquire((int)id, cue.priority, cue.maxConcurrent, now); // gate 3
        if (slot < 0) return;

        AudioSource src = pool[slot];
        src.Stop();
        src.clip = clip;
        src.outputAudioMixerGroup = ResolveGroup(cue.bus);
        src.volume = cue.volume * attenuation;
        src.pitch = Random.Range(cue.pitchRange.x, cue.pitchRange.y);
        src.panStereo = pan;
        src.spatialBlend = 0f;
        src.loop = false;
        src.Play();
    }

    /// <summary>Round-robin rather than random: random repeats the same clip back-to-back roughly
    /// 1/n of the time, which is exactly the case the variants exist to prevent.</summary>
    private AudioClip NextVariant(AudioCueId id, SoundCue cue)
    {
        if (cue.variants.Length == 1) return cue.variants[0];

        variantCursor.TryGetValue(id, out int cursor);
        AudioClip clip = cue.variants[cursor % cue.variants.Length];
        variantCursor[id] = (cursor + 1) % cue.variants.Length;
        return clip != null ? clip : cue.variants[0];
    }

    public AudioMixerGroup ResolveGroup(AudioBus bus)
        => groups.TryGetValue(bus, out AudioMixerGroup group) ? group : null;

    private void OnSceneChanged(Scene previous, Scene next)
    {
        ResetWind();
        StopVoices(sfxSources, sfxBudget);
        StopVoices(uiSources, uiBudget);
        dedupe.Clear();
        uiClipDedupe.Clear();
        listenerCamera = null;
    }

    private static void StopVoices(AudioSource[] sources, VoiceBudget budget)
    {
        if (sources == null || budget == null) return;
        for (int i = 0; i < sources.Length; i++) sources[i].Stop();
        budget.ReleaseAll();
    }

    private void OnDestroy()
    {
        ResetWind();
        SceneManager.activeSceneChanged -= OnSceneChanged;
        music?.Shutdown();
        if (SettingsService.Mixer == config?.Mixer) SettingsService.Mixer = null;
        if (Instance == this) Instance = null;
    }
}

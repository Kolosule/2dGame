using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Game.Audio.Core;
using UnityEngine;
using UnityEngine.Audio;
using UnityEditor;

public class AudioAssetIntegrityTests
{
    // Duplicated from SettingsService.cs:26-29 as literals: SettingsService lives in
    // Assembly-CSharp, which no asmdef can reference. If these ever diverge, that IS the bug this
    // test exists to catch — the four volume sliders would silently stop working.
    private static readonly string[] RequiredExposedParams =
    {
        "MasterVolume", "MusicVolume", "SfxVolume", "UiVolume"
    };

    private static readonly AudioCueId[] SupportedCues =
    {
        AudioCueId.UiClick, AudioCueId.UiBack, AudioCueId.UiToggle, AudioCueId.UiSliderTick,
        AudioCueId.PanelOpen, AudioCueId.PanelClose, AudioCueId.ToastNotification,
        AudioCueId.TeamBuffUnlocked, AudioCueId.CountdownTick, AudioCueId.MatchStart,
        AudioCueId.MeleeSwing, AudioCueId.MeleeSwingHeavy, AudioCueId.HitConfirm,
        AudioCueId.HitConfirmHeavy, AudioCueId.TookDamage, AudioCueId.ProjectileFire,
        AudioCueId.ProjectileImpact, AudioCueId.PlayerDeath, AudioCueId.Land,
        AudioCueId.CoinPickupWorld, AudioCueId.CoinPickupSelf, AudioCueId.DepositWorld,
        AudioCueId.DepositSelf, AudioCueId.StealthEnter, AudioCueId.StealthExit,
        AudioCueId.EnemyHurt, AudioCueId.EnemyDeath, AudioCueId.MovementWind
    };

    private static readonly HashSet<string> ApprovedFiles = new HashSet<string>
    {
        "Assets/Sound/Effects/Interface Sounds/back_001.ogg",
        "Assets/Sound/Effects/Interface Sounds/click_001.ogg",
        "Assets/Sound/Effects/Interface Sounds/close_001.ogg",
        "Assets/Sound/Effects/Interface Sounds/confirmation_001.ogg",
        "Assets/Sound/Effects/Interface Sounds/open_001.ogg",
        "Assets/Sound/Effects/Interface Sounds/switch_001.ogg",
        "Assets/Sound/Effects/Interface Sounds/tick_001.ogg",
        "Assets/Sound/Effects/RPG Audio/handleCoins.ogg",
        "Assets/Sound/Effects/RPG Audio/knifeSlice.ogg",
        "Assets/Sound/Effects/Sci-Fi Sounds/explosionCrunch_000.ogg",
        "Assets/Sound/Effects/Sci-Fi Sounds/forceField_000.ogg",
        "Assets/Sound/Effects/Sci-Fi Sounds/impactMetal_000.ogg",
        "Assets/Sound/Effects/Sci-Fi Sounds/laserSmall_000.ogg",
        "Assets/Sound/Effects/Impact Sounds/impactGeneric_light_000.ogg",
        "Assets/Sound/Effects/Impact Sounds/impactPunch_medium_000.ogg",
        "Assets/Sound/Effects/wind_movement.wav"
    };

    private static AudioConfig LoadConfig()
    {
        AudioConfig config = Resources.Load<AudioConfig>("AudioConfig");
        Assert.IsNotNull(config, "Resources/AudioConfig.asset is missing — the game boots silent.");
        return config;
    }

    [Test]
    public void AudioConfig_ExistsWithAMixerAndABank()
    {
        AudioConfig config = LoadConfig();
        Assert.IsNotNull(config.Mixer, "AudioConfig has no AudioMixer assigned.");
        Assert.IsNotNull(config.Bank, "AudioConfig has no SoundBank assigned.");
    }

    [Test]
    public void MovementWind_HasAnApprovedWorldBusLoop()
    {
        AudioConfig config = LoadConfig();
        Assert.IsTrue(config.Bank.TryGet(AudioCueId.MovementWind, out SoundCue cue));
        Assert.IsTrue(cue.HasClip);
        Assert.AreEqual(AudioBus.World, cue.bus);
        Assert.IsFalse(cue.positional);
        Assert.IsTrue(ApprovedFiles.Contains(AssetDatabase.GetAssetPath(cue.variants[0])));
        Assert.Greater(config.WindFullSpeed, config.WindStartSpeed);
    }

    [Test]
    public void SupportedCues_HavePlayableApprovedClips()
    {
        SoundBank bank = LoadConfig().Bank;
        var missing = new List<string>();

        foreach (AudioCueId id in SupportedCues)
        {
            if (!bank.TryGet(id, out SoundCue cue)) missing.Add($"{id}: no bank entry");
            else if (!cue.HasClip) missing.Add($"{id}: entry has no clip");
        }

        Assert.IsEmpty(missing,
            "Supported cues must resolve to a bank entry with at least one clip:\n"
            + string.Join("\n", missing));
    }

    [Test]
    public void EveryAssignedClip_IsFromTheApprovedLibrary()
    {
        foreach (SoundCue cue in LoadConfig().Bank.Cues)
        {
            Assert.IsNotNull(cue);
            Assert.IsTrue(cue.HasClip, $"{cue.id} has no clip.");
            foreach (AudioClip clip in cue.variants)
            {
                Assert.IsNotNull(clip, $"{cue.id} has a null variant.");
                string path = AssetDatabase.GetAssetPath(clip);
                Assert.IsTrue(ApprovedFiles.Contains(path),
                              $"{cue.id} uses unapproved clip '{path}'.");
            }
        }
    }

    [Test]
    public void EveryBankEntry_RoutesToAGroupThatExistsInTheMixer()
    {
        AudioConfig config = LoadConfig();
        var missing = new List<string>();

        foreach (SoundCue cue in config.Bank.Cues)
        {
            if (cue == null || cue.id == AudioCueId.None) continue;

            AudioMixerGroup[] groups = config.Mixer.FindMatchingGroups(cue.bus.ToString());
            if (groups == null || groups.Length == 0) missing.Add($"{cue.id} -> '{cue.bus}'");
        }

        Assert.IsEmpty(missing, "Cues routed to mixer groups that do not exist:\n" + string.Join("\n", missing));
    }

    [Test]
    public void Mixer_ExposesExactlyTheFourContractedVolumeParameters()
    {
        AudioMixer mixer = LoadConfig().Mixer;

        foreach (string param in RequiredExposedParams)
            Assert.IsTrue(mixer.GetFloat(param, out _),
                $"Mixer does not expose '{param}'. SettingsService.ApplyAudio would silently no-op for it.");
    }

    [Test]
    public void EverySnapshotNameInTheEnum_ExistsInTheMixer()
    {
        AudioMixer mixer = LoadConfig().Mixer;

        foreach (MixerSnapshotId id in System.Enum.GetValues(typeof(MixerSnapshotId)))
            Assert.IsNotNull(mixer.FindSnapshot(id.ToString()),
                $"Mixer has no snapshot named '{id}'.");
    }

    // The same music clip plays across Warmup (Menu snapshot) and Live (Default snapshot) without
    // restarting, so any MusicBed level difference between snapshots is heard as a jump mid-song.
    // AudioMixerSnapshot exposes no values to script, so read the serialized asset directly.
    [Test]
    public void EverySnapshot_SetsTheSameMusicBedLevel_AndNoPlayerVolume()
    {
        AudioMixer mixer = LoadConfig().Mixer;
        string[] lines = File.ReadAllLines(AssetDatabase.GetAssetPath(mixer));

        var exposed = new Dictionary<string, string>();
        string musicBedGuid = null;
        var snapshotValues = new Dictionary<string, Dictionary<string, string>>();

        string currentName = null;
        bool inGroup = false, inSnapshot = false, inFloatValues = false, inExposed = false;
        string pendingExposedGuid = null;

        foreach (string raw in lines)
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("--- "))
            {
                inGroup = inSnapshot = inFloatValues = inExposed = false;
                currentName = null;
                continue;
            }
            if (line == "AudioMixerGroupController:") { inGroup = true; continue; }
            if (line == "AudioMixerSnapshotController:") { inSnapshot = true; continue; }

            string trimmed = line.Trim();
            if (trimmed.StartsWith("m_Name: ")) currentName = trimmed.Substring("m_Name: ".Length);

            if (inGroup && currentName == "MusicBed" && trimmed.StartsWith("m_Volume: "))
                musicBedGuid = trimmed.Substring("m_Volume: ".Length);

            if (trimmed == "m_ExposedParameters:") { inExposed = true; continue; }
            if (inExposed)
            {
                if (trimmed.StartsWith("- guid: ")) { pendingExposedGuid = trimmed.Substring(8); continue; }
                if (trimmed.StartsWith("name: ") && pendingExposedGuid != null)
                {
                    exposed[pendingExposedGuid] = trimmed.Substring(6);
                    pendingExposedGuid = null;
                    continue;
                }
                inExposed = false;
            }

            if (inSnapshot && trimmed.StartsWith("m_FloatValues:"))
            {
                snapshotValues[currentName] = new Dictionary<string, string>();
                inFloatValues = !trimmed.EndsWith("{}");
                continue;
            }
            if (inFloatValues)
            {
                if (!line.StartsWith("    ")) { inFloatValues = false; continue; }
                int colon = trimmed.IndexOf(':');
                snapshotValues[currentName][trimmed.Substring(0, colon)] = trimmed.Substring(colon + 1).Trim();
            }
        }

        Assert.IsNotNull(musicBedGuid, "Mixer has no MusicBed group.");
        foreach (MixerSnapshotId id in System.Enum.GetValues(typeof(MixerSnapshotId)))
            Assert.IsTrue(snapshotValues.ContainsKey(id.ToString()), $"Snapshot '{id}' not found in the mixer asset.");

        string expected = null;
        foreach (KeyValuePair<string, Dictionary<string, string>> snapshot in snapshotValues)
        {
            Assert.IsTrue(snapshot.Value.TryGetValue(musicBedGuid, out string level),
                $"Snapshot '{snapshot.Key}' leaves MusicBed at its 0 dB default; music will jump in volume " +
                "when transitioning to or from it.");
            expected = expected ?? level;
            Assert.AreEqual(expected, level, $"Snapshot '{snapshot.Key}' sets a different MusicBed level.");

            foreach (string guid in snapshot.Value.Keys)
                if (exposed.TryGetValue(guid, out string param))
                    Assert.Fail($"Snapshot '{snapshot.Key}' sets player-owned '{param}'.");
        }
    }

    [Test]
    public void ArenaAmbientBed_IsUnassigned()
    {
        AudioConfig config = LoadConfig();
        Assert.IsNull(config.GetMusicClip(MusicTrackId.ArenaAmbientBed));
    }

    // Licensing is a shipping requirement, not a nicety: an unlicensed file in Assets/Sound is a
    // legal problem, and "we'll remember to check" has already failed once in this project.
    [Test]
    public void EveryAudioFile_HasALicenseRow()
    {
        const string soundRoot = "Assets/Sound";
        const string licensePath = "Assets/Sound/LICENSES.md";

        Assert.IsTrue(File.Exists(licensePath), $"{licensePath} is missing.");
        string licenses = File.ReadAllText(licensePath);

        var undocumented = new List<string>();
        foreach (string path in Directory.GetFiles(soundRoot, "*.*", SearchOption.AllDirectories))
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".wav" && extension != ".ogg" && extension != ".mp3") continue;

            string fileName = Path.GetFileName(path);
            if (!licenses.Contains(fileName)) undocumented.Add(fileName);
        }

        Assert.IsEmpty(undocumented,
            "Audio files with no row in LICENSES.md:\n" + string.Join("\n", undocumented));
    }
}

using System;
using System.Reflection;
using Game.Audio.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class SceneMusicTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [TestCase(MusicTrackId.MenuLoop, "There and Back Again")]
    [TestCase(MusicTrackId.LobbyLoop, "Sacred Word")]
    [TestCase(MusicTrackId.GameplayLoop, "Sacred Word")]
    [TestCase(MusicTrackId.SuddenDeathLoop, "Sacred Word")]
    public void MusicIds_ResolveToTheRequestedRecording(MusicTrackId id, string title)
    {
        AudioConfig config = Resources.Load<AudioConfig>("AudioConfig");
        Assert.IsNotNull(config);
        AudioClip clip = config.GetMusicClip(id);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Sound/Music/{title}.wav"), clip);
        Assert.IsNotNull(clip);
        Assert.Greater(clip.length, 1f);
    }

    [TestCase("There and Back Again")]
    [TestCase("Sacred Word")]
    public void LongMusic_IsStreamedInStereoWithoutPreloading(string title)
    {
        var importer = (AudioImporter)AssetImporter.GetAtPath($"Assets/Sound/Music/{title}.wav");
        Assert.IsNotNull(importer);
        Assert.AreEqual(AudioClipLoadType.Streaming, importer.defaultSampleSettings.loadType);
        Assert.IsFalse(importer.forceToMono);
        Assert.IsFalse(importer.defaultSampleSettings.preloadAudioData);
    }

    [Test]
    public void UnspawnedMatch_DoesNotReadNetworkedPhaseOrCountdown()
    {
        Type matchType = Type.GetType("MatchManager, Assembly-CSharp", true);
        Type directorType = Type.GetType("MusicDirector, Assembly-CSharp", true);
        FieldInfo singleton = matchType.GetField("<Instance>k__BackingField",
            BindingFlags.Static | BindingFlags.NonPublic);
        object original = singleton.GetValue(null);
        var root = new GameObject("Unspawned match");
        try
        {
            Component match = root.AddComponent(matchType);
            singleton.SetValue(null, match);
            object director = Activator.CreateInstance(directorType);
            directorType.GetField("wasInGameplayScene", PrivateInstance).SetValue(director,
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Gameplay");
            Assert.DoesNotThrow(() => directorType.GetMethod("Tick")
                .Invoke(director, new object[] { 0.1f }));
            Assert.IsNull(directorType.GetField("lastMatch", PrivateInstance).GetValue(director));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            singleton.SetValue(null, original);
        }
    }

    [Test]
    public void SharedGameplayRecording_DoesNotCrossfadeToItself_AndPostMatchStopsIt()
    {
        Type directorType = Type.GetType("MusicDirector, Assembly-CSharp", true);
        object director = Activator.CreateInstance(directorType);
        var root = new GameObject(nameof(SceneMusicTests));
        try
        {
            var sources = new AudioSource[2];
            for (int i = 0; i < sources.Length; i++)
            {
                var child = new GameObject($"Bed{i}");
                child.transform.SetParent(root.transform);
                sources[i] = child.AddComponent<AudioSource>();
                sources[i].playOnAwake = false;
                sources[i].loop = true;
            }

            directorType.GetField("config", PrivateInstance)
                .SetValue(director, Resources.Load<AudioConfig>("AudioConfig"));
            directorType.GetField("bedSources", PrivateInstance).SetValue(director, sources);
            MethodInfo apply = directorType.GetMethod("ApplyBed", PrivateInstance);
            MethodInfo fade = directorType.GetMethod("AdvanceCrossfade", PrivateInstance);
            FieldInfo active = directorType.GetField("activeBed", PrivateInstance);

            apply.Invoke(director, new object[] { MusicTrackId.MenuLoop, true });
            Assert.AreEqual("There and Back Again", sources[(int)active.GetValue(director)].clip.name);
            apply.Invoke(director, new object[] { MusicTrackId.LobbyLoop, false });
            int gameplaySource = (int)active.GetValue(director);

            // A phase can change before the menu-to-gameplay crossfade finishes.
            apply.Invoke(director, new object[] { MusicTrackId.GameplayLoop, false });
            Assert.AreEqual(gameplaySource, active.GetValue(director));
            fade.Invoke(director, new object[] { 2f });
            apply.Invoke(director, new object[] { MusicTrackId.SuddenDeathLoop, false });
            Assert.AreEqual(gameplaySource, active.GetValue(director));
            Assert.AreEqual("Sacred Word", sources[gameplaySource].clip.name);

            apply.Invoke(director, new object[] { MusicTrackId.None, false });
            fade.Invoke(director, new object[] { 2f });
            Assert.IsNull(sources[(int)active.GetValue(director)].clip);
            Assert.AreEqual(0f, sources[gameplaySource].volume);
            Assert.IsFalse(sources[gameplaySource].isPlaying);

            apply.Invoke(director, new object[] { MusicTrackId.MenuLoop, true });
            Assert.AreEqual("There and Back Again", sources[(int)active.GetValue(director)].clip.name);
            Assert.AreEqual(1f, sources[(int)active.GetValue(director)].volume);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}

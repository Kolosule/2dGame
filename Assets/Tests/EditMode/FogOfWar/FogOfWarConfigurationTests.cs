using System.Collections.Generic;
using System.Reflection;
using NetworkObject = Fusion.NetworkObject;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class FogOfWarConfigurationTests
{
    private const string GameplayScenePath = "Assets/Scenes/Gameplay.unity";
    private static readonly string[] TargetComponents = { "PlayerTeamData", "Enemy", "Projectile", "NetworkedCoinPickup" };

    [Test]
    public void EveryPlayerEnemyProjectileAndCoinPrefabIsAFogTarget()
    {
        var targets = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || !HasAny(prefab, TargetComponents)) continue;
            targets.Add(path);
            Assert.IsTrue(HasAny(prefab, new[] { "FogOfWarTarget" }), path + " is missing FogOfWarTarget.");
        }

        CollectionAssert.IsSupersetOf(targets, new[]
        {
            "Assets/Scripts/Player/PlayerPrefab.prefab",
            "Assets/Scripts/Player/Projectile/Projectile Prefab.prefab",
            "Assets/Scripts/Enemy/Prefabs/BlueEnemy.prefab",
            "Assets/Scripts/Coins/BlueCoin.prefab",
        });
        Assert.GreaterOrEqual(targets.Count, 16, "1 player + 7 enemies + 1 projectile + 7 coins.");
    }

    [Test]
    public void GameplaySceneHasOneConfiguredFogOfWarSystem()
    {
        Scene scene = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Additive);
        try
        {
            var systems = new List<Component>();
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Component component in root.GetComponentsInChildren<Component>(true))
                    if (component != null && component.GetType().FullName == "FogOfWarSystem")
                        systems.Add(component);

            Assert.AreEqual(1, systems.Count);
            Assert.IsTrue(((Behaviour)systems[0]).enabled);
            Assert.IsTrue(systems[0].gameObject.activeInHierarchy);

            var settings = new SerializedObject(systems[0]);
            int ground = LayerMask.NameToLayer("Ground");
            Assert.AreNotEqual(0, settings.FindProperty("occluderMask").intValue & (1 << ground));

            var material = settings.FindProperty("fogMaterial").objectReferenceValue as Material;
            Assert.IsNotNull(material);
            Assert.IsTrue(AssetDatabase.Contains(material), "The fog material must be an asset so builds include its shader.");
            Assert.IsTrue(material.shader.isSupported);
            Assert.AreEqual("Sprites/Default", material.shader.name);

            float radius = settings.FindProperty("visionRadius").floatValue;
            Assert.That(radius, Is.GreaterThan(0f).And.LessThan(25f),
                "Vision must stay inside the Area-of-Interest radius so revealed targets are replicated.");

            // The sky is near-black, so a darkening fog is invisible there. The mist must be clearly
            // lighter than the camera background for fogged space to read as fogged.
            Color fog = settings.FindProperty("fogColor").colorValue;
            Camera camera = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if ((camera = root.GetComponentInChildren<Camera>(true)) != null) break;
            Assert.IsNotNull(camera);
            Assert.Greater(Luminance(fog) - Luminance(camera.backgroundColor), 0.15f);
            Assert.That(fog.a, Is.InRange(0.5f, 0.95f), "Visible enough to read, thin enough to see terrain.");
            Assert.Greater(settings.FindProperty("mistStrength").floatValue, 0f);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    [Test]
    public void AudioVisibilityIsBoundToCurrentViewerAndClearedOnDisable()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
        GameObject a = Object.Instantiate(prefab);
        GameObject b = Object.Instantiate(prefab);
        GameObject targetObject = Object.Instantiate(prefab);
        try
        {
            Component viewerA = a.GetComponent("FogOfWarTarget");
            Component viewerB = b.GetComponent("FogOfWarTarget");
            Component target = targetObject.GetComponent("FogOfWarTarget");
            var type = target.GetType();
            FieldInfo networkObject = type.GetField("networkObject", BindingFlags.Instance | BindingFlags.NonPublic);
            networkObject.SetValue(viewerA, a.GetComponent<NetworkObject>());
            networkObject.SetValue(viewerB, b.GetComponent<NetworkObject>());
            MethodInfo set = type.GetMethod("SetViewerVisibility");
            MethodInfo has = type.GetMethod("HasVisibilityFor");

            Assert.IsFalse((bool)has.Invoke(target, new object[] { a.GetComponent<NetworkObject>() }));
            set.Invoke(target, new object[] { false, viewerA });
            Assert.IsTrue((bool)has.Invoke(target, new object[] { a.GetComponent<NetworkObject>() }));
            Assert.IsFalse((bool)has.Invoke(target, new object[] { b.GetComponent<NetworkObject>() }));

            ((Behaviour)target).enabled = false;
            Assert.IsFalse((bool)has.Invoke(target, new object[] { a.GetComponent<NetworkObject>() }));
            ((Behaviour)target).enabled = true;
            set.Invoke(target, new object[] { false, viewerB });
            Assert.IsFalse((bool)has.Invoke(target, new object[] { a.GetComponent<NetworkObject>() }));
            Assert.IsTrue((bool)has.Invoke(target, new object[] { b.GetComponent<NetworkObject>() }));
        }
        finally
        {
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
            Object.DestroyImmediate(targetObject);
        }
    }

    private static float Luminance(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    private static bool HasAny(GameObject gameObject, string[] typeNames)
    {
        foreach (Component component in gameObject.GetComponents<Component>())
        {
            if (component == null) continue;
            string name = component.GetType().FullName;
            foreach (string typeName in typeNames)
                if (name == typeName) return true;
        }
        return false;
    }
}

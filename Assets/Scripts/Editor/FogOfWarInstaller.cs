using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Idempotent installer for the line-of-sight fog of war. Creates the fog material, adds one
/// configured FogOfWarSystem to Gameplay.unity (occluders = Ground) and adds FogOfWarTarget to
/// every player, AI enemy, projectile and coin prefab. Safe to re-run: existing components are
/// kept and their wiring is refreshed. Batch: -executeMethod FogOfWarInstaller.InstallBatch -quit
/// </summary>
public static class FogOfWarInstaller
{
    public const string GameplayScenePath = "Assets/Scenes/Gameplay.unity";
    public const string MaterialPath = "Assets/Art/FogOfWar/FogOfWar.mat";
    public const string SystemObjectName = "FogOfWarSystem";
    public const string OccluderLayer = "Ground";

    private static readonly string[] TargetComponentNames =
        { "PlayerTeamData", "Enemy", "Projectile", "NetworkedCoinPickup" };

    [MenuItem("Tools/Fog of War/Install Into Gameplay")]
    public static void InstallFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string summary = Install();
        EditorUtility.DisplayDialog("Fog of War", summary, "OK");
    }

    public static void InstallBatch()
    {
        Debug.Log("[FogOfWarInstaller] " + Install());
    }

    public static string Install()
    {
        Material material = EnsureMaterial();
        List<string> prefabs = EnsurePrefabTargets();
        EnsureSceneSystem(material);
        AssetDatabase.SaveAssets();
        return $"Fog of war installed: material {MaterialPath}, {SystemObjectName} in {GameplayScenePath}, " +
               $"FogOfWarTarget on {prefabs.Count} prefabs ({string.Join(", ", prefabs)}).";
    }

    /// <summary>Prefabs whose root carries a player, AI enemy, projectile or coin component.</summary>
    public static List<string> FindTargetPrefabPaths()
    {
        var paths = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null && IsFogTarget(prefab)) paths.Add(path);
        }
        paths.Sort(System.StringComparer.Ordinal);
        return paths;
    }

    private static bool IsFogTarget(GameObject root)
    {
        foreach (Component component in root.GetComponents<Component>())
        {
            if (component == null) continue;
            string name = component.GetType().FullName;
            for (int i = 0; i < TargetComponentNames.Length; i++)
                if (name == TargetComponentNames[i]) return true;
        }
        return false;
    }

    private static Material EnsureMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material != null) return material;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) throw new System.InvalidOperationException("Sprites/Default shader not found.");

        Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
        material = new Material(shader) { name = "FogOfWar" };
        AssetDatabase.CreateAsset(material, MaterialPath);
        return material;
    }

    private static List<string> EnsurePrefabTargets()
    {
        List<string> paths = FindTargetPrefabPaths();
        foreach (string path in paths)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponent<FogOfWarTarget>() != null) continue;
                root.AddComponent<FogOfWarTarget>();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        return paths;
    }

    private static void EnsureSceneSystem(Material material)
    {
        Scene scene = SceneManager.GetSceneByPath(GameplayScenePath);
        if (!scene.IsValid() || !scene.isLoaded)
            scene = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);

        FogOfWarSystem system = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            system = root.GetComponentInChildren<FogOfWarSystem>(true);
            if (system != null) break;
        }
        if (system == null)
        {
            var go = new GameObject(SystemObjectName);
            SceneManager.MoveGameObjectToScene(go, scene);
            system = go.AddComponent<FogOfWarSystem>();
        }

        int layer = LayerMask.NameToLayer(OccluderLayer);
        if (layer < 0) throw new System.InvalidOperationException($"Layer '{OccluderLayer}' is missing.");

        var settings = new SerializedObject(system);
        SerializedProperty mask = settings.FindProperty("occluderMask");
        mask.intValue = mask.intValue | (1 << layer);
        settings.FindProperty("fogMaterial").objectReferenceValue = material;
        settings.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new System.InvalidOperationException($"Could not save {GameplayScenePath}.");
    }
}

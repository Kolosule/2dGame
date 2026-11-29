using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class CoinCarrierAuraConfigurationTests
{
    [Test]
    public void PlayerHasAnInitiallyHiddenGoldHaloBehindItsBody()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
        Assert.IsNotNull(prefab);
        Component component = FindComponent(prefab, "CoinCarrierAura");
        var settings = new SerializedObject(component);
        var halo = settings.FindProperty("auraRenderer").objectReferenceValue as SpriteRenderer;
        Assert.IsNotNull(halo);
        Assert.IsFalse(halo.enabled, "Do not show the halo before replicated state is available.");
        Assert.AreSame(prefab.transform, halo.transform.parent);
        Assert.IsNotNull(halo.sprite);
        Assert.IsNotNull(halo.sharedMaterial);
        Assert.IsTrue(halo.sharedMaterial.shader.isSupported);
        Assert.AreEqual(new Color(1f, 198f / 255f, 75f / 255f, 0f), halo.color);
        Assert.IsNotNull(settings.FindProperty("trailTexture").objectReferenceValue);
        Assert.IsNull(prefab.transform.Find("CoinTrail"), "Headless players must not instantiate cosmetic particles.");

        var stealth = new SerializedObject(FindComponent(prefab, "PlayerStealthVisual"));
        SerializedProperty bodies = stealth.FindProperty("bodyRenderers");
        Assert.Greater(bodies.arraySize, 0);
        for (int i = 0; i < bodies.arraySize; i++)
        {
            var body = bodies.GetArrayElementAtIndex(i).objectReferenceValue as SpriteRenderer;
            Assert.IsNotNull(body);
            Assert.AreNotSame(body, halo, "Stealth body fading must not override halo alpha.");
            Assert.AreEqual(body.sortingLayerID, halo.sortingLayerID);
            Assert.Less(halo.sortingOrder, body.sortingOrder);
        }
        var firstBody = (SpriteRenderer)bodies.GetArrayElementAtIndex(0).objectReferenceValue;
        Assert.AreEqual(firstBody.transform.localPosition, halo.transform.localPosition);
        float minimumSize = settings.FindProperty("minScale").floatValue;
        Assert.Greater(halo.bounds.size.x * minimumSize, firstBody.bounds.size.x);
        Assert.Greater(halo.bounds.size.y * minimumSize, firstBody.bounds.size.y);
    }

    [Test]
    public void UnspawnedPlayerHidesHaloWithoutReadingNetworkedProperties()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
        GameObject player = new GameObject("Unspawned aura test");
        player.SetActive(false);
        try
        {
            player.AddComponent(FindComponent(prefab, "NetworkedPlayerInventory").GetType());
            player.AddComponent(FindComponent(prefab, "PlayerBuffs").GetType());
            player.AddComponent(FindComponent(prefab, "PlayerStatsHandler").GetType());
            Component component = player.AddComponent(FindComponent(prefab, "CoinCarrierAura").GetType());
            GameObject child = new GameObject("CoinAura");
            child.transform.SetParent(player.transform);
            var halo = child.AddComponent<SpriteRenderer>();
            var settings = new SerializedObject(component);
            settings.FindProperty("auraRenderer").objectReferenceValue = halo;
            var prefabSettings = new SerializedObject(FindComponent(prefab, "CoinCarrierAura"));
            settings.FindProperty("trailTexture").objectReferenceValue =
                prefabSettings.FindProperty("trailTexture").objectReferenceValue;
            halo.sharedMaterial = ((SpriteRenderer)prefabSettings.FindProperty("auraRenderer").objectReferenceValue)
                .sharedMaterial;
            settings.ApplyModifiedPropertiesWithoutUndo();
            Invoke(component, "Awake");
            halo.enabled = true;
            Invoke(component, "Update");
            Invoke(component, "LateUpdate");
            Assert.IsFalse(halo.enabled);
            Assert.IsNull(player.transform.Find("CoinTrail"));
            halo.enabled = true;
            Invoke(component, "OnDisable");
            Assert.IsFalse(halo.enabled, "Disabling the component must hide its renderer.");
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    private static void Invoke(Component component, string method)
    {
        component.GetType().GetMethod(method,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(component, null);
    }

    private static Component FindComponent(GameObject gameObject, string name)
    {
        foreach (Component component in gameObject.GetComponents<Component>())
            if (component != null && component.GetType().FullName == name)
                return component;
        Assert.Fail("Missing component: " + name);
        return null;
    }
}

using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;

public class RangedChargeConfigurationTests
{
    private const string PlayerPrefabPath = "Assets/Scripts/Player/PlayerPrefab.prefab";

    [Test]
    public void Player_Prefab_Splits_Existing_Timing_Equally_Without_Changing_Projectile_Tuning()
    {
        Component combat = LoadCombat();
        var serialized = new SerializedObject(combat);
        Assert.AreEqual(5f, serialized.FindProperty("projectileMinimumSpeed").floatValue);
        Assert.AreEqual(40f, serialized.FindProperty("projectileSpeed").floatValue);
        Assert.AreEqual(2f, serialized.FindProperty("projectileTimingBudget").floatValue);
        PropertyInfo phaseTime = combat.GetType().GetProperty(
            "ProjectilePhaseTime", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(phaseTime);
        Assert.AreEqual(1f, phaseTime.GetValue(combat));
        Assert.AreEqual(15, serialized.FindProperty("projectileDamage").intValue);
        Assert.AreEqual(1f, serialized.FindProperty("projectileScale").floatValue);
        Assert.IsNotNull(serialized.FindProperty("projectilePrefab").objectReferenceValue);
        Assert.IsNotNull(serialized.FindProperty("projectileSpawnPoint").objectReferenceValue);
        Assert.IsNull(serialized.FindProperty("projectileCooldown"));
        Assert.IsNull(serialized.FindProperty("projectileChargeTime"));
    }

    [TestCase("projectileCooldown")]
    [TestCase("projectileChargeTime")]
    public void Existing_Serialized_Timing_Overrides_Migrate_To_The_Shared_Budget(string oldName)
    {
        FieldInfo field = LoadCombat().GetType().GetField(
            "projectileTimingBudget", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field);
        object[] attributes = field.GetCustomAttributes(typeof(FormerlySerializedAsAttribute), false);
        Assert.IsTrue(Array.Exists(attributes,
            attribute => ((FormerlySerializedAsAttribute)attribute).oldName == oldName));
    }

    [Test]
    public void Player_Prefab_Has_A_Charge_Bar_On_The_Combat_Root()
    {
        Component combat = LoadCombat();
        Component bar = combat.GetComponent("RangedChargeBar");
        Assert.IsNotNull(bar);
        var serialized = new SerializedObject(bar);
        Assert.Greater(serialized.FindProperty("width").floatValue, 0f);
        Assert.Greater(serialized.FindProperty("thickness").floatValue, 0f);
    }

    private static Component LoadCombat()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.IsNotNull(prefab);
        Component combat = prefab.GetComponent("PlayerCombat");
        Assert.IsNotNull(combat);
        return combat;
    }
}

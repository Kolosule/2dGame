using System;
using System.Collections;
using System.Reflection;
using Fusion;
using Fusion.Addons.Physics;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;
using Object = UnityEngine.Object;

public class ProjectileLifetimeSimulationTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly Vector2 Origin = new Vector2(0f, 1000f);
    private NetworkRunner runner;
    private GameObject settingsObject;
    private ScriptableObject config;
    private GameObject impactEffect;
    private GameObject wall;
    private Type presentation;
    private object oldActive;
    private object oldRoleResolved;
    private object oldProcessIsHeadless;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        presentation = Type.GetType("DedicatedServerPresentation, Assembly-CSharp", true);
        oldActive = GetPresentationField("active");
        oldRoleResolved = GetPresentationField("roleResolved");
        oldProcessIsHeadless = GetPresentationField("processIsHeadless");

        config = ScriptableObject.CreateInstance(Type.GetType("CombatConfig, Assembly-CSharp", true));
        settingsObject = new GameObject("Projectile test settings");
        settingsObject.SetActive(false);
        Component settings = settingsObject.AddComponent(Type.GetType("GameSettingsManager, Assembly-CSharp", true));
        SetField(settings, "combatConfig", config);
        settingsObject.SetActive(true);
        impactEffect = new GameObject("Projectile test impact");

        var runnerObject = new GameObject("Projectile test runner");
        runner = runnerObject.AddComponent<NetworkRunner>();
        runnerObject.AddComponent<RunnerSimulatePhysics2D>();
        var sceneManager = runnerObject.AddComponent<NetworkSceneManagerDefault>();
        var provider = (NetworkObjectProviderDefault)runnerObject.AddComponent(
            Type.GetType("PooledNetworkObjectProvider, Assembly-CSharp", true));
        var start = runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Single,
            SceneManager = sceneManager,
            ObjectProvider = provider,
            Config = NetworkProjectConfig.Global
        });
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!start.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsTrue(start.IsCompleted, "Offline Fusion startup timed out.");
        Assert.IsFalse(start.IsFaulted, start.Exception?.ToString());
        Assert.IsTrue(start.Result.Ok, start.Result.ToString());
        Step(8);
        Assert.Greater((int)runner.Tick, 3);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (runner != null)
        {
            var shutdown = runner.Shutdown();
            while (!shutdown.IsCompleted) yield return null;
        }
        SetPresentationField("active", oldActive);
        SetPresentationField("roleResolved", oldRoleResolved);
        SetPresentationField("processIsHeadless", oldProcessIsHeadless);
        GameObject clone = GameObject.Find("Projectile test impact(Clone)");
        if (clone != null) Object.DestroyImmediate(clone);
        if (impactEffect != null) Object.DestroyImmediate(impactEffect);
        if (wall != null) Object.DestroyImmediate(wall);
        if (settingsObject != null) Object.DestroyImmediate(settingsObject);
        if (config != null) Object.DestroyImmediate(config);
        yield return new ExitPlayMode();
    }

    [Test]
    public void MissExpiresAtItsDeadlineWithoutDamageOrImpactEffects()
    {
        NetworkObject target = SpawnPlayer("Team2");
        Component stats = Component(target, "PlayerStatsHandler");
        NetworkObject shot = SpawnShot();
        Component projectile = Component(shot, "Projectile");
        EnableImpactPresentation();
        int remaining = Get<TickTimer>(projectile, "LifetimeTimer").RemainingTicks(runner).Value;

        Step(remaining - 1);
        Assert.IsTrue(shot.IsValid, "A normal shot must remain active until its deadline.");
        Assert.IsTrue(shot.gameObject.activeSelf);
        Assert.AreEqual(100f, Get<float>(stats, "CurrentHealth"));
        Assert.IsNull(GameObject.Find("Projectile test impact(Clone)"));

        Step(1);
        Assert.IsFalse(shot.IsValid);
        Assert.IsFalse(shot.gameObject.activeSelf, "Expiration must release to the real pool.");
        Assert.AreEqual(100f, Get<float>(stats, "CurrentHealth"));
        Assert.IsNull(GameObject.Find("Projectile test impact(Clone)"));

        // Simulate a queued trigger after release; it must not damage or emit an impact.
        Invoke(projectile, "OnTriggerEnter2D", target.GetComponent<Collider2D>());
        Assert.AreEqual(100f, Get<float>(stats, "CurrentHealth"));
        Assert.IsNull(GameObject.Find("Projectile test impact(Clone)"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GroundOrWallImpactStillDespawnsBeforeExpiration(bool verticalWall)
    {
        NetworkObject shot = SpawnShot();
        EnableImpactPresentation();
        wall = new GameObject("Projectile test wall");
        wall.layer = LayerMask.NameToLayer("Ground");
        wall.transform.position = Origin + new Vector2(-8f, verticalWall ? 0f : -1f);
        wall.AddComponent<BoxCollider2D>().size = verticalWall
            ? new Vector2(1f, 10f)
            : new Vector2(100f, 1f);
        Physics2D.SyncTransforms();

        Step(32);
        Assert.IsFalse(shot.IsValid, "The physical impact should precede the lifetime.");
        Assert.IsFalse(shot.gameObject.activeSelf);
        Assert.IsNotNull(GameObject.Find("Projectile test impact(Clone)"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DamageableImpactStillDealsDamageAndDespawnsOnce(bool hitEnemy)
    {
        NetworkObject target = hitEnemy
            ? runner.Spawn(LoadPrefab("Assets/Scripts/Enemy/Prefabs/BlueEnemy.prefab"), Origin, Quaternion.identity)
            : SpawnPlayer("Team2");
        Component stats = Component(target, hitEnemy ? "Enemy" : "PlayerStatsHandler");
        if (hitEnemy) Set(stats, "CurrentHealth", 100);
        NetworkObject shot = SpawnShot();
        Component projectile = Component(shot, "Projectile");
        EnableImpactPresentation();
        Collider2D collider = target.GetComponent<Collider2D>();

        Invoke(projectile, "OnTriggerEnter2D", collider);
        Assert.IsFalse(shot.IsValid);
        Assert.IsFalse(shot.gameObject.activeSelf);
        Assert.IsNotNull(GameObject.Find("Projectile test impact(Clone)"));
        float health = hitEnemy ? Get<int>(stats, "CurrentHealth") : Get<float>(stats, "CurrentHealth");
        Assert.Less(health, 100f);
        Invoke(projectile, "OnTriggerEnter2D", collider);
        Assert.AreEqual(health, hitEnemy ? Get<int>(stats, "CurrentHealth") : Get<float>(stats, "CurrentHealth"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FriendlyOrSelfContactDoesNotImpactAndStillExpires(bool self)
    {
        NetworkObject target = SpawnPlayer("Team1", self ? runner.LocalPlayer : PlayerRef.None);
        NetworkObject shot = SpawnShot();
        Component projectile = Component(shot, "Projectile");
        EnableImpactPresentation();
        Invoke(projectile, "OnTriggerEnter2D", target.GetComponent<Collider2D>());
        Assert.IsTrue(shot.IsValid);
        Assert.AreEqual(100f, Get<float>(Component(target, "PlayerStatsHandler"), "CurrentHealth"));
        Assert.IsNull(GameObject.Find("Projectile test impact(Clone)"));

        // Isolate lifetime from further physics contacts.
        shot.GetComponent<Rigidbody2D>().simulated = false;
        Step(Get<TickTimer>(projectile, "LifetimeTimer").RemainingTicks(runner).Value);
        Assert.IsFalse(shot.IsValid);
        Assert.IsNull(GameObject.Find("Projectile test impact(Clone)"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PooledReuseGetsFullLifetimeAndCanImpactAgain(bool firstExpired)
    {
        NetworkObject first = SpawnShot();
        Component projectile = Component(first, "Projectile");
        TickTimer firstTimer = Get<TickTimer>(projectile, "LifetimeTimer");
        int fullLifetimeTicks = firstTimer.RemainingTicks(runner).Value;
        if (firstExpired) Step(firstTimer.RemainingTicks(runner).Value);
        else
        {
            Step(4);
            Invoke(projectile, "Hit");
        }
        Assert.IsFalse(first.IsValid);
        Assert.IsFalse(first.gameObject.activeSelf);
        Step(4);

        NetworkObject reused = SpawnShot(Vector2.up, 5f, 2f);
        Assert.AreSame(first, reused, "This must exercise actual same-instance provider reuse.");
        TickTimer newTimer = Get<TickTimer>(projectile, "LifetimeTimer");
        Assert.Greater(newTimer.TargetTick.Value, firstTimer.TargetTick.Value);
        Assert.AreEqual(fullLifetimeTicks, newTimer.RemainingTicks(runner).Value,
            "A pooled spawn must rearm the entire lifetime, not retain a partial countdown.");
        Assert.AreEqual(Vector2.up * 5f, reused.GetComponent<Rigidbody2D>().linearVelocity);
        Assert.AreEqual(Vector3.one * 2f, reused.transform.localScale);

        // Freeze motion so the test isolates timer reset from map/target contacts.
        reused.GetComponent<Rigidbody2D>().simulated = false;
        int untilOldDeadline = firstTimer.TargetTick.Value - (int)runner.Tick + 1;
        if (untilOldDeadline > 0) Step(untilOldDeadline);
        Assert.IsTrue(reused.IsValid, "The previous lifetime must not kill a recycled shot.");
        Step(Get<TickTimer>(projectile, "LifetimeTimer").RemainingTicks(runner).Value - 1);
        Assert.IsTrue(reused.IsValid, "Reuse must receive a complete new lifetime.");
        EnableImpactPresentation();
        Invoke(projectile, "Hit");
        Assert.IsFalse(reused.IsValid, "The previous consumed flag must not suppress a new impact.");
        Assert.IsNotNull(GameObject.Find("Projectile test impact(Clone)"));
    }

    private NetworkObject SpawnShot() => SpawnShot(Vector2.right, 40f, 1f);

    private NetworkObject SpawnShot(Vector2 direction, float speed, float scale)
    {
        GameObject prefab = LoadPrefab("Assets/Scripts/Player/Projectile/Projectile Prefab.prefab");
        NetworkObject obj = runner.Spawn(prefab, Origin + new Vector2(-10f, 0f), Quaternion.identity,
            runner.LocalPlayer, (r, spawned) =>
                Invoke(Component(spawned, "Projectile"), "ServerInitialize", direction, speed, 15, Team("Team1"), scale));
        SetField(Component(obj, "Projectile"), "impactEffect", impactEffect);
        return obj;
    }

    private NetworkObject SpawnPlayer(string team, PlayerRef inputAuthority = default)
    {
        NetworkObject obj = runner.Spawn(LoadPrefab("Assets/Scripts/Player/PlayerPrefab.prefab"),
            Origin, Quaternion.identity, inputAuthority);
        Invoke(Component(obj, "PlayerTeamData"), "SetTeam", Team(team));
        Set(Component(obj, "PlayerStatsHandler"), "SpawnImmunityTimer", default(TickTimer));
        obj.GetComponent<Rigidbody2D>().simulated = false;
        return obj;
    }

    private void EnableImpactPresentation()
    {
        // A headless no-VFX assertion alone would pass even if expiration incorrectly called Hit().
        SetPresentationField("active", false);
        SetPresentationField("roleResolved", true);
        SetPresentationField("processIsHeadless", false);
    }

    private object GetPresentationField(string name) =>
        presentation.GetField(name, StaticMembers).GetValue(null);

    private void SetPresentationField(string name, object value) =>
        presentation.GetField(name, StaticMembers).SetValue(null, value);

    private void Step(int ticks)
    {
        for (int i = 0; i < ticks; i++) runner.UpdateInternal(runner.DeltaTime);
    }

    private static GameObject LoadPrefab(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
    private static object Team(string name) => Enum.Parse(Type.GetType("Team, Assembly-CSharp", true), name);
    private static Component Component(NetworkObject obj, string name) =>
        obj.GetComponent(Type.GetType(name + ", Assembly-CSharp", true));
    private static object Invoke(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Members).Invoke(target, args);
    private static T Get<T>(object target, string name) =>
        (T)target.GetType().GetProperty(name, Members).GetValue(target);
    private static void Set(object target, string name, object value) =>
        target.GetType().GetProperty(name, Members).SetValue(target, value);
    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, Members).SetValue(target, value);
}

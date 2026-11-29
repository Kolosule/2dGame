using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using Fusion.Addons.Physics;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;
using Object = UnityEngine.Object;

/// <summary>
/// End-to-end fog of war on an offline Fusion runner: real player/enemy/coin prefabs, a Ground wall,
/// and the real FogOfWarSystem LateUpdate deciding what the local Team1 player can see.
/// </summary>
public class FogOfWarSimulationTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.NonPublic;

    private readonly List<GameObject> sceneObjects = new List<GameObject>();
    private NetworkRunner runner;
    private GameObject settingsObject;
    private ScriptableObject config;
    private Material fogMaterial;
    private Component system;

    private FieldInfo headlessActive;
    private FieldInfo roleResolved;
    private FieldInfo processIsHeadless;
    private object oldActive;
    private object oldRoleResolved;
    private object oldProcessIsHeadless;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();

        // Batch mode counts as a headless server; present as a client for these checks.
        Type presentation = Type.GetType("DedicatedServerPresentation, Assembly-CSharp", true);
        headlessActive = presentation.GetField("active", StaticMembers);
        roleResolved = presentation.GetField("roleResolved", StaticMembers);
        processIsHeadless = presentation.GetField("processIsHeadless", StaticMembers);
        oldActive = headlessActive.GetValue(null);
        oldRoleResolved = roleResolved.GetValue(null);
        oldProcessIsHeadless = processIsHeadless.GetValue(null);
        SetHeadless(false);

        config = ScriptableObject.CreateInstance(Type.GetType("CombatConfig, Assembly-CSharp", true));
        settingsObject = new GameObject("Fog test settings");
        settingsObject.SetActive(false);
        Component settings = settingsObject.AddComponent(Type.GetType("GameSettingsManager, Assembly-CSharp", true));
        SetField(settings, "combatConfig", config);
        settingsObject.SetActive(true);

        int ground = LayerMask.NameToLayer("Ground");
        Box("Fog test floor", new Vector2(0f, -0.5f), new Vector2(100f, 1f), ground);
        Box("Fog test wall", new Vector2(5f, 3f), new Vector2(1f, 7f), ground);

        var runnerObject = new GameObject("Fog test runner");
        runner = runnerObject.AddComponent<NetworkRunner>();
        runnerObject.AddComponent<RunnerSimulatePhysics2D>();
        var sceneManager = runnerObject.AddComponent<NetworkSceneManagerDefault>();
        var start = runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Single,
            SceneManager = sceneManager,
            Config = NetworkProjectConfig.Global
        });
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!start.IsCompleted && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.IsTrue(start.IsCompleted, "Offline Fusion startup timed out.");
        Assert.IsFalse(start.IsFaulted, start.Exception?.ToString());
        Assert.IsTrue(start.Result.Ok, start.Result.ToString());
        Step(8);

        fogMaterial = new Material(Shader.Find("Sprites/Default"));
        system = CreateSystem(1 << ground, fogMaterial);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (system != null) Object.DestroyImmediate(system.gameObject);
        if (runner != null)
        {
            var shutdown = runner.Shutdown();
            while (!shutdown.IsCompleted) yield return null;
        }
        foreach (GameObject go in sceneObjects) if (go != null) Object.DestroyImmediate(go);
        sceneObjects.Clear();
        if (settingsObject != null) Object.DestroyImmediate(settingsObject);
        if (config != null) Object.DestroyImmediate(config);
        if (fogMaterial != null) Object.DestroyImmediate(fogMaterial);

        headlessActive.SetValue(null, oldActive);
        roleResolved.SetValue(null, oldRoleResolved);
        processIsHeadless.SetValue(null, oldProcessIsHeadless);
        yield return new ExitPlayMode();
    }

    [Test]
    public void WallHidesEnemiesButNotTeammatesOrThingsInTheOpen()
    {
        NetworkObject local = SpawnPlayer(new Vector2(0f, 1.05f), "Team1", inputAuthority: true);
        NetworkObject hiddenEnemy = SpawnPlayer(new Vector2(10f, 1.05f), "Team2");
        NetworkObject openEnemy = SpawnPlayer(new Vector2(-6f, 1.05f), "Team2");
        NetworkObject teammate = SpawnPlayer(new Vector2(10f, 4f), "Team1");
        NetworkObject hiddenAi = Spawn("Assets/Scripts/Enemy/Prefabs/BlueEnemy.prefab", new Vector2(12f, 1f));
        NetworkObject openAi = Spawn("Assets/Scripts/Enemy/Prefabs/BlueEnemy.prefab", new Vector2(-10f, 1f));
        NetworkObject hiddenCoin = Spawn("Assets/Scripts/Coins/BlueCoin.prefab", new Vector2(8f, 0.3f));
        NetworkObject farEnemy = SpawnPlayer(new Vector2(-40f, 1.05f), "Team2");

        Render();

        AssertHidden(hiddenEnemy, true, "enemy player behind the wall");
        AssertHidden(hiddenAi, true, "AI behind the wall");
        AssertHidden(hiddenCoin, true, "coin behind the wall");
        AssertHidden(farEnemy, true, "enemy beyond the vision radius");
        AssertHidden(local, false, "local player");
        AssertHidden(teammate, false, "teammate behind the wall");
        AssertHidden(openEnemy, false, "enemy player in the open");
        AssertHidden(openAi, false, "AI in the open");

        var fogRenderer = GameObject.Find("FogOfWar Mesh").GetComponent<MeshRenderer>();
        Assert.IsTrue(fogRenderer.enabled);
        Assert.Greater(fogRenderer.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0);

        // Children created while hidden (e.g. the lazily built coin trail) must not give it away.
        var lateChild = new GameObject("Late child renderer").AddComponent<SpriteRenderer>();
        lateChild.transform.SetParent(hiddenEnemy.transform, false);
        Render();
        AssertHidden(hiddenEnemy, true, "enemy with a renderer added while hidden");

        // Walking around the wall reveals the enemy; stepping back keeps it shown for the short linger
        // (expiry itself is covered by the RevealLatch tests, since time does not advance here).
        Place(hiddenEnemy, new Vector2(-3f, 1.05f));
        Render();
        AssertHidden(hiddenEnemy, false, "enemy that walked into view");
        Place(hiddenEnemy, new Vector2(10f, 1.05f));
        Render();
        AssertHidden(hiddenEnemy, false, "enemy during the reveal linger");

        // Disabling the fog removes the overlay and reveals everything.
        ((UnityEngine.Behaviour)system).enabled = false;
        Assert.IsFalse(fogRenderer.enabled);
        AssertHidden(hiddenEnemy, false, "enemy with fog disabled");
        AssertHidden(hiddenAi, false, "AI with fog disabled");
        AssertHidden(hiddenCoin, false, "coin with fog disabled");
    }

    [Test]
    public void HeadlessServerNeverRunsTheFog()
    {
        SetHeadless(true);
        Component headless = CreateSystem(1 << LayerMask.NameToLayer("Ground"), fogMaterial);
        try
        {
            Assert.IsFalse(((UnityEngine.Behaviour)headless).enabled);
            NetworkObject enemy = SpawnPlayer(new Vector2(10f, 1.05f), "Team2");
            Assert.IsFalse(Get<bool>(Component(enemy, "FogOfWarTarget"), "IsHidden"));
            Assert.AreEqual(0, ((ICollection)ActiveTargets()).Count, "Headless targets must not register.");
        }
        finally
        {
            Object.DestroyImmediate(headless.gameObject);
        }
    }

    private Component CreateSystem(int occluderMask, Material material)
    {
        var go = new GameObject("Fog test system");
        go.SetActive(false);
        Component component = go.AddComponent(Type.GetType("FogOfWarSystem, Assembly-CSharp", true));
        SetField(component, "occluderMask", (LayerMask)occluderMask);
        SetField(component, "fogMaterial", material);
        go.SetActive(true);
        return component;
    }

    private void Render() => Invoke(system, "LateUpdate");

    private void AssertHidden(NetworkObject obj, bool hidden, string label)
    {
        Component target = Component(obj, "FogOfWarTarget");
        Assert.IsNotNull(target, label + " has no FogOfWarTarget");
        Assert.AreEqual(hidden, Get<bool>(target, "IsHidden"), label);
        foreach (Renderer renderer in obj.GetComponentsInChildren<Renderer>(true))
            Assert.AreEqual(hidden, renderer.forceRenderingOff, label + ": " + renderer.name);
    }

    private NetworkObject SpawnPlayer(Vector2 position, string team, bool inputAuthority = false)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
        NetworkObject obj = runner.Spawn(prefab, position, Quaternion.identity,
            inputAuthority ? runner.LocalPlayer : PlayerRef.None);
        Invoke(Component(obj, "PlayerTeamData"), "SetTeam", Enum.Parse(Type.GetType("Team, Assembly-CSharp", true), team));
        Place(obj, position);
        return obj;
    }

    private NetworkObject Spawn(string path, Vector2 position)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        NetworkObject obj = runner.Spawn(prefab, position, Quaternion.identity);
        Place(obj, position);
        return obj;
    }

    private static void Place(NetworkObject obj, Vector2 position)
    {
        var body = obj.GetComponent<NetworkRigidbody2D>();
        if (body != null) body.Teleport(position);
        obj.transform.position = position;
        Physics2D.SyncTransforms();
    }

    private void Box(string name, Vector2 center, Vector2 size, int layer)
    {
        var go = new GameObject(name) { layer = layer };
        go.transform.position = center;
        go.AddComponent<BoxCollider2D>().size = size;
        sceneObjects.Add(go);
        Physics2D.SyncTransforms();
    }

    private void SetHeadless(bool headless)
    {
        headlessActive.SetValue(null, headless);
        roleResolved.SetValue(null, true);
        processIsHeadless.SetValue(null, headless);
    }

    private static object ActiveTargets() =>
        Type.GetType("FogOfWarTarget, Assembly-CSharp", true).GetProperty("Active").GetValue(null);

    private void Step(int ticks)
    {
        for (int i = 0; i < ticks; i++) runner.UpdateInternal(runner.DeltaTime);
    }

    private static Component Component(NetworkObject obj, string name) =>
        obj.GetComponent(Type.GetType(name + ", Assembly-CSharp", true));

    private static object Invoke(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Members).Invoke(target, args);

    private static T Get<T>(object target, string name) =>
        (T)target.GetType().GetProperty(name, Members).GetValue(target);

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, Members).SetValue(target, value);
}

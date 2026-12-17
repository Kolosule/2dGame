using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using Fusion.Addons.Physics;
using Fusion.Sockets;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;
using Object = UnityEngine.Object;

public class CtfGameplaySimulationTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly Vector2 BlueSpawnPos = new Vector2(-30f, 1.05f);
    private static readonly Vector2 BlueBasePos = new Vector2(-22f, 1.05f);
    private static readonly Vector2 BlueFlagPos = new Vector2(-18f, 1.05f);
    private static readonly Vector2 RedFlagPos = new Vector2(18f, 1.05f);
    private static readonly Vector2 RedBasePos = new Vector2(22f, 1.05f);
    private static readonly Vector2 RedSpawnPos = new Vector2(30f, 1.05f);

    private NetworkRunner runner;
    private SimulatedInputCallbacks inputCallbacks;
    private GameObject settingsObject;
    private ScriptableObject combatConfig;
    private GameObject floor;
    private GameObject sceneRoot;

    private NetworkBehaviour matchManager;
    private NetworkBehaviour matchStatsManager;
    private NetworkBehaviour ctfGameManager;
    private NetworkBehaviour spawnManager;
    private NetworkBehaviour areaOfInterest;
    private NetworkBehaviour team1Flag;
    private NetworkBehaviour team2Flag;
    private NetworkBehaviour team1Base;
    private NetworkBehaviour team2Base;
    private Transform team1SpawnTransform;
    private Transform team2SpawnTransform;

    private Type inputType;
    private Type flagType;
    private Type matchPhaseType;
    private Type teamEnumType;

    private bool previousPresentationActive;
    private bool previousRoleResolved;
    private bool previousProcessIsHeadless;

    private sealed class SimPlayer
    {
        public PlayerRef Ref;
        public NetworkObject Object;
        public Component Stats;
        public Component TeamData;
        public Component Movement;
        public Component Inventory;
        public Component Marker;
        public Rigidbody2D Body;
        public Collider2D Collider;
    }

    private sealed class SimulatedInputCallbacks : MonoBehaviour, INetworkRunnerCallbacks
    {
        public Type NetInputType;
        public sbyte Horizontal;
        private MethodInfo genericSetMethod;

        public void OnInput(NetworkRunner r, NetworkInput input)
        {
            if (NetInputType == null) return;

            if (genericSetMethod == null)
            {
                foreach (MethodInfo method in typeof(NetworkInput).GetMethods(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (method.Name == "Set" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1)
                    {
                        genericSetMethod = method.MakeGenericMethod(NetInputType);
                        break;
                    }
                }
            }

            object data = Activator.CreateInstance(NetInputType);
            NetInputType.GetField("Horizontal").SetValue(data, Horizontal);
            genericSetMethod.Invoke(input, new[] { data });
        }

        public void OnPlayerJoined(NetworkRunner r, PlayerRef player) { }
        public void OnPlayerLeft(NetworkRunner r, PlayerRef player) { }
        public void OnInputMissing(NetworkRunner r, PlayerRef player, NetworkInput input) { }
        public void OnShutdown(NetworkRunner r, ShutdownReason shutdownReason) { }
        public void OnConnectedToServer(NetworkRunner r) { }
        public void OnDisconnectedFromServer(NetworkRunner r, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner r, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner r, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnUserSimulationMessage(NetworkRunner r, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner r, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner r, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner r, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner r, PlayerRef player, ReliableKey key, ArraySegment<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner r, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner r) { }
        public void OnSceneLoadStart(NetworkRunner r) { }
        public void OnObjectExitAOI(NetworkRunner r, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner r, NetworkObject obj, PlayerRef player) { }
    }

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        previousPresentationActive = (bool)PresentationField("active").GetValue(null);
        previousRoleResolved = (bool)PresentationField("roleResolved").GetValue(null);
        previousProcessIsHeadless = (bool)PresentationField("processIsHeadless").GetValue(null);

        // Start from an empty scene so no open editor scene (e.g. Gameplay.unity) injects
        // duplicate singletons (CTFGameManager, MatchManager, MatchStatsManager) into PlayMode.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        yield return new EnterPlayMode();

        inputType = Type.GetType("NetInput, Assembly-CSharp", true);
        flagType = Type.GetType("Flag, Assembly-CSharp", true);
        matchPhaseType = Type.GetType("Game.Match.Core.MatchPhase, Game.Match.Core", true);
        teamEnumType = Type.GetType("Team, Assembly-CSharp", true);

        combatConfig = ScriptableObject.CreateInstance(Type.GetType("CombatConfig, Assembly-CSharp", true));
        settingsObject = new GameObject("CTF test settings");
        settingsObject.SetActive(false);
        Component settings = settingsObject.AddComponent(Type.GetType("GameSettingsManager, Assembly-CSharp", true));
        SetField(settings, "combatConfig", combatConfig);
        settingsObject.SetActive(true);

        floor = new GameObject("CTF test floor");
        floor.layer = LayerMask.NameToLayer("Ground");
        floor.transform.position = new Vector3(0f, -0.5f, 0f);
        floor.AddComponent<BoxCollider2D>().size = new Vector2(200f, 1f);

        sceneRoot = new GameObject("CTF scene objects");

        var runnerObject = new GameObject("CTF simulation runner");
        runner = runnerObject.AddComponent<NetworkRunner>();
        runner.ProvideInput = true;
        runnerObject.AddComponent<RunnerSimulatePhysics2D>();
        inputCallbacks = runnerObject.AddComponent<SimulatedInputCallbacks>();
        inputCallbacks.NetInputType = inputType;
        runner.AddCallbacks(inputCallbacks);
        var sceneManager = runnerObject.AddComponent<NetworkSceneManagerDefault>();

        var start = runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Single,
            PlayerCount = 8,
            SceneManager = sceneManager,
            Config = NetworkProjectConfig.Global
        });
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!start.IsCompleted && Time.realtimeSinceStartup < deadline)
            yield return null;

        Assert.IsTrue(start.IsCompleted, "Offline Fusion startup timed out.");
        Assert.IsFalse(start.IsFaulted, start.Exception?.ToString());
        Assert.IsTrue(start.Result.Ok, start.Result.ToString());

        BuildCtfArena();
        Step(4);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (runner != null)
        {
            var shutdown = runner.Shutdown();
            while (!shutdown.IsCompleted) yield return null;
        }
        if (sceneRoot != null) Object.DestroyImmediate(sceneRoot);
        if (settingsObject != null) Object.DestroyImmediate(settingsObject);
        if (combatConfig != null) Object.DestroyImmediate(combatConfig);
        if (floor != null) Object.DestroyImmediate(floor);

        yield return new ExitPlayMode();

        PresentationField("active").SetValue(null, previousPresentationActive);
        PresentationField("roleResolved").SetValue(null, previousRoleResolved);
        PresentationField("processIsHeadless").SetValue(null, previousProcessIsHeadless);
    }

    // =========================================================================
    // 1. Flagship reproduction of the original audit sequence (both teams, Live & SuddenDeath,
    //    both graphical client/host mode and dedicated-server headless mode)
    // =========================================================================

    [Test]
    public void AuditSequence_LethalDamageBeforeFlagContactCannotAcquireRespawnWithOrCaptureEnemyFlag()
    {
        (string team, string phase, bool headless)[] cases =
        {
            ("Team1", "Live", false),
            ("Team1", "SuddenDeath", false),
            ("Team2", "Live", false),
            ("Team2", "SuddenDeath", false),
            ("Team1", "Live", true),
            ("Team2", "SuddenDeath", true)
        };

        for (int i = 0; i < cases.Length; i++)
        {
            (string attackingTeam, string activePhaseName, bool dedicatedServerHeadless) = cases[i];
            string context = $"[{attackingTeam}, {activePhaseName}, headless={dedicatedServerHeadless}]";

            ResetArenaForSubcase(activePhaseName, dedicatedServerHeadless);

            bool attackerIsTeam1 = attackingTeam == "Team1";
            string defendingTeam = attackerIsTeam1 ? "Team2" : "Team1";
            NetworkBehaviour enemyFlag = attackerIsTeam1 ? team2Flag : team1Flag;
            NetworkBehaviour ownBase = attackerIsTeam1 ? team1Base : team2Base;
            Vector2 enemyFlagSite = attackerIsTeam1 ? RedFlagPos : BlueFlagPos;
            Vector2 expectedRespawnSite = attackerIsTeam1 ? BlueSpawnPos : RedSpawnPos;
            sbyte walkDirectionIntoOwnBase = attackerIsTeam1 ? (sbyte)1 : (sbyte)-1;

            // Spawn attacker with local input authority so real keyboard horizontal input drives movement
            // after respawn, plus an enemy defender to deal authoritative lethal damage.
            SimPlayer attacker = SpawnRegisteredPlayer(
                runner.LocalPlayer,
                attackerIsTeam1 ? new Vector2(RedFlagPos.x - 4f, 1.05f) : new Vector2(BlueFlagPos.x + 4f, 1.05f),
                attackingTeam);
            SimPlayer defender = SpawnCombatDummy(
                attackerIsTeam1 ? RedSpawnPos : BlueSpawnPos,
                defendingTeam);

            ConfigureRespawnSeconds(attacker.Stats, 0.2f);

            // Step 1 & 2: Attacker reaches the enemy flag, and receives lethal damage immediately BEFORE
            // the flag's OnTriggerEnter2D processes the contact.
            PlaceWithoutStepping(attacker.Object, enemyFlagSite);
            Invoke(attacker.Stats, "ServerApplyDamage", 100f, defender.Object.Id);

            // Step 3 & 4: Death handler has already executed; player is now dead with zero HP and no flag.
            Assert.IsTrue(Get<bool>(attacker.Stats, "IsDead"), $"{context} Attacker must be dead after lethal hit.");
            Assert.AreEqual(0f, Get<float>(attacker.Stats, "CurrentHealth"), 0.001f, context);
            Assert.AreEqual("AtHome", FlagStateName(enemyFlag), context);

            // Step 5: Flag's OnTriggerEnter2D processes the contact anyway (both explicit trigger callback
            // and full physics simulation step while the corpse overlaps the flag collider).
            Invoke(enemyFlag, "OnTriggerEnter2D", attacker.Collider);
            Step(2);

            // Step 6: Dead player MUST NOT acquire the enemy flag, marker, or AoI override.
            Assert.AreEqual("AtHome", FlagStateName(enemyFlag), $"{context} Dead player must never pick up enemy flag.");
            Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(enemyFlag, "CarrierPlayerRef"), context);
            Assert.IsFalse((bool)Invoke(ctfGameManager, "IsCarrying", attacker.Ref), context);
            Assert.IsFalse((bool)Invoke(attacker.Marker, "IsCarryingFlag"), context);

            // Step 7: Advance simulation until RespawnTimer expires naturally and teleports player to spawn.
            StepUntil(() => !Get<bool>(attacker.Stats, "IsDead"), maxTicks: 90);
            Invoke(enemyFlag, "LateUpdate");

            Assert.IsFalse(Get<bool>(attacker.Stats, "IsDead"), $"{context} Attacker should have respawned.");
            Assert.AreEqual(100f, Get<float>(attacker.Stats, "CurrentHealth"), 0.001f, context);
            Assert.Less(Vector2.Distance(attacker.Object.transform.position, expectedRespawnSite), 1.5f,
                $"{context} Attacker must respawn at their own spawn point.");
            Assert.AreEqual("AtHome", FlagStateName(enemyFlag), $"{context} Enemy flag must remain at enemy home.");
            Assert.Less(Vector2.Distance(enemyFlag.transform.position, enemyFlagSite), 0.1f,
                $"{context} Enemy flag must never be transported to the attacker's respawn location.");
            Assert.IsFalse((bool)Invoke(ctfGameManager, "IsCarrying", attacker.Ref), context);

            // Step 8: Drive normal horizontal movement input all the way into the attacker's own HomeBase.
            inputCallbacks.Horizontal = walkDirectionIntoOwnBase;
            Collider2D ownBaseCollider = ownBase.GetComponent<Collider2D>();
            StepUntil(
                () => ownBaseCollider.bounds.Intersects(attacker.Collider.bounds),
                maxTicks: 240);
            Step(5);
            inputCallbacks.Horizontal = 0;

            Assert.IsTrue(ownBaseCollider.bounds.Intersects(attacker.Collider.bounds),
                $"{context} Respawned player should have walked into their own home base via NetInput.");
            Assert.AreEqual(activePhaseName, Get<object>(matchManager, "Phase").ToString(),
                $"{context} Walking into home base after respawning must NOT end or win the match.");
            Assert.AreEqual((byte)0, Get<byte>(matchManager, "Winner"), context);
            Assert.AreEqual(0, GetPlayerCaptures(attacker.Ref), context);

            DespawnSimPlayer(attacker);
            DespawnSimPlayer(defender);
        }
    }

    // =========================================================================
    // 2. Lethal damage immediately AFTER legitimate pickup
    // =========================================================================

    [Test]
    public void LethalDamageImmediatelyAfterLegitimatePickupDropsFlagAtDeathSiteAndRespawnsClean()
    {
        (string team, string phase)[] cases =
        {
            ("Team1", "Live"),
            ("Team2", "SuddenDeath")
        };

        for (int i = 0; i < cases.Length; i++)
        {
            (string attackingTeam, string activePhaseName) = cases[i];
            ResetArenaForSubcase(activePhaseName, headless: false);

            bool attackerIsTeam1 = attackingTeam == "Team1";
            string defendingTeam = attackerIsTeam1 ? "Team2" : "Team1";
            NetworkBehaviour enemyFlag = attackerIsTeam1 ? team2Flag : team1Flag;
            Vector2 enemyFlagSite = attackerIsTeam1 ? RedFlagPos : BlueFlagPos;
            Vector2 deathSite = attackerIsTeam1 ? new Vector2(6f, 1.05f) : new Vector2(-6f, 1.05f);
            Vector2 expectedRespawnSite = attackerIsTeam1 ? BlueSpawnPos : RedSpawnPos;

            SimPlayer attacker = SpawnRegisteredPlayer(runner.LocalPlayer, enemyFlagSite, attackingTeam);
            SimPlayer defender = SpawnCombatDummy(deathSite + Vector2.right * 2f, defendingTeam);
            ConfigureRespawnSeconds(attacker.Stats, 0.2f);

            // Legitimate pickup on trigger contact
            Step(2);
            Assert.AreEqual("Carried", FlagStateName(enemyFlag));
            Assert.AreEqual(attacker.Ref, Get<PlayerRef>(enemyFlag, "CarrierPlayerRef"));
            Assert.IsTrue((bool)Invoke(attacker.Marker, "IsCarryingFlag"));

            // Move carrier to midfield and apply lethal damage immediately
            Place(attacker.Object, deathSite);
            Invoke(attacker.Stats, "ServerApplyDamage", 100f, defender.Object.Id);

            Assert.IsTrue(Get<bool>(attacker.Stats, "IsDead"));
            Assert.AreEqual("Dropped", FlagStateName(enemyFlag), "Flag must drop immediately when carrier dies.");
            Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(enemyFlag, "CarrierPlayerRef"));
            Assert.IsFalse((bool)Invoke(attacker.Marker, "IsCarryingFlag"), "Carrier marker must clear on death.");
            Assert.IsFalse(Get<TickTimer>(enemyFlag, "AutoReturnTimer").ExpiredOrNotRunning(runner),
                "Dropped flag must start its auto-return timer.");

            Invoke(enemyFlag, "LateUpdate");
            Assert.Less(Vector2.Distance(enemyFlag.transform.position, deathSite + Vector2.up * 1.5f), 0.15f,
                "Flag must drop at the carrier's death position.");

            // Respawn at home spawn and verify flag stays dropped at midfield and cannot score
            StepUntil(() => !Get<bool>(attacker.Stats, "IsDead"), maxTicks: 90);
            Invoke(enemyFlag, "LateUpdate");

            Assert.Less(Vector2.Distance(attacker.Object.transform.position, expectedRespawnSite), 1.5f);
            Assert.AreEqual("Dropped", FlagStateName(enemyFlag));
            Assert.Less(Vector2.Distance(enemyFlag.transform.position, deathSite + Vector2.up * 1.5f), 0.15f);

            Place(attacker.Object, attackerIsTeam1 ? BlueBasePos : RedBasePos);
            Step(2);
            Assert.AreEqual(activePhaseName, Get<object>(matchManager, "Phase").ToString());
            Assert.AreEqual((byte)0, Get<byte>(matchManager, "Winner"));

            DespawnSimPlayer(attacker);
            DespawnSimPlayer(defender);
        }
    }

    // =========================================================================
    // 3. Dead player touching enemy flag (AtHome and Dropped) & own Dropped flag
    // =========================================================================

    [Test]
    public void DeadPlayerCannotPickUpEnemyFlagAtHomeOrDroppedNorReturnOwnDroppedFlag()
    {
        ResetArenaForSubcase("Live", headless: false);

        Vector2 redDropSite = new Vector2(4f, 1.05f);
        Vector2 blueDropSite = new Vector2(-2f, 1.05f);
        SimPlayer redEnemy = SpawnCombatDummy(new Vector2(28f, 1.05f), "Team2");

        // Case A: Dead Blue player touches enemy Red flag AtHome
        SimPlayer blueDead = SpawnRegisteredPlayer(runner.LocalPlayer, new Vector2(-5f, 1.05f), "Team1");
        ConfigureRespawnSeconds(blueDead.Stats, 30f);
        Invoke(blueDead.Stats, "ServerApplyDamage", 100f, redEnemy.Object.Id);
        Assert.IsTrue(Get<bool>(blueDead.Stats, "IsDead"));

        PlaceWithoutStepping(blueDead.Object, RedFlagPos);
        Invoke(team2Flag, "OnTriggerEnter2D", blueDead.Collider);
        Step(2);
        Assert.AreEqual("AtHome", FlagStateName(team2Flag));
        Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(team2Flag, "CarrierPlayerRef"));
        DespawnSimPlayer(blueDead);

        // Prepare both Red flag (enemy) and Blue flag (own) in Dropped state via real pickup + DropFlag
        DropFlagAtSiteViaTemporaryRaider(team2Flag, RedFlagPos, "Team1", redDropSite);
        DropFlagAtSiteViaTemporaryRaider(team1Flag, BlueFlagPos, "Team2", blueDropSite);
        Assert.AreEqual("Dropped", FlagStateName(team2Flag));
        Assert.AreEqual("Dropped", FlagStateName(team1Flag));

        // Spawn fresh Team1 player and kill them before touching either dropped flag
        blueDead = SpawnRegisteredPlayer(runner.LocalPlayer, new Vector2(-10f, 1.05f), "Team1");
        ConfigureRespawnSeconds(blueDead.Stats, 30f);
        Invoke(blueDead.Stats, "ServerApplyDamage", 100f, redEnemy.Object.Id);
        Assert.IsTrue(Get<bool>(blueDead.Stats, "IsDead"));

        TickTimer redAutoReturnBefore = Get<TickTimer>(team2Flag, "AutoReturnTimer");
        Vector3 redDropPosBefore = Get<Vector3>(team2Flag, "DropPosition");
        TickTimer blueAutoReturnBefore = Get<TickTimer>(team1Flag, "AutoReturnTimer");

        // Case B: Dead Blue player touches Dropped enemy Red flag
        PlaceWithoutStepping(blueDead.Object, redDropSite);
        Invoke(team2Flag, "OnTriggerEnter2D", blueDead.Collider);
        Step(2);
        Assert.AreEqual("Dropped", FlagStateName(team2Flag), "Dead player must not pick up a dropped enemy flag.");
        Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(team2Flag, "CarrierPlayerRef"));
        Assert.AreEqual(redAutoReturnBefore, Get<TickTimer>(team2Flag, "AutoReturnTimer"),
            "Rejected pickup must not modify AutoReturnTimer.");
        Assert.AreEqual(redDropPosBefore, Get<Vector3>(team2Flag, "DropPosition"));

        // Case C: Dead Blue player touches their OWN Dropped Blue flag
        PlaceWithoutStepping(blueDead.Object, blueDropSite);
        Invoke(team1Flag, "OnTriggerEnter2D", blueDead.Collider);
        Step(2);
        Assert.AreEqual("Dropped", FlagStateName(team1Flag), "Dead player must never return their own dropped flag.");
        Assert.AreEqual(blueAutoReturnBefore, Get<TickTimer>(team1Flag, "AutoReturnTimer"),
            "Rejected return must not reset or cancel AutoReturnTimer.");
        Assert.AreEqual(0, GetPlayerFlagReturns(blueDead.Ref),
            "Dead player must not be credited with a flag return stat.");

        DespawnSimPlayer(blueDead);
        DespawnSimPlayer(redEnemy);
    }

    // =========================================================================
    // 4. Capture revalidation: dead/disconnected carrier in base & pending return
    // =========================================================================

    [Test]
    public void DeadOrDisconnectedCarrierIsRejectedAndCleanedUpOnBaseEntryAndPendingReevaluation()
    {
        ResetArenaForSubcase("Live", headless: false);

        SimPlayer redEnemy = SpawnCombatDummy(RedSpawnPos, "Team2");

        // Part A: Dead carrier entering scoring zone with forcibly injected carried state
        SimPlayer blueCarrier = SpawnRegisteredPlayer(runner.LocalPlayer, new Vector2(-10f, 1.05f), "Team1");
        ConfigureRespawnSeconds(blueCarrier.Stats, 30f);
        Invoke(blueCarrier.Stats, "ServerApplyDamage", 100f, redEnemy.Object.Id);
        Assert.IsTrue(Get<bool>(blueCarrier.Stats, "IsDead"));
        ForceFlagCarriedBy(team2Flag, blueCarrier);

        PlaceWithoutStepping(blueCarrier.Object, BlueBasePos);
        Invoke(team1Base, "OnTriggerEnter2D", blueCarrier.Collider);

        Assert.AreEqual("Live", Get<object>(matchManager, "Phase").ToString(),
            "Dead carrier entering home base must never score a capture.");
        Assert.AreEqual((byte)0, Get<byte>(matchManager, "Winner"));
        Assert.AreEqual(0, GetPlayerCaptures(blueCarrier.Ref));
        Assert.AreEqual("Dropped", FlagStateName(team2Flag),
            "OnCarrierEnteredBase must immediately drop any flag invalidly associated with an ineligible player.");
        Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(team2Flag, "CarrierPlayerRef"));
        DespawnSimPlayer(blueCarrier);

        // Part B: Pending capture reevaluation when carrier dies while waiting in own base
        Invoke(team2Flag, "ReturnFlag", PlayerRef.None);
        SetField(team1Flag, "autoReturnTime", 0.3f);
        DropFlagAtSiteViaTemporaryRaider(team1Flag, BlueFlagPos, "Team2", new Vector2(0f, 1.05f));
        Assert.AreEqual("Dropped", FlagStateName(team1Flag));

        blueCarrier = SpawnRegisteredPlayer(runner.LocalPlayer, RedFlagPos, "Team1");
        ConfigureRespawnSeconds(blueCarrier.Stats, 30f);
        Step(2); // Legitimate pickup of Red flag
        Assert.AreEqual("Carried", FlagStateName(team2Flag));

        Place(blueCarrier.Object, BlueBasePos);
        Step(2); // Enters Blue base occupants while Blue flag is Dropped -> pending capture
        Assert.AreEqual("Live", Get<object>(matchManager, "Phase").ToString(),
            "Capture must stay pending while own flag is dropped.");

        // Blue carrier dies inside Blue base; even if carried state is forcibly re-injected right
        // before own flag returns home, ReevaluateOccupants must reject and drop the flag!
        Invoke(blueCarrier.Stats, "ServerApplyDamage", 100f, redEnemy.Object.Id);
        ForceFlagCarriedBy(team2Flag, blueCarrier);
        Invoke(team1Flag, "ReturnFlag", PlayerRef.None); // triggers OnFlagReturnedHome -> ReevaluateOccupants

        Assert.AreEqual("AtHome", FlagStateName(team1Flag));
        Assert.AreEqual("Live", Get<object>(matchManager, "Phase").ToString(),
            "Dead occupant parked inside home base must not capture when own flag returns.");
        Assert.AreEqual((byte)0, Get<byte>(matchManager, "Winner"));
        Assert.AreEqual(0, GetPlayerCaptures(blueCarrier.Ref));
        Assert.AreEqual("Dropped", FlagStateName(team2Flag));
        DespawnSimPlayer(blueCarrier);

        // Part C: Despawned/disconnected carrier in OnCarrierEnteredBase / ReevaluateOccupants
        Invoke(team2Flag, "ReturnFlag", PlayerRef.None);
        SimPlayer leaver = SpawnRegisteredPlayer(runner.LocalPlayer, BlueBasePos, "Team1");
        Step(2); // enters Blue base occupants
        ForceFlagCarriedBy(team2Flag, leaver);
        runner.SetPlayerObject(leaver.Ref, null);
        runner.Despawn(leaver.Object);

        Invoke(team1Base, "ReevaluateOccupants");
        Assert.AreEqual("Live", Get<object>(matchManager, "Phase").ToString());
        Assert.AreEqual((byte)0, Get<byte>(matchManager, "Winner"));
        Assert.AreEqual("Dropped", FlagStateName(team2Flag));

        DespawnSimPlayer(redEnemy);
    }

    // =========================================================================
    // 5. Respawn pre-teleport cleanup & unexpected callback order in FixedUpdateNetwork
    // =========================================================================

    [Test]
    public void RespawnClearsInvalidCarrierBeforeTeleportAndFixedUpdateNetworkDropsDeadCarrier()
    {
        ResetArenaForSubcase("Live", headless: false);

        Vector2 deathSite = new Vector2(16f, 1.05f);
        SimPlayer blue = SpawnRegisteredPlayer(runner.LocalPlayer, deathSite, "Team1");
        SimPlayer red = SpawnCombatDummy(RedSpawnPos, "Team2");

        // Part A: Unexpected callback order leaves a dead player marked as carrying while alive->dead
        // happened without Die() dropping it. Flag.FixedUpdateNetwork must drop it immediately.
        Place(blue.Object, RedFlagPos);
        Step(2);
        Assert.AreEqual("Carried", FlagStateName(team2Flag));
        Place(blue.Object, deathSite);
        Set(blue.Stats, "CurrentHealth", 0f);
        Set(blue.Stats, "IsDead", true);
        Set(blue.Stats, "RespawnTimer", TickTimer.CreateFromSeconds(runner, 10f));

        Step(1);
        Assert.AreEqual("Dropped", FlagStateName(team2Flag),
            "Flag.FixedUpdateNetwork must drop carried flag immediately if carrier becomes dead.");
        Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(team2Flag, "CarrierPlayerRef"));
        Assert.AreEqual(0, GetPlayerFlagCarrySeconds(blue.Ref));

        // Part B: Forcibly inject invalid flag ownership right before Respawn() executes, verifying
        // Respawn() drops the flag at deathSite BEFORE reviving or teleporting to BlueSpawnPos.
        Invoke(team2Flag, "ReturnFlag", PlayerRef.None);
        Invoke(blue.Stats, "Respawn");
        Set(blue.Stats, "SpawnImmunityTimer", default(TickTimer));
        Place(blue.Object, deathSite);
        ConfigureRespawnSeconds(blue.Stats, 5f);
        Invoke(blue.Stats, "ServerApplyDamage", 100f, red.Object.Id);
        Assert.IsTrue(Get<bool>(blue.Stats, "IsDead"));

        ForceFlagCarriedBy(team2Flag, blue);
        Invoke(blue.Stats, "Respawn");
        Invoke(team2Flag, "LateUpdate");

        Assert.IsFalse(Get<bool>(blue.Stats, "IsDead"));
        Assert.Less(Vector2.Distance(blue.Object.transform.position, BlueSpawnPos), 1.0f,
            "Player must teleport to RespawnPosition.");
        Assert.IsFalse((bool)Invoke(ctfGameManager, "IsCarrying", blue.Ref));
        Assert.IsFalse((bool)Invoke(blue.Marker, "IsCarryingFlag"));
        Assert.AreEqual("Dropped", FlagStateName(team2Flag),
            "Respawn must drop invalidly held flag before reviving/teleporting.");
        Assert.Less(Vector2.Distance(team2Flag.transform.position, deathSite + Vector2.up * 1.5f), 0.2f,
            "Dropped flag must remain at pre-teleport death location, never transported to spawn.");

        DespawnSimPlayer(blue);
        DespawnSimPlayer(red);
    }

    // =========================================================================
    // 6. Inactive match phases block all player-initiated flag interactions
    // =========================================================================

    [Test]
    public void InactiveMatchPhasesRejectPickupReturnAndCapture()
    {
        string[] inactivePhases = { "Warmup", "Countdown", "PostMatch", "Intermission" };

        foreach (string inactivePhaseName in inactivePhases)
        {
            ResetArenaForSubcase("Live", headless: false);
            Vector2 blueDropSite = new Vector2(-8f, 1.05f);
            Vector2 redDropSite = new Vector2(8f, 1.05f);
            DropFlagAtSiteViaTemporaryRaider(team1Flag, BlueFlagPos, "Team2", blueDropSite);
            DropFlagAtSiteViaTemporaryRaider(team2Flag, RedFlagPos, "Team1", redDropSite);
            Assert.AreEqual("Dropped", FlagStateName(team1Flag), inactivePhaseName);
            Assert.AreEqual("Dropped", FlagStateName(team2Flag), inactivePhaseName);

            SimPlayer blue = SpawnRegisteredPlayer(runner.LocalPlayer, new Vector2(-5f, 1.05f), "Team1");
            SetMatchPhase(inactivePhaseName);

            // 1) Living Blue player touches Dropped enemy Red flag -> rejected
            Place(blue.Object, redDropSite);
            Invoke(team2Flag, "OnTriggerEnter2D", blue.Collider);
            Step(2);
            Assert.AreEqual("Dropped", FlagStateName(team2Flag), inactivePhaseName);
            Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(team2Flag, "CarrierPlayerRef"), inactivePhaseName);

            // 2) Living Blue player touches enemy Red flag AtHome -> rejected
            Invoke(team2Flag, "ReturnFlag", PlayerRef.None);
            Place(blue.Object, RedFlagPos);
            Invoke(team2Flag, "OnTriggerEnter2D", blue.Collider);
            Step(2);
            Assert.AreEqual("AtHome", FlagStateName(team2Flag), inactivePhaseName);
            Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(team2Flag, "CarrierPlayerRef"), inactivePhaseName);

            // 3) Living Blue player touches own Dropped Blue flag -> rejected, 0 return stats
            Place(blue.Object, blueDropSite);
            Invoke(team1Flag, "OnTriggerEnter2D", blue.Collider);
            Step(2);
            Assert.AreEqual("Dropped", FlagStateName(team1Flag), inactivePhaseName);
            Assert.AreEqual(0, GetPlayerFlagReturns(blue.Ref), inactivePhaseName);

            // 4) Carrier entering base during inactive phase -> rejected
            Invoke(team1Flag, "ReturnFlag", PlayerRef.None);
            ForceFlagCarriedBy(team2Flag, blue);
            Place(blue.Object, BlueBasePos);
            Invoke(team1Base, "OnTriggerEnter2D", blue.Collider);
            Assert.AreEqual(inactivePhaseName, Get<object>(matchManager, "Phase").ToString(), inactivePhaseName);
            Assert.AreEqual(0, GetPlayerCaptures(blue.Ref), inactivePhaseName);

            DespawnSimPlayer(blue);
        }
    }

    // =========================================================================
    // 7. Preserve existing behavior: legitimate captures, pending captures, auto-return, disconnect
    // =========================================================================

    [Test]
    public void NormalLegitimateCapturesDisconnectDropAutoReturnAndPendingCaptureWorkAcrossBothTeams()
    {
        (string team, string phase, int expectedWinner)[] captureCases =
        {
            ("Team1", "Live", 1),
            ("Team1", "SuddenDeath", 1),
            ("Team2", "Live", 2),
            ("Team2", "SuddenDeath", 2)
        };

        for (int i = 0; i < captureCases.Length; i++)
        {
            (string teamName, string phaseName, int expectedWinner) = captureCases[i];
            ResetArenaForSubcase(phaseName, headless: false);

            bool isTeam1 = teamName == "Team1";
            NetworkBehaviour enemyFlag = isTeam1 ? team2Flag : team1Flag;
            Vector2 enemyFlagSite = isTeam1 ? RedFlagPos : BlueFlagPos;
            Vector2 ownBaseSite = isTeam1 ? BlueBasePos : RedBasePos;

            SimPlayer carrier = SpawnRegisteredPlayer(runner.LocalPlayer, enemyFlagSite, teamName);
            Step(2);

            Assert.AreEqual("Carried", FlagStateName(enemyFlag));
            Assert.AreEqual(carrier.Ref, Get<PlayerRef>(enemyFlag, "CarrierPlayerRef"));
            Assert.IsTrue((bool)Invoke(ctfGameManager, "IsCarrying", carrier.Ref));
            Assert.IsTrue((bool)Invoke(carrier.Marker, "IsCarryingFlag"));

            // Carrying blocks dash in Live play; Sudden Death maxes all buff tiers to Tier 3,
            // activating Flag Runner T3 (CanDashWhileCarryingFlag = true).
            NetworkButtons dashPress = default;
            dashPress.Set(1, true); // PlayerButton.Dash = 1
            object neutralInput = Activator.CreateInstance(inputType);
            Invoke(carrier.Movement, "Simulate", neutralInput, dashPress, default(NetworkButtons));
            bool expectedCanDash = phaseName == "SuddenDeath";
            Assert.AreEqual(expectedCanDash, (bool)Invoke(carrier.Movement, "IsDashing"),
                $"Unexpected dash gate while carrying during {phaseName}.");
            if (expectedCanDash)
            {
                Invoke(carrier.Movement, "EndDash");
                carrier.Body.linearVelocity = Vector2.zero;
            }

            // Step > 1 second to verify carry-seconds stat accumulation
            int ticksForCarryStat = Mathf.CeilToInt(1.05f / runner.DeltaTime);
            Step(ticksForCarryStat);
            Assert.GreaterOrEqual(GetPlayerFlagCarrySeconds(carrier.Ref), 1);

            // Enter own base while own flag is AtHome -> immediate capture & win
            Place(carrier.Object, ownBaseSite);
            Step(2);

            Assert.AreEqual("PostMatch", Get<object>(matchManager, "Phase").ToString());
            Assert.AreEqual((byte)expectedWinner, Get<byte>(matchManager, "Winner"));
            Assert.AreEqual(1, GetPlayerCaptures(carrier.Ref));

            DespawnSimPlayer(carrier);
        }

        // Now verify manual own-flag return, disconnect drop, auto-return timer, and pending capture in base
        ResetArenaForSubcase("Live", headless: false);

        // 1) Legitimate manual own-flag return by a living teammate
        Vector2 manualReturnSite = new Vector2(-6f, 1.05f);
        DropFlagAtSiteViaTemporaryRaider(team1Flag, BlueFlagPos, "Team2", manualReturnSite);
        SimPlayer blueReturner = SpawnRegisteredPlayer(runner.LocalPlayer, manualReturnSite, "Team1");
        Step(2);
        Assert.AreEqual("AtHome", FlagStateName(team1Flag), "Living teammate touching own dropped flag must return it.");
        Assert.AreEqual(1, GetPlayerFlagReturns(blueReturner.Ref));
        DespawnSimPlayer(blueReturner);

        // 2) Disconnect drop via NetworkedSpawnManager.OnPlayerLeft (leave autoReturnTime short so it
        //    also drives the pending-capture + automatic-return check right after!)
        ResetArenaForSubcase("Live", headless: false);
        SetField(team1Flag, "autoReturnTime", 0.45f);
        SetField(team2Flag, "autoReturnTime", 15f);

        SimPlayer redRaider = SpawnRegisteredPlayer(runner.LocalPlayer, BlueFlagPos, "Team2");
        Step(2);
        Assert.AreEqual("Carried", FlagStateName(team1Flag));

        Vector2 disconnectSite = new Vector2(3f, 1.05f);
        Place(redRaider.Object, disconnectSite);
        Invoke(spawnManager, "OnPlayerLeft", runner, redRaider.Ref);

        Assert.AreEqual("Dropped", FlagStateName(team1Flag), "Disconnect must drop the carried flag.");
        Assert.AreEqual(PlayerRef.None, Get<PlayerRef>(team1Flag, "CarrierPlayerRef"));
        Assert.IsFalse(runner.TryGetPlayerObject(redRaider.Ref, out _),
            "OnPlayerLeft must clear the leaving player's registered PlayerObject.");
        Invoke(team1Flag, "LateUpdate");
        Assert.Less(Vector2.Distance(team1Flag.transform.position, disconnectSite + Vector2.up * 1.5f), 0.2f);

        // 3) Pending capture + automatic return: Blue carrier picks up Red flag and waits in Blue base
        //    while Blue flag is still Dropped from the disconnect; when AutoReturnTimer expires, Blue
        //    flag returns home unattributed and immediately scores the waiting carrier's capture!
        SimPlayer blueCarrier = SpawnRegisteredPlayer(runner.LocalPlayer, RedFlagPos, "Team1");
        Step(2);
        Assert.AreEqual("Carried", FlagStateName(team2Flag));

        Place(blueCarrier.Object, BlueBasePos);
        Step(2);
        Assert.AreEqual("Live", Get<object>(matchManager, "Phase").ToString(),
            "Carrier waiting in own base must not score until own flag returns home.");

        StepUntil(() => FlagStateName(team1Flag) == "AtHome", maxTicks: 60);

        Assert.AreEqual("AtHome", FlagStateName(team1Flag));
        Assert.Less(Vector2.Distance(team1Flag.transform.position, BlueFlagPos), 0.1f);
        Assert.AreEqual(0, GetPlayerFlagReturns(blueCarrier.Ref),
            "Automatic flag return must not credit any player with a manual return.");
        Assert.AreEqual("PostMatch", Get<object>(matchManager, "Phase").ToString(),
            "Waiting living carrier in own base must immediately capture when own flag returns home.");
        Assert.AreEqual((byte)1, Get<byte>(matchManager, "Winner"));
        Assert.AreEqual(1, GetPlayerCaptures(blueCarrier.Ref));

        DespawnSimPlayer(blueCarrier);
    }

    // =========================================================================
    // Arena & Helper Methods
    // =========================================================================

    private void BuildCtfArena()
    {
        var netObjects = new List<NetworkObject>();

        // AreaOfInterestRegistrar (plain MonoBehaviour singleton)
        var aoiGo = new GameObject("AreaOfInterestRegistrar");
        aoiGo.transform.SetParent(sceneRoot.transform);
        areaOfInterest = null;
        aoiGo.AddComponent(Type.GetType("AreaOfInterestRegistrar, Assembly-CSharp", true));

        // MatchStatsManager
        matchStatsManager = CreateSceneNetworkBehaviour("MatchStatsManager", "MatchStatsManager", Vector2.zero, netObjects);

        // MatchManager (prevent auto-transition out of Warmup until each test selects its phase)
        matchManager = CreateSceneNetworkBehaviour("MatchManager", "MatchManager", Vector2.zero, netObjects,
            beforeRegister: behaviour =>
            {
                SetField(behaviour, "warmupSeconds", 300f);
                SetField(behaviour, "countdownSeconds", 300f);
                SetField(behaviour, "postMatchSeconds", 300f);
            });

        // Flags
        team1Flag = CreateSceneNetworkBehaviour("Team1Flag", "Flag", BlueFlagPos, netObjects,
            beforeRegister: behaviour =>
            {
                SetField(behaviour, "owningTeam", "Team1");
                var col = behaviour.gameObject.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(1.5f, 2f);
                SetField(behaviour, "triggerCollider", col);
            });

        team2Flag = CreateSceneNetworkBehaviour("Team2Flag", "Flag", RedFlagPos, netObjects,
            beforeRegister: behaviour =>
            {
                SetField(behaviour, "owningTeam", "Team2");
                var col = behaviour.gameObject.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(1.5f, 2f);
                SetField(behaviour, "triggerCollider", col);
            });

        // Home bases
        team1Base = CreateSceneNetworkBehaviour("Team1Base", "NetworkedHomeBase", BlueBasePos, netObjects,
            beforeRegister: behaviour =>
            {
                SetField(behaviour, "baseTeam", "Team1");
                var col = behaviour.gameObject.GetComponent<Collider2D>();
                if (col is BoxCollider2D box) box.size = new Vector2(3f, 3f);
                col.isTrigger = true;
            });

        team2Base = CreateSceneNetworkBehaviour("Team2Base", "NetworkedHomeBase", RedBasePos, netObjects,
            beforeRegister: behaviour =>
            {
                SetField(behaviour, "baseTeam", "Team2");
                var col = behaviour.gameObject.GetComponent<Collider2D>();
                if (col is BoxCollider2D box) box.size = new Vector2(3f, 3f);
                col.isTrigger = true;
            });

        // CTFGameManager
        ctfGameManager = CreateSceneNetworkBehaviour("CTFGameManager", "CTFGameManager", Vector2.zero, netObjects,
            beforeRegister: behaviour =>
            {
                SetField(behaviour, "team1Flag", team1Flag);
                SetField(behaviour, "team2Flag", team2Flag);
            });

        // Spawn points & NetworkedSpawnManager
        var t1SpawnGo = new GameObject("Team1SpawnPoint");
        t1SpawnGo.transform.SetParent(sceneRoot.transform);
        t1SpawnGo.transform.position = BlueSpawnPos;
        team1SpawnTransform = t1SpawnGo.transform;

        var t2SpawnGo = new GameObject("Team2SpawnPoint");
        t2SpawnGo.transform.SetParent(sceneRoot.transform);
        t2SpawnGo.transform.position = RedSpawnPos;
        team2SpawnTransform = t2SpawnGo.transform;

        spawnManager = CreateSceneNetworkBehaviour("NetworkedSpawnManager", "NetworkedSpawnManager", Vector2.zero, netObjects,
            beforeRegister: behaviour =>
            {
                SetField(behaviour, "team1SpawnPoints", new[] { team1SpawnTransform });
                SetField(behaviour, "team2SpawnPoints", new[] { team2SpawnTransform });
                GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
                Assert.IsNotNull(playerPrefab);
                SetField(behaviour, "playerPrefab", playerPrefab.GetComponent<NetworkObject>());

                // Prevent Spawned() from attempting a GameNetworkManager lobby-handoff spawn in offline tests;
                // each test spawns its own registered players explicitly via SpawnRegisteredPlayer.
                var spawnedSet = (HashSet<PlayerRef>)behaviour.GetType().GetField("spawnedPlayers", Members).GetValue(behaviour);
                foreach (PlayerRef activePlayer in runner.ActivePlayers)
                    spawnedSet.Add(activePlayer);
            });

        runner.RegisterSceneObjects(SceneRef.FromIndex(0), netObjects.ToArray());
        foreach (NetworkObject netObj in netObjects)
            Assert.IsTrue(netObj.IsValid, $"{netObj.name} should be valid after RegisterSceneObjects.");

        object singletonInstance = ctfGameManager.GetType().GetProperty("Instance", BindingFlags.Static | BindingFlags.Public).GetValue(null);
        Assert.AreSame(ctfGameManager, singletonInstance, "CTFGameManager.Instance must point to the arena's authoritative manager.");
    }

    private void ResetArenaForSubcase(string phaseName, bool headless)
    {
        inputCallbacks.Horizontal = 0;
        ConfigureHeadlessMode(headless);
        SetField(team1Flag, "autoReturnTime", 15f);
        SetField(team2Flag, "autoReturnTime", 15f);
        Invoke(team1Flag, "ReturnFlag", PlayerRef.None);
        Invoke(team2Flag, "ReturnFlag", PlayerRef.None);
        SetMatchPhase(phaseName);
        Step(1);
    }

    private static void ConfigureRespawnSeconds(Component stats, float seconds)
    {
        SetField(stats, "respawnStartSeconds", seconds);
        SetField(stats, "respawnEndSeconds", seconds);
        SetField(stats, "respawnFloorSeconds", seconds);
    }

    private void DespawnSimPlayer(SimPlayer sim)
    {
        if (sim == null) return;
        if (sim.Ref != PlayerRef.None)
            runner.SetPlayerObject(sim.Ref, null);
        if (sim.Object != null && sim.Object.IsValid)
            runner.Despawn(sim.Object);
        Step(1);
    }

    private NetworkBehaviour CreateSceneNetworkBehaviour(
        string objectName,
        string typeName,
        Vector2 position,
        List<NetworkObject> registry,
        Action<NetworkBehaviour> beforeRegister = null)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(sceneRoot.transform);
        go.transform.position = position;
        if (typeName == "Flag" || typeName == "NetworkedHomeBase")
        {
            int collectibleLayer = LayerMask.NameToLayer("Collectible");
            Assert.GreaterOrEqual(collectibleLayer, 0, "Collectible physics layer must exist.");
            go.layer = collectibleLayer;
        }
        if (typeName == "NetworkedHomeBase")
        {
            var box = go.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = new Vector2(3f, 3f);
        }

        var netObj = go.AddComponent<NetworkObject>();
        var behaviour = (NetworkBehaviour)go.AddComponent(Type.GetType(typeName + ", Assembly-CSharp", true));
        netObj.NetworkedBehaviours = new[] { behaviour };
        netObj.NestedObjects = Array.Empty<NetworkObject>();
        beforeRegister?.Invoke(behaviour);
        registry.Add(netObj);
        return behaviour;
    }

    private SimPlayer SpawnRegisteredPlayer(PlayerRef playerRef, Vector2 position, string teamName)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
        NetworkObject obj = runner.Spawn(prefab, position, Quaternion.identity, playerRef);
        runner.SetPlayerObject(playerRef, obj);

        Assert.AreEqual(playerRef, obj.InputAuthority, "Spawned player must retain InputAuthority.");
        Assert.IsTrue(runner.IsPlayerValid(playerRef), "Registered player must be valid in Runner simulation.");
        Assert.IsTrue(runner.TryGetPlayerObject(playerRef, out NetworkObject reg) && reg == obj,
            "Runner.TryGetPlayerObject must resolve the spawned avatar.");

        var sim = new SimPlayer
        {
            Ref = playerRef,
            Object = obj,
            Stats = Component(obj, "PlayerStatsHandler"),
            TeamData = Component(obj, "PlayerTeamData"),
            Movement = Component(obj, "PlayerMovement"),
            Inventory = Component(obj, "NetworkedPlayerInventory"),
            Marker = Component(obj, "FlagCarrierMarker"),
            Body = obj.GetComponent<Rigidbody2D>(),
            Collider = obj.GetComponent<Collider2D>()
        };

        object teamEnum = Enum.Parse(teamEnumType, teamName);
        int teamNumber = teamName == "Team1" ? 1 : 2;
        Invoke(sim.TeamData, "SetTeam", teamEnum);
        Invoke(matchStatsManager, "RegisterPlayer", playerRef.PlayerId, teamNumber, $"{teamName}_{playerRef.PlayerId}");

        var spawnedSet = (HashSet<PlayerRef>)spawnManager.GetType().GetField("spawnedPlayers", Members).GetValue(spawnManager);
        var teamMap = (Dictionary<PlayerRef, int>)spawnManager.GetType().GetField("playerTeams", Members).GetValue(spawnManager);
        spawnedSet.Add(playerRef);
        teamMap[playerRef] = teamNumber;

        Set(sim.Stats, "SpawnImmunityTimer", default(TickTimer));
        PlaceWithoutStepping(obj, position);
        return sim;
    }

    private SimPlayer SpawnCombatDummy(Vector2 position, string teamName)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
        NetworkObject obj = runner.Spawn(prefab, position, Quaternion.identity, PlayerRef.None);

        var sim = new SimPlayer
        {
            Ref = PlayerRef.None,
            Object = obj,
            Stats = Component(obj, "PlayerStatsHandler"),
            TeamData = Component(obj, "PlayerTeamData"),
            Movement = Component(obj, "PlayerMovement"),
            Inventory = Component(obj, "NetworkedPlayerInventory"),
            Marker = Component(obj, "FlagCarrierMarker"),
            Body = obj.GetComponent<Rigidbody2D>(),
            Collider = obj.GetComponent<Collider2D>()
        };

        object teamEnum = Enum.Parse(teamEnumType, teamName);
        Invoke(sim.TeamData, "SetTeam", teamEnum);
        Set(sim.Stats, "SpawnImmunityTimer", default(TickTimer));
        PlaceWithoutStepping(obj, position);
        return sim;
    }

    private void DropFlagAtSiteViaTemporaryRaider(
        NetworkBehaviour flagBehaviour,
        Vector2 flagHomePos,
        string raiderTeam,
        Vector2 dropSite)
    {
        SimPlayer raider = SpawnRegisteredPlayer(runner.LocalPlayer, flagHomePos, raiderTeam);
        Step(2);
        Assert.AreEqual("Carried", FlagStateName(flagBehaviour));
        Place(raider.Object, dropSite);
        Invoke(flagBehaviour, "DropFlag");
        Assert.AreEqual("Dropped", FlagStateName(flagBehaviour));
        DespawnSimPlayer(raider);
    }

    private void ForceFlagCarriedBy(NetworkBehaviour flagBehaviour, SimPlayer player)
    {
        PropertyInfo stateProp = flagType.GetProperty("CurrentState", Members);
        stateProp.SetValue(flagBehaviour, Enum.Parse(stateProp.PropertyType, "Carried"));
        Set(flagBehaviour, "CarrierPlayerRef", player.Ref);
        SetField(flagBehaviour, "carrierGameObject", player.Object != null ? player.Object.gameObject : null);
    }

    private void SetMatchPhase(string phaseName)
    {
        object phaseValue = Enum.Parse(matchPhaseType, phaseName);
        Set(matchManager, "Phase", phaseValue);
        Set(matchManager, "Winner", (byte)0);
        // Set a generous PhaseTimer so Live / Countdown / PostMatch do not auto-advance mid-test
        Set(matchManager, "PhaseTimer", TickTimer.CreateFromSeconds(runner, 300f));
    }

    private static void ConfigureHeadlessMode(bool isHeadless)
    {
        PresentationField("active").SetValue(null, isHeadless);
        PresentationField("roleResolved").SetValue(null, true);
        PresentationField("processIsHeadless").SetValue(null, isHeadless);
    }

    private PlayerRef RemotePlayer(int slot) =>
        PlayerRef.FromIndex(runner.LocalPlayer.AsIndex + slot);

    private string FlagStateName(NetworkBehaviour flagBehaviour) =>
        Get<object>(flagBehaviour, "CurrentState").ToString();

    private int GetPlayerCaptures(PlayerRef playerRef) =>
        GetStatField<int>(playerRef, "Captures");

    private int GetPlayerFlagReturns(PlayerRef playerRef) =>
        GetStatField<int>(playerRef, "FlagReturns");

    private int GetPlayerFlagCarrySeconds(PlayerRef playerRef) =>
        GetStatField<int>(playerRef, "FlagCarrySeconds");

    private TField GetStatField<TField>(PlayerRef playerRef, string fieldName)
    {
        MethodInfo tryGet = matchStatsManager.GetType().GetMethod("TryGetEntry", Members);
        object[] args = { playerRef.PlayerId, null };
        bool found = (bool)tryGet.Invoke(matchStatsManager, args);
        if (!found || args[1] == null) return default;
        FieldInfo field = args[1].GetType().GetField(fieldName, Members);
        return (TField)field.GetValue(args[1]);
    }

    private void Step(int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            runner.UpdateInternal(runner.DeltaTime);
            Physics2D.SyncTransforms();
        }
    }

    private void StepUntil(Func<bool> predicate, int maxTicks)
    {
        for (int i = 0; i < maxTicks && !predicate(); i++)
        {
            runner.UpdateInternal(runner.DeltaTime);
            Physics2D.SyncTransforms();
        }
    }

    private void Place(NetworkObject obj, Vector2 position)
    {
        PlaceWithoutStepping(obj, position);
        Step(1);
    }

    private static void PlaceWithoutStepping(NetworkObject obj, Vector2 position)
    {
        obj.GetComponent<NetworkRigidbody2D>().Teleport(position);
        obj.transform.position = position;
        Rigidbody2D rb = obj.GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.position = position;
            rb.linearVelocity = Vector2.zero;
        }
        Physics2D.SyncTransforms();
    }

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

    private static FieldInfo PresentationField(string name) =>
        Type.GetType("DedicatedServerPresentation, Assembly-CSharp", true)
            .GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using Fusion;
using Game.Hud.Core;
using Game.Match.Core;
using Game.Stats.Core;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assert = NUnit.Framework.Assert;
using LogType = UnityEngine.LogType;
using Object = UnityEngine.Object;

public class MatchStatsRosterSimulationTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private NetworkRunner runner;
    private NetworkBehaviour statsManager;
    private List<GameObject> cleanupObjects;

    private Type statsManagerType;
    private Type statEntryType;
    private Type gameNetManagerType;
    private Type matchManagerType;
    private Type spawnManagerType;
    private Type scoreboardPanelType;
    private Type scoreboardRowViewType;

    private bool previousPresentationActive;
    private bool previousRoleResolved;
    private bool previousProcessIsHeadless;

    private void ResolveTypes()
    {
        statsManagerType = Type.GetType("MatchStatsManager, Assembly-CSharp", true);
        statEntryType = Type.GetType("PlayerStatEntry, Assembly-CSharp", true);
        gameNetManagerType = Type.GetType("GameNetworkManager, Assembly-CSharp", true);
        matchManagerType = Type.GetType("MatchManager, Assembly-CSharp", true);
        spawnManagerType = Type.GetType("NetworkedSpawnManager, Assembly-CSharp", true);
        scoreboardPanelType = Type.GetType("ScoreboardPanel, Assembly-CSharp", true);
        scoreboardRowViewType = Type.GetType("ScoreboardRowView, Assembly-CSharp", true);
    }

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        previousPresentationActive = (bool)PresentationField("active").GetValue(null);
        previousRoleResolved = (bool)PresentationField("roleResolved").GetValue(null);
        previousProcessIsHeadless = (bool)PresentationField("processIsHeadless").GetValue(null);

        yield return new EnterPlayMode();

        cleanupObjects = new List<GameObject>();
        ResolveTypes();

        // Ensure client UI components like ScoreboardPanel do not self-disable under -batchmode.
        PresentationField("processIsHeadless").SetValue(null, false);
        PresentationField("roleResolved").SetValue(null, true);
        PresentationField("active").SetValue(null, false);

        var runnerGo = Track(new GameObject("StatsSimulationRunner"));
        runner = runnerGo.AddComponent<NetworkRunner>();
        var sceneManager = runnerGo.AddComponent<NetworkSceneManagerDefault>();
        var start = runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Single,
            SceneManager = sceneManager,
            Config = NetworkProjectConfig.Global
        });

        float deadline = Time.realtimeSinceStartup + 15f;
        while (!start.IsCompleted && Time.realtimeSinceStartup < deadline)
            yield return null;

        Assert.IsTrue(start.IsCompleted, "Offline Fusion runner startup timed out.");
        Assert.IsFalse(start.IsFaulted, start.Exception?.ToString());
        Assert.IsTrue(start.Result.Ok, start.Result.ToString());

        statsManager = SpawnSceneSingleton(statsManagerType, "MatchStatsManager", sceneIndex: 0);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (runner != null)
        {
            var shutdown = runner.Shutdown();
            while (!shutdown.IsCompleted)
                yield return null;
        }

        if (cleanupObjects != null)
        {
            for (int i = cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (cleanupObjects[i] != null)
                    Object.DestroyImmediate(cleanupObjects[i]);
            }
            cleanupObjects.Clear();
        }

        ResolveTypes();
        gameNetManagerType.GetProperty("Instance", StaticMembers).SetValue(null, null);
        matchManagerType.GetProperty("Instance", StaticMembers).SetValue(null, null);
        statsManagerType.GetProperty("Instance", StaticMembers).SetValue(null, null);

        yield return new ExitPlayMode();

        PresentationField("active").SetValue(null, previousPresentationActive);
        PresentationField("roleResolved").SetValue(null, previousRoleResolved);
        PresentationField("processIsHeadless").SetValue(null, previousProcessIsHeadless);
    }

    [Test]
    public void AuditRegression_Ids19_20_21_48_AndHigher_RegisterEarnPointsAndRestoreStats()
    {
        int[] auditIds = { 19, 20, 21, 48, 137 };

        foreach (int id in auditIds)
        {
            Assert.IsTrue(RegisterPlayer(id, team: (id % 2) + 1, $"Player_{id}"),
                $"Registration must succeed for PlayerId {id}.");

            PlayerRef p = PlayerRef.FromIndex(id);
            Invoke(statsManager, "RecordKill", p);
            Invoke(statsManager, "RecordKill", p);
            Invoke(statsManager, "RecordDeposit", p, 20);
            Invoke(statsManager, "RecordFlagCarrySeconds", p, 5);
            Invoke(statsManager, "RecordFlagReturn", p);
            Invoke(statsManager, "RecordCapture", p);
            Invoke(statsManager, "RecordDeath", p);

            Assert.IsTrue(TryGetEntry(statsManager, id, out EntrySnapshot entry),
                $"TryGetEntry must resolve PlayerId {id}.");
            Assert.IsTrue(entry.Active);
            Assert.AreEqual(id, entry.PlayerId);
            Assert.AreEqual(2, entry.Kills);
            Assert.AreEqual(1, entry.Deaths);
            Assert.AreEqual(1, entry.Captures);
            Assert.AreEqual(20, entry.CoinsDeposited);
            Assert.AreEqual(5, entry.FlagCarrySeconds);
            Assert.AreEqual(1, entry.FlagReturns);

            // Default weights: 2*10 + 20*0.75 + 5*1 + 1*20 = 60 earned points (deaths excluded).
            float lifePoints = LifePoints(id);
            Assert.AreEqual(60f, lifePoints, 0.001f, $"Earned life points must be non-zero for PlayerId {id}.");
        }

        // Release all five and verify RestoreEntry also succeeds for 20, 21, 48, and 250.
        foreach (int id in auditIds)
            Assert.IsTrue(ReleasePlayer(id));

        int[] restoreIds = { 20, 21, 48, 250 };
        foreach (int newId in restoreIds)
        {
            var held = new ReconnectHeldSlot
            {
                Team = 2,
                DisplayName = $"Rejoined_{newId}",
                Kills = 4,
                Deaths = 2,
                Captures = 0,
                CoinsDeposited = 16,
                FlagCarrySeconds = 8,
                FlagReturns = 1
            };

            Assert.IsTrue(RestoreEntry(newId, held.Team, held.DisplayName, held),
                $"RestoreEntry must succeed for PlayerId {newId}.");
            Assert.IsTrue(TryGetEntry(statsManager, newId, out EntrySnapshot restored));
            Assert.AreEqual(newId, restored.PlayerId);
            Assert.AreEqual(4, restored.Kills);
            Assert.AreEqual(2, restored.Deaths);
            Assert.AreEqual(16, restored.CoinsDeposited);
            Assert.AreEqual(8, restored.FlagCarrySeconds);
            Assert.AreEqual(1, restored.FlagReturns);
            Assert.AreEqual(0f, LifePoints(newId), 0.001f,
                $"Restored entry for PlayerId {newId} must baseline lifeStartScore to restored earned score.");
        }
    }

    [Test]
    public void TwentySimultaneousPlayers_WithNonSequentialIds_TrackIndependentStats()
    {
        int[] playerIds =
        {
            0, 2, 6, 11, 19, 20, 21, 24, 31, 39,
            48, 57, 68, 82, 95, 114, 150, 222, 512, 999
        };
        Assert.AreEqual(20, playerIds.Length);

        for (int i = 0; i < playerIds.Length; i++)
        {
            int id = playerIds[i];
            Assert.IsTrue(RegisterPlayer(id, team: (i % 2) + 1, $"P{id}"));

            PlayerRef player = PlayerRef.FromIndex(id);
            for (int k = 0; k <= i % 4; k++)
                Invoke(statsManager, "RecordKill", player);
            Invoke(statsManager, "RecordDeposit", player, (i + 1) * 4);
        }

        Assert.AreEqual(20, (int)GetProperty(statsManager, "ActivePlayerCount"));

        for (int i = 0; i < playerIds.Length; i++)
        {
            int id = playerIds[i];
            Assert.IsTrue(TryGetEntry(statsManager, id, out EntrySnapshot entry));
            Assert.AreEqual(id, entry.PlayerId);
            Assert.AreEqual((i % 2) + 1, entry.Team);
            Assert.AreEqual($"P{id}", entry.DisplayName);
            Assert.AreEqual((i % 4) + 1, entry.Kills);
            Assert.AreEqual((i + 1) * 4, entry.CoinsDeposited);
        }
    }

    [Test]
    public void RepeatedJoinsAndDepartures_ExceedingTwentyCumulativeConnections_SucceedWithinCap()
    {
        var connected = new List<int>();

        for (int cumulativeId = 0; cumulativeId < 60; cumulativeId++)
        {
            if (connected.Count == 20)
            {
                int evictIndex = (cumulativeId * 3) % connected.Count;
                int leavingId = connected[evictIndex];
                connected.RemoveAt(evictIndex);

                Assert.IsTrue(ReleasePlayer(leavingId));
                Assert.IsFalse(TryGetEntry(statsManager, leavingId, out _));
            }

            Assert.IsTrue(RegisterPlayer(cumulativeId, team: (cumulativeId % 2) + 1, $"Conn{cumulativeId}"));
            Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(cumulativeId));
            connected.Add(cumulativeId);

            Assert.AreEqual(connected.Count, (int)GetProperty(statsManager, "ActivePlayerCount"));
            Assert.IsTrue(TryGetEntry(statsManager, cumulativeId, out EntrySnapshot current));
            Assert.AreEqual(1, current.Kills);
        }
    }

    [Test]
    public void SlotReuse_ClearsPreviousOccupantStatsStateAndLifeStartScore()
    {
        Assert.IsTrue(RegisterPlayer(19, team: 1, "Veteran"));
        Assert.IsTrue(TryGetSlotIndex(statsManager, 19, out int firstSlot));

        PlayerRef p19 = PlayerRef.FromIndex(19);
        for (int i = 0; i < 6; i++)
            Invoke(statsManager, "RecordKill", p19);
        Invoke(statsManager, "RecordDeath", p19);
        Invoke(statsManager, "RecordCapture", p19);
        Invoke(statsManager, "RecordDeposit", p19, 40);
        Invoke(statsManager, "RecordFlagCarrySeconds", p19, 15);
        Invoke(statsManager, "RecordFlagReturn", p19);
        Invoke(statsManager, "SetDead", 19, true);
        // Seed a high lifeStartScore (125 points) on physical slot 0 before departure.
        Invoke(statsManager, "BeginLife", 19);
        Assert.AreEqual(0f, LifePoints(19), 0.001f);

        Assert.IsTrue(ReleasePlayer(19));
        Assert.IsFalse(TryGetEntry(statsManager, 19, out _));

        // New player with ID 48 reuses that exact physical slot.
        Assert.IsTrue(RegisterPlayer(48, team: 2, "FreshJoiner"));
        Assert.IsTrue(TryGetSlotIndex(statsManager, 48, out int reusedSlot));
        Assert.AreEqual(firstSlot, reusedSlot, "Freed physical slot should be reused.");

        Assert.IsTrue(TryGetEntry(statsManager, 48, out EntrySnapshot fresh));
        Assert.IsTrue(fresh.Active);
        Assert.AreEqual(48, fresh.PlayerId);
        Assert.AreEqual(2, fresh.Team);
        Assert.AreEqual("FreshJoiner", fresh.DisplayName);
        Assert.IsFalse(fresh.IsDead);
        Assert.AreEqual(0, fresh.Kills);
        Assert.AreEqual(0, fresh.Deaths);
        Assert.AreEqual(0, fresh.Captures);
        Assert.AreEqual(0, fresh.CoinsDeposited);
        Assert.AreEqual(0, fresh.FlagCarrySeconds);
        Assert.AreEqual(0, fresh.FlagReturns);
        Assert.AreEqual(0f, LifePoints(48), 0.001f);

        // Earning a single kill (+10) must immediately yield 10 life points, proving the prior
        // occupant's 125-point lifeStartScore baseline was cleared on release/reuse.
        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(48));
        Assert.AreEqual(10f, LifePoints(48), 0.001f);
    }

    [Test]
    public void ReconnectLifecycle_CapturesBeforeSlotRelease_AndRestoresUnderNewPlayerIdWithBaseline()
    {
        NetworkBehaviour match = SpawnSceneSingleton(matchManagerType, "MatchManager", sceneIndex: 2);
        SetProperty(match, "Phase", MatchPhase.Live);

        Component gameNet = CreateConfiguredGameNetworkManager();
        PlayerRef originalPlayer = PlayerRef.FromIndex(20);
        const string identityToken = "aabbccddeeff00112233445566778899";

        IDictionary tokensByPlayer = (IDictionary)GetField(gameNet, "tokensByPlayer");
        tokensByPlayer[originalPlayer] = identityToken;
        LobbySessionHandoff handoff = (LobbySessionHandoff)GetField(gameNet, "lobbyHandoff");
        handoff.SetTeam(20, 2);
        handoff.SetNickname(20, "ReconnectHero");

        Assert.IsTrue(RegisterPlayer(20, team: 2, "ReconnectHero"));
        Assert.IsTrue(TryGetSlotIndex(statsManager, 20, out int originalSlot));
        Invoke(statsManager, "RecordKill", originalPlayer);
        Invoke(statsManager, "RecordKill", originalPlayer);
        Invoke(statsManager, "RecordKill", originalPlayer);
        Invoke(statsManager, "RecordDeath", originalPlayer);
        Invoke(statsManager, "RecordDeposit", originalPlayer, 20);
        Invoke(statsManager, "RecordFlagReturn", originalPlayer);

        // In GameMode.Single, non-local PlayerId 20 has no registered Runner PlayerObject, so
        // ServerCaptureForReconnect logs its expected avatar-missing error while still capturing
        // all MatchStatsManager stats BEFORE releasing the roster slot.
        LogAssert.Expect(LogType.Error, new Regex(@"ServerCaptureForReconnect: no avatar for Player 20"));
        Invoke(gameNet, "OnPlayerLeft", runner, originalPlayer);

        // 1) Old slot was released after capture, so PlayerId 20 is gone and another joiner can take its slot.
        Assert.IsFalse(TryGetEntry(statsManager, 20, out _));
        Assert.AreEqual(0, (int)GetProperty(statsManager, "ActivePlayerCount"));
        Assert.IsTrue(RegisterPlayer(21, team: 1, "SlotTaker"));
        Assert.IsTrue(TryGetSlotIndex(statsManager, 21, out int reusedByOther));
        Assert.AreEqual(originalSlot, reusedByOther);

        // 2) Held reconnect record captured PlayerId 20's exact stats before the slot was scrubbed.
        ReconnectRegistry registry = (ReconnectRegistry)GetField(gameNet, "reconnectRegistry");
        Assert.IsTrue(registry.TryClaim(identityToken, out ReconnectHeldSlot captured));
        Assert.IsNotNull(captured);
        Assert.AreEqual(2, captured.Team);
        Assert.AreEqual("ReconnectHero", captured.DisplayName);
        Assert.AreEqual(3, captured.Kills);
        Assert.AreEqual(1, captured.Deaths);
        Assert.AreEqual(20, captured.CoinsDeposited);
        Assert.AreEqual(1, captured.FlagReturns);

        // 3) Reconnect under brand-new high PlayerId 48 into a different physical slot.
        Assert.IsTrue(RestoreEntry(48, captured.Team, captured.DisplayName, captured));
        Assert.IsTrue(TryGetSlotIndex(statsManager, 48, out int newSlot));
        Assert.AreNotEqual(originalSlot, newSlot);

        Assert.IsTrue(TryGetEntry(statsManager, 48, out EntrySnapshot restored));
        Assert.AreEqual(48, restored.PlayerId);
        Assert.AreEqual(2, restored.Team);
        Assert.AreEqual("ReconnectHero", restored.DisplayName);
        Assert.AreEqual(3, restored.Kills);
        Assert.AreEqual(1, restored.Deaths);
        Assert.AreEqual(20, restored.CoinsDeposited);
        Assert.AreEqual(1, restored.FlagReturns);

        // Post-reconnect life starts with 0 life points (restored points are not double-counted),
        // and new points earned in this life accumulate from that baseline.
        Assert.AreEqual(0f, LifePoints(48), 0.001f);
        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(48));
        Assert.AreEqual(10f, LifePoints(48), 0.001f);
    }

    [Test]
    public void RespawnCalculations_UseLifePointsAndPriorDeaths_ForHighPlayerIdsAndReconnects()
    {
        NetworkBehaviour match = SpawnSceneSingleton(matchManagerType, "MatchManager", sceneIndex: 3);
        SetProperty(match, "Phase", MatchPhase.Live);
        // Configure half-way progress (liveElapsed = 150s of 300s -> progress = 0.5).
        SetField(match, "liveDurationSeconds", 300f);
        SetField(match, "liveStartTick", (int)runner.Tick - Mathf.RoundToInt(150f / runner.DeltaTime));

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
        Assert.IsNotNull(prefab, "PlayerPrefab.prefab must exist.");

        PlayerRef highPlayer = PlayerRef.FromIndex(48);
        NetworkObject playerObj = runner.Spawn(prefab, Vector3.zero, Quaternion.identity, runner.LocalPlayer);
        Assert.IsNotNull(playerObj);
        ForceInputAuthority(playerObj, highPlayer);
        Assert.AreEqual(48, playerObj.InputAuthority.PlayerId);

        Component handler = playerObj.GetComponent(Type.GetType("PlayerStatsHandler, Assembly-CSharp", true));
        Assert.IsNotNull(handler);

        // Simulate reconnecting player under ID 48 with 2 earlier deaths and 30 restored points,
        // who then earns 2 kills (+20 life points) before dying a 3rd time.
        var restoredSlot = new ReconnectHeldSlot
        {
            Team = 1,
            DisplayName = "HighIdPlayer",
            Kills = 3,
            Deaths = 2
        };
        Assert.IsTrue(RestoreEntry(48, 1, "HighIdPlayer", restoredSlot));
        Assert.AreEqual(0f, LifePoints(48), 0.001f);

        Invoke(statsManager, "RecordKill", highPlayer);
        Invoke(statsManager, "RecordKill", highPlayer);
        Assert.AreEqual(20f, LifePoints(48), 0.001f);

        // ReportDeathToStats increments Deaths from 2 -> 3 (so priorDeaths = 2) and marks IsDead.
        Invoke(handler, "ReportDeathToStats");
        Assert.IsTrue(TryGetEntry(statsManager, 48, out EntrySnapshot afterDeath));
        Assert.IsTrue(afterDeath.IsDead);
        Assert.AreEqual(3, afterDeath.Deaths);

        RespawnDelay actualDelay = (RespawnDelay)Invoke(handler, "ComputeRespawnDelay");

        float progress = RespawnFormula.Progress(
            MatchPhase.Live,
            (float)GetProperty(match, "LiveElapsedSeconds"),
            (float)GetProperty(match, "LiveDurationSeconds"));
        var tuning = new RespawnTuning
        {
            StartSeconds = (float)GetField(handler, "respawnStartSeconds"),
            EndSeconds = (float)GetField(handler, "respawnEndSeconds"),
            FloorSeconds = (float)GetField(handler, "respawnFloorSeconds"),
            PointsFalloff = (float)GetField(handler, "lifePointsFalloff"),
            SecondsPerDeath = (float)GetField(handler, "respawnSecondsPerDeath"),
            MaxBaseSeconds = (float)GetField(handler, "respawnMaxBaseSeconds")
        };
        RespawnDelay expectedDelay = RespawnFormula.Compute(progress, priorDeaths: 2, lifePoints: 20f, tuning);

        Assert.Greater(actualDelay.DeathSeconds, 0f, "Restored priorDeaths on PlayerId 48 must contribute death penalty.");
        Assert.Greater(actualDelay.BonusSeconds, 0f, "Earned LifePoints on PlayerId 48 must grant respawn bonus.");
        Assert.AreEqual(expectedDelay.TimeSeconds, actualDelay.TimeSeconds, 0.001f);
        Assert.AreEqual(expectedDelay.DeathSeconds, actualDelay.DeathSeconds, 0.001f);
        Assert.AreEqual(expectedDelay.BonusSeconds, actualDelay.BonusSeconds, 0.001f);
        Assert.AreEqual(expectedDelay.TotalSeconds, actualDelay.TotalSeconds, 0.001f);

        // Respawn clears IsDead and resets LifePoints baseline to 0 for the next life.
        Invoke(handler, "Respawn");
        Assert.IsTrue(TryGetEntry(statsManager, 48, out EntrySnapshot afterRespawn));
        Assert.IsFalse(afterRespawn.IsDead);
        Assert.AreEqual(0f, LifePoints(48), 0.001f);
    }

    [Test]
    public void DuplicateRegistration_InvalidIds_FullCapacity_UnspawnedAccess_AndFailedSpawn_AreSafe()
    {
        // 1) Invalid negative IDs (PlayerRef.None = -1, MasterClient = -2) are rejected safely.
        LogAssert.Expect(LogType.Warning, new Regex(@"RegisterPlayer: invalid playerId -1"));
        Assert.IsFalse(RegisterPlayer(PlayerRef.None.PlayerId, 1, "None"));
        LogAssert.Expect(LogType.Warning, new Regex(@"RegisterPlayer: invalid playerId -2"));
        Assert.IsFalse(RegisterPlayer(PlayerRef.MasterClient.PlayerId, 1, "Master"));
        Assert.IsFalse(ReleasePlayer(-1));
        Assert.AreEqual(0, (int)GetProperty(statsManager, "ActivePlayerCount"));

        // 2) Duplicate registration keeps the same physical slot and preserves live stats.
        Assert.IsTrue(RegisterPlayer(48, 1, "InitialName"));
        Assert.IsTrue(TryGetSlotIndex(statsManager, 48, out int slot48));
        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(48));
        Assert.IsTrue(RegisterPlayer(48, 2, "UpdatedName"));
        Assert.IsTrue(TryGetSlotIndex(statsManager, 48, out int slot48AfterDup));
        Assert.AreEqual(slot48, slot48AfterDup);
        Assert.AreEqual(1, (int)GetProperty(statsManager, "ActivePlayerCount"));
        Assert.IsTrue(TryGetEntry(statsManager, 48, out EntrySnapshot dupEntry));
        Assert.AreEqual(2, dupEntry.Team);
        Assert.AreEqual("UpdatedName", dupEntry.DisplayName);
        Assert.AreEqual(1, dupEntry.Kills);

        // 3) Fill remaining 19 slots -> 21st distinct player rejected cleanly without corrupting slots.
        for (int i = 0; i < 19; i++)
            Assert.IsTrue(RegisterPlayer(100 + i, 1, $"Fill{i}"));
        Assert.AreEqual(20, (int)GetProperty(statsManager, "ActivePlayerCount"));

        LogAssert.Expect(LogType.Error, new Regex(@"cannot register playerId 999"));
        Assert.IsFalse(RegisterPlayer(999, 1, "Overflow"));
        Assert.AreEqual(20, (int)GetProperty(statsManager, "ActivePlayerCount"));
        Assert.IsTrue(TryGetEntry(statsManager, 48, out EntrySnapshot intact48));
        Assert.AreEqual(1, intact48.Kills);

        // 4) Unspawned MatchStatsManager access never throws NullChecksForNetworkedProperties.
        var unspawnedGo = Track(new GameObject("UnspawnedStatsManager"));
        unspawnedGo.SetActive(false);
        unspawnedGo.AddComponent<NetworkObject>();
        var unspawnedStats = (NetworkBehaviour)unspawnedGo.AddComponent(statsManagerType);
        Assert.IsFalse(TryGetEntry(unspawnedStats, 48, out _));
        Assert.IsFalse((bool)Invoke(unspawnedStats, "RegisterPlayer", 48, 1, "Noop"));
        Assert.IsFalse((bool)Invoke(unspawnedStats, "ReleasePlayer", 48));
        Assert.AreEqual(0f, (float)Invoke(unspawnedStats, "LifePoints", 48));
        Invoke(unspawnedStats, "ResetAll");

        // 5) Failed avatar spawn (missing playerPrefab) rolls back bookkeeping, returns restore,
        //    and does NOT allocate or overwrite a MatchStatsManager slot.
        Invoke(statsManager, "ResetAll");
        Assert.AreEqual(0, (int)GetProperty(statsManager, "ActivePlayerCount"));

        Component gameNet = CreateConfiguredGameNetworkManager();
        PlayerRef localPlayer = runner.LocalPlayer;
        Assert.IsTrue(localPlayer.IsRealPlayer);
        LobbySessionHandoff handoff = (LobbySessionHandoff)GetField(gameNet, "lobbyHandoff");
        handoff.SetTeam(localPlayer.PlayerId, 2);
        handoff.SetNickname(localPlayer.PlayerId, "RetryMe");
        var pendingSlot = new ReconnectHeldSlot { Team = 2, DisplayName = "RetryMe", Kills = 5 };
        IDictionary pendingRestores = (IDictionary)GetField(gameNet, "pendingRestores");
        pendingRestores[localPlayer] = pendingSlot;

        LogAssert.Expect(LogType.Error, "Player prefab not assigned!");
        NetworkBehaviour spawner = SpawnSceneSingleton(
            spawnManagerType,
            "NetworkedSpawnManager_FailTest",
            sceneIndex: 4,
            beforeAttach: b =>
            {
                Transform[] dummySpawns = { b.transform };
                SetField(b, "team1SpawnPoints", dummySpawns);
                SetField(b, "team2SpawnPoints", dummySpawns);
            });
        Assert.IsNotNull(spawner);

        Assert.AreEqual(0, (int)GetProperty(statsManager, "ActivePlayerCount"),
            "Failed spawn must not register a MatchStatsManager entry.");
        Assert.IsTrue(pendingRestores.Contains(localPlayer),
            "Failed spawn must return the unconsumed ReconnectHeldSlot so retry still restores.");
    }

    [Test]
    public void FreshMatchInitialization_ResetAll_AndPreSpawnedSceneOrder_PreserveInvariants()
    {
        Assert.IsTrue(RegisterPlayer(20, 1, "P20"));
        Assert.IsTrue(RegisterPlayer(48, 2, "P48"));
        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(20));
        Invoke(statsManager, "BeginLife", 20);

        Invoke(statsManager, "ResetAll");

        Assert.AreEqual(0, (int)GetProperty(statsManager, "ActivePlayerCount"));
        Assert.IsFalse(TryGetEntry(statsManager, 20, out _));
        Assert.IsFalse(TryGetEntry(statsManager, 48, out _));

        // Fresh player in slot 0 starts with clean baseline.
        Assert.IsTrue(RegisterPlayer(77, 1, "FreshMatchPlayer"));
        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(77));
        Assert.AreEqual(10f, LifePoints(77), 0.001f);

        // Simulate Gameplay.unity scene order where NetworkedSpawnManager registers an active player
        // right after Attach and BEFORE MatchStatsManager.Spawned() runs: active entry must survive!
        Invoke(statsManager, "Spawned");
        Assert.IsTrue(TryGetEntry(statsManager, 77, out EntrySnapshot survived));
        Assert.AreEqual("FreshMatchPlayer", survived.DisplayName);
        Assert.AreEqual(1, survived.Kills);
        Assert.AreEqual(10f, LifePoints(77), 0.001f);
    }

    [Test]
    public void ClientAndLateJoinerScoreboard_RendersConsistentRowsForHighNonSequentialPlayerIds()
    {
        Assert.IsTrue(RegisterPlayer(0, 1, "HostZero"));
        Assert.IsTrue(RegisterPlayer(19, 2, "TempLeaver"));
        Assert.IsTrue(RegisterPlayer(20, 1, "Twenty"));
        Assert.IsTrue(RegisterPlayer(21, 2, "TwentyOne"));
        Assert.IsTrue(RegisterPlayer(48, 1, "FortyEight"));
        Assert.IsTrue(RegisterPlayer(105, 2, "LateHigh"));

        // Release 19 and reuse its physical slot for 77.
        Assert.IsTrue(ReleasePlayer(19));
        Assert.IsTrue(RegisterPlayer(77, 2, "SlotReuser77"));

        // Distinct stats (including a deliberate score+kills tie between 21 and 48 to verify PlayerId tie-break).
        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(77));
        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(77));
        Invoke(statsManager, "RecordFlagReturn", PlayerRef.FromIndex(77)); // 40 pts

        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(21)); // 10 pts, 1 kill
        Invoke(statsManager, "RecordKill", PlayerRef.FromIndex(48)); // 10 pts, 1 kill
        Invoke(statsManager, "RecordDeposit", PlayerRef.FromIndex(20), 20); // 15 pts, 0 kills
        Invoke(statsManager, "RecordDeath", PlayerRef.FromIndex(105)); // -10 pts

        // Create a second MatchStatsManager representing a late-joining client replica:
        // NEVER call RegisterPlayer / RestoreEntry / ReleasePlayer on it; copy ONLY the replicated
        // NetworkArray<PlayerStatEntry> elements (0..19) as Fusion snapshot replication does.
        SetPropertyStatic(statsManagerType, "Instance", null);
        NetworkBehaviour clientReplica = SpawnSceneSingleton(statsManagerType, "ClientReplicaStatsManager", sceneIndex: 5);
        SetPropertyStatic(statsManagerType, "Instance", statsManager);

        CopyReplicatedEntries(source: statsManager, destination: clientReplica);

        // Build two ScoreboardPanels (server view with local=0, late-joiner client view with local=48)
        // and feed them DIFFERENT ActivePlayers iteration orders (plus departed player 19 still lingering).
        Component serverBoard = BuildScoreboardUi("ServerScoreboard", out Transform serverRows);
        Component clientBoard = BuildScoreboardUi("ClientScoreboard", out Transform clientRows);

        var serverActiveOrder = new List<PlayerRef>
        {
            PlayerRef.FromIndex(0),
            PlayerRef.FromIndex(19), // departed — must be ignored
            PlayerRef.FromIndex(20),
            PlayerRef.FromIndex(21),
            PlayerRef.FromIndex(48),
            PlayerRef.FromIndex(77),
            PlayerRef.FromIndex(105)
        };
        var clientShuffledOrder = new List<PlayerRef>
        {
            PlayerRef.FromIndex(105),
            PlayerRef.FromIndex(48),
            PlayerRef.FromIndex(77),
            PlayerRef.FromIndex(19), // departed — must be ignored
            PlayerRef.FromIndex(21),
            PlayerRef.FromIndex(0),
            PlayerRef.FromIndex(20)
        };

        Invoke(serverBoard, "PaintRowsForPlayers", statsManager, serverActiveOrder, PlayerRef.FromIndex(0));
        Invoke(clientBoard, "PaintRowsForPlayers", clientReplica, clientShuffledOrder, PlayerRef.FromIndex(48));

        List<RenderedRow> serverRendered = ReadActiveRows(serverRows);
        List<RenderedRow> clientRendered = ReadActiveRows(clientRows);

        // Expected deterministic order across all peers:
        // 1. SlotReuser77 (40)
        // 2. Twenty (15)
        // 3. TwentyOne (10, 1 kill, id 21)
        // 4. FortyEight (10, 1 kill, id 48)
        // 5. HostZero (0, 0 kills, id 0)
        // 6. LateHigh (-10, 0 kills, id 105)
        string[] expectedNames = { "SlotReuser77", "Twenty", "TwentyOne", "FortyEight", "HostZero", "LateHigh" };
        string[] expectedScores = { "40", "15", "10", "10", "0", "-10" };

        Assert.AreEqual(expectedNames.Length, serverRendered.Count);
        Assert.AreEqual(expectedNames.Length, clientRendered.Count);

        for (int i = 0; i < expectedNames.Length; i++)
        {
            Assert.AreEqual($"{i + 1}.", serverRendered[i].Rank);
            Assert.AreEqual(expectedNames[i], serverRendered[i].Name);
            Assert.AreEqual(expectedScores[i], serverRendered[i].Score);

            Assert.AreEqual(serverRendered[i].Rank, clientRendered[i].Rank);
            Assert.AreEqual(serverRendered[i].Name, clientRendered[i].Name);
            Assert.AreEqual(serverRendered[i].Score, clientRendered[i].Score);
            Assert.AreEqual(serverRendered[i].Kd, clientRendered[i].Kd);

            // Local highlight outlines HostZero on server and FortyEight on client48.
            Assert.AreEqual(expectedNames[i] == "HostZero", serverRendered[i].SelfHighlighted);
            Assert.AreEqual(expectedNames[i] == "FortyEight", clientRendered[i].SelfHighlighted);
        }
    }

    // ============================
    // Helpers
    // ============================

    private struct EntrySnapshot
    {
        public bool Active;
        public int PlayerId;
        public byte Team;
        public string DisplayName;
        public bool IsDead;
        public int Kills;
        public int Deaths;
        public int Captures;
        public int CoinsDeposited;
        public int FlagCarrySeconds;
        public int FlagReturns;
    }

    private struct RenderedRow
    {
        public string Rank;
        public string Name;
        public string Score;
        public string Kd;
        public bool SelfHighlighted;
    }

    private GameObject Track(GameObject go)
    {
        cleanupObjects.Add(go);
        return go;
    }

    private NetworkBehaviour SpawnSceneSingleton(
        Type behaviourType,
        string name,
        int sceneIndex,
        Action<NetworkBehaviour> beforeAttach = null)
    {
        var go = Track(new GameObject(name));
        var netObj = go.AddComponent<NetworkObject>();
        var behaviour = (NetworkBehaviour)go.AddComponent(behaviourType);
        beforeAttach?.Invoke(behaviour);
        netObj.NetworkedBehaviours = new[] { behaviour };
        netObj.NestedObjects = Array.Empty<NetworkObject>();
        runner.RegisterSceneObjects(SceneRef.FromIndex(sceneIndex), new[] { netObj });
        Assert.IsTrue(netObj.IsValid, $"{name} NetworkObject failed to attach.");
        return behaviour;
    }

    private static unsafe void ForceInputAuthority(NetworkObject netObj, PlayerRef player)
    {
        FieldInfo ptrField = typeof(NetworkObject).GetField("Ptr", Members);
        Assert.IsNotNull(ptrField, "NetworkObject.Ptr field must exist.");

        NetworkObjectHeader* header = (NetworkObjectHeader*)Pointer.Unbox(ptrField.GetValue(netObj));
        Assert.IsTrue(header != null, "NetworkObjectHeader pointer must be non-null.");
        header->InputAuthority = player;
    }

    private Component CreateConfiguredGameNetworkManager()
    {
        var go = Track(new GameObject("TestGameNetworkManager"));
        // Keep inactive during AddComponent so Start() does not launch a second dedicated server runner.
        go.SetActive(false);
        Component manager = go.AddComponent(gameNetManagerType);
        SetField(manager, "runner", runner);
        SetPropertyStatic(gameNetManagerType, "Instance", manager);
        return manager;
    }

    private bool RegisterPlayer(int playerId, int team, string name) =>
        (bool)Invoke(statsManager, "RegisterPlayer", playerId, team, name);

    private bool RestoreEntry(int playerId, int team, string name, ReconnectHeldSlot slot) =>
        (bool)Invoke(statsManager, "RestoreEntry", playerId, team, name, slot);

    private bool ReleasePlayer(int playerId) =>
        (bool)Invoke(statsManager, "ReleasePlayer", playerId);

    private float LifePoints(int playerId) =>
        (float)Invoke(statsManager, "LifePoints", playerId);

    private bool TryGetSlotIndex(NetworkBehaviour target, int playerId, out int slotIndex)
    {
        object[] args = { playerId, -1 };
        bool ok = (bool)target.GetType().GetMethod("TryGetSlotIndex", Members).Invoke(target, args);
        slotIndex = (int)args[1];
        return ok;
    }

    private bool TryGetEntry(NetworkBehaviour target, int playerId, out EntrySnapshot snapshot)
    {
        object[] args = { playerId, Activator.CreateInstance(statEntryType) };
        bool ok = (bool)target.GetType().GetMethod("TryGetEntry", Members).Invoke(target, args);
        if (!ok)
        {
            snapshot = default;
            return false;
        }

        object raw = args[1];
        object displayNameObj = statEntryType.GetField("DisplayName", Members).GetValue(raw);
        string displayName = (string)displayNameObj.GetType().GetProperty("Value", Members).GetValue(displayNameObj);

        snapshot = new EntrySnapshot
        {
            Active = (NetworkBool)statEntryType.GetField("Active", Members).GetValue(raw),
            PlayerId = (int)statEntryType.GetField("PlayerId", Members).GetValue(raw),
            Team = (byte)statEntryType.GetField("Team", Members).GetValue(raw),
            DisplayName = displayName,
            IsDead = (NetworkBool)statEntryType.GetField("IsDead", Members).GetValue(raw),
            Kills = (int)statEntryType.GetField("Kills", Members).GetValue(raw),
            Deaths = (int)statEntryType.GetField("Deaths", Members).GetValue(raw),
            Captures = (int)statEntryType.GetField("Captures", Members).GetValue(raw),
            CoinsDeposited = (int)statEntryType.GetField("CoinsDeposited", Members).GetValue(raw),
            FlagCarrySeconds = (int)statEntryType.GetField("FlagCarrySeconds", Members).GetValue(raw),
            FlagReturns = (int)statEntryType.GetField("FlagReturns", Members).GetValue(raw)
        };
        return true;
    }

    private static void CopyReplicatedEntries(NetworkBehaviour source, NetworkBehaviour destination)
    {
        object srcEntries = GetProperty(source, "Entries");
        object dstEntries = GetProperty(destination, "Entries");
        MethodInfo getter = srcEntries.GetType().GetMethod("Get", Members);
        MethodInfo setter = dstEntries.GetType().GetMethod("Set", Members);

        for (int i = 0; i < 20; i++)
        {
            object element = getter.Invoke(srcEntries, new object[] { i });
            setter.Invoke(dstEntries, new[] { (object)i, element });
        }
    }

    private Component BuildScoreboardUi(string name, out Transform rowContainer)
    {
        var root = Track(new GameObject(name, typeof(RectTransform), typeof(Canvas)));
        var panelRoot = new GameObject("PanelRoot", typeof(RectTransform));
        panelRoot.transform.SetParent(root.transform, false);

        var containerGo = new GameObject("Rows", typeof(RectTransform));
        containerGo.transform.SetParent(panelRoot.transform, false);
        rowContainer = containerGo.transform;

        var templateGo = new GameObject("RowTemplate", typeof(RectTransform));
        templateGo.transform.SetParent(rowContainer, false);
        Component rowView = templateGo.AddComponent(scoreboardRowViewType);

        SetField(rowView, "teamStripe", CreateImage(templateGo.transform, "TeamStripe"));
        SetField(rowView, "selfOutline", CreateImage(templateGo.transform, "SelfOutline"));
        SetField(rowView, "rankText", CreateText(templateGo.transform, "Rank"));
        SetField(rowView, "nameText", CreateText(templateGo.transform, "Name"));
        SetField(rowView, "scoreText", CreateText(templateGo.transform, "Score"));
        SetField(rowView, "kdText", CreateText(templateGo.transform, "KD"));
        SetField(rowView, "capturesText", CreateText(templateGo.transform, "Captures"));
        SetField(rowView, "coinsText", CreateText(templateGo.transform, "Coins"));
        SetField(rowView, "carryTimeText", CreateText(templateGo.transform, "Carry"));
        SetField(rowView, "returnsText", CreateText(templateGo.transform, "Returns"));
        SetField(rowView, "deadIcon", CreateImage(templateGo.transform, "Dead"));
        SetField(rowView, "carryIcon", CreateImage(templateGo.transform, "CarryIcon"));
        templateGo.SetActive(false);

        Component board = root.AddComponent(scoreboardPanelType);
        SetField(board, "panelRoot", panelRoot);
        SetField(board, "rowContainer", rowContainer);
        SetField(board, "rowTemplate", rowView);
        return board;
    }

    private List<RenderedRow> ReadActiveRows(Transform rowContainer)
    {
        var list = new List<RenderedRow>();
        for (int i = 0; i < rowContainer.childCount; i++)
        {
            Transform child = rowContainer.GetChild(i);
            if (!child.gameObject.activeSelf) continue;

            Component view = child.GetComponent(scoreboardRowViewType);
            if (view == null) continue;

            list.Add(new RenderedRow
            {
                Rank = ((TextMeshProUGUI)GetField(view, "rankText")).text,
                Name = ((TextMeshProUGUI)GetField(view, "nameText")).text,
                Score = ((TextMeshProUGUI)GetField(view, "scoreText")).text,
                Kd = ((TextMeshProUGUI)GetField(view, "kdText")).text,
                SelfHighlighted = ((Image)GetField(view, "selfOutline")).enabled
            });
        }
        return list;
    }

    private static Image CreateImage(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        return go.GetComponent<Image>();
    }

    private static TextMeshProUGUI CreateText(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        return go.GetComponent<TextMeshProUGUI>();
    }

    private static FieldInfo PresentationField(string name) =>
        Type.GetType("DedicatedServerPresentation, Assembly-CSharp", true)
            .GetField(name, StaticMembers);

    private static object Invoke(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, Members).Invoke(target, args);

    private static object GetField(object target, string name) =>
        target.GetType().GetField(name, Members).GetValue(target);

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, Members).SetValue(target, value);

    private static object GetProperty(object target, string name) =>
        target.GetType().GetProperty(name, Members).GetValue(target);

    private static void SetProperty(object target, string name, object value) =>
        target.GetType().GetProperty(name, Members).SetValue(target, value);

    private static void SetPropertyStatic(Type type, string name, object value) =>
        type.GetProperty(name, StaticMembers).SetValue(null, value);
}

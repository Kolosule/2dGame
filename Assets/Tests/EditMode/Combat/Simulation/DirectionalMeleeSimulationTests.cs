using System;
using System.Collections;
using System.Reflection;
using Fusion;
using Fusion.Addons.Physics;
using Game.Combat.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;
using Object = UnityEngine.Object;

public class DirectionalMeleeSimulationTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private NetworkRunner runner;
    private GameObject settingsObject;
    private GameObject floor;
    private ScriptableObject config;
    private Type inputType;

    private sealed class Player
    {
        public NetworkObject Object;
        public Component Combat;
        public Component Movement;
        public Component Stats;
        public Component Animator;
        public Rigidbody2D Body;
    }

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        inputType = Type.GetType("NetInput, Assembly-CSharp", true);
        config = ScriptableObject.CreateInstance(Type.GetType("CombatConfig, Assembly-CSharp", true));
        settingsObject = new GameObject("Directional combat settings");
        settingsObject.SetActive(false);
        Component settings = settingsObject.AddComponent(Type.GetType("GameSettingsManager, Assembly-CSharp", true));
        SetField(settings, "combatConfig", config);
        settingsObject.SetActive(true);

        floor = new GameObject("Directional combat floor");
        floor.layer = LayerMask.NameToLayer("Ground");
        floor.transform.position = new Vector3(0f, -0.5f, 0f);
        floor.AddComponent<BoxCollider2D>().size = new Vector2(100f, 1f);

        var runnerObject = new GameObject("Directional combat runner");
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
        Assert.IsTrue(start.IsCompleted,
            $"Offline Fusion startup timed out (playing={Application.isPlaying}, paused={EditorApplication.isPaused}, running={runner.IsRunning}).");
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
        if (settingsObject != null) Object.DestroyImmediate(settingsObject);
        if (config != null) Object.DestroyImmediate(config);
        if (floor != null) Object.DestroyImmediate(floor);
        yield return new ExitPlayMode();
    }

    [Test]
    public void GroundedDownDoesNotCommitAndUpCanStartImmediately()
    {
        Player player = SpawnPlayer(new Vector2(0f, 1.05f), "Team1", inputAuthority: true);
        Assert.IsTrue((bool)Invoke(player.Movement, "IsGrounded"));
        player.Body.linearVelocity = new Vector2(3f, 0f);
        Swing(player, -1, pressed: true);

        Assert.AreEqual(0, Get<int>(player.Combat, "AttackStartTick"));
        Assert.IsTrue(Get<TickTimer>(player.Combat, "AttackCooldownTimer").ExpiredOrNotRunning(runner));
        Assert.IsTrue(Get<TickTimer>(player.Animator, "ActionTimer").ExpiredOrNotRunning(runner));
        Assert.AreEqual(new Vector2(3f, 0f), player.Body.linearVelocity);

        Swing(player, 1, pressed: true);
        Invoke(player.Animator, "Simulate");
        Assert.AreEqual((int)runner.Tick, Get<int>(player.Combat, "AttackStartTick"));
        Assert.AreEqual(1, Get<int>(player.Combat, "AttackAim"));
        Assert.AreEqual("AttackUp", Get<object>(player.Animator, "OverrideState").ToString());
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LandingCancelsDownPermanentlyWithoutResettingCommitment(bool active)
    {
        Player attacker = SpawnPlayer(new Vector2(0f, 10f), "Team1", inputAuthority: true);
        Player target = SpawnPlayer(new Vector2(0f, 8.63f), "Team2");
        Swing(attacker, -1, pressed: true);
        if (active) ActivateSwing(attacker);
        int startTick = Get<int>(attacker.Combat, "AttackStartTick");
        TickTimer cooldown = Get<TickTimer>(attacker.Combat, "AttackCooldownTimer");

        Place(attacker.Object, new Vector2(0f, 1.05f));
        Swing(attacker, -1);
        Assert.IsTrue((bool)Get<NetworkBool>(attacker.Combat, "DownAttackCancelled"));
        Assert.AreEqual(startTick, Get<int>(attacker.Combat, "AttackStartTick"));
        Assert.AreEqual(cooldown, Get<TickTimer>(attacker.Combat, "AttackCooldownTimer"));
        Assert.IsTrue(Get<bool>(attacker.Combat, "IsSwingCommitted"));
        Assert.IsTrue(Get<TickTimer>(attacker.Animator, "ActionTimer").ExpiredOrNotRunning(runner));

        Place(attacker.Object, new Vector2(0f, 10f));
        ActivateSwing(attacker);
        Swing(attacker, 1);
        Assert.AreEqual(100f, Get<float>(target.Stats, "CurrentHealth"));
        Assert.AreEqual(-1, Get<int>(attacker.Combat, "AttackAim"));
    }

    [Test]
    public void LandingDoesNotCancelAnUnrelatedShootPose()
    {
        Player player = SpawnPlayer(new Vector2(0f, 10f), "Team1", inputAuthority: true);
        Swing(player, -1, pressed: true);
        Invoke(player.Animator, "TriggerShoot");
        TickTimer shootTimer = Get<TickTimer>(player.Animator, "ActionTimer");
        Place(player.Object, new Vector2(0f, 1.05f));
        Swing(player, -1);
        Invoke(player.Animator, "Simulate");
        Assert.AreEqual(shootTimer, Get<TickTimer>(player.Animator, "ActionTimer"));
        Assert.AreEqual("Shoot", Get<object>(player.Animator, "OverrideState").ToString());
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DownSpikesNpcAndOpponentOnceWithoutMovingAttacker(bool historical)
    {
        SetField(config, "enableLagCompensation", historical);
        Player attacker = SpawnPlayer(new Vector2(0f, 10f), "Team1", inputAuthority: true);
        Player target = SpawnPlayer(new Vector2(0.7f, 8.63f), "Team2");
        NetworkObject enemy = SpawnEnemy(new Vector2(-0.7f, 8.63f));
        Component enemyHealth = Component(enemy, "Enemy");
        Rigidbody2D enemyBody = enemy.GetComponent<Rigidbody2D>();
        Step(2);
        Assert.IsTrue(runner.LocalPlayer.IsRealPlayer);
        Assert.IsNotNull(runner.LagCompensation);

        Invoke(target.Movement, "StartDash");
        Set(target.Movement, "JumpBufferCounter", 5);
        target.Body.linearVelocity = new Vector2(3f, 25f);
        enemyBody.linearVelocity = new Vector2(-3f, 25f);
        attacker.Body.linearVelocity = new Vector2(4f, 9f);
        Swing(attacker, -1, pressed: true);
        ActivateSwing(attacker);
        Swing(attacker, 1);
        Invoke(attacker.Animator, "Simulate");

        Assert.AreEqual(75f, Get<float>(target.Stats, "CurrentHealth"));
        Assert.AreEqual(75, Get<int>(enemyHealth, "CurrentHealth"));
        Assert.AreEqual(new Vector2(3f, -20f), target.Body.linearVelocity);
        Assert.AreEqual(new Vector2(-3f, -20f), enemyBody.linearVelocity);
        Assert.AreEqual(new Vector2(4f, 9f), attacker.Body.linearVelocity);
        Assert.IsFalse((bool)Invoke(target.Movement, "IsDashing"));
        Assert.AreEqual(0, Get<int>(target.Movement, "JumpBufferCounter"));
        Assert.IsTrue((bool)Invoke(enemyHealth, "IsKnockedBack"));
        Assert.AreEqual("AttackDown", Get<object>(attacker.Animator, "OverrideState").ToString());

        target.Body.linearVelocity = new Vector2(3f, 6f);
        enemyBody.linearVelocity = new Vector2(-3f, 6f);
        Swing(attacker, -1);
        Assert.AreEqual(75f, Get<float>(target.Stats, "CurrentHealth"));
        Assert.AreEqual(75, Get<int>(enemyHealth, "CurrentHealth"));
        Assert.AreEqual(6f, target.Body.linearVelocity.y);
        Assert.AreEqual(6f, enemyBody.linearVelocity.y);
    }

    [TestCase("friendly")]
    [TestCase("immune")]
    [TestCase("dead")]
    [TestCase("self")]
    [TestCase("cooldown")]
    public void RejectedTargetsKeepTheirVelocityAndDash(string rejection)
    {
        Player attacker = SpawnPlayer(new Vector2(0f, 10f), "Team1", inputAuthority: true);
        Player target = rejection == "self" ? attacker
            : SpawnPlayer(new Vector2(0f, 8.63f), rejection == "friendly" ? "Team1" : "Team2",
                immune: rejection == "immune");
        if (rejection == "dead") Set(target.Stats, "IsDead", true);
        if (rejection == "cooldown")
            Invoke(target.Stats, "ServerApplyDamage", 1f, attacker.Object.Id);
        float health = Get<float>(target.Stats, "CurrentHealth");
        Invoke(target.Movement, "StartDash");
        target.Body.linearVelocity = new Vector2(3f, 8f);

        Invoke(attacker.Combat, "TryApplyPlayerMeleeHit",
            target.Stats, new AttackHitRegistry(), false, -1, false);

        Assert.AreEqual(health, Get<float>(target.Stats, "CurrentHealth"));
        Assert.AreEqual(new Vector2(3f, 8f), target.Body.linearVelocity);
        Assert.IsTrue((bool)Invoke(target.Movement, "IsDashing"));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void OrdinaryHitsDoNotInheritAnEarlierSpike(int hitAim)
    {
        Player attacker = SpawnPlayer(new Vector2(0f, 10f), "Team1", inputAuthority: true);
        Player target = SpawnPlayer(new Vector2(1.37f, 10f), "Team2");
        NetworkObject enemy = SpawnEnemy(new Vector2(1.37f, 11f));
        Set(attacker.Combat, "AttackAim", -1);
        target.Body.linearVelocity = Vector2.zero;
        enemy.GetComponent<Rigidbody2D>().linearVelocity = Vector2.zero;
        Physics2D.SyncTransforms();

        Invoke(attacker.Combat, "ApplyMeleeHits", new Vector2(1.37f, 10f),
            new Vector2(2f, 3f), new AttackHitRegistry(), hitAim);

        Assert.AreEqual(75f, Get<float>(target.Stats, "CurrentHealth"));
        Assert.AreEqual(75, Get<int>(Component(enemy, "Enemy"), "CurrentHealth"));
        Assert.Greater(target.Body.linearVelocity.y, 0f);
        Assert.Greater(enemy.GetComponent<Rigidbody2D>().linearVelocity.y, 0f);
    }

    [Test]
    public void AimAndFacingStayCommittedWhenTheAttackerTurns()
    {
        foreach (int aim in new[] { -1, 0, 1 })
        {
            Player player = SpawnPlayer(new Vector2(aim * 5f, 10f), "Team1", inputAuthority: true);
            Swing(player, aim, pressed: true);
            object input = Input(aim == 0 ? 1 : -aim);
            inputType.GetField("Horizontal").SetValue(input, (sbyte)-1);
            Invoke(player.Movement, "Simulate", input, default(NetworkButtons), default(NetworkButtons));
            Vector2 velocity = player.Body.linearVelocity;
            ActivateSwing(player);
            Invoke(player.Combat, "Simulate", input, default(NetworkButtons), true);

            Assert.IsFalse((bool)Invoke(player.Movement, "IsFacingRight"));
            Assert.IsTrue((bool)Get<NetworkBool>(player.Combat, "AttackFacingRight"));
            Assert.AreEqual(aim, Get<int>(player.Combat, "AttackAim"));
            Assert.AreEqual(velocity, player.Body.linearVelocity, "A missed swing must not move its attacker.");
            object[] box = { Vector2.zero, Vector2.zero };
            Invoke(player.Combat, "ResolveSwingBox", box);
            Vector2 offset = aim == 0 ? new Vector2(1.37f, 0f) : new Vector2(0f, aim * 1.37f);
            Assert.Less(Vector2.Distance((Vector2)player.Object.transform.position + offset,
                (Vector2)box[0]), 0.0001f);
        }
    }

    [Test]
    public void SpikeSurvivesMovementAndStopsAtTheFloorWithoutLockingJump()
    {
        Player player = SpawnPlayer(new Vector2(-6f, 3f), "Team2");
        NetworkObject enemy = SpawnEnemy(new Vector2(6f, 3f));
        Invoke(player.Movement, "StartDash");
        player.Body.linearVelocity = new Vector2(0f, 25f);
        Invoke(player.Movement, "ApplySpike", 20f);
        Invoke(Component(enemy, "Enemy"), "ServerTakeSpikeDamage", 1, 20f);

        Invoke(player.Movement, "Simulate", Input(0), default(NetworkButtons), default(NetworkButtons));
        Assert.AreEqual(-20f, player.Body.linearVelocity.y);
        Step(20);
        Assert.GreaterOrEqual(player.Object.GetComponent<Collider2D>().bounds.min.y, -0.05f);
        Assert.GreaterOrEqual(enemy.GetComponent<Collider2D>().bounds.min.y, -0.05f);
        Assert.Less(player.Body.position.y, 2f);
        Assert.IsTrue((bool)Invoke(player.Movement, "IsGrounded"));

        NetworkButtons jump = default;
        jump.Set(0, true);
        Invoke(player.Movement, "Simulate", Input(0), jump, default(NetworkButtons));
        Assert.Greater(player.Body.linearVelocity.y, 0f);
    }

    [Test]
    public void RangedChargeBarFollowsLocalPredictedChargeAndHidesOnCancellation()
    {
        Type presentation = Type.GetType("DedicatedServerPresentation, Assembly-CSharp", true);
        const BindingFlags staticMembers = BindingFlags.Static | BindingFlags.NonPublic;
        FieldInfo active = presentation.GetField("active", staticMembers);
        FieldInfo roleResolved = presentation.GetField("roleResolved", staticMembers);
        FieldInfo processIsHeadless = presentation.GetField("processIsHeadless", staticMembers);
        object oldActive = active.GetValue(null);
        object oldRoleResolved = roleResolved.GetValue(null);
        object oldProcessIsHeadless = processIsHeadless.GetValue(null);
        try
        {
            active.SetValue(null, false);
            roleResolved.SetValue(null, true);
            processIsHeadless.SetValue(null, false);

            Player local = SpawnPlayer(new Vector2(0f, 4f), "Team1", inputAuthority: true);
            Player remote = SpawnPlayer(new Vector2(3f, 4f), "Team2");
            Component localBar = Component(local.Object, "RangedChargeBar");
            Component remoteBar = Component(remote.Object, "RangedChargeBar");
            Invoke(localBar, "LateUpdate");
            Assert.IsNull(local.Object.transform.Find("RangedChargeBar"));

            object input = Input(0);
            Invoke(local.Combat, "SimulateRangedCharge", input);
            NetworkButtons held = default;
            held.Set(3, true);
            inputType.GetField("Buttons").SetValue(input, held);
            inputType.GetField("ShootSequence").SetValue(input, 1u);
            Invoke(local.Combat, "SimulateRangedCharge", input);
            Set(local.Combat, "ChargeStartTick", (int)runner.Tick - 64);
            Invoke(localBar, "LateUpdate");

            Transform bar = local.Object.transform.Find("RangedChargeBar");
            Assert.IsNotNull(bar);
            Assert.IsTrue(bar.gameObject.activeSelf);
            LineRenderer fill = bar.Find("Fill").GetComponent<LineRenderer>();
            float expectedFraction = RangedCharge.ResolveFraction(64, runner.DeltaTime, 2f);
            Assert.AreEqual(-0.6f + 1.2f * expectedFraction, fill.GetPosition(1).x, 0.0001f);

            Set(local.Combat, "ChargeStartTick", (int)runner.Tick - 10000);
            Invoke(localBar, "LateUpdate");
            Assert.AreEqual(0.6f, fill.GetPosition(1).x, 0.0001f);

            local.Object.transform.localScale = new Vector3(-1f, 1f, 1f);
            Invoke(localBar, "LateUpdate");
            Assert.Greater(bar.lossyScale.x, 0f);
            Set(remote.Combat, "IsChargingShot", (NetworkBool)true);
            Invoke(remoteBar, "LateUpdate");
            Assert.IsNull(remote.Object.transform.Find("RangedChargeBar"));

            Set(local.Stats, "IsDead", true);
            Invoke(localBar, "LateUpdate");
            Assert.IsFalse(bar.gameObject.activeSelf);
            Set(local.Stats, "IsDead", false);
            Invoke(localBar, "LateUpdate");
            Assert.IsTrue(bar.gameObject.activeSelf);

            active.SetValue(null, true);
            Invoke(localBar, "LateUpdate");
            Assert.IsFalse(bar.gameObject.activeSelf);
            active.SetValue(null, false);

            inputType.GetField("Buttons").SetValue(input, default(NetworkButtons));
            inputType.GetField("ShootSequence").SetValue(input, 2u);
            Invoke(local.Combat, "SimulateRangedCharge", input);
            Invoke(localBar, "LateUpdate");
            Assert.IsFalse(bar.gameObject.activeSelf);
            inputType.GetField("Buttons").SetValue(input, held);
            inputType.GetField("ShootSequence").SetValue(input, 3u);
            Invoke(local.Combat, "SimulateRangedCharge", input);
            Invoke(localBar, "LateUpdate");
            Assert.IsTrue(bar.gameObject.activeSelf);

            Invoke(local.Combat, "CancelRangedCharge", true, input);
            Invoke(localBar, "LateUpdate");
            Assert.IsFalse(bar.gameObject.activeSelf);
        }
        finally
        {
            active.SetValue(null, oldActive);
            roleResolved.SetValue(null, oldRoleResolved);
            processIsHeadless.SetValue(null, oldProcessIsHeadless);
        }
    }

    [Test]
    public void CoinAuraUsesContinuousValueForLocalAndRemotePlayersAndRespectsStealth()
    {
        Type presentation = Type.GetType("DedicatedServerPresentation, Assembly-CSharp", true);
        const BindingFlags staticMembers = BindingFlags.Static | BindingFlags.NonPublic;
        FieldInfo active = presentation.GetField("active", staticMembers);
        FieldInfo roleResolved = presentation.GetField("roleResolved", staticMembers);
        FieldInfo processIsHeadless = presentation.GetField("processIsHeadless", staticMembers);
        object oldActive = active.GetValue(null);
        object oldRoleResolved = roleResolved.GetValue(null);
        object oldProcessIsHeadless = processIsHeadless.GetValue(null);
        try
        {
            active.SetValue(null, false);
            roleResolved.SetValue(null, true);
            processIsHeadless.SetValue(null, false);
            VerifyCoinAuraOnPlayers(active);
        }
        finally
        {
            active.SetValue(null, oldActive);
            roleResolved.SetValue(null, oldRoleResolved);
            processIsHeadless.SetValue(null, oldProcessIsHeadless);
        }
    }

    private void VerifyCoinAuraOnPlayers(FieldInfo headlessActive)
    {
        Player local = SpawnPlayer(new Vector2(0f, 2f), "Team1", inputAuthority: true);
        Player remote = SpawnPlayer(new Vector2(4f, 2f), "Team2");
        foreach (Player player in new[] { local, remote })
        {
            Component inventory = Component(player.Object, "NetworkedPlayerInventory");
            Component buffs = Component(player.Object, "PlayerBuffs");
            Component aura = Component(player.Object, "CoinCarrierAura");
            var settings = new SerializedObject(aura);
            var halo = (SpriteRenderer)settings.FindProperty("auraRenderer").objectReferenceValue;
            float minAlpha = settings.FindProperty("minAlpha").floatValue;
            float maxAlpha = settings.FindProperty("maxAlpha").floatValue;
            float pulseDepth = settings.FindProperty("pulseFraction").floatValue;
            Set(buffs, "IsStealthed", (NetworkBool)false);

            foreach (int value in new[] { 0, 1, 10, 25, 50, 75 })
            {
                Set(inventory, "TotalCoinValue", value);
                Invoke(aura, "Update");
                Assert.AreEqual(value > 0, halo.enabled, "Value " + value);
                if (value == 0) continue;
                float normalized = Mathf.Min(value / 50f, 1f);
                float intensity = 0.5f * (normalized + normalized * normalized);
                float scale = Mathf.Lerp(1.2f, 1.9f, intensity);
                Assert.AreEqual(1.7f * scale, halo.transform.localScale.x, 0.0001f);
                Assert.AreEqual(1.7f * scale, halo.transform.localScale.y, 0.0001f);
                float alpha = Mathf.Lerp(minAlpha, maxAlpha, intensity);
                Assert.That(halo.color.a, Is.InRange(alpha * (1f - pulseDepth), alpha));
            }

            Set(buffs, "IsStealthed", (NetworkBool)true);
            Invoke(aura, "Update");
            Assert.IsFalse(halo.enabled);
            Set(buffs, "IsStealthed", (NetworkBool)false);
            Invoke(aura, "Update");
            Assert.IsTrue(halo.enabled);

            ((UnityEngine.Behaviour)aura).enabled = false;
            Assert.IsFalse(halo.enabled);
            Set(inventory, "TotalCoinValue", 25);
            ((UnityEngine.Behaviour)aura).enabled = true;
            Invoke(aura, "Update");
            Assert.IsTrue(halo.enabled, "Existing carried value must not require a change callback.");
            headlessActive.SetValue(null, true);
            Invoke(aura, "Update");
            Assert.IsFalse(halo.enabled, "Headless presentation must suppress the halo.");
            headlessActive.SetValue(null, false);
            Set(inventory, "TotalCoinValue", 0);
            Invoke(aura, "Update");
            Assert.IsFalse(halo.enabled, "Cleared inventory must hide the halo.");
            VerifyCoinTrail(player, inventory, buffs, aura, headlessActive);
        }

        headlessActive.SetValue(null, true);
        Player headless = SpawnPlayer(new Vector2(8f, 2f), "Team1");
        Set(Component(headless.Object, "NetworkedPlayerInventory"), "TotalCoinValue", 50);
        Invoke(Component(headless.Object, "CoinCarrierAura"), "UpdateTrail", 0.2f);
        Assert.IsNull(headless.Object.transform.Find("CoinTrail"));
        headlessActive.SetValue(null, false);
    }

    private void VerifyCoinTrail(Player player, Component inventory, Component buffs, Component aura,
        FieldInfo headlessActive)
    {
        Set(inventory, "TotalCoinValue", 49);
        AdvanceCoinTrail(player, aura, moving: true);
        Assert.IsNull(player.Object.transform.Find("CoinTrail"), "Below 50 must not emit.");
        Set(inventory, "TotalCoinValue", 50);
        AdvanceCoinTrail(player, aura, moving: false);
        Assert.IsNull(player.Object.transform.Find("CoinTrail"), "Stationary carriers must not emit.");
        AdvanceQuantizedCoinTrail(player, aura, renderFrames: 144, movementTicks: 60);
        Transform quantizedTrail = player.Object.transform.Find("CoinTrail");
        Assert.IsNotNull(quantizedTrail, "Tick-based movement between render frames must still emit.");
        Assert.That(quantizedTrail.GetComponent<ParticleSystem>().particleCount, Is.InRange(5, 6));
        Invoke(aura, "ClearTrail");
        AdvanceCoinTrail(player, aura, moving: true);
        ParticleSystem particles = player.Object.transform.Find("CoinTrail").GetComponent<ParticleSystem>();
        Assert.That(particles.particleCount, Is.InRange(5, 6), "One second of motion should emit about six sparkles.");
        var settings = new SerializedObject(aura);
        var halo = (SpriteRenderer)settings.FindProperty("auraRenderer").objectReferenceValue;
        Material material = particles.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        Assert.AreNotSame(halo.sharedMaterial, material);
        Assert.AreSame(settings.FindProperty("trailTexture").objectReferenceValue, material.mainTexture);
        Texture sharedTexture = halo.sharedMaterial.mainTexture;

        int count = particles.particleCount;
        AdvanceCoinTrail(player, aura, moving: false);
        Assert.AreEqual(count, particles.particleCount, "Standing still must add no particles.");
        var live = new ParticleSystem.Particle[12];
        particles.GetParticles(live);
        Vector3 oldPosition = live[0].position;
        player.Object.transform.position += Vector3.right * 0.5f;
        Invoke(aura, "UpdateTrail", 0.01f);
        particles.GetParticles(live);
        Assert.AreEqual(oldPosition, live[0].position, "Existing sparkles must remain in world space.");
        for (int frame = 0; frame < 61; frame++)
            particles.Simulate(0.01f, false, false, false);
        Assert.AreEqual(0, particles.particleCount, "Stopped sparkles must expire within 0.6 seconds.");

        Set(inventory, "TotalCoinValue", 75);
        AdvanceCoinTrail(player, aura, moving: true);
        Assert.Greater(particles.particleCount, 0, "Above 50 must also emit.");
        particles.Emit(100);
        Assert.LessOrEqual(particles.particleCount, 12, "The live-particle cap must hold under excessive emission.");

        foreach (string reason in new[] { "stealth", "value", "death", "disable", "headless", "teleport" })
        {
            particles.Play();
            particles.Emit(1);
            Assert.Greater(particles.particleCount, 0);
            switch (reason)
            {
                case "stealth": Set(buffs, "IsStealthed", (NetworkBool)true); break;
                case "value": Set(inventory, "TotalCoinValue", 49); break;
                case "death": Set(player.Stats, "IsDead", true); break;
                case "disable": ((UnityEngine.Behaviour)aura).enabled = false; break;
                case "headless": headlessActive.SetValue(null, true); break;
                case "teleport":
                    Invoke(aura, "UpdateTrail", 0.01f);
                    player.Object.transform.position += Vector3.right * 10f;
                    break;
            }
            if (reason != "disable") Invoke(aura, "UpdateTrail", 0.01f);
            Assert.AreEqual(0, particles.particleCount, reason + " must immediately clear existing sparkles.");
            Set(buffs, "IsStealthed", (NetworkBool)false);
            Set(inventory, "TotalCoinValue", 50);
            Set(player.Stats, "IsDead", false);
            headlessActive.SetValue(null, false);
            ((UnityEngine.Behaviour)aura).enabled = true;
        }

        Invoke(aura, "UpdateTrail", 0.2f);
        Assert.AreEqual(0, particles.particleCount, "Re-enable must baseline without a catch-up burst.");
        player.Object.transform.position += Vector3.right * 0.1f;
        Invoke(aura, "UpdateTrail", 1f);
        Assert.AreEqual(1, particles.particleCount, "A slow frame must emit at most one sparkle.");
        Assert.AreSame(sharedTexture, halo.sharedMaterial.mainTexture, "Do not modify shared sky/halo material.");
        runner.Despawn(player.Object);
        Invoke(aura, "UpdateTrail", 0.2f);
        Assert.AreEqual(0, particles.particleCount, "Despawn must clear the trail without unsafe network reads.");
    }

    private static void AdvanceCoinTrail(Player player, Component aura, bool moving)
    {
        for (int frame = 0; frame < 60; frame++)
        {
            if (moving) player.Object.transform.position += Vector3.right * (5f / 60f);
            Invoke(aura, "UpdateTrail", 1f / 60f);
        }
    }

    private static void AdvanceQuantizedCoinTrail(Player player, Component aura, int renderFrames, int movementTicks)
    {
        float elapsed = 0f;
        float tickTime = 1f / movementTicks;
        for (int frame = 0; frame < renderFrames; frame++)
        {
            elapsed += 1f / renderFrames;
            if (elapsed >= tickTime)
            {
                player.Object.transform.position += Vector3.right * (5f * tickTime);
                elapsed -= tickTime;
            }
            Invoke(aura, "UpdateTrail", 1f / renderFrames);
        }
    }

    private Player SpawnPlayer(Vector2 position, string team, bool inputAuthority = false, bool immune = false)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Player/PlayerPrefab.prefab");
        NetworkObject obj = runner.Spawn(prefab, position, Quaternion.identity,
            inputAuthority ? runner.LocalPlayer : PlayerRef.None);
        var player = new Player
        {
            Object = obj,
            Combat = Component(obj, "PlayerCombat"),
            Movement = Component(obj, "PlayerMovement"),
            Stats = Component(obj, "PlayerStatsHandler"),
            Animator = Component(obj, "PlayerAnimator"),
            Body = obj.GetComponent<Rigidbody2D>()
        };
        Component teamData = Component(obj, "PlayerTeamData");
        Invoke(teamData, "SetTeam", Enum.Parse(Type.GetType("Team, Assembly-CSharp", true), team));
        if (!immune) Set(player.Stats, "SpawnImmunityTimer", default(TickTimer));
        Place(obj, position);
        return player;
    }

    private NetworkObject SpawnEnemy(Vector2 position)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Enemy/Prefabs/BlueEnemy.prefab");
        NetworkObject enemy = runner.Spawn(prefab, position, Quaternion.identity);
        Set(Component(enemy, "Enemy"), "CurrentHealth", 100);
        Place(enemy, position);
        return enemy;
    }

    private void Step(int ticks)
    {
        for (int i = 0; i < ticks; i++) runner.UpdateInternal(runner.DeltaTime);
    }

    private void Swing(Player player, int aim, bool pressed = false)
    {
        NetworkButtons buttons = default;
        buttons.Set(2, pressed);
        Invoke(player.Combat, "Simulate", Input(aim), buttons, true);
    }

    private object Input(int aim)
    {
        object input = Activator.CreateInstance(inputType);
        inputType.GetField("VerticalAim").SetValue(input, (sbyte)aim);
        return input;
    }

    private void ActivateSwing(Player player) =>
        Set(player.Combat, "AttackStartTick", (int)runner.Tick - 3);

    private static void Place(NetworkObject obj, Vector2 position)
    {
        obj.GetComponent<NetworkRigidbody2D>().Teleport(position);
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
}

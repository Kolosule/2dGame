using UnityEngine;
using Fusion;
using Game.Audio.Core;
using Game.Combat.Core;

/// <summary>
/// Networked enemy with health replicated to all clients.
/// Damage and death are handled by the server.
/// </summary>
public class Enemy : NetworkBehaviour
{
    [Header("Enemy Configuration")]
    [SerializeField] private EnemyStats stats;

    [Header("Coin Drop Settings")]
    [Tooltip("Coin prefab to spawn when this enemy dies")]
    [SerializeField] private NetworkObject coinPrefab;

    [Tooltip("How many coins to drop on death. AUTHORED PER ARCHETYPE, no randomness — pacing " +
             "cannot be tuned against a random drop. Stronger archetypes drop more.")]
    [SerializeField] private int coinsToDrop = 2;

    [Tooltip("How far coins should scatter from death position")]
    [SerializeField] private float coinScatterRadius = 1.5f;

    // Health is replicated so all clients see the same value.
    [Networked]
    private int CurrentHealth { get; set; }

    // Networked visual state so proxies (other clients) still see the attack
    // telegraph flash and correct facing — the AI itself only runs on the
    // state authority, so these must be synced for remote viewers.
    [Networked] public NetworkBool IsTelegraphing { get; set; }
    [Networked] public NetworkBool FacingLeft { get; set; }

    // The enemy's team, networked so CLIENTS colorize correctly. The spawner used to set
    // EnemyTeamComponent.teamID in the spawn callback, which runs on the server only —
    // every client kept the prefab default and showed the wrong team color.
    [Networked, OnChangedRender(nameof(OnTeamChangedRender))]
    public Team Team { get; private set; }

    // Knockback tracking (TickTimer = simulation-path timing, authority only)
    private TickTimer knockbackTimer;

    // Combat tracking (attack cooldown, authority only)
    private TickTimer attackCooldownTimer;

    // Team component reference
    private EnemyTeamComponent teamComponent;

    // Rigidbody reference
    private Rigidbody2D rb;

    // AI driver (authority only)
    private EnemyAI ai;

    // Server-only backref to the spawner that created us, for its live-count bookkeeping.
    private NetworkedEnemySpawner ownerSpawner;

    // Effective (ring-scaled) stats, resolved once on the authority in Spawned().
    private int effectiveMaxHealth;
    private int effectiveAttackDamage;
    private float effectiveMoveSpeed;
    private int effectiveCoinDrop;

    // Render-side only: previous health, so Render can fire the hurt cue on a damage edge without
    // depending on a server-only code path. Never read by simulation, never networked.
    private int lastRenderedHealth = int.MinValue;
    private bool renderedHealthPrimed;

    // Render-side only: previous telegraph state, so the cue fires on the rising edge rather than
    // every frame the enemy spends winding up. Never networked.
    private bool wasTelegraphing;

    // Home anchor captured at spawn (authority); the AI leashes to this point.
    public Vector2 Home { get; private set; }

    /// <summary>
    /// Called when this enemy spawns on the network
    /// </summary>
    public override void Spawned()
    {
        renderedHealthPrimed = false;
        wasTelegraphing = false;
        // Get components first (needed by both authority and proxies).
        teamComponent = GetComponent<EnemyTeamComponent>();
        rb = GetComponent<Rigidbody2D>();
        ai = GetComponent<EnemyAI>();

        // OnChangedRender does not fire for initial state, so initialize client presentation once.
        OnTeamChangedRender();

        if (stats == null)
        {
            Debug.LogError($"Enemy on {gameObject.name} has no EnemyStats assigned!");
            return;
        }

        if (HasStateAuthority)
        {
            ResolveEffectiveStats();
            CurrentHealth = effectiveMaxHealth;

            if (ai != null)
            {
                ai.Initialize(Home, effectiveMoveSpeed, stats);
            }
        }

        if (coinPrefab == null)
        {
            Debug.LogWarning($"{gameObject.name} has no coin prefab assigned - won't drop coins on death!");
        }
    }

    /// <summary>
    /// Authority-only: capture home and copy this enemy's base stats. Difficulty is no longer
    /// scaled automatically by distance from a map center — it is tuned manually per-color-
    /// prefab via each prefab's EnemyStats asset (and coinsToDrop below).
    /// </summary>
    private void ResolveEffectiveStats()
    {
        Home = transform.position;

        effectiveMaxHealth = stats.maxHealth;
        effectiveAttackDamage = stats.attackDamage;
        effectiveMoveSpeed = stats.moveSpeed;
        effectiveCoinDrop = coinsToDrop;
    }

    /// <summary>SERVER: assign this enemy's team (called from the spawner's spawn callback).</summary>
    public void ServerSetTeam(Team team)
    {
        if (!HasStateAuthority) return;
        Team = team;
        EnemyTeamComponent tc = teamComponent != null ? teamComponent : GetComponent<EnemyTeamComponent>();
        if (tc != null) tc.SetTeam(team);
    }

    /// <summary>Render-time callback: apply only the replicated team color.</summary>
    private void OnTeamChangedRender()
    {
        if (DedicatedServerPresentation.IsHeadless) return;
        if (Team == global::Team.None) return;
        EnemyTeamComponent tc = teamComponent != null ? teamComponent : GetComponent<EnemyTeamComponent>();
        if (tc != null) tc.ApplyTeamVisual(Team);
    }

    /// <summary>SERVER: called by the spawner's spawn callback so we can report our despawn.</summary>
    public void ServerSetOwnerSpawner(NetworkedEnemySpawner spawner)
    {
        ownerSpawner = spawner;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (hasState && CurrentHealth <= 0 && Audio.CanHearRemote(this))
            Audio.PlayAt(AudioCueId.EnemyDeath, transform.position);

        // Event-driven count decrement (replaces the spawner's per-enemy polling coroutine).
        // ownerSpawner is set on the server only; Unity's == also guards a destroyed spawner.
        if (ownerSpawner != null)
        {
            ownerSpawner.NotifyEnemyDespawned();
            ownerSpawner = null;
        }
    }

    /// <summary>
    /// Authoritative AI step. The state machine and Rigidbody2D are only driven on
    /// the state authority; proxies interpolate position via NetworkRigidbody2D and
    /// read the networked visual state in Render().
    /// </summary>
    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;
        if (ai != null) ai.Tick();
    }

    /// <summary>Applies networked visual state (facing + telegraph flash) on every client.</summary>
    public override void Render()
    {
        if (DedicatedServerPresentation.IsHeadless) return;

        if (ai != null) ai.RenderVisuals();

        // Hurt is derived from the replicated health rather than from RPC_TakeDamage, which is
        // StateAuthority-targeted and therefore never runs on a client. The primed flag skips the
        // first frame, so a spawning enemy's initial health value is not heard as a hit.
        if (renderedHealthPrimed && CurrentHealth < lastRenderedHealth && Audio.CanHearRemote(this))
            Audio.PlayAt(AudioCueId.EnemyHurt, transform.position);
        lastRenderedHealth = CurrentHealth;
        renderedHealthPrimed = true;

        // The telegraph is the counterplay window — if it is inaudible the enemy is unfair, which
        // is why this cue carries priority 100 and is never stolen from the voice pool.
        bool telegraphing = IsTelegraphing;
        if (telegraphing && !wasTelegraphing && Audio.CanHearRemote(this))
            Audio.PlayAt(AudioCueId.EnemyTelegraph, transform.position);
        wasTelegraphing = telegraphing;
    }

    /// <summary>
    /// Apply damage to this enemy with knockback
    /// 
    /// HOW THIS WORKS:
    /// - Any client can call this (e.g., when player hits enemy)
    /// - But only the SERVER actually applies the damage
    /// - The health change is then synced to all clients automatically
    /// </summary>
    public void TakeDamage(int amount, Vector2 knockbackForce, Vector2 hitPoint)
    {
        // CRITICAL: Only server can modify health
        // If a client tries to damage an enemy, we need to tell the server
        if (!HasStateAuthority)
        {
            // Client detected a hit - tell the server about it
            RPC_TakeDamage(amount, knockbackForce, hitPoint);
            return;
        }

        ApplyDamage(amount, knockbackForce);
    }

    public void ServerTakeSpikeDamage(int amount, float downwardSpeed)
    {
        if (!HasStateAuthority) return;
        float velocityY = MeleeAttackRules.SpikeVelocity(
            rb != null ? rb.linearVelocity.y : 0f, downwardSpeed);
        ApplyDamage(amount, Vector2.zero, velocityY);
    }

    private void ApplyDamage(int amount, Vector2 knockbackForce, float? spikeVelocity = null)
    {
        if (CurrentHealth <= 0) return;
        CurrentHealth -= amount;

        // Apply knockback, scaled by this archetype's knockback multiplier (bigger = easier
        // to knock out of an attack, which is how a well-timed hit interrupts the telegraph).
        if (rb != null)
        {
            if (spikeVelocity.HasValue)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, spikeVelocity.Value);
            }
            else
            {
                float knockbackMultiplier = stats != null ? stats.knockbackMultiplier : 1f;
                rb.linearVelocity = Vector2.zero;
                rb.AddForce(knockbackForce * knockbackMultiplier, ForceMode2D.Impulse);
            }

            // Set knockback state with duration (0.3s) — pauses AI movement
            knockbackTimer = TickTimer.CreateFromSeconds(Runner, 0.3f);
        }

        // Check if dead
        if (CurrentHealth <= 0)
        {
            Die();
        }
    }

    /// <summary>
    /// RPC that lets clients tell the server about damage
    /// 
    /// WHAT IS AN RPC?
    /// - RPC = Remote Procedure Call
    /// - It's like a phone call from client to server
    /// - Client says "hey, I hit this enemy for X damage"
    /// - Server then processes the damage
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_TakeDamage(int amount, Vector2 knockbackForce, Vector2 hitPoint)
    {
        // This runs on the SERVER when a client reports a hit
        TakeDamage(amount, knockbackForce, hitPoint);
    }

    /// <summary>
    /// Check if enemy is currently knocked back (AI should pause movement)
    /// </summary>
    public bool IsKnockedBack()
    {
        // Knocked back while the timer is running and not yet expired.
        return !knockbackTimer.ExpiredOrNotRunning(Runner);
    }

    /// <summary>
    /// Attack a player
    /// </summary>
    public void AttackPlayer(PlayerStatsHandler player)
    {
        // IMPORTANT: Only server should attack
        // Clients will see the attack results through health sync
        if (!HasStateAuthority)
        {
            return;
        }

        if (player == null)
        {
            Debug.LogWarning($"{stats.enemyName} tried to attack null player!");
            return;
        }

        // Check attack cooldown
        if (!attackCooldownTimer.ExpiredOrNotRunning(Runner))
        {
            return;
        }

        // Calculate damage through the unified pipeline, keyed by the DEFENDER (the player being
        // attacked): they take more damage the farther they are from their own base.
        int finalDamage = effectiveAttackDamage;
        CombatConfig config = GameSettingsManager.Instance != null
            ? GameSettingsManager.Instance.GetCombatConfig()
            : null;
        if (config != null)
        {
            PlayerTeamData targetTeam = player.GetComponent<PlayerTeamData>();
            Team defenderTeam = targetTeam != null ? targetTeam.Team : Team.None;
            finalDamage = config.ResolveDamage(effectiveAttackDamage, defenderTeam, player.transform.position);
        }
        else
        {
            CombatConfig.WarnMissingOnce();
        }

        // Deal damage to player, attributed to this enemy (per-attacker hit cooldown).
        player.ServerApplyDamage(finalDamage, Object.Id);
        attackCooldownTimer = TickTimer.CreateFromSeconds(Runner, stats.attackCooldown);

    }

    /// <summary>
    /// Enemy death handler, including coin drops.
    /// Only runs on server
    /// </summary>
    private void Die()
    {
        // Double-check we're on the server
        if (!HasStateAuthority)
        {
            return;
        }


        // Spawn coins if we have a coin prefab
        if (coinPrefab != null)
        {
            SpawnCoins();
        }

        // IMPORTANT: Use Runner.Despawn instead of Destroy
        // This removes the enemy from the network properly
        Runner.Despawn(Object);
    }

    /// <summary>
    /// Spawns coins at the enemy's death position
    /// Only called on server
    /// </summary>
    private void SpawnCoins()
    {
        // Deterministic: archetype base + this enemy's ring bonus, both resolved once at spawn.
        int coinCount = effectiveCoinDrop;


        // Spawn each coin with slight scatter
        for (int i = 0; i < coinCount; i++)
        {
            // Calculate random scatter position
            Vector2 randomOffset = Random.insideUnitCircle * coinScatterRadius;
            Vector3 spawnPosition = transform.position + new Vector3(randomOffset.x, randomOffset.y, 0);

            // Spawn the coin on the network
            // Runner.Spawn makes sure ALL clients see the coin!
            // The coin gives itself its "pop" and falls under its own server-side simulation
            // (see NetworkedCoinPickup), so no Rigidbody/force handling is needed here.
            Runner.Spawn(
                coinPrefab,
                spawnPosition,
                Quaternion.identity
            );
        }

    }

    /// <summary>
    /// Get current health (useful for health bars)
    /// </summary>
    public int GetCurrentHealth()
    {
        return CurrentHealth;
    }

    /// <summary>
    /// Get max health
    /// </summary>
    public int GetMaxHealth()
    {
        return effectiveMaxHealth;
    }

    // Visual feedback for detection range in editor
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, 5f); // Detection range

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, 1.5f); // Attack range

        // Show coin scatter radius
        Gizmos.color = new Color(1f, 0.84f, 0f, 0.3f); // Transparent gold
        Gizmos.DrawWireSphere(transform.position, coinScatterRadius);
    }
}
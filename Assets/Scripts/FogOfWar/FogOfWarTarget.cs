using System.Collections.Generic;
using Fusion;
using Game.FogOfWar.Core;
using UnityEngine;

/// <summary>
/// Marks a networked entity the fog of war may hide from the local viewer: players, AI enemies,
/// projectiles and coins. Its kind is detected from sibling components. Pool-safe: registers in
/// OnEnable and unregisters (and un-hides) in OnDisable. Hiding uses Renderer.forceRenderingOff,
/// which is independent of the enabled flags and colors written by stealth, death-dim, hit flash
/// and the coin aura, so those effects keep working and resume when the target is revealed.
/// FogOfWarSystem decides visibility each frame; positional audio uses the same visibility result.
/// </summary>
[DisallowMultipleComponent]
public class FogOfWarTarget : MonoBehaviour
{
    private static readonly List<FogOfWarTarget> active = new List<FogOfWarTarget>();

    /// <summary>Every enabled target on this client.</summary>
    public static IReadOnlyList<FogOfWarTarget> Active => active;

    private readonly List<Renderer> renderers = new List<Renderer>();
    private NetworkObject networkObject;
    private PlayerTeamData playerTeam;
    private PlayerStatsHandler playerStats;
    private EnemyTeamComponent enemyTeam;
    private Enemy enemy;
    private Projectile projectile;
    private Collider2D body;
    private bool hasKind;
    private RevealLatch latch;

    public FogTargetKind Kind { get; private set; }
    public bool IsHidden { get; private set; }
    public bool HasVisibilitySample { get; private set; }
    private FogOfWarTarget visibilityViewer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry() => active.Clear();

    private void Awake()
    {
        networkObject = GetComponent<NetworkObject>();
        body = GetComponent<Collider2D>();
        hasKind = TryResolveKind();
        if (!hasKind)
            Debug.LogError("FogOfWarTarget needs a PlayerTeamData, Enemy, Projectile or NetworkedCoinPickup on the same object.", this);
    }

    private void OnEnable()
    {
        if (!hasKind || DedicatedServerPresentation.IsHeadless) return;
        latch.Reset();
        HasVisibilitySample = false;
        if (!active.Contains(this)) active.Add(this);
    }

    private void OnDisable()
    {
        active.Remove(this);
        HasVisibilitySample = false;
        visibilityViewer = null;
        SetHidden(false);
    }

    public bool IsSpawned => networkObject != null && networkObject.IsValid;

    /// <summary>True for the object this client controls (its own player or its own projectile).</summary>
    public bool IsLocallyControlled => IsSpawned && networkObject.HasInputAuthority;

    public bool IsDead => Kind == FogTargetKind.Player && IsSpawned && playerStats != null && playerStats.IsDead;

    /// <summary>Replicated team as a TeamUtil number, or 0 when unknown/neutral.</summary>
    public int TeamNumber
    {
        get
        {
            if (!IsSpawned) return 0;
            switch (Kind)
            {
                case FogTargetKind.Player:
                    return playerTeam != null ? TeamUtil.ToNumber(playerTeam.Team) : 0;
                case FogTargetKind.AiEnemy:
                    if (enemyTeam != null) return TeamUtil.ToNumber(enemyTeam.Team);
                    return enemy != null ? TeamUtil.ToNumber(enemy.Team) : 0;
                case FogTargetKind.Projectile:
                    return projectile != null ? TeamUtil.ToNumber(projectile.ShooterTeam) : 0;
                default:
                    return 0;
            }
        }
    }

    public bool IsCarryingFlag =>
        Kind == FogTargetKind.Player && IsSpawned && CTFGameManager.Instance != null &&
        CTFGameManager.Instance.IsCarrying(networkObject.InputAuthority);

    /// <summary>Center of the body collider (render-interpolated transform), or the pivot.</summary>
    public Vector2 Center => body != null ? (Vector2)transform.TransformPoint(body.offset) : (Vector2)transform.position;

    public float HalfHeight => body != null ? body.bounds.extents.y : 0.25f;

    public bool EvaluateLatch(bool inSight, float now, float lingerSeconds) =>
        latch.Evaluate(inSight, now, lingerSeconds);

    public void SetHidden(bool hidden)
    {
        if (!hidden && !IsHidden) return;
        IsHidden = hidden;

        // Re-collect every frame while hidden: children can be created later (CoinCarrierAura
        // builds its CoinTrail particles lazily) and must not reveal a hidden target's position.
        if (hidden) GetComponentsInChildren(true, renderers);
        for (int i = 0; i < renderers.Count; i++)
        {
            if (renderers[i] != null) renderers[i].forceRenderingOff = hidden;
        }
    }

    public bool HasVisibilityFor(NetworkObject viewer) =>
        HasVisibilitySample && isActiveAndEnabled && visibilityViewer != null &&
        visibilityViewer.networkObject == viewer;

    public void SetViewerVisibility(bool hidden, FogOfWarTarget viewer)
    {
        HasVisibilitySample = true;
        visibilityViewer = viewer;
        SetHidden(hidden);
    }

    /// <summary>Un-hide every registered target (fog disabled or no local viewer).</summary>
    public static void RevealAll()
    {
        for (int i = 0; i < active.Count; i++)
        {
            active[i].SetHidden(false);
            active[i].HasVisibilitySample = false;
            active[i].visibilityViewer = null;
            active[i].latch.Reset();
        }
    }

    private bool TryResolveKind()
    {
        playerTeam = GetComponent<PlayerTeamData>();
        if (playerTeam != null)
        {
            Kind = FogTargetKind.Player;
            playerStats = GetComponent<PlayerStatsHandler>();
            return true;
        }

        enemy = GetComponent<Enemy>();
        if (enemy != null)
        {
            Kind = FogTargetKind.AiEnemy;
            enemyTeam = GetComponent<EnemyTeamComponent>();
            return true;
        }

        projectile = GetComponent<Projectile>();
        if (projectile != null)
        {
            Kind = FogTargetKind.Projectile;
            return true;
        }

        if (GetComponent<NetworkedCoinPickup>() != null)
        {
            Kind = FogTargetKind.Coin;
            return true;
        }

        return false;
    }
}

using Fusion;
using UnityEngine;
using Game.Match.Core;
using Game.Stats.Core;
using Game.Audio.Core;

/// <summary>
/// Manages flag state and interactions for Capture the Flag mode
/// Attach this to each team's flag GameObject
/// </summary>
public class Flag : NetworkBehaviour
{
    [Header("Flag Configuration")]
    [Tooltip("Which team owns this flag (Team1 or Team2)")]
    [SerializeField] private string owningTeam = "Team1";

    [Header("Flag Visuals")]
    [Tooltip("The sprite renderer for the flag")]
    [SerializeField] private SpriteRenderer flagSprite;

    [Tooltip("Particle effect when flag is picked up")]
    [SerializeField] private ParticleSystem pickupEffect;

    [Tooltip("Particle effect when flag is dropped")]
    [SerializeField] private ParticleSystem dropEffect;

    [Header("Flag Settings")]
    [Tooltip("Time in seconds before dropped flag auto-returns")]
    [SerializeField] private float autoReturnTime = 15f;

    [Tooltip("Height offset when flag is carried above player")]
    [SerializeField] private float carrierOffset = 1.5f;

    [Header("Collision")]
    [Tooltip("Trigger collider for flag pickup")]
    [SerializeField] private Collider2D triggerCollider;

    // Network properties to sync flag state across all clients
    [Networked, OnChangedRender(nameof(OnStateChanged))]
    public FlagState CurrentState { get; set; }

    [Networked, OnChangedRender(nameof(OnCarrierPlayerRefChanged))]
    public PlayerRef CarrierPlayerRef { get; set; }

    [Networked]
    public Vector3 HomePosition { get; set; }

    // Networked drop location so a dropped flag appears in the same place on every peer.
    // A bare NetworkObject does not replicate its transform (this project uses no
    // NetworkTransform), so without this the dropped/returned flag desyncs on clients.
    [Networked] private Vector3 DropPosition { get; set; }

    // True while DropPosition holds a real drop location. Replaces the Vector3.zero sentinel
    // check, which would break for a flag legitimately dropped at the world origin.
    [Networked] private NetworkBool HasDropPosition { get; set; }

    // Server-evaluated auto-return countdown (simulation-path TickTimer, deterministic).
    [Networked] private TickTimer AutoReturnTimer { get; set; }

    // Local references
    private GameObject carrierGameObject;
    private GameObject markedCarrier;      // who currently shows the flag icon on THIS peer

    // Non-networked, server-only: sub-second remainder for flag-carry-time reporting. Reset to 0
    // whenever the flag is not being carried, so a later pickup starts clean.
    private float carrySecondsRemainder;

    // Flag states
    public enum FlagState
    {
        AtHome,     // Flag is at home base
        Carried,    // Flag is being carried by a player
        Dropped     // Flag is dropped on the ground
    }

    // Public properties
    public string OwningTeam => owningTeam;

    /// <summary>Canonical Team for this flag (HUD/color lookups). Derived from the authored string.</summary>
    public Team OwningTeamEnum => TeamUtil.Normalize(owningTeam);
    public FlagState State => CurrentState;
    public GameObject Carrier => carrierGameObject;

    private void Awake()
    {
        if (triggerCollider == null)
            triggerCollider = GetComponent<Collider2D>();

        if (triggerCollider != null)
            triggerCollider.isTrigger = true;

        if (!DedicatedServerPresentation.IsHeadless && flagSprite == null)
            flagSprite = GetComponent<SpriteRenderer>();
    }

    public override void Spawned()
    {
        // Server sets the home position when flag spawns
        if (HasStateAuthority)
        {
            HomePosition = transform.position;
            CurrentState = FlagState.AtHome;
            CarrierPlayerRef = PlayerRef.None;
        }

        // Initialize visuals on all clients based on current state
        OnStateChanged();
    }

    // Fusion interpolates player transforms after Update and before LateUpdate.
    private void LateUpdate()
    {
        // IMPORTANT: Only access networked properties if the object has been spawned
        if (Object == null || !Object.IsValid)
            return;

        // Resolve the carrier locally if needed. Doing this here (rather than relying only on
        // the OnChangedRender callback) makes it robust on every peer, including the client.
        if (CurrentState == FlagState.Carried && carrierGameObject == null &&
            CarrierPlayerRef != PlayerRef.None &&
            Runner.TryGetPlayerObject(CarrierPlayerRef, out NetworkObject carrierObj))
        {
            carrierGameObject = carrierObj.gameObject;
        }

        // Position the flag from networked state so every peer agrees on where it is
        // (this project has no NetworkTransform; the transform is driven locally here).
        switch (CurrentState)
        {
            case FlagState.Carried:
                if (carrierGameObject != null)
                    transform.position = carrierGameObject.transform.position + Vector3.up * carrierOffset;
                break;
            case FlagState.Dropped:
                if (HasDropPosition) transform.position = DropPosition;
                break;
            case FlagState.AtHome:
                // Guard against the brief window before HomePosition has replicated on a
                // freshly-joined client (scene flags already sit at home, so this is safe).
                if (HomePosition != Vector3.zero) transform.position = HomePosition;
                break;
        }

        if (!DedicatedServerPresentation.IsHeadless)
        {
            // Reconcile the carrier marker on every client from networked state.
            GameObject desiredCarrier = CurrentState == FlagState.Carried ? carrierGameObject : null;
            if (desiredCarrier != markedCarrier)
            {
                if (markedCarrier != null) SetCarrierMarker(markedCarrier, false);
                if (desiredCarrier != null) SetCarrierMarker(desiredCarrier, true);
                markedCarrier = desiredCarrier;
            }
        }
    }

    /// <summary>
    /// SERVER: three responsibilities per tick -- (1) drop the flag if its carrier's player object
    /// has vanished without dying (disconnect/crash guard), (2) accumulate flag-carry-time stats
    /// while the flag is actively carried during live play, and (3) auto-return a dropped flag
    /// once its countdown elapses.
    /// </summary>
    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;

        // Drop immediately if the carrier disconnected, despawned, died, or otherwise became
        // ineligible (including if physics/death callbacks ever executed in an unexpected order).
        if (CurrentState == FlagState.Carried && !HasValidLivingCarrier())
        {
            DropFlag();
        }

        if (CurrentState == FlagState.Carried && CarrierPlayerRef != PlayerRef.None &&
            CTFGameManager.IsMatchPlayActive())
        {
            int wholeSeconds = FlagCarryAccumulator.Tick(ref carrySecondsRemainder, Runner.DeltaTime);
            if (wholeSeconds > 0 && MatchStatsManager.Instance != null)
                MatchStatsManager.Instance.RecordFlagCarrySeconds(CarrierPlayerRef, wholeSeconds);
        }
        else
        {
            carrySecondsRemainder = 0f;
        }

        if (CurrentState == FlagState.Dropped && AutoReturnTimer.Expired(Runner))
        {
            AutoReturnTimer = default;
            ReturnFlag(); // no attribution: an auto-return is not a player action
        }
    }

    private bool HasValidLivingCarrier()
    {
        bool carrierEligible = CTFGameManager.TryValidatePlayer(
            Runner, CarrierPlayerRef, out NetworkObject carrierObj, out Team carrierTeam);
        if (!FlagInteractionGate.CanRetainCarriedFlag(
                carrierEligible,
                TeamUtil.ToNumber(carrierTeam),
                TeamUtil.ToNumber(OwningTeamEnum)))
        {
            return false;
        }

        if (carrierGameObject != carrierObj.gameObject)
            carrierGameObject = carrierObj.gameObject;

        return true;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        // Only process on server
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        if (collision == null) return;

        // Player-initiated flag interactions are only permitted during Live or Sudden Death,
        // and only for valid, living, spawned players.
        if (!CTFGameManager.IsMatchPlayActive()) return;
        if (!CTFGameManager.TryValidatePlayerObject(
                Runner, collision.gameObject, out NetworkObject playerNetworkObject, out PlayerRef playerRef, out Team playerTeam))
        {
            return;
        }

        Team owner = OwningTeamEnum;
        if (!TeamUtil.IsPlayerTeam(owner)) return;

        // Handle different flag states
        switch (CurrentState)
        {
            case FlagState.AtHome:
                // Enemy team can pick up flag from home
                if (playerTeam != owner)
                {
                    PickupFlag(playerNetworkObject.gameObject, playerRef);
                }
                break;

            case FlagState.Dropped:
                // Own team returns a dropped flag straight home; the enemy steals it (carries it).
                if (playerTeam == owner)
                    ReturnFlag(playerRef);
                else
                    PickupFlag(playerNetworkObject.gameObject, playerRef);
                break;

            case FlagState.Carried:
                // Carried flag checks are handled by CTFGameManager
                // based on position, not triggers
                break;
        }
    }

    /// <summary>
    /// SERVER: Pick up the flag
    /// </summary>
    private void PickupFlag(GameObject player, PlayerRef playerRef)
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;

        bool playActive = CTFGameManager.IsMatchPlayActive();
        bool playerEligible = CTFGameManager.TryValidatePlayerObject(
            Runner, player, out NetworkObject carrierObj, out PlayerRef resolvedRef, out Team playerTeam) &&
            resolvedRef == playerRef;

        Team owner = OwningTeamEnum;
        if (!FlagInteractionGate.CanPlayerPickupFlag(
                playActive,
                playerEligible,
                TeamUtil.ToNumber(playerTeam),
                TeamUtil.ToNumber(owner),
                CurrentState == FlagState.Carried))
        {
            return;
        }

        // Cancel auto-return if it was running
        AutoReturnTimer = default;
        HasDropPosition = false;

        // Set flag state
        CurrentState = FlagState.Carried;
        CarrierPlayerRef = resolvedRef;
        carrierGameObject = carrierObj.gameObject;

        // Set flag carrier marker (if you have this component)
        FlagCarrierMarker marker = carrierGameObject.GetComponent<FlagCarrierMarker>();
        if (marker != null)
        {
            marker.SetCarryingFlag(true);
        }

        // Area of Interest: the carrier must replicate to EVERY player (even distant ones) or the
        // flag-direction HUD and carried-flag position desync for players outside the carrier's
        // region. NetworkRigidbody2D carries no position to a culling client otherwise.
        if (AreaOfInterestRegistrar.Instance != null)
            AreaOfInterestRegistrar.Instance.AddAlwaysInterested(carrierObj);

        // Play pickup effect
        if (!DedicatedServerPresentation.IsHeadless && pickupEffect != null)
            pickupEffect.Play();

        // Notify clients
        string notification = $"{TeamUtil.DisplayName(playerTeam)} team has captured {TeamUtil.DisplayName(owner)}'s flag!";

        // Notify clients via CTFGameManager
        if (CTFGameManager.Instance != null && HasStateAuthority)
        {
            CTFGameManager.Instance.RPC_ShowNotification(notification);
        }
    }

    /// <summary>
    /// SERVER: Drop the flag at current position
    /// </summary>
    public void DropFlag()
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        if (CurrentState != FlagState.Carried) return;

        // Resolve carrier GameObject if needed so drop position, marker, and AoI cleanup always
        // use the carrier's current pre-teleport position even if LateUpdate has not run yet.
        ResolveCarrierGameObjectIfMissing();

        if (carrierGameObject != null)
        {
            transform.position = carrierGameObject.transform.position + Vector3.up * carrierOffset;
        }

        // Save drop position (networked so clients see the dropped flag in the right place)
        DropPosition = transform.position;
        HasDropPosition = true;

        // Clear carrier
        ClearCarrierBinding();

        // Update state
        CurrentState = FlagState.Dropped;
        CarrierPlayerRef = PlayerRef.None;

        // Play drop effect
        if (!DedicatedServerPresentation.IsHeadless && dropEffect != null)
            dropEffect.Play();

        // Start auto-return countdown (evaluated server-side in FixedUpdateNetwork)
        AutoReturnTimer = TickTimer.CreateFromSeconds(Runner, autoReturnTime);

        // Notify clients
        if (CTFGameManager.Instance != null && HasStateAuthority)
        {
            CTFGameManager.Instance.RPC_ShowNotification($"{TeamUtil.DisplayName(TeamUtil.Normalize(owningTeam))} flag has been dropped!");
        }
    }

    /// <summary>
    /// SERVER: Return flag to home position. returner is the player who touched the dropped flag
    /// to return it; default (unattributed) for the auto-return timer and the raw RPC path, which
    /// have no verified player action behind them.
    /// </summary>
    public void ReturnFlag(PlayerRef returner = default)
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;

        // Player-initiated returns require active play and a valid, living, spawned teammate
        // before modifying any flag state, timer, marker, notification, or return statistic.
        if (returner != PlayerRef.None)
        {
            bool playActive = CTFGameManager.IsMatchPlayActive();
            bool playerEligible = CTFGameManager.TryValidatePlayer(Runner, returner, out _, out Team returnerTeam);
            if (!FlagInteractionGate.CanPlayerReturnFlag(
                    playActive,
                    playerEligible,
                    TeamUtil.ToNumber(returnerTeam),
                    TeamUtil.ToNumber(OwningTeamEnum),
                    CurrentState == FlagState.Dropped))
            {
                return;
            }
        }

        // Cancel auto-return if running
        AutoReturnTimer = default;
        HasDropPosition = false;

        // Clear carrier
        ClearCarrierBinding();

        // Reset state
        CurrentState = FlagState.AtHome;
        CarrierPlayerRef = PlayerRef.None;
        transform.position = HomePosition;

        if (returner != PlayerRef.None && MatchStatsManager.Instance != null)
            MatchStatsManager.Instance.RecordFlagReturn(returner);

        // Notify clients, and re-check captures for any carrier already parked in a base
        // (this flag returning home may complete a pending capture).
        if (CTFGameManager.Instance != null && HasStateAuthority)
        {
            CTFGameManager.Instance.RPC_ShowNotification($"{TeamUtil.DisplayName(TeamUtil.Normalize(owningTeam))} flag has been returned!");
            CTFGameManager.Instance.OnFlagReturnedHome();
        }
    }

    private void ResolveCarrierGameObjectIfMissing()
    {
        if (carrierGameObject == null && CarrierPlayerRef != PlayerRef.None &&
            Runner != null && Runner.IsRunning &&
            Runner.TryGetPlayerObject(CarrierPlayerRef, out NetworkObject resolvedCarrier) &&
            resolvedCarrier != null)
        {
            carrierGameObject = resolvedCarrier.gameObject;
        }
    }

    private void ClearCarrierBinding()
    {
        ResolveCarrierGameObjectIfMissing();
        if (carrierGameObject == null) return;

        FlagCarrierMarker marker = carrierGameObject.GetComponent<FlagCarrierMarker>();
        if (marker != null)
        {
            marker.SetCarryingFlag(false);
        }

        NetworkObject carrierObj = carrierGameObject.GetComponent<NetworkObject>();
        if (carrierObj != null && AreaOfInterestRegistrar.Instance != null)
            AreaOfInterestRegistrar.Instance.RemoveAlwaysInterested(carrierObj);

        carrierGameObject = null;
    }

    /// <summary>
    /// Called when flag state changes (via OnChangedRender attribute)
    /// </summary>
    private void OnStateChanged()
    {
        if (DedicatedServerPresentation.IsHeadless) return;
        UpdateVisuals();
        PlayStateCue();
    }

    /// <summary>
    /// Fires on every peer (this is an OnChangedRender callback), so no RPC is involved and no
    /// authority check is needed. Two layers: a positional cue at the flag for anyone nearby, and
    /// — when it is YOUR team's flag being taken — a flat, distance-independent alert. That second
    /// layer deliberately breaks the positional rule: it is the most match-relevant event in the
    /// game and by definition happens far away from you.
    /// </summary>
    private void PlayStateCue()
    {
        switch (CurrentState)
        {
            case FlagState.Carried:
                Audio.PlayAt(AudioCueId.FlagTaken, transform.position);
                if (LocalPlayerOwnsThisFlag()) Audio.PlayUi(AudioCueId.AlertOwnFlagTaken);
                break;

            case FlagState.Dropped:
                Audio.PlayAt(AudioCueId.FlagDropped, transform.position);
                break;

            case FlagState.AtHome:
                Audio.PlayAt(AudioCueId.FlagReturned, transform.position);
                break;
        }
    }

    /// <summary>True when this flag belongs to the local player's own team. False for spectators
    /// and for any player whose team has not replicated yet — fail toward not alerting.</summary>
    private bool LocalPlayerOwnsThisFlag()
    {
        if (Runner == null) return false;
        if (!Runner.TryGetPlayerObject(Runner.LocalPlayer, out NetworkObject localObject)) return false;
        if (localObject == null) return false;

        PlayerTeamData teamData = localObject.GetComponent<PlayerTeamData>();
        if (teamData == null || teamData.Team == Team.None) return false;

        return teamData.Team == OwningTeamEnum;
    }

    /// <summary>
    /// Called when carrier PlayerRef changes (via OnChangedRender attribute)
    /// </summary>
    private void OnCarrierPlayerRefChanged()
    {
        if (DedicatedServerPresentation.IsHeadless) return;

        // Resolve (or clear) the carrier GameObject on this peer. The marker visual itself is
        // reconciled every frame in Update() from the networked state, so it shows on every
        // peer regardless of exactly when this callback fires.
        if (CarrierPlayerRef != PlayerRef.None)
        {
            if (Runner.TryGetPlayerObject(CarrierPlayerRef, out NetworkObject networkObject))
                carrierGameObject = networkObject.gameObject;

            // "You are now the carrier" — only on the carrier's own client.
            if (Runner != null && CarrierPlayerRef == Runner.LocalPlayer)
                Audio.PlayUi(AudioCueId.FlagPickupSelf);
        }
        else
        {
            carrierGameObject = null;
        }
    }

    private static void SetCarrierMarker(GameObject carrier, bool carrying)
    {
        if (carrier == null) return; // carrier may have despawned (player left) mid-carry
        FlagCarrierMarker marker = carrier.GetComponent<FlagCarrierMarker>();
        if (marker != null) marker.SetCarryingFlag(carrying);
    }

    /// <summary>
    /// Update visual feedback based on current state
    /// </summary>
    private void UpdateVisuals()
    {
        if (flagSprite == null) return;

        switch (CurrentState)
        {
            case FlagState.AtHome:
                flagSprite.color = Color.white;
                flagSprite.enabled = true;
                break;

            case FlagState.Carried:
                flagSprite.color = new Color(1f, 1f, 1f, 0.7f); // Slightly transparent
                flagSprite.enabled = true;
                break;

            case FlagState.Dropped:
                flagSprite.color = new Color(1f, 0.5f, 0.5f); // Reddish tint
                flagSprite.enabled = true;
                break;
        }
    }

    /// <summary>
    /// Check if a specific player is carrying this flag
    /// </summary>
    public bool IsCarriedBy(PlayerRef playerRef)
    {
        return playerRef != PlayerRef.None &&
               CurrentState == FlagState.Carried &&
               CarrierPlayerRef == playerRef;
    }

    public bool IsHeldByPlayer(PlayerRef playerRef, GameObject playerObject = null)
    {
        if (CurrentState != FlagState.Carried) return false;
        if (playerRef != PlayerRef.None && CarrierPlayerRef == playerRef) return true;
        return playerObject != null && carrierGameObject == playerObject;
    }

    /// <summary>
    /// Get the distance to home position
    /// </summary>
    public float GetDistanceToHome()
    {
        return Vector3.Distance(transform.position, HomePosition);
    }

    private void OnDrawGizmos()
    {
        // Draw home position in editor
        if (Application.isPlaying && HomePosition != Vector3.zero)
        {
            Gizmos.color = owningTeam == "Team1" ? Color.blue : Color.red;
            Gizmos.DrawWireSphere(HomePosition, 0.5f);
            Gizmos.DrawLine(transform.position, HomePosition);
        }
    }
}
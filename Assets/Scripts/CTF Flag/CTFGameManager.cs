using Fusion;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Linq;
using Game.Match.Core;

/// <summary>
/// Manages Capture the Flag game mode
/// Tracks both flags and checks win conditions
/// Attach this to a GameObject in your Gameplay scene
/// </summary>
public class CTFGameManager : NetworkBehaviour
{
    public static CTFGameManager Instance { get; private set; }

    [Header("Flag References")]
    [Tooltip("Reference to Team1/Blue flag")]
    [SerializeField] private Flag team1Flag;

    [Tooltip("Reference to Team2/Red flag")]
    [SerializeField] private Flag team2Flag;

    [Header("UI References")]
    [Tooltip("Text element for notifications")]
    [SerializeField] private TextMeshProUGUI notificationText;

    [Header("Settings")]
    [Tooltip("Time in seconds to show notifications")]
    [SerializeField] private float notificationDuration = 3f;

    // Cached flag references so other systems (e.g. PlayerStatsHandler death drop) don't
    // have to do a scene-wide Find.
    public Flag Team1Flag => team1Flag;
    public Flag Team2Flag => team2Flag;

    // Lazily-cached base zones, used only for the rare flag-returned-home re-check.
    private NetworkedHomeBase[] homeBases;

    private void Awake()
    {
        // Singleton pattern
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public override void Spawned()
    {
        base.Spawned();

        // Find flags if not assigned
        if (team1Flag == null || team2Flag == null)
        {
            FindFlags();
        }
    }

    private void OnDestroy()
    {
        // Clean up singleton
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// True when the authoritative match is currently in an active play phase (Live or SuddenDeath).
    /// </summary>
    public static bool IsMatchPlayActive()
    {
        MatchManager match = MatchManager.Instance;
        return match != null && match.Object != null && match.Object.IsValid && match.IsPlayActive;
    }

    /// <summary>
    /// Validates that <paramref name="candidate"/> is the live, spawned, living canonical player
    /// avatar for a real connected player on Team1 or Team2.
    /// </summary>
    public static bool TryValidatePlayerObject(
        NetworkRunner runner,
        GameObject candidate,
        out NetworkObject playerObj,
        out PlayerRef playerRef,
        out Team playerTeam)
    {
        playerObj = null;
        playerRef = PlayerRef.None;
        playerTeam = Team.None;

        if (runner == null || !runner.IsRunning || candidate == null || !candidate.activeInHierarchy)
            return false;

        playerObj = candidate.GetComponent<NetworkObject>();
        if (playerObj == null || !playerObj.IsValid)
            return false;

        playerRef = playerObj.InputAuthority;
        bool isRealPlayer = playerRef != PlayerRef.None && playerRef.IsRealPlayer;
        bool isConnected = isRealPlayer && runner.IsPlayerValid(playerRef);
        bool isCanonical = isRealPlayer &&
                           runner.TryGetPlayerObject(playerRef, out NetworkObject registeredObj) &&
                           registeredObj != null &&
                           registeredObj.IsValid &&
                           registeredObj == playerObj;

        PlayerStatsHandler stats = playerObj.GetComponent<PlayerStatsHandler>();
        PlayerTeamData teamData = playerObj.GetComponent<PlayerTeamData>();
        playerTeam = teamData != null ? teamData.Team : Team.None;

        return FlagInteractionGate.IsPlayerEligible(
            hasStateAuthority: runner.IsServer || runner.IsSharedModeMasterClient || runner.GameMode == GameMode.Single,
            isRealPlayer: isRealPlayer,
            isConnectedPlayer: isConnected,
            isSpawnedCanonicalPlayer: isCanonical && stats != null,
            isDead: stats == null || stats.IsDead,
            currentHealth: stats != null ? stats.CurrentHealth : 0f,
            playerTeamNumber: TeamUtil.ToNumber(playerTeam));
    }

    /// <summary>
    /// Validates that <paramref name="playerRef"/> resolves to a live, spawned, living canonical
    /// player avatar on Team1 or Team2.
    /// </summary>
    public static bool TryValidatePlayer(
        NetworkRunner runner,
        PlayerRef playerRef,
        out NetworkObject playerObj,
        out Team playerTeam)
    {
        playerObj = null;
        playerTeam = Team.None;

        if (runner == null || !runner.IsRunning || playerRef == PlayerRef.None || !playerRef.IsRealPlayer)
            return false;

        if (!runner.IsPlayerValid(playerRef))
            return false;

        if (!runner.TryGetPlayerObject(playerRef, out NetworkObject registeredObj) ||
            registeredObj == null ||
            !registeredObj.IsValid ||
            registeredObj.InputAuthority != playerRef)
        {
            return false;
        }

        return TryValidatePlayerObject(runner, registeredObj.gameObject, out playerObj, out _, out playerTeam);
    }

    /// <summary>
    /// Defensively drops any flag currently held by <paramref name="player"/> (or bound to
    /// <paramref name="playerObject"/>), using cached CTFGameManager references when available
    /// and falling back to scene Flag lookup otherwise.
    /// </summary>
    public static void ClearCarriedFlagsForPlayer(
        NetworkRunner runner,
        PlayerRef player,
        GameObject playerObject = null)
    {
        if (Instance != null && Instance.Object != null && Instance.Object.IsValid && Instance.HasStateAuthority)
        {
            Instance.DropFlagsCarriedBy(player, playerObject);
            return;
        }

        if (runner == null || !runner.IsRunning) return;

        Flag[] flags = FindObjectsByType<Flag>(FindObjectsSortMode.None);
        for (int i = 0; i < flags.Length; i++)
        {
            Flag flag = flags[i];
            if (flag != null && flag.Object != null && flag.Object.IsValid &&
                flag.HasStateAuthority && flag.IsHeldByPlayer(player, playerObject))
            {
                flag.DropFlag();
            }
        }
    }

    /// <summary>
    /// Find flag objects in the scene
    /// </summary>
    private void FindFlags()
    {
        Flag[] flags = FindObjectsByType<Flag>(FindObjectsSortMode.None);
        foreach (Flag flag in flags)
        {
            if (flag == null) continue;
            Team owner = flag.OwningTeamEnum;
            if (owner == Team.Team1)
                team1Flag = flag;
            else if (owner == Team.Team2)
                team2Flag = flag;
        }

        if (team1Flag == null)
            Debug.LogError("Team1 flag not found!");

        if (team2Flag == null)
            Debug.LogError("Team2 flag not found!");
    }

    private bool EnsureFlagsResolved()
    {
        if (team1Flag == null || team2Flag == null)
            FindFlags();
        return team1Flag != null && team2Flag != null;
    }

    /// <summary>
    /// Drops any flag currently carried by <paramref name="player"/> (checking both flags).
    /// </summary>
    public void DropFlagsCarriedBy(PlayerRef player, GameObject playerObject = null)
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        EnsureFlagsResolved();

        if (team1Flag != null && team1Flag.IsHeldByPlayer(player, playerObject))
            team1Flag.DropFlag();

        if (team2Flag != null && team2Flag.IsHeldByPlayer(player, playerObject))
            team2Flag.DropFlag();
    }

    /// <summary>
    /// SERVER: Event-driven capture check. Called from a base trigger when a player enters
    /// their own base. A team scores by carrying the ENEMY flag into their base while their
    /// own flag is at home - no per-tick distance polling required.
    /// </summary>
    public void OnCarrierEnteredBase(PlayerRef carrier, Team baseTeam, GameObject carrierObject = null)
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        if (!EnsureFlagsResolved()) return;

        bool playActive = IsMatchPlayActive();
        bool carrierEligible = TryValidatePlayer(Runner, carrier, out _, out Team carrierTeam);

        // Reject dead, disconnected, despawned, or invalid carriers and immediately clean up
        // any invalid flag ownership they might still hold.
        if (!carrierEligible)
        {
            DropFlagsCarriedBy(carrier, carrierObject);
            return;
        }

        if (!playActive) return;

        if (baseTeam == Team.Team1 &&
            FlagInteractionGate.CanCaptureFlag(
                playActive,
                carrierEligible,
                TeamUtil.ToNumber(carrierTeam),
                TeamUtil.ToNumber(Team.Team1),
                team2Flag.IsCarriedBy(carrier),
                team1Flag.State == Flag.FlagState.AtHome))
        {
            if (MatchStatsManager.Instance != null) MatchStatsManager.Instance.RecordCapture(carrier);
            MatchManager.Instance.ReportCapture(Team.Team1);
        }
        else if (baseTeam == Team.Team2 &&
            FlagInteractionGate.CanCaptureFlag(
                playActive,
                carrierEligible,
                TeamUtil.ToNumber(carrierTeam),
                TeamUtil.ToNumber(Team.Team2),
                team1Flag.IsCarriedBy(carrier),
                team2Flag.State == Flag.FlagState.AtHome))
        {
            if (MatchStatsManager.Instance != null) MatchStatsManager.Instance.RecordCapture(carrier);
            MatchManager.Instance.ReportCapture(Team.Team2);
        }
    }

    /// <summary>
    /// SERVER: called when a flag returns home (the defending flag of a possible capture).
    /// Re-checks any carrier already parked in a base so they complete the capture without
    /// having to re-enter the trigger. Rare event - not a per-tick path - so the base list is
    /// found once and cached.
    /// </summary>
    public void OnFlagReturnedHome()
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        if (!IsMatchPlayActive()) return;

        if (homeBases == null || homeBases.Length == 0)
            homeBases = FindObjectsByType<NetworkedHomeBase>(FindObjectsSortMode.None);

        foreach (NetworkedHomeBase baseZone in homeBases)
        {
            if (baseZone != null) baseZone.ReevaluateOccupants();
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_ShowNotification(string message)
    {
        if (DedicatedServerPresentation.IsHeadless) return;

        if (notificationText != null)
        {
            notificationText.text = message;
            notificationText.gameObject.SetActive(true);
            CancelInvoke(nameof(HideNotification));
            Invoke(nameof(HideNotification), notificationDuration);
        }
    }

    private void HideNotification()
    {
        if (notificationText != null)
        {
            notificationText.gameObject.SetActive(false);
        }
    }

    #region Public Getters

    public bool IsGameOver() =>
        MatchManager.Instance != null &&
        (MatchManager.Instance.Phase == MatchPhase.PostMatch ||
         MatchManager.Instance.Phase == MatchPhase.Intermission);

    /// <summary>
    /// Is this player currently carrying either flag? Derived purely from the flags'
    /// [Networked] state (CurrentState + CarrierPlayerRef), so it is safe to read inside
    /// FixedUpdateNetwork/Simulate on a predicting client — unlike FlagCarrierMarker's
    /// local bool, which is render-path state and lags/never rewinds on resimulation.
    /// </summary>
    public bool IsCarrying(PlayerRef player)
    {
        return (team1Flag != null && team1Flag.IsCarriedBy(player)) ||
               (team2Flag != null && team2Flag.IsCarriedBy(player));
    }

    public int GetPlayerCount()
    {
        if (Runner == null) return 0;
        return Runner.ActivePlayers.Count();
    }

    #endregion
}
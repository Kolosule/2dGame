using System;
using Fusion;
using UnityEngine;
using Game.Stats.Core;

/// <summary>
/// Single central, always-interested source of per-player match stats (kills, deaths, captures,
/// coins deposited, flag carry time, flag returns) plus the small subset of identity/state
/// (team, display name, alive/dead) the scoreboard needs for every player regardless of distance.
///
/// AoI applies per NetworkObject, not per component: a stats component living on each player's
/// own (AoI-culled) avatar would force that whole avatar object always-interested for every
/// viewer, defeating AoI at 20-player scale. This is a scene singleton instead -- mark its
/// GameObject with AlwaysInterestedMarker in the inspector, exactly like TeamScoreManager and
/// MatchManager.
///
/// Physical Entries slots (0 .. RosterCapacity - 1) are reusable and decoupled from Photon's
/// monotonically increasing PlayerIds; each active PlayerStatEntry carries its owner's PlayerId
/// so every client and late joiner resolves the same mapping from replicated state.
/// </summary>
public class MatchStatsManager : NetworkBehaviour
{
    public static MatchStatsManager Instance { get; private set; }

    /// <summary>Matches GameNetworkManager.maxPlayers (20 concurrent players); slots are reusable.</summary>
    public const int RosterCapacity = 20;

    [Networked, Capacity(RosterCapacity)]
    public NetworkArray<PlayerStatEntry> Entries { get; }

    [Header("Overall score weights (tunable -- see the design spec's weight table)")]
    [SerializeField] private float killWeight = 10f;
    [SerializeField] private float deathWeight = -10f;
    [SerializeField] private float coinWeight = 0.75f;
    [SerializeField] private float flagCarrySecondWeight = 1f;
    [SerializeField] private float flagReturnWeight = 20f;

    public ScoreWeights Weights => new ScoreWeights
    {
        Kill = killWeight,
        Death = deathWeight,
        Coin = coinWeight,
        FlagCarrySecond = flagCarrySecondWeight,
        FlagReturn = flagReturnWeight
    };

    // SERVER-only, never networked: each slot's earned score (deaths excluded) when its occupant's
    // current life began, so LifePoints() can report what they earned since. Indexed by physical
    // roster slot (0 .. RosterCapacity - 1) and always cleared before a slot is reused. Seeded by
    // RegisterPlayer / RestoreEntry -- not by the avatar's Spawned(), which runs BEFORE RestoreEntry
    // and would count a rejoiner's restored stats as points earned this life.
    private readonly float[] lifeStartScore = new float[RosterCapacity];

    private bool IsSpawnedAndValid => Object != null && Object.IsValid;
    private bool CanMutateAuthorityState => IsSpawnedAndValid && HasStateAuthority;

    public int ActivePlayerCount
    {
        get
        {
            if (!IsSpawnedAndValid) return 0;
            int count = 0;
            for (int i = 0; i < RosterCapacity; i++)
            {
                PlayerStatEntry entry = Entries.Get(i);
                if (entry.Active && RosterIndex.IsValidPlayerId(entry.PlayerId))
                    count++;
            }
            return count;
        }
    }

    private void Awake()
    {
        // Never Destroy() a spawned NetworkObject locally (desyncs Fusion's object table on this
        // peer); disable the duplicate and leave it inert, matching TeamScoreManager's guard.
        if (Instance != null && Instance != this) { enabled = false; return; }
        Instance = this;
        Array.Clear(lifeStartScore, 0, lifeStartScore.Length);
    }

    public override void Spawned()
    {
        // NetworkedSpawnManager appears earlier in Gameplay.unity and may have already registered
        // initial players during RegisterSceneObjects before this Spawned() runs; preserve active
        // slots and normalize only unoccupied slots.
        for (int i = 0; i < RosterCapacity; i++)
        {
            PlayerStatEntry entry = Entries.Get(i);
            if (!entry.Active)
            {
                lifeStartScore[i] = 0f;
                if (HasStateAuthority)
                    Entries.Set(i, CreateClearedEntry());
            }
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        Array.Clear(lifeStartScore, 0, lifeStartScore.Length);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// SERVER: create/refresh a player's roster entry in a reusable physical slot. Called once at
    /// spawn from NetworkedSpawnManager.TrySpawnPlayer, which already knows the resolved team --
    /// so this sets Team directly and does not depend on PlayerTeamData.SetTeam's mirror having run first.
    /// </summary>
    public bool RegisterPlayer(int playerId, int team, string displayName)
    {
        if (!CanMutateAuthorityState) return false;
        if (!RosterIndex.IsValidPlayerId(playerId))
        {
            Debug.LogWarning($"MatchStatsManager.RegisterPlayer: invalid playerId {playerId} ignored.");
            return false;
        }

        Span<int> slotPlayerIds = stackalloc int[RosterCapacity];
        ReadSlotOwners(slotPlayerIds);
        if (!RosterIndex.TryAllocate(slotPlayerIds, playerId, out int index, out bool alreadyRegistered))
        {
            Debug.LogError($"MatchStatsManager.RegisterPlayer: cannot register playerId {playerId}; " +
                           $"all {RosterCapacity} roster slots are already occupied.");
            return false;
        }

        if (alreadyRegistered)
        {
            PlayerStatEntry existing = Entries.Get(index);
            existing.Team = (byte)team;
            existing.DisplayName = displayName ?? string.Empty;
            Entries.Set(index, existing);
            return true;
        }

        ClearSlot(index);
        Entries.Set(index, new PlayerStatEntry
        {
            Active = true,
            PlayerId = playerId,
            Team = (byte)team,
            DisplayName = displayName ?? string.Empty,
            IsDead = false,
            Kills = 0,
            Deaths = 0,
            Captures = 0,
            CoinsDeposited = 0,
            FlagCarrySeconds = 0,
            FlagReturns = 0
        });
        lifeStartScore[index] = 0f;
        return true;
    }

    /// <summary>
    /// SERVER: recreate a reconnecting player's roster entry under their NEW PlayerId in a free
    /// reusable slot, carrying the counters saved when they dropped and seeding lifeStartScore from
    /// their restored earned score so the fresh post-reconnect life begins at 0 life points.
    /// </summary>
    public bool RestoreEntry(int playerId, int team, string displayName, ReconnectHeldSlot slot)
    {
        if (!CanMutateAuthorityState || slot == null) return false;
        if (!RosterIndex.IsValidPlayerId(playerId))
        {
            Debug.LogWarning($"MatchStatsManager.RestoreEntry: invalid playerId {playerId} ignored.");
            return false;
        }

        Span<int> slotPlayerIds = stackalloc int[RosterCapacity];
        ReadSlotOwners(slotPlayerIds);
        if (!RosterIndex.TryAllocate(slotPlayerIds, playerId, out int index, out bool alreadyRegistered))
        {
            Debug.LogError($"MatchStatsManager.RestoreEntry: cannot restore playerId {playerId}; " +
                           $"all {RosterCapacity} roster slots are already occupied.");
            return false;
        }

        if (!alreadyRegistered)
            ClearSlot(index);

        PlayerStatEntry restored = new PlayerStatEntry
        {
            Active = true,
            PlayerId = playerId,
            Team = (byte)team,
            DisplayName = displayName ?? string.Empty,
            IsDead = false,
            Kills = slot.Kills,
            Deaths = slot.Deaths,
            Captures = slot.Captures,
            CoinsDeposited = slot.CoinsDeposited,
            FlagCarrySeconds = slot.FlagCarrySeconds,
            FlagReturns = slot.FlagReturns
        };
        Entries.Set(index, restored);
        lifeStartScore[index] = EarnedScore(restored);
        return true;
    }

    /// <summary>
    /// SERVER: scrub and free a departing player's physical roster slot (including lifeStartScore)
    /// so a future joiner reusing that slot starts completely clean. Must be called AFTER reconnect
    /// state capture (GameNetworkManager.ServerCaptureForReconnect).
    /// </summary>
    public bool ReleasePlayer(int playerId)
    {
        if (!CanMutateAuthorityState || !RosterIndex.IsValidPlayerId(playerId))
            return false;

        Span<int> slotPlayerIds = stackalloc int[RosterCapacity];
        ReadSlotOwners(slotPlayerIds);
        if (!RosterIndex.TryRelease(slotPlayerIds, playerId, out int releasedIndex))
            return false;

        ClearSlot(releasedIndex);
        return true;
    }

    /// <summary>SERVER: clear all roster slots and life-score baselines for a match reset.</summary>
    public void ResetAll()
    {
        Array.Clear(lifeStartScore, 0, lifeStartScore.Length);
        if (!CanMutateAuthorityState) return;

        for (int i = 0; i < RosterCapacity; i++)
            ClearSlot(i);
    }

    /// <summary>SERVER: mirrors a team reassignment after the entry already exists (e.g. a team switch).</summary>
    public void SetTeam(int playerId, int team)
    {
        if (!TryGetMutable(playerId, out int index, out var entry)) return;
        entry.Team = (byte)team;
        Entries.Set(index, entry);
    }

    public void SetDead(int playerId, bool isDead)
    {
        if (!TryGetMutable(playerId, out int index, out var entry)) return;
        entry.IsDead = isDead;
        Entries.Set(index, entry);
    }

    public void RecordKill(PlayerRef attacker)
    {
        if (!attacker.IsRealPlayer) return;
        if (!TryGetMutable(attacker.PlayerId, out int index, out var entry)) return;
        entry.Kills++;
        Entries.Set(index, entry);
    }

    public void RecordDeath(PlayerRef player)
    {
        if (!player.IsRealPlayer) return;
        if (!TryGetMutable(player.PlayerId, out int index, out var entry)) return;
        entry.Deaths++;
        Entries.Set(index, entry);
    }

    public void RecordCapture(PlayerRef carrier)
    {
        if (!carrier.IsRealPlayer) return;
        if (!TryGetMutable(carrier.PlayerId, out int index, out var entry)) return;
        entry.Captures++;
        Entries.Set(index, entry);
    }

    public void RecordDeposit(PlayerRef player, int points)
    {
        if (!player.IsRealPlayer || points <= 0) return;
        if (!TryGetMutable(player.PlayerId, out int index, out var entry)) return;
        entry.CoinsDeposited += points;
        Entries.Set(index, entry);
    }

    public void RecordFlagCarrySeconds(PlayerRef carrier, int seconds)
    {
        if (!carrier.IsRealPlayer || seconds <= 0) return;
        if (!TryGetMutable(carrier.PlayerId, out int index, out var entry)) return;
        entry.FlagCarrySeconds += seconds;
        Entries.Set(index, entry);
    }

    public void RecordFlagReturn(PlayerRef returner)
    {
        if (!returner.IsRealPlayer) return;
        if (!TryGetMutable(returner.PlayerId, out int index, out var entry)) return;
        entry.FlagReturns++;
        Entries.Set(index, entry);
    }

    /// <summary>Read accessor for server and clients (including late joiners). False when not registered.</summary>
    public bool TryGetEntry(int playerId, out PlayerStatEntry entry)
    {
        entry = default;
        if (!TryGetSlotIndex(playerId, out int index)) return false;
        entry = Entries.Get(index);
        return entry.Active;
    }

    /// <summary>Resolves the physical Entries slot index currently assigned to playerId on any peer.</summary>
    public bool TryGetSlotIndex(int playerId, out int slotIndex)
    {
        if (!IsSpawnedAndValid || !RosterIndex.IsValidPlayerId(playerId))
        {
            slotIndex = -1;
            return false;
        }

        Span<int> slotPlayerIds = stackalloc int[RosterCapacity];
        ReadSlotOwners(slotPlayerIds);
        return RosterIndex.TryResolve(slotPlayerIds, playerId, out slotIndex);
    }

    /// <summary>SERVER: a new life starts now (respawn); LifePoints() counts from here.</summary>
    public void BeginLife(int playerId)
    {
        if (!TryGetMutable(playerId, out int index, out var entry)) return;
        lifeStartScore[index] = EarnedScore(entry);
    }

    /// <summary>
    /// SERVER: overall-score points earned since this player's current life began, excluding the
    /// death penalty (it is the death being rewarded against, not something earned). Never negative.
    /// </summary>
    public float LifePoints(int playerId)
    {
        if (!TryGetMutable(playerId, out int index, out var entry)) return 0f;
        return Mathf.Max(0f, EarnedScore(entry) - lifeStartScore[index]);
    }

    private float EarnedScore(PlayerStatEntry e) =>
        ScoreFormula.Compute(e.Kills, 0, e.CoinsDeposited, e.FlagCarrySeconds, e.FlagReturns, Weights);

    private void ReadSlotOwners(Span<int> slotPlayerIds)
    {
        for (int i = 0; i < RosterCapacity; i++)
        {
            PlayerStatEntry entry = Entries.Get(i);
            slotPlayerIds[i] = entry.Active && RosterIndex.IsValidPlayerId(entry.PlayerId)
                ? entry.PlayerId
                : RosterIndex.UnassignedPlayerId;
        }
    }

    private static PlayerStatEntry CreateClearedEntry() => new PlayerStatEntry
    {
        Active = false,
        PlayerId = RosterIndex.UnassignedPlayerId
    };

    private void ClearSlot(int index)
    {
        Entries.Set(index, CreateClearedEntry());
        lifeStartScore[index] = 0f;
    }

    private bool TryGetMutable(int playerId, out int index, out PlayerStatEntry entry)
    {
        index = -1;
        entry = default;
        if (!CanMutateAuthorityState || !RosterIndex.IsValidPlayerId(playerId)) return false;

        Span<int> slotPlayerIds = stackalloc int[RosterCapacity];
        ReadSlotOwners(slotPlayerIds);
        if (!RosterIndex.TryResolve(slotPlayerIds, playerId, out index)) return false;

        entry = Entries.Get(index);
        if (!entry.Active)
        {
            index = -1;
            entry = default;
            return false;
        }
        return true;
    }
}

/// <summary>
/// One player's replicated match stats, plus the identity/state slice (including PlayerId) that
/// every client needs regardless of AoI distance to resolve scoreboard rows from reusable slots.
/// </summary>
public struct PlayerStatEntry : INetworkStruct
{
    public NetworkBool Active;
    public int PlayerId;
    public byte Team;
    // _16 matches LobbyProtocol.MaxNicknameChars, the cap SanitizeNickname actually enforces.
    // (MaxNicknameBytes = 64 is the UTF-8 wire budget for the lobby message -- a different unit.)
    public NetworkString<_16> DisplayName;
    public NetworkBool IsDead;
    public int Kills;
    public int Deaths;
    public int Captures;
    public int CoinsDeposited;
    public int FlagCarrySeconds;
    public int FlagReturns;
}

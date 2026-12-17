using System;

namespace Game.Stats.Core
{
    /// <summary>
    /// Maps arbitrary non-negative Photon Fusion PlayerIds onto a fixed-capacity table of reusable
    /// physical roster slots (0 .. capacity - 1).
    ///
    /// Negative PlayerIds (including PlayerRef.None = -1 and PlayerRef.MasterClient = -2) are
    /// invalid and rejected by every operation.
    /// </summary>
    public sealed class RosterIndex
    {
        public const int DefaultCapacity = 20;
        public const int UnassignedPlayerId = -1;

        private readonly int[] slotPlayerIds;
        private int activeCount;

        public int Capacity => slotPlayerIds.Length;
        public int ActiveCount => activeCount;

        public RosterIndex(int capacity = DefaultCapacity)
        {
            if (capacity < 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Roster capacity cannot be negative.");

            slotPlayerIds = capacity == 0 ? Array.Empty<int>() : new int[capacity];
            ResetSlots(slotPlayerIds);
        }

        public static bool IsValidPlayerId(int playerId) => playerId >= 0;

        public static void ResetSlots(Span<int> slotPlayerIds)
        {
            slotPlayerIds.Fill(UnassignedPlayerId);
        }

        public static bool TryResolve(ReadOnlySpan<int> slotPlayerIds, int playerId, out int index)
        {
            if (!IsValidPlayerId(playerId))
            {
                index = -1;
                return false;
            }

            for (int i = 0; i < slotPlayerIds.Length; i++)
            {
                if (slotPlayerIds[i] == playerId)
                {
                    index = i;
                    return true;
                }
            }

            index = -1;
            return false;
        }

        public static bool TryAllocate(Span<int> slotPlayerIds, int playerId, out int index, out bool alreadyRegistered)
        {
            if (!IsValidPlayerId(playerId))
            {
                index = -1;
                alreadyRegistered = false;
                return false;
            }

            int firstFree = -1;
            for (int i = 0; i < slotPlayerIds.Length; i++)
            {
                int owner = slotPlayerIds[i];
                if (owner == playerId)
                {
                    index = i;
                    alreadyRegistered = true;
                    return true;
                }

                if (firstFree < 0 && owner == UnassignedPlayerId)
                    firstFree = i;
            }

            if (firstFree < 0)
            {
                index = -1;
                alreadyRegistered = false;
                return false;
            }

            slotPlayerIds[firstFree] = playerId;
            index = firstFree;
            alreadyRegistered = false;
            return true;
        }

        public static bool TryRelease(Span<int> slotPlayerIds, int playerId, out int releasedIndex)
        {
            if (!IsValidPlayerId(playerId))
            {
                releasedIndex = -1;
                return false;
            }

            for (int i = 0; i < slotPlayerIds.Length; i++)
            {
                if (slotPlayerIds[i] == playerId)
                {
                    slotPlayerIds[i] = UnassignedPlayerId;
                    releasedIndex = i;
                    return true;
                }
            }

            releasedIndex = -1;
            return false;
        }

        public bool TryResolve(int playerId, out int index) =>
            TryResolve(slotPlayerIds, playerId, out index);

        public bool TryAllocate(int playerId, out int index) =>
            TryAllocate(playerId, out index, out _);

        public bool TryAllocate(int playerId, out int index, out bool alreadyRegistered)
        {
            bool ok = TryAllocate(slotPlayerIds, playerId, out index, out alreadyRegistered);
            if (ok && !alreadyRegistered)
                activeCount++;
            return ok;
        }

        public bool TryRelease(int playerId, out int releasedIndex)
        {
            bool ok = TryRelease(slotPlayerIds, playerId, out releasedIndex);
            if (ok)
                activeCount--;
            return ok;
        }

        public bool Release(int playerId) => TryRelease(playerId, out _);

        public int GetPlayerIdAt(int slotIndex)
        {
            if ((uint)slotIndex >= (uint)slotPlayerIds.Length)
                throw new ArgumentOutOfRangeException(nameof(slotIndex));
            return slotPlayerIds[slotIndex];
        }

        public void Clear()
        {
            ResetSlots(slotPlayerIds);
            activeCount = 0;
        }
    }
}

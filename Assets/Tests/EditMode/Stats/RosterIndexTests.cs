using System;
using System.Collections.Generic;
using NUnit.Framework;
using Game.Stats.Core;

public class RosterIndexTests
{
    [Test]
    public void HighAndBoundaryPlayerIds_AllocateAndResolve_Including19_20_21_48_AndHigher()
    {
        var roster = new RosterIndex(RosterIndex.DefaultCapacity);
        int[] ids = { 0, 5, 19, 20, 21, 48, 250, int.MaxValue };

        for (int expectedSlot = 0; expectedSlot < ids.Length; expectedSlot++)
        {
            int playerId = ids[expectedSlot];
            Assert.IsTrue(roster.TryAllocate(playerId, out int allocatedSlot, out bool alreadyRegistered),
                $"PlayerId {playerId} should allocate cleanly.");
            Assert.IsFalse(alreadyRegistered);
            Assert.AreEqual(expectedSlot, allocatedSlot);
            Assert.IsTrue(roster.TryResolve(playerId, out int resolvedSlot));
            Assert.AreEqual(expectedSlot, resolvedSlot);
            Assert.AreEqual(playerId, roster.GetPlayerIdAt(expectedSlot));
        }

        Assert.AreEqual(ids.Length, roster.ActiveCount);
    }

    [Test]
    public void NegativePlayerIds_AreRejectedAcrossAllOperations()
    {
        var roster = new RosterIndex(RosterIndex.DefaultCapacity);
        int[] invalidIds = { -1, -2, -20, int.MinValue };

        foreach (int invalidId in invalidIds)
        {
            Assert.IsFalse(RosterIndex.IsValidPlayerId(invalidId));
            Assert.IsFalse(roster.TryAllocate(invalidId, out int allocatedIndex, out bool alreadyRegistered));
            Assert.AreEqual(-1, allocatedIndex);
            Assert.IsFalse(alreadyRegistered);
            Assert.IsFalse(roster.TryResolve(invalidId, out int resolvedIndex));
            Assert.AreEqual(-1, resolvedIndex);
            Assert.IsFalse(roster.TryRelease(invalidId, out int releasedIndex));
            Assert.AreEqual(-1, releasedIndex);
        }

        Assert.AreEqual(0, roster.ActiveCount);
    }

    [Test]
    public void ZeroCapacityRejectsEverything_AndNegativeCapacityThrows()
    {
        var zeroRoster = new RosterIndex(0);
        Assert.AreEqual(0, zeroRoster.Capacity);
        Assert.IsFalse(zeroRoster.TryAllocate(0, out int allocIdx));
        Assert.AreEqual(-1, allocIdx);
        Assert.IsFalse(zeroRoster.TryResolve(0, out int resolveIdx));
        Assert.AreEqual(-1, resolveIdx);
        Assert.IsFalse(RosterIndex.TryAllocate(Span<int>.Empty, 20, out _, out _));
        Assert.IsFalse(RosterIndex.TryResolve(ReadOnlySpan<int>.Empty, 20, out _));

        Assert.Throws<ArgumentOutOfRangeException>(() => new RosterIndex(-1));
    }

    [Test]
    public void TwentySimultaneousPlayers_WithNonSequentialIds_OccupyDistinctPhysicalSlots()
    {
        var roster = new RosterIndex(RosterIndex.DefaultCapacity);
        int[] nonSequentialIds =
        {
            0, 3, 7, 12, 19, 20, 21, 27, 33, 41,
            48, 59, 72, 88, 105, 134, 199, 312, 640, 1200
        };
        Assert.AreEqual(20, nonSequentialIds.Length);

        var usedSlots = new HashSet<int>();
        foreach (int id in nonSequentialIds)
        {
            Assert.IsTrue(roster.TryAllocate(id, out int slot));
            Assert.That(slot, Is.InRange(0, 19));
            Assert.IsTrue(usedSlots.Add(slot), $"Physical slot {slot} must not be assigned twice.");
        }

        Assert.AreEqual(20, roster.ActiveCount);

        foreach (int id in nonSequentialIds)
        {
            Assert.IsTrue(roster.TryResolve(id, out int slot));
            Assert.AreEqual(id, roster.GetPlayerIdAt(slot));
        }
    }

    [Test]
    public void DuplicateRegistration_ReusesExistingSlot_AndFullCapacityRejectsOnlyTwentyFirstDistinctPlayer()
    {
        var roster = new RosterIndex(RosterIndex.DefaultCapacity);

        Assert.IsTrue(roster.TryAllocate(48, out int firstSlot, out bool firstDuplicate));
        Assert.IsFalse(firstDuplicate);
        Assert.AreEqual(1, roster.ActiveCount);

        // Duplicate registration while below capacity keeps the same slot and count.
        Assert.IsTrue(roster.TryAllocate(48, out int secondSlot, out bool secondDuplicate));
        Assert.IsTrue(secondDuplicate);
        Assert.AreEqual(firstSlot, secondSlot);
        Assert.AreEqual(1, roster.ActiveCount);

        // Fill remaining 19 slots with distinct high IDs.
        for (int i = 0; i < 19; i++)
            Assert.IsTrue(roster.TryAllocate(100 + i * 3, out _));

        Assert.AreEqual(20, roster.ActiveCount);

        // Duplicate registration at full capacity still resolves to the existing slot.
        Assert.IsTrue(roster.TryAllocate(48, out int fullDuplicateSlot, out bool fullDuplicate));
        Assert.IsTrue(fullDuplicate);
        Assert.AreEqual(firstSlot, fullDuplicateSlot);

        // 21st distinct player is rejected without altering existing occupants.
        Assert.IsFalse(roster.TryAllocate(999, out int rejectedSlot, out bool rejectedDuplicate));
        Assert.AreEqual(-1, rejectedSlot);
        Assert.IsFalse(rejectedDuplicate);
        Assert.AreEqual(20, roster.ActiveCount);
        Assert.IsTrue(roster.TryResolve(48, out int preservedSlot));
        Assert.AreEqual(firstSlot, preservedSlot);
    }

    [Test]
    public void RepeatedJoinsAndDepartures_ExceedingTwentyCumulativeConnections_ReuseSlotsCleanly()
    {
        var roster = new RosterIndex(RosterIndex.DefaultCapacity);
        var activeIds = new List<int>();

        // 70 cumulative connections cycling through 20 physical slots.
        for (int nextPlayerId = 0; nextPlayerId < 70; nextPlayerId++)
        {
            if (activeIds.Count == RosterIndex.DefaultCapacity)
            {
                // Depart in non-FIFO order to exercise interior holes as well as front/back slots.
                int removePos = (nextPlayerId * 7) % activeIds.Count;
                int departingId = activeIds[removePos];
                activeIds.RemoveAt(removePos);

                Assert.IsTrue(roster.TryRelease(departingId, out int freedSlot));
                Assert.That(freedSlot, Is.InRange(0, 19));
                Assert.IsFalse(roster.TryResolve(departingId, out _));
                // Stale / duplicate release is a safe no-op.
                Assert.IsFalse(roster.TryRelease(departingId, out int staleSlot));
                Assert.AreEqual(-1, staleSlot);
            }

            Assert.IsTrue(roster.TryAllocate(nextPlayerId, out int assignedSlot));
            Assert.That(assignedSlot, Is.InRange(0, 19));
            activeIds.Add(nextPlayerId);
            Assert.AreEqual(activeIds.Count, roster.ActiveCount);

            foreach (int liveId in activeIds)
                Assert.IsTrue(roster.TryResolve(liveId, out _), $"Active PlayerId {liveId} must remain resolvable.");
        }
    }

    [Test]
    public void Clear_ResetsAllSlotsAndCount_ForFreshMatchInitialization()
    {
        var roster = new RosterIndex(RosterIndex.DefaultCapacity);
        Assert.IsTrue(roster.TryAllocate(20, out _));
        Assert.IsTrue(roster.TryAllocate(21, out _));
        Assert.IsTrue(roster.TryAllocate(48, out _));
        Assert.AreEqual(3, roster.ActiveCount);

        roster.Clear();

        Assert.AreEqual(0, roster.ActiveCount);
        for (int slot = 0; slot < roster.Capacity; slot++)
            Assert.AreEqual(RosterIndex.UnassignedPlayerId, roster.GetPlayerIdAt(slot));

        Assert.IsFalse(roster.TryResolve(20, out _));
        Assert.IsFalse(roster.TryResolve(21, out _));
        Assert.IsFalse(roster.TryResolve(48, out _));

        Assert.IsTrue(roster.TryAllocate(99, out int freshSlot));
        Assert.AreEqual(0, freshSlot);
    }
}

using Game.Match.Core;
using NUnit.Framework;

public class FlagInteractionGateTests
{
    [Test]
    public void LivingSpawnedConnectedPlayerOnValidTeamIsEligible()
    {
        Assert.IsTrue(FlagInteractionGate.IsPlayerEligible(
            hasStateAuthority: true,
            isRealPlayer: true,
            isConnectedPlayer: true,
            isSpawnedCanonicalPlayer: true,
            isDead: false,
            currentHealth: 100f,
            playerTeamNumber: 1));

        Assert.IsTrue(FlagInteractionGate.IsPlayerEligible(
            hasStateAuthority: true,
            isRealPlayer: true,
            isConnectedPlayer: true,
            isSpawnedCanonicalPlayer: true,
            isDead: false,
            currentHealth: 0.5f,
            playerTeamNumber: 2));
    }

    [TestCase(false, true, true, true, false, 100f, 1, Description = "Non-authority cannot validate")]
    [TestCase(true, false, true, true, false, 100f, 1, Description = "Non-real PlayerRef rejected")]
    [TestCase(true, true, false, true, false, 100f, 1, Description = "Disconnected player rejected")]
    [TestCase(true, true, true, false, false, 100f, 1, Description = "Unregistered or despawned object rejected")]
    [TestCase(true, true, true, true, true, 100f, 1, Description = "IsDead player rejected")]
    [TestCase(true, true, true, true, false, 0f, 1, Description = "Zero-HP player rejected")]
    [TestCase(true, true, true, true, false, -5f, 2, Description = "Negative-HP player rejected")]
    [TestCase(true, true, true, true, false, 100f, 0, Description = "Unassigned Team.None rejected")]
    [TestCase(true, true, true, true, false, 100f, 3, Description = "AI Team3 rejected")]
    public void IneligiblePlayersAreRejected(
        bool hasAuthority,
        bool isReal,
        bool isConnected,
        bool isSpawned,
        bool isDead,
        float health,
        int teamNumber)
    {
        Assert.IsFalse(FlagInteractionGate.IsPlayerEligible(
            hasAuthority, isReal, isConnected, isSpawned, isDead, health, teamNumber));
    }

    [TestCase(1, 2, true)]
    [TestCase(2, 1, true)]
    [TestCase(1, 1, false)]
    [TestCase(2, 2, false)]
    [TestCase(1, 0, false)]
    [TestCase(0, 2, false)]
    public void PickupRequiresActivePlayEligiblePlayerAndEnemyFlag(int playerTeam, int flagTeam, bool expected)
    {
        Assert.AreEqual(expected, FlagInteractionGate.CanPlayerPickupFlag(
            isPlayActive: true,
            isPlayerEligible: playerTeam == 1 || playerTeam == 2,
            playerTeamNumber: playerTeam,
            flagTeamNumber: flagTeam,
            isFlagAlreadyCarried: false));

        Assert.IsFalse(FlagInteractionGate.CanPlayerPickupFlag(
            isPlayActive: false,
            isPlayerEligible: true,
            playerTeamNumber: playerTeam,
            flagTeamNumber: flagTeam,
            isFlagAlreadyCarried: false));

        Assert.IsFalse(FlagInteractionGate.CanPlayerPickupFlag(
            isPlayActive: true,
            isPlayerEligible: false,
            playerTeamNumber: playerTeam,
            flagTeamNumber: flagTeam,
            isFlagAlreadyCarried: false));

        Assert.IsFalse(FlagInteractionGate.CanPlayerPickupFlag(
            isPlayActive: true,
            isPlayerEligible: true,
            playerTeamNumber: playerTeam,
            flagTeamNumber: flagTeam,
            isFlagAlreadyCarried: true));
    }

    [TestCase(1, 1, true)]
    [TestCase(2, 2, true)]
    [TestCase(1, 2, false)]
    [TestCase(2, 1, false)]
    public void PlayerReturnRequiresActivePlayEligibleTeammateAndDroppedFlag(int playerTeam, int flagTeam, bool expected)
    {
        Assert.AreEqual(expected, FlagInteractionGate.CanPlayerReturnFlag(
            isPlayActive: true,
            isPlayerEligible: true,
            playerTeamNumber: playerTeam,
            flagTeamNumber: flagTeam,
            isFlagDropped: true));

        Assert.IsFalse(FlagInteractionGate.CanPlayerReturnFlag(
            isPlayActive: false,
            isPlayerEligible: true,
            playerTeamNumber: playerTeam,
            flagTeamNumber: flagTeam,
            isFlagDropped: true));

        Assert.IsFalse(FlagInteractionGate.CanPlayerReturnFlag(
            isPlayActive: true,
            isPlayerEligible: false,
            playerTeamNumber: playerTeam,
            flagTeamNumber: flagTeam,
            isFlagDropped: true));

        Assert.IsFalse(FlagInteractionGate.CanPlayerReturnFlag(
            isPlayActive: true,
            isPlayerEligible: true,
            playerTeamNumber: playerTeam,
            flagTeamNumber: flagTeam,
            isFlagDropped: false));
    }

    [Test]
    public void CaptureRequiresActivePlayEligibleAlliedCarrierEnemyFlagAndOwnFlagHome()
    {
        Assert.IsTrue(FlagInteractionGate.CanCaptureFlag(true, true, 1, 1, true, true));
        Assert.IsTrue(FlagInteractionGate.CanCaptureFlag(true, true, 2, 2, true, true));

        Assert.IsFalse(FlagInteractionGate.CanCaptureFlag(false, true, 1, 1, true, true), "Inactive phase");
        Assert.IsFalse(FlagInteractionGate.CanCaptureFlag(true, false, 1, 1, true, true), "Dead/invalid carrier");
        Assert.IsFalse(FlagInteractionGate.CanCaptureFlag(true, true, 1, 2, true, true), "Enemy base");
        Assert.IsFalse(FlagInteractionGate.CanCaptureFlag(true, true, 1, 1, false, true), "Not carrying enemy flag");
        Assert.IsFalse(FlagInteractionGate.CanCaptureFlag(true, true, 1, 1, true, false), "Own flag not at home");
    }
}
